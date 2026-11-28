namespace AssistZ.Map
{
    /// <summary>
    /// A map's satellite image as a pyramid of 256 px tiles (wwwroot/maps/&lt;map&gt;/sat/&lt;level&gt;/&lt;x&gt;_&lt;y&gt;.jpg, made by Lab/harness/sat_tiles.py from the game's layer tiles).
    /// Level L has 2^L x 2^L tiles over the whole world, x from the west and y from the north. Only the tiles in view are drawn, at the level the zoom needs
    /// (TJ, 2026-11-28: one big image is slow to draw; his 2015 WebGL map tiled the map for the same reason).
    /// </summary>
    public sealed record SatTiles(string Base, float WorldSize, int Levels)
    {
        public const int TilePixels = 256;

        /// <summary>The lowest level whose pixels are no larger than the screen's, for a view <paramref name="span"/> metres wide over <paramref name="screenPixels"/>.</summary>
        public int LevelFor(double span, double screenPixels = 800)
        {
            double metresPerScreenPixel = span / screenPixels;
            for (int l = 0; l < Levels; l++)
                if (WorldSize / (TilePixels << l) <= metresPerScreenPixel) return l;
            return Levels - 1;
        }

        public double TileMetres(int level) => WorldSize / (1 << level);

        /// <summary>The tiles at <paramref name="level"/> that touch the square view centred on (cx, cz) and <paramref name="span"/> metres wide.</summary>
        public IEnumerable<(int X, int Y)> Visible(int level, double cx, double cz, double span)
        {
            int n = 1 << level;
            double t = TileMetres(level);
            int x0 = Math.Max(0, (int)Math.Floor((cx - span / 2) / t)), x1 = Math.Min(n - 1, (int)Math.Floor((cx + span / 2) / t));
            int y0 = Math.Max(0, (int)Math.Floor((WorldSize - cz - span / 2) / t)), y1 = Math.Min(n - 1, (int)Math.Floor((WorldSize - cz + span / 2) / t));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    yield return (x, y);
        }

        public string Url(int level, int x, int y) => $"{Base}/{level}/{x}_{y}.jpg";
    }
}
