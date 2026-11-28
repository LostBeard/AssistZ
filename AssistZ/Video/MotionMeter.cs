using ILGPU;
using ILGPU.Runtime;
using SpawnDev.ILGPU;

namespace AssistZ.Video
{
    /// <summary>One frame-to-frame measurement of the ground's vertical slide.</summary>
    /// <param name="ShiftPixels">Vertical shift of the lower picture's row profile, + = content moved down (walking forward slides the ground down).</param>
    /// <param name="Score">Normalised correlation at the best shift; 1 = the rows did not change.</param>
    public readonly record struct MotionSample(double TimeSeconds, float ShiftPixels, float Score);

    /// <summary>
    /// Is the player moving? (docs/PLAN.md, video checks audio.) Walking slides the ground in the lower picture; standing still leaves it put. The row profile (mean luminance of each row over the middle 60% of columns, rows 50% to 85%, above the hotbar) of this frame is matched to the last one's over +-<see cref="Range"/> px, on the GPU, one readback of 2 floats. A first look on 2 fps lab frames: any band shifted 4+ px said moving on 100% of moving pairs and 12% of still ones; at video rate it is measured, not assumed. Lab logging only until it has a test.
    /// </summary>
    public sealed class MotionMeter : IDisposable
    {
        public const int Range = 24;
        const int Count = 2 * Range + 1;

        readonly Accelerator _accelerator;
        readonly Action<Index1D, ArrayView2D<int, Stride2D.DenseX>, ArrayView<float>> _profile;
        readonly Action<Index1D, ArrayView<float>, ArrayView<float>, ArrayView<float>, int> _ncc;
        readonly Action<Index1D, ArrayView<float>, ArrayView<float>> _peak;
        MemoryBuffer1D<float, Stride1D.Dense>? _prev, _cur;
        readonly MemoryBuffer1D<float, Stride1D.Dense> _scores, _result;
        int _rows, _height;
        bool _havePrev;

        public MotionMeter(Accelerator accelerator)
        {
            _accelerator = accelerator;
            _scores = accelerator.Allocate1D<float>(Count);
            _result = accelerator.Allocate1D<float>(2);
            _profile = accelerator.LoadAutoGroupedStreamKernel<Index1D, ArrayView2D<int, Stride2D.DenseX>, ArrayView<float>>(ProfileKernel);
            _ncc = accelerator.LoadAutoGroupedStreamKernel<Index1D, ArrayView<float>, ArrayView<float>, ArrayView<float>, int>(NccKernel);
            _peak = accelerator.LoadAutoGroupedStreamKernel<Index1D, ArrayView<float>, ArrayView<float>>(PeakKernel);
        }

        /// <summary>Rows of the band the profile covers, for a picture <paramref name="height"/> high.</summary>
        public static (int Y0, int Y1) Band(int height) => (height / 2, height * 85 / 100);

        public async Task<MotionSample?> MeasureAsync(MemoryBuffer2D<int, Stride2D.DenseX> frame, double timeSeconds)
        {
            int height = frame.IntExtent.Y;
            var (y0, y1) = Band(height);
            int rows = y1 - y0;
            if (rows < 2 * Range + 32) return null;
            if (rows != _rows || height != _height || _prev == null || _cur == null)
            {
                _prev?.Dispose(); _cur?.Dispose();
                _prev = _accelerator.Allocate1D<float>(rows);
                _cur = _accelerator.Allocate1D<float>(rows);
                _rows = rows; _height = height;
                _havePrev = false;
            }
            _profile(rows, frame.View, _cur.View);
            MotionSample? sample = null;
            if (_havePrev)
            {
                _ncc(Count, _prev.View, _cur.View, _scores.View, rows);
                _peak(1, _scores.View, _result.View);
                var r = await _result.View.CopyToHostAsync();
                sample = new MotionSample(timeSeconds, r[0], r[1]);
            }
            (_prev, _cur) = (_cur, _prev);
            _havePrev = true;
            return sample;
        }

        // Mean luminance of row (band start + r) over the middle 60% of columns.
        static void ProfileKernel(Index1D r, ArrayView2D<int, Stride2D.DenseX> frame, ArrayView<float> profile)
        {
            int width = frame.IntExtent.X, height = frame.IntExtent.Y;
            int y = height / 2 + r;
            int x0 = width / 5, x1 = width - width / 5;
            float sum = 0f;
            for (int x = x0; x < x1; x++)
            {
                int c = frame[x, y];
                sum += 0.299f * (c & 0xFF) + 0.587f * ((c >> 8) & 0xFF) + 0.114f * ((c >> 16) & 0xFF);
            }
            profile[r] = sum / (x1 - x0);
        }

        // Pearson correlation of prev[i] with cur[i + shift] over the rows both cover, shift = k - Range (content moved down = +).
        static void NccKernel(Index1D k, ArrayView<float> prev, ArrayView<float> cur, ArrayView<float> scores, int rows)
        {
            int shift = k - Range;
            int i0 = Range, i1 = rows - Range;
            int n = i1 - i0;
            float sa = 0f, sb = 0f, saa = 0f, sbb = 0f, sab = 0f;
            for (int i = i0; i < i1; i++)
            {
                float a = prev[i], b = cur[i + shift];
                sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b;
            }
            float cov = sab - sa * sb / n, va = saa - sa * sa / n, vb = sbb - sb * sb / n;
            scores[k] = va > 1e-6f && vb > 1e-6f ? cov / MathF.Sqrt(va * vb) : 0f;
        }

        static void PeakKernel(Index1D _, ArrayView<float> scores, ArrayView<float> result)
        {
            int best = 0;
            for (int k = 1; k < Count; k++) if (scores[k] > scores[best]) best = k;
            result[0] = best - Range;
            result[1] = scores[best];
        }

        public void Dispose()
        {
            _prev?.Dispose(); _cur?.Dispose();
            _scores.Dispose(); _result.Dispose();
        }
    }
}
