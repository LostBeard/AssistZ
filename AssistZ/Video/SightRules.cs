namespace AssistZ.Video
{
    /// <summary>A person box from the detector, in the pixels of a 1600 wide picture. Kind is "full" or a tile.</summary>
    public readonly record struct SightBox(string Kind, float X, float Y, float W, float H, float Confidence);

    /// <summary>A person the rules believe in: where, how far, how sure.</summary>
    public readonly record struct Sighting(float X, float Y, float W, float H, float Confidence, double BearingDegrees, double Meters);

    /// <summary>A detector's own numbers: its confidences and box heights differ, so each gets bars and a distance constant chosen on the lab's runs (docs/PLAN.md).</summary>
    /// <param name="FullBar">Least confidence for a box from the whole frame.</param>
    /// <param name="TileBar">Least confidence for a box from a tile.</param>
    /// <param name="StrongConfidence">A track counts once one of its boxes reached this.</param>
    /// <param name="MetersConstant">Distance is this over the box's height in a 1600 wide picture.</param>
    public sealed record SightSetup(string Name, float FullBar, float TileBar, float StrongConfidence, double MetersConstant)
    {
        /// <summary>Setup 4, YOLOv8n: passed every written limit, still and moving, but speed live. The lab's yardstick only: its weights are AGPL and do not ship.</summary>
        public static readonly SightSetup Yolo4 = new("YOLOv8n setup 4", 0.25f, 0.35f, 0.6f, 1268);
        /// <summary>D-FINE-S (Apache-2.0), chosen on the runs that chose setup 4, still and moving (see18 to see42, Lab/see_sweep.py): 74 of 78 slots sighted (YOLOv8n 74), 0 false at rest, 3 during slots (YOLOv8n 9); K 1350 pooled, 84% within 25%. The still runs alone chose 0.6, 0.6, 0.7, which failed on the moving runs (7 false at rest at dusk), so the grid was raised after seeing that. Not yet tested on fresh runs; live, it also boxed the player's own arms and raised rifle (2026-11-27).</summary>
        public static readonly SightSetup DFineS = new("D-FINE-S", 0.75f, 0.65f, 0.8f, 1350);
    }

    /// <summary>
    /// The rules every detector shares: tiles, view geometry, the inventory. Bars and the distance constant are each detector's own (<see cref="SightSetup"/>).
    /// </summary>
    public static class SightRules
    {
        /// <summary>The tiles' top in a 1600 wide picture: a box on that edge was cut there, and is scenery far more often than a person.</summary>
        public const float TileTop = 120f;
        /// <summary>Focal length in px at 1600 wide: 8.8 px per degree at the centre at 960 wide. The picture is a flat projection, 87 degrees across.</summary>
        public const double FocalPixels = 840.34;

        public static bool Keep(SightBox b) => Keep(b, SightSetup.Yolo4);

        /// <summary>A box reaching this row of the 900 high picture is at arm's length. Live in first person, the player's own arms and raised rifle were boxed as a person at 3-7 m (2026-11-27). On the lab's runs, dropping these cost no 10-30 m sighting and no false one changed; only 0-10 m frames, where sound names an attacker. Chosen on those runs; the next live run with a raised rifle tests it.</summary>
        public const float ArmsReach = 880f;

        /// <summary>A person standing or walking is 2 to 3 times taller than wide. Live, every false box from the player's own raised rifle at the centre was wider than tall (59 of 59, width over height 1.24 to 1.9; 2026-11-27). On the lab's runs, dropping boxes wider than tall cost no 10-30 m sighting and changed no false one; only 0-10 m frames, where sound names an attacker.</summary>
        public static bool Standing(SightBox b) => b.W <= b.H;

        /// <summary>The player's own rifle raised, in first person: a box wider than tall, centred near the middle of the picture. Offline on the first live run with the rifle up (`live_s3tiles`): 53 of 60 passes in the fire phase, 1 outside it (as the rifle came down). Before any confidence bar: these are the boxes the rules drop.</summary>
        public static bool RifleUp(IEnumerable<SightBox> boxes)
        {
            foreach (var b in boxes)
                if (b.Confidence >= 0.5f && b.W > b.H && b.X + b.W / 2 is >= 500 and <= 1100) return true;
            return false;
        }

        /// <summary>The centre for a shot while the rifle check (RiflePass) says the rifle is up. Live, 16 of 20 own M4 shots still named gunfire came at 10-21 degrees (2026-11-28); 25 covers them. Chosen on that run: fresh runs and the cost scene (shots from in front while aiming, Lab/own_cost.py) test it.</summary>
        public const double RifleShotCentre = 25;

        /// <summary>How near in time a pass with the rifle up must be to the sound.</summary>
        public static readonly TimeSpan RifleWindow = TimeSpan.FromSeconds(1.5);

        /// <summary>
        /// A gunshot from straight ahead while the player's rifle is up is the player's own (docs/PLAN.md, own shots from video). Live, own rifle shots were still named gunshot 2, 12 and 27 times of about 50 a run; offline, 12 of 13 had the rifle up within 1.5 s. Only within <paramref name="centreDegrees"/> of centre, so another player's shot from the side is never taken.
        /// </summary>
        public static bool OwnShot(string? label, double azimuthDegrees, DateTime soundUtc, IEnumerable<DateTime> rifleUpUtc, double centreDegrees)
        {
            if (label is not ("gunshot" or "automatic fire") || Math.Abs(azimuthDegrees) >= centreDegrees) return false;
            foreach (var t in rifleUpUtc)
                if ((t - soundUtc).Duration() <= RifleWindow) return true;
            return false;
        }

        public static bool Keep(SightBox b, SightSetup setup) =>
            Standing(b) && b.Y + b.H < ArmsReach && (b.Kind == "full" ? b.Confidence >= setup.FullBar : b.Confidence >= setup.TileBar && Math.Abs(b.Y - TileTop) >= 2);

        /// <summary>The game picture inside a shared window: a shared window comes with its title bar and borders (1602 x 938 for a 1600 x 900 game). A 16:9 share is taken as all game; other shapes as a 16:9 game inside a 1 px border, at the bottom.</summary>
        public static (int X, int Y, int W, int H) GameArea(int shareW, int shareH)
        {
            if (Math.Abs(shareH / (double)shareW - 9.0 / 16) <= 0.005 || shareW <= 2) return (0, 0, shareW, shareH);
            int w = shareW - 2, h = (int)Math.Round(w * 9.0 / 16);
            return h + 1 <= shareH ? (1, shareH - h - 1, w, h) : (0, 0, shareW, shareH);
        }

        public static double BearingOf(float centreX) => Math.Atan((centreX - 800) / FocalPixels) * 180 / Math.PI;

        public static double MetersOf(float height) => MetersOf(height, SightSetup.Yolo4);

        public static double MetersOf(float height, SightSetup setup) => setup.MetersConstant / Math.Max(height, 1);

        // Either side of the VICINITY, EQUIPMENT and HANDS headers' text, in a 400 x 225 copy of the picture. Numbers, not game art. Tested at the default interface scale, 16:9.
        static readonly (int X0, int X1, int Y0, int Y1)[] Strips = { (26, 56, 17, 24), (98, 128, 17, 24), (272, 302, 17, 24), (344, 374, 17, 24), (149, 179, 152, 159), (218, 248, 152, 159) };

        public const int InventoryWidth = 400, InventoryHeight = 225;

        /// <summary>Is this the inventory screen? YOLOv8n calls its character preview a person at up to 0.86, and the movement rule lets it by. All 661 frames held open on fresh runs, none of about 37,000 others.</summary>
        public static bool IsInventory(byte[] rgba)
        {
            foreach (var (x0, x1, y0, y1) in Strips)
            {
                double r = 0, g = 0, b = 0, sum = 0, squares = 0;
                int n = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int i = (y * InventoryWidth + x) * 4;
                        r += rgba[i]; g += rgba[i + 1]; b += rgba[i + 2];
                        sum += rgba[i] + rgba[i + 1] + rgba[i + 2];
                        squares += rgba[i] * rgba[i] + rgba[i + 1] * rgba[i + 1] + rgba[i + 2] * rgba[i + 2];
                        n++;
                    }
                r /= n; g /= n; b /= n;
                double low = Math.Min(r, Math.Min(g, b)), high = Math.Max(r, Math.Max(g, b));
                double mean = sum / (3.0 * n);
                double rough = Math.Sqrt(Math.Max(0, squares / (3.0 * n) - mean * mean));
                if (low < 110 || high > 142 || high - low > 25 || rough > 9)
                    return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Links boxes into tracks: up to 5 s apart and within 60 px. A track counts once it has moved 10 px from where it began and had one box at 0.6. Scenery stays put, and a calm infected rarely does (under 1 m in 2% of 10 s windows).
    /// </summary>
    public sealed class SightTracker
    {
        public const double GapSeconds = 5;
        public const float LinkPixels = 60, MovePixels = 10;

        sealed class Track { public float StartX, StartY, X, Y, Best; public double Last; public bool Moved; }

        readonly List<Track> _tracks = new();
        readonly SightSetup _setup;

        public SightTracker() : this(SightSetup.Yolo4) { }

        public SightTracker(SightSetup setup) => _setup = setup;

        /// <summary>Takes one picture's boxes; returns those that count as sightings now.</summary>
        public List<Sighting> Update(double seconds, IEnumerable<SightBox> boxes)
        {
            var seen = new List<Sighting>();
            _tracks.RemoveAll(t => seconds - t.Last > GapSeconds);
            foreach (var b in boxes)
            {
                if (!SightRules.Keep(b, _setup)) continue;
                float cx = b.X + b.W / 2, foot = b.Y + b.H;
                var t = _tracks.Find(k => Math.Abs(k.X - cx) <= LinkPixels && Math.Abs(k.Y - foot) <= LinkPixels);
                if (t == null)
                {
                    t = new Track { StartX = cx, StartY = foot };
                    _tracks.Add(t);
                }
                t.X = cx;
                t.Y = foot;
                t.Last = seconds;
                t.Best = Math.Max(t.Best, b.Confidence);
                float dx = cx - t.StartX, dy = foot - t.StartY;
                if (dx * dx + dy * dy >= MovePixels * MovePixels) t.Moved = true;
                if (t.Moved && t.Best >= _setup.StrongConfidence)
                    seen.Add(new Sighting(b.X, b.Y, b.W, b.H, b.Confidence, SightRules.BearingOf(cx), SightRules.MetersOf(b.H, _setup)));
            }
            return seen;
        }
    }
}
