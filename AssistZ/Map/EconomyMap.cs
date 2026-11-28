using System.Globalization;
using System.Xml;

namespace AssistZ.Map
{
    /// <summary>A lootable building: its type (a group in mapgroupproto.xml) and where it stands, in world metres (x east, z north).</summary>
    public readonly record struct LootBuilding(string Type, float X, float Z);

    /// <summary>What a building type can hold: the game's usages for it (Industrial, Farm, Military, ...) and the item categories its containers take.</summary>
    public sealed record BuildingProto(string Type, IReadOnlySet<string> Usages, IReadOnlySet<string> Categories);

    /// <summary>A static contaminated (gas) zone from cfgeffectarea.json: centre and radius in world metres. A danger area, and where "ContaminatedArea" loot spawns.</summary>
    public readonly record struct ContaminatedZone(string Name, float X, float Z, float Radius);

    /// <summary>A place an event can spawn (cfgeventspawns.xml): heli crashes, convoys, police cars, locked containers, vehicles.</summary>
    public readonly record struct EventSpawn(string Event, float X, float Z);

    /// <summary>An item as the economy spawns it: its category (tools, weapons, ...) and the usages it spawns in.</summary>
    /// <param name="Values">The loot tiers it spawns in (Tier1 to Tier4, Unique); empty = any tier.</param>
    public sealed record ItemType(string Name, string? Category, IReadOnlySet<string> Usages, IReadOnlySet<string> Values)
    {
        public ItemType(string name, string? category, IReadOnlySet<string> usages) : this(name, category, usages, new HashSet<string>()) { }
    }

    /// <summary>
    /// A map's loot, from the game's own Central Economy files, which Bohemia publishes per map (github.com/BohemiaInteractive/DayZ-Central-Economy, Arma and DayZ Public License Share Alike: attribution, non-commercial, DayZ and Arma only). The app fetches them at run time; the repo holds none (docs/PLAN.md, the map).
    /// The game's rule, without loot tiers: an item can spawn in a building when one of the building's usages is one of the item's, and one of the building's containers takes the item's category.
    /// </summary>
    public sealed class EconomyMap
    {
        public string MapName { get; }
        public IReadOnlyList<LootBuilding> Buildings { get; }
        public IReadOnlyDictionary<string, BuildingProto> Protos { get; }
        public IReadOnlyDictionary<string, ItemType> Items { get; }
        public IReadOnlyList<ContaminatedZone> Zones { get; }
        public IReadOnlyList<EventSpawn> Events { get; private set; } = Array.Empty<EventSpawn>();

        /// <summary>The loot tier names in their bit order in areaflags.map's value plane (cfglimitsdefinition.xml valueflags).</summary>
        public static readonly string[] TierNames = { "Tier1", "Tier2", "Tier3", "Tier4", "Unique" };

        /// <summary>An item's tiers as bits in that order; 0 = no value tags, so any tier.</summary>
        public static byte TierMask(ItemType item)
        {
            byte m = 0;
            for (int i = 0; i < TierNames.Length; i++)
                if (item.Values.Contains(TierNames[i])) m |= (byte)(1 << i);
            return m;
        }

        /// <summary>Each building's tier bits from areaflags.map (TierMap), in Buildings order; null until loaded.</summary>
        public byte[]? BuildingTiers { get; private set; }

        public EconomyMap WithTiers(byte[] tiers)
        {
            if (tiers.Length != Buildings.Count) throw new ArgumentException($"{tiers.Length} tiers for {Buildings.Count} buildings");
            BuildingTiers = tiers;
            return this;
        }

        /// <summary>The game's tier rule: an item with value tags spawns only where the area has one of them; an item without, anywhere.</summary>
        public static bool InTier(byte areaTiers, byte itemMask) => itemMask == 0 || (areaTiers & itemMask) != 0;

        /// <summary>The map's event spawn places, set after loading (a map without the file has none).</summary>
        public EconomyMap WithEvents(IReadOnlyList<EventSpawn> events) { Events = events; return this; }

        /// <summary>cfgeventspawns.xml: &lt;event name&gt; with &lt;pos x z/&gt; children.</summary>
        public static List<EventSpawn> ParseEvents(string xml)
        {
            var list = new List<EventSpawn>();
            using var r = Reader(xml);
            string? ev = null;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.Element && r.Name == "event") ev = r.GetAttribute("name");
                else if (r.NodeType == XmlNodeType.Element && r.Name == "pos" && ev != null && r.GetAttribute("x") is string x && r.GetAttribute("z") is string z)
                    list.Add(new EventSpawn(ev, float.Parse(x, CultureInfo.InvariantCulture), float.Parse(z, CultureInfo.InvariantCulture)));
            }
            return list;
        }

        /// <summary>The kinds of event a player looks for, by the event names that make them up.</summary>
        public static readonly (string Name, string Class, Func<string, bool> Match)[] EventKinds =
        {
            ("Heli crashes", "e-heli", e => e.StartsWith("StaticHeliCrash", StringComparison.OrdinalIgnoreCase)),
            ("Military convoys", "e-convoy", e => e.Equals("StaticMilitaryConvoy", StringComparison.OrdinalIgnoreCase)),
            ("Police cars", "e-police", e => e.Equals("StaticPoliceCar", StringComparison.OrdinalIgnoreCase)),
            ("Locked containers", "e-locked", e => e.Equals("StaticContainerLocked", StringComparison.OrdinalIgnoreCase)),
            ("Vehicles", "e-vehicle", e => e.StartsWith("Vehicle", StringComparison.OrdinalIgnoreCase)),
        };

        public EconomyMap(string mapName, IReadOnlyList<LootBuilding> buildings, IReadOnlyDictionary<string, BuildingProto> protos, IReadOnlyDictionary<string, ItemType> items, IReadOnlyList<ContaminatedZone>? zones = null)
        {
            MapName = mapName;
            Buildings = buildings;
            Protos = protos;
            Items = items;
            Zones = zones ?? Array.Empty<ContaminatedZone>();
        }

        /// <summary>The usage the game gives buildings inside a contaminated zone: an M4A1 on Nasdara spawns only there (usage ContaminatedArea), so without zones it found no building.</summary>
        public const string ContaminatedUsage = "ContaminatedArea";

        /// <summary>cfgeffectarea.json: the static contaminated zones (Type ContaminatedArea_Static), Data.Pos [x, y, z] and Data.Radius.</summary>
        public static List<ContaminatedZone> ParseZones(string json)
        {
            var zones = new List<ContaminatedZone>();
            using var doc = System.Text.Json.JsonDocument.Parse(json, new System.Text.Json.JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = System.Text.Json.JsonCommentHandling.Skip });
            if (!doc.RootElement.TryGetProperty("Areas", out var areas)) return zones;
            foreach (var a in areas.EnumerateArray())
            {
                if (!a.TryGetProperty("Type", out var t) || t.GetString()?.Contains("ContaminatedArea_Static") != true) continue;
                if (!a.TryGetProperty("Data", out var d) || !d.TryGetProperty("Pos", out var pos) || !d.TryGetProperty("Radius", out var r)) continue;
                var p = pos.EnumerateArray().Select(v => v.GetSingle()).ToArray();
                if (p.Length < 3) continue;
                zones.Add(new ContaminatedZone(a.TryGetProperty("AreaName", out var n) ? n.GetString() ?? "" : "", p[0], p[2], r.GetSingle()));
            }
            return zones;
        }

        /// <summary>Is (x, z) inside a contaminated zone?</summary>
        public bool InZone(float x, float z)
        {
            foreach (var zn in Zones)
                if ((x - zn.X) * (x - zn.X) + (z - zn.Z) * (z - zn.Z) <= zn.Radius * zn.Radius) return true;
            return false;
        }

        /// <summary>The raw files' address in Bohemia's repo, for a map folder such as "dayzOffline.nasdara".</summary>
        public const string RawBase = "https://raw.githubusercontent.com/BohemiaInteractive/DayZ-Central-Economy/master/";

        /// <summary>Folders for the official maps.</summary>
        public static readonly IReadOnlyDictionary<string, string> Folders = new Dictionary<string, string>
        {
            ["chernarusplus"] = "dayzOffline.chernarusplus",
            ["enoch"] = "dayzOffline.enoch",
            ["sakhal"] = "dayzOffline.sakhal",
            ["nasdara"] = "dayzOffline.nasdara",
        };

        public static async Task<EconomyMap> LoadAsync(HttpClient http, string mapName, CancellationToken ct = default)
        {
            string folder = RawBase + Folders[mapName] + "/";
            var pos = http.GetStringAsync(folder + "mapgrouppos.xml", ct);
            var proto = http.GetStringAsync(folder + "mapgroupproto.xml", ct);
            var types = http.GetStringAsync(folder + "db/types.xml", ct);
            var zones = http.GetStringAsync(folder + "cfgeffectarea.json", ct);
            List<ContaminatedZone> zoneList;
            try { zoneList = ParseZones(await zones); }
            catch (HttpRequestException) { zoneList = new(); }   // a map without the file has no static zones
            var map = new EconomyMap(mapName, ParsePositions(await pos), ParseProtos(await proto), ParseTypes(await types), zoneList);
            try { map.WithEvents(ParseEvents(await http.GetStringAsync(folder + "cfgeventspawns.xml", ct))); }
            catch (HttpRequestException) { }   // no event places on this map
            return map;
        }

        static XmlReader Reader(string xml) => XmlReader.Create(new StringReader(xml), new XmlReaderSettings { IgnoreComments = true, DtdProcessing = DtdProcessing.Ignore });

        /// <summary>mapgrouppos.xml: &lt;group name="..." pos="x y z" .../&gt;.</summary>
        public static List<LootBuilding> ParsePositions(string xml)
        {
            var list = new List<LootBuilding>();
            using var r = Reader(xml);
            while (r.Read())
            {
                if (r.NodeType != XmlNodeType.Element || r.Name != "group") continue;
                string? name = r.GetAttribute("name"), pos = r.GetAttribute("pos");
                if (name == null || pos == null) continue;
                var p = pos.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 3) continue;
                list.Add(new LootBuilding(name, float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture)));
            }
            return list;
        }

        /// <summary>mapgroupproto.xml: &lt;group name&gt; with &lt;usage name&gt; children and &lt;container&gt; children holding &lt;category name&gt;.</summary>
        public static Dictionary<string, BuildingProto> ParseProtos(string xml)
        {
            var protos = new Dictionary<string, BuildingProto>(StringComparer.OrdinalIgnoreCase);
            using var r = Reader(xml);
            string? group = null;
            HashSet<string>? usages = null, categories = null;
            int depth = -1;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.Element)
                {
                    if (r.Name == "group" && r.GetAttribute("name") is string name && group == null)
                    {
                        group = name;
                        usages = new(StringComparer.OrdinalIgnoreCase);
                        categories = new(StringComparer.OrdinalIgnoreCase);
                        depth = r.Depth;
                        if (r.IsEmptyElement) { protos[group] = new BuildingProto(group, usages, categories); group = null; }
                    }
                    else if (group != null && r.Name == "usage" && r.GetAttribute("name") is string u) usages!.Add(u);
                    else if (group != null && r.Name == "category" && r.GetAttribute("name") is string c) categories!.Add(c);
                }
                else if (r.NodeType == XmlNodeType.EndElement && r.Name == "group" && group != null && r.Depth == depth)
                {
                    protos[group] = new BuildingProto(group, usages!, categories!);
                    group = null;
                }
            }
            return protos;
        }

        /// <summary>db/types.xml: &lt;type name&gt; with &lt;category name&gt; and &lt;usage name&gt; children.</summary>
        public static Dictionary<string, ItemType> ParseTypes(string xml)
        {
            var items = new Dictionary<string, ItemType>(StringComparer.OrdinalIgnoreCase);
            using var r = Reader(xml);
            string? name = null, category = null;
            HashSet<string>? usages = null, values = null;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.Element)
                {
                    if (r.Name == "type" && r.GetAttribute("name") is string n)
                    {
                        name = n; category = null; usages = new(StringComparer.OrdinalIgnoreCase); values = new(StringComparer.OrdinalIgnoreCase);
                        if (r.IsEmptyElement) { items[name] = new ItemType(name, null, usages, values); name = null; }
                    }
                    else if (name != null && r.Name == "category") category = r.GetAttribute("name");
                    else if (name != null && r.Name == "usage" && r.GetAttribute("name") is string u) usages!.Add(u);
                    else if (name != null && r.Name == "value" && r.GetAttribute("name") is string v) values!.Add(v);
                }
                else if (r.NodeType == XmlNodeType.EndElement && r.Name == "type" && name != null)
                {
                    items[name] = new ItemType(name, category, usages!, values!);
                    name = null;
                }
            }
            return items;
        }

        /// <summary>Can this item spawn in a building of this type? The game's rule without tiers.</summary>
        public static bool CanHold(BuildingProto building, ItemType item) =>
            item.Category != null && building.Categories.Contains(item.Category) && building.Usages.Overlaps(item.Usages);

        /// <summary>A name as a player types it: no spaces, underscores or hyphens, lower case. "plate carrier" finds PlateCarrierVest.</summary>
        public static string Squash(string s)
        {
            var b = new System.Text.StringBuilder(s.Length);
            foreach (char c in s)
                if (c is not (' ' or '_' or '-')) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }

        /// <summary>Items whose name holds every word of the text (as <see cref="Squash"/> reads them), for a search box: an exact name first, then names that start with it, then the shortest.</summary>
        public IEnumerable<ItemType> FindItems(string text)
        {
            string whole = Squash(text);
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Squash).Where(w => w.Length > 0).ToArray();
            if (words.Length == 0) return Array.Empty<ItemType>();
            return Items.Values
                .Select(i => (Item: i, Key: Squash(i.Name)))
                .Where(x => words.All(w => x.Key.Contains(w)))
                .OrderBy(x => x.Key != whole).ThenBy(x => !x.Key.StartsWith(whole)).ThenBy(x => x.Key.Length)
                .Select(x => x.Item);
        }

        /// <summary>Buildings where the item can spawn, nearest to (x, z) first when a place is given.</summary>
        public List<LootBuilding> WhereToFind(ItemType item, float? x = null, float? z = null)
        {
            var hits = new List<LootBuilding>();
            bool zoneItem = item.Usages.Contains(ContaminatedUsage);
            byte mask = TierMask(item);
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!Protos.TryGetValue(b.Type, out var p)) continue;
                if (BuildingTiers != null && !InTier(BuildingTiers[i], mask)) continue;
                // Inside a zone a building also counts as ContaminatedArea, the usage the game gives it there.
                if (CanHold(p, item) || (zoneItem && item.Category != null && p.Categories.Contains(item.Category) && InZone(b.X, b.Z))) hits.Add(b);
            }
            if (x is float px && z is float pz)
                hits.Sort((a, b) => ((a.X - px) * (a.X - px) + (a.Z - pz) * (a.Z - pz)).CompareTo((b.X - px) * (b.X - px) + (b.Z - pz) * (b.Z - pz)));
            return hits;
        }

        /// <summary>What a player hunts for first, for a building's colour: a shed that is both Industrial and Farm shows as Farm, a police station as Police. Most buildings list Industrial first, so the first usage painted nearly the whole map orange.</summary>
        public static readonly string[] UsagePriority = { "Military", "Police", "Medic", "Firefighter", "Hunting", "Farm", "Industrial", "Town", "Village" };

        /// <summary>The building type's most sought usage (<see cref="UsagePriority"/>), else its first; null for a type with none.</summary>
        public string? MainUsage(string type)
        {
            if (!Protos.TryGetValue(type, out var p) || p.Usages.Count == 0) return null;
            foreach (var u in UsagePriority)
                if (p.Usages.Contains(u)) return u;
            return p.Usages.First();
        }
    }
}
