using SpawnDev.SpawnJS;
using SpawnDev.SpawnJS.JSObjects;

namespace AssistZ.Map
{
    /// <summary>
    /// The loot tier of every lootable building, from the map's areaflags.map in Bohemia's economy repo. Format, worked out 2026-11-28 (docs/PLAN.md): a 24 byte header of int32 width, height, world size x, world size z, 32, 0; then a width x height plane of 32-bit usage flags; then a width x height plane of 8-bit value flags (Tier1, Tier2, Tier3, Tier4, Unique, bits 0-4). Row = z / cell, column = x / cell, row 0 at the south: under that layout 5 of Nasdara's 6 static gas zone centres sit on ContaminatedArea cells, against 0 and 2 for the other layouts.
    /// Nasdara's file is 84 MB, so only the 24 byte header and the 16 MB value plane are fetched, with Range requests, into a JS typed array: the bytes never cross into .NET, and only one small result per building does.
    /// </summary>
    public static class TierMap
    {
        public static async Task<byte[]> BuildingTiersAsync(SpawnJSRuntime js, string url, IReadOnlyList<LootBuilding> buildings)
        {
            int width, height, worldX, worldZ;
            using (var head = await js.Fetch(url, new FetchOptions { Headers = new() { ["Range"] = "bytes=0-23" } }))
            using (var headBuffer = await head.ArrayBuffer())
            using (var ints = new Int32Array(headBuffer))
            {
                width = ints[0]; height = ints[1]; worldX = ints[2]; worldZ = ints[3];
            }
            if (width <= 0 || height <= 0 || worldX <= 0 || worldZ <= 0 || (long)width * height > 1L << 28)
                throw new InvalidDataException($"areaflags.map header {width} x {height}, world {worldX} x {worldZ}");
            long cells = (long)width * height;
            long start = 24 + 4 * cells;
            using var response = await js.Fetch(url, new FetchOptions { Headers = new() { ["Range"] = $"bytes={start}-{start + cells - 1}" } });
            using var buffer = await response.ArrayBuffer();
            using var plane = new Uint8Array(buffer);
            if (plane.Length != cells) throw new InvalidDataException($"areaflags.map value plane: {plane.Length} bytes, expected {cells}");
            double cellX = (double)worldX / width, cellZ = (double)worldZ / height;
            var tiers = new byte[buildings.Count];
            for (int i = 0; i < buildings.Count; i++)
            {
                int col = Math.Clamp((int)(buildings[i].X / cellX), 0, width - 1);
                int row = Math.Clamp((int)(buildings[i].Z / cellZ), 0, height - 1);
                tiers[i] = plane[(long)row * width + col];
            }
            return tiers;
        }

        /// <summary>The file's address for a map.</summary>
        public static string Url(string mapName) => EconomyMap.RawBase + EconomyMap.Folders[mapName] + "/areaflags.map";
    }
}
