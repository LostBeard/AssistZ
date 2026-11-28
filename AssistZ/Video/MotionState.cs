namespace AssistZ.Video
{
    /// <summary>
    /// Is the player moving, from <see cref="MotionMeter"/>'s frame-to-frame change of the lower picture (1 - match score). First live run with the driver (`live_motion1`, 2026-11-28): median change 0.002-0.006 standing, 0.037-0.049 walking, jogging, sprinting, crouch-walking and crawling; a half-second rolling median over <see cref="Bar"/> said moving on 94.5% of moving frames and 4.5% of still ones, and never while jumping or firing in place. Chosen on that run: a fresh run tests it.
    /// </summary>
    public sealed class MotionState
    {
        public const double Bar = 0.01;
        public static readonly TimeSpan Window = TimeSpan.FromSeconds(0.5);
        static readonly TimeSpan Keep = TimeSpan.FromSeconds(10);

        readonly List<(DateTime Utc, double Change)> _samples = new();

        public void Add(DateTime utc, float score)
        {
            _samples.Add((utc, 1 - score));
            int drop = 0;
            while (drop < _samples.Count && utc - _samples[drop].Utc > Keep) drop++;
            if (drop > 0) _samples.RemoveRange(0, drop);
        }

        /// <summary>Moving at <paramref name="utc"/>: the median change over the half second before it is over <see cref="Bar"/>. Null when no frame was measured then (no video, or a gap).</summary>
        public bool? IsMoving(DateTime utc)
        {
            var window = new List<double>();
            foreach (var (t, c) in _samples)
                if (t > utc - Window && t <= utc) window.Add(c);
            if (window.Count == 0) return null;
            window.Sort();
            double median = window.Count % 2 == 1 ? window[window.Count / 2] : (window[window.Count / 2 - 1] + window[window.Count / 2]) / 2;
            return median > Bar;
        }

        /// <summary>
        /// The player's own steps, named gunshot (docs/PLAN.md). Live, walking was named gunshot 9 times in one run, the probe unsure (0.16-0.40), CLAP's word "footsteps", at centre. The same rule on sound alone lost real gunfire in rain (92 to 79 of 103), because rain-covered shots look alike; the lab's rain runs all had a still listener, so the video's "moving" is what tells them apart.
        /// </summary>
        public static bool OwnSteps(string? label, string? clapWord, float probability, double azimuthDegrees, bool? moving, double centreDegrees) =>
            label is "gunshot" or "automatic fire" && clapWord == "footsteps" && probability < 0.45f && Math.Abs(azimuthDegrees) < centreDegrees && moving == true;
    }
}
