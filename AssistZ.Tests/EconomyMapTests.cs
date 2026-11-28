using AssistZ.Map;
using Xunit;

namespace AssistZ.Tests
{
    public class EconomyMapTests
    {
        // Hand-written in the files' own shapes (not Bohemia's content).
        const string Pos = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
            <map>
                <group name="Land_Shed_A" pos="100.5 280.0 200.25" rpy="0 0 0" a="0" />
                <group name="Land_Barracks_A" pos="5000 300 6000" rpy="0 0 0" a="0" />
                <group name="Land_Shed_A" pos="900 280 900" rpy="0 0 0" a="0" />
            </map>
            """;
        const string Proto = """
            <?xml version='1.0' encoding='UTF-8'?>
            <prototype>
                <defaults><default name="group" lootmax="6" /></defaults>
                <group name="Land_Shed_A" lootmax="2">
                    <usage name="Industrial" />
                    <usage name="Farm" />
                    <container name="lootFloor" lootmax="2">
                        <category name="tools" />
                        <tag name="floor" />
                        <point pos="0 0 0" range="0.5" height="1" flags="32" />
                    </container>
                </group>
                <group name="Land_Barracks_A" lootmax="6">
                    <usage name="Military" />
                    <container name="lootFloor"><category name="weapons" /></container>
                </group>
            </prototype>
            """;
        const string Types = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
            <types>
                <type name="CarBattery"><nominal>40</nominal><category name="tools"/><usage name="Industrial"/></type>
                <type name="M4A1"><category name="weapons"/><usage name="Military"/></type>
                <type name="Apple"><category name="food"/><usage name="Farm"/></type>
                <type name="CarRadiator"><category name="tools"/><usage name="Industrial"/></type>
            </types>
            """;

        static EconomyMap Sample() => new("test", EconomyMap.ParsePositions(Pos), EconomyMap.ParseProtos(Proto), EconomyMap.ParseTypes(Types));

        [Fact]
        public void Parses_PositionsProtosAndTypes()
        {
            var m = Sample();
            Assert.Equal(3, m.Buildings.Count);
            Assert.Equal(new LootBuilding("Land_Shed_A", 100.5f, 200.25f), m.Buildings[0]);
            Assert.Equal(2, m.Protos.Count);
            Assert.True(m.Protos["Land_Shed_A"].Usages.SetEquals(new[] { "Industrial", "Farm" }));
            Assert.True(m.Protos["Land_Shed_A"].Categories.SetEquals(new[] { "tools" }));
            Assert.Equal("tools", m.Items["CarBattery"].Category);
            Assert.Contains("Industrial", m.Items["carbattery"].Usages);      // names are case-blind, as in the game
        }

        [Fact]
        public void AnItemSpawnsWhereUsageAndCategoryBothMatch()
        {
            var m = Sample();
            Assert.Equal(2, m.WhereToFind(m.Items["CarBattery"]).Count);      // both sheds: Industrial and tools
            Assert.Single(m.WhereToFind(m.Items["M4A1"]));                     // the barracks
            Assert.Empty(m.WhereToFind(m.Items["Apple"]));                      // the shed is Farm, but takes no food
        }

        [Fact]
        public void Search_ReadsNamesAsAPlayerTypesThem()
        {
            var types = EconomyMap.ParseTypes(Types.Replace("</types>", "<type name='PlateCarrierVest'><category name='clothes'/></type><type name='PlateCarrierHolster'><category name='clothes'/></type><type name='Plate'><category name='tools'/></type></types>"));
            var m = new EconomyMap("test", EconomyMap.ParsePositions(Pos), EconomyMap.ParseProtos(Proto), types);
            Assert.Equal("PlateCarrierVest", m.FindItems("plate carrier vest").First().Name);
            Assert.Equal(new[] { "PlateCarrierVest", "PlateCarrierHolster" }, m.FindItems("carrier plate").Select(i => i.Name).OrderByDescending(n => n).ToArray());   // words in any order
            Assert.Equal("Plate", m.FindItems("plate").First().Name);                       // an exact name first
            Assert.Equal("CarBattery", m.FindItems("car_battery").First().Name);
            Assert.Empty(m.FindItems("   "));
        }

        [Fact]
        public void Colour_FollowsWhatAPlayerHuntsFor()
        {
            var m = Sample();
            Assert.Equal("Farm", m.MainUsage("Land_Shed_A"));       // listed Industrial first
            Assert.Equal("Military", m.MainUsage("Land_Barracks_A"));
            Assert.Null(m.MainUsage("Land_Unknown"));
        }

        [Fact]
        public void NearestFirst_WhenAPlaceIsGiven()
        {
            var m = Sample();
            var hits = m.WhereToFind(m.Items["CarBattery"], 1000, 1000);
            Assert.Equal(900f, hits[0].X);
            Assert.Equal(100.5f, hits[1].X);
        }

        [Fact]
        public void Search_PutsAnExactNameFirst()
        {
            var m = Sample();
            Assert.Equal(new[] { "CarBattery" }, m.FindItems("battery").Select(i => i.Name));
            Assert.Equal("CarRadiator", m.FindItems("car").Skip(1).First().Name);
        }

        [Fact]
        public void ZoneLoot_SpawnsInBuildingsInsideAContaminatedZone()
        {
            const string zonesJson = """
                { "Areas": [
                  { "AreaName": "Gas1", "Type": "ContaminatedArea_Static", "Data": { "Pos": [ 5000, 300, 6000 ], "Radius": 100 } },
                  { "AreaName": "Dyn", "Type": "ContaminatedArea_Dynamic", "Data": { "Pos": [ 100, 0, 200 ], "Radius": 500 } }
                ] }
                """;
            var zones = EconomyMap.ParseZones(zonesJson);
            Assert.Single(zones);                                                     // static zones only
            var types = EconomyMap.ParseTypes(Types.Replace("</types>", "<type name='Gun2'><category name='weapons'/><usage name='ContaminatedArea'/></type></types>"));
            var m = new EconomyMap("test", EconomyMap.ParsePositions(Pos), EconomyMap.ParseProtos(Proto), types, zones);
            Assert.True(m.InZone(5050, 6000));
            Assert.False(m.InZone(900, 900));
            Assert.Single(m.WhereToFind(m.Items["Gun2"]));                            // the barracks inside the zone takes weapons
        }

        [Fact]
        public void Events_ParseAndGroupIntoKinds()
        {
            var ev = EconomyMap.ParseEvents("""
                <eventposdef>
                    <event name="AmbientFox" />
                    <event name="StaticHeliCrash"><pos x="2531.7" z="5604.9" /><pos x="3218.4" z="10732.8" /></event>
                    <event name="VehicleTruck01"><pos x="10" z="20" a="90" /></event>
                </eventposdef>
                """);
            Assert.Equal(3, ev.Count);
            Assert.Equal(new EventSpawn("StaticHeliCrash", 2531.7f, 5604.9f), ev[0]);
            var heli = EconomyMap.EventKinds.First(k => k.Name == "Heli crashes");
            Assert.Equal(2, ev.Count(e => heli.Match(e.Event)));
            Assert.Single(ev, e => EconomyMap.EventKinds.First(k => k.Name == "Vehicles").Match(e.Event));
        }

        [Fact]
        public void Tiers_LimitWhereTaggedItemsSpawn()
        {
            var types = EconomyMap.ParseTypes(Types.Replace("</types>", "<type name='Tier3Gun'><category name='tools'/><usage name='Industrial'/><value name='Tier3'/><value name='Tier4'/></type></types>"));
            var m = new EconomyMap("test", EconomyMap.ParsePositions(Pos), EconomyMap.ParseProtos(Proto), types);
            Assert.Equal(0b1100, EconomyMap.TierMask(m.Items["Tier3Gun"]));
            Assert.Equal(0, EconomyMap.TierMask(m.Items["CarBattery"]));                 // no value tags: any tier
            Assert.Equal(2, m.WhereToFind(m.Items["Tier3Gun"]).Count);                    // tiers not loaded: no limit yet
            m.WithTiers(new byte[] { 0b0001, 0b0100, 0b0100 });                            // shed in Tier1, barracks and shed in Tier3
            Assert.Equal(new[] { 900f }, m.WhereToFind(m.Items["Tier3Gun"]).Select(b => b.X));   // only the Tier3 shed
            Assert.Equal(2, m.WhereToFind(m.Items["CarBattery"]).Count);                  // untagged: both sheds still
            Assert.Throws<ArgumentException>(() => m.WithTiers(new byte[2]));
        }

        // Bohemia's real Nasdara files, fetched as the app fetches them. Needs the network.
        [Fact]
        public async Task Nasdara_FromBohemiasRepo()
        {
            using var http = new HttpClient();
            var m = await EconomyMap.LoadAsync(http, "nasdara");
            Assert.True(m.Buildings.Count > 1000, $"{m.Buildings.Count} buildings");
            Assert.True(m.Protos.Count > 100, $"{m.Protos.Count} building types");
            Assert.True(m.Items.ContainsKey("CarBattery"));
            var batteries = m.WhereToFind(m.Items["CarBattery"]);
            Assert.True(batteries.Count > 10, $"{batteries.Count} places for a car battery");
            Assert.All(batteries, b => Assert.True(EconomyMap.CanHold(m.Protos[b.Type], m.Items["CarBattery"])));
            Assert.NotEmpty(m.Zones);
            Assert.Contains(m.Events, e => e.Event == "StaticHeliCrash");
            Assert.NotEmpty(m.WhereToFind(m.Items["M4A1"]));                         // usage ContaminatedArea: found only through the zones
        }
    }
}
