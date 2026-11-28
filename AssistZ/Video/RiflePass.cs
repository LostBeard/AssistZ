using System.Diagnostics;
using System.Globalization;
using global::ILGPU.Runtime;
using SpawnDev.ILGPU.ML.Hub;
using SpawnDev.ILGPU.ML.Pipelines;
using SpawnDev.SpawnJS;
using SpawnDev.SpawnJS.JSObjects;

namespace AssistZ.Video
{
    /// <summary>
    /// Is the player's own rifle raised? (docs/PLAN.md, own shots from video.) DINOv2-small on the lower centre-right of the game picture, where a raised rifle and the hands show in first person, and a logistic probe (models/rifle-probe.json, Lab/rifle_dino.py). Ten lab runs, each held out in turn, four rifles, dawn to dusk and rain: at <see cref="Bar"/> 99.8% of rifle-up frames found, 0.15% of others called up. Feeds <see cref="SightRules.OwnShot"/>. Lab switch ?rifle=1 until its live test passes.
    /// </summary>
    public sealed class RiflePass : IDisposable
    {
        /// <summary>The crop in 1600 x 900 game pixels: square, so DINOv2's centre crop keeps all of it.</summary>
        public const int CropX = 880, CropY = 460, CropSide = 440;
        public const float Bar = 0.5f;
        const int MinimumIntervalMs = 300;
        const string ProbePath = "models/rifle-probe.json";

        readonly SpawnJSRuntime _js;
        readonly HttpClient _http;
        readonly Accelerator _accelerator;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Queue<DateTime> _up = new();
        Dinov2EmbeddingPipeline? _dino;
        ClapProbe? _probe;
        OffscreenCanvas? _canvas;
        CanvasRenderingContext2D? _context;
        long _lastStart = -MinimumIntervalMs;
        bool _busy;

        public RiflePass(SpawnJSRuntime js, HttpClient http, Accelerator accelerator)
        {
            _js = js;
            _http = http;
            _accelerator = accelerator;
        }

        public bool Loaded => _dino != null && _probe != null;
        public long Passes { get; private set; }

        public async Task LoadAsync()
        {
            if (Loaded) return;
            var clock = Stopwatch.StartNew();
            _probe = ClapProbe.FromJson(await _http.GetStringAsync(ProbePath));
            _dino = await Dinov2EmbeddingPipeline.CreateFromHubAsync(_accelerator, new HubModelSource(_js, _http), Dinov2EmbeddingPipeline.SmallRepo);
            Console.WriteLine($"[AssistZ] rifle loaded ms={clock.ElapsedMilliseconds} probe={_probe.Checkpoint}");
        }

        public bool Due => Loaded && !_busy && _clock.ElapsedMilliseconds - _lastStart >= MinimumIntervalMs;

        /// <summary>Copies the crop of the frame, which the caller closes, then checks it in the background.</summary>
        public Task StartAsync(VideoFrame frame)
        {
            var (gx, gy, gw, gh) = SightRules.GameArea(frame.DisplayWidth, frame.DisplayHeight);
            double scale = gw / 1600.0;
            int side = Math.Max(1, (int)Math.Round(CropSide * scale));
            if (_canvas == null)
            {
                _canvas = new OffscreenCanvas(CropSide, CropSide);
                _context = _canvas.Get2DContext(new CanvasRenderingContext2DSettings { WillReadFrequently = true });
            }
            _context!.DrawImage(frame, gx + CropX * scale, gy + CropY * scale, side, side, 0, 0, CropSide, CropSide);
            _busy = true;
            _lastStart = _clock.ElapsedMilliseconds;
            return RunAsync();
        }

        async Task RunAsync()
        {
            try
            {
                var clock = Stopwatch.StartNew();
                using var image = _context!.GetImageData(0, 0, CropSide, CropSide);
                using var data = image.Data;
                var e = await _dino!.EmbedAsync(data, CropSide, CropSide, includeTokens: false);
                float p = _probe!.Predict(e.Pooled)[1];
                bool up = p >= Bar;
                if (up)
                {
                    var now = DateTime.UtcNow;
                    lock (_up)
                    {
                        _up.Enqueue(now);
                        while (_up.Count > 0 && now - _up.Peek() > TimeSpan.FromSeconds(10)) _up.Dequeue();
                    }
                }
                Passes++;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[AssistZ] rifle utc={DateTime.UtcNow:HH:mm:ss.fff} p={p:0.000} up={(up ? 1 : 0)} ms={clock.Elapsed.TotalMilliseconds:0.0}"));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AssistZ] rifle failed {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>When checks in the last 10 s saw the rifle up.</summary>
        public DateTime[] RifleUpTimes()
        {
            lock (_up) return _up.ToArray();
        }

        public void Dispose()
        {
            _context?.Dispose();
            _canvas?.Dispose();
            _dino?.Dispose();
        }
    }
}
