using System;

namespace Debrief.Core
{
    /// <summary>The sound of a film while it is recorded: whatever number of loudspeakers it was made for, it becomes left and right.</summary>
    public sealed class SoundTape
    {
        private readonly int rate; private float[] both; private int count; private readonly object door = new object();
        public float Peak { get; private set; }
        public SoundTape(int rate, float expected = 60f) { this.rate = Math.Max(8000, rate); both = new float[(int)(this.rate * 2 * (expected + 4f))]; }

        /// <summary>How many seconds there are. This is the clock that the film goes by while its sound is recorded.</summary>
        public double Seconds { get { lock (door) return count / 2 / (double)rate; } }

        public void Add(float[] data, int channels)
        {
            if (channels < 1) return; int n = data.Length / channels;
            lock (door)
            {
                if (count + n * 2 > both.Length) Array.Resize(ref both, Math.Max(both.Length * 2, count + n * 2)); float peak = Peak;
                for (int i = 0; i < n; i++)
                {
                    int o = i * channels; float l = data[o], r = channels > 1 ? data[o + 1] : l;
                    // Front left and right, middle, bass, and then the ones at the back or at the sides.
                    if (channels >= 6) { l = (l + data[o + 2] * 0.71f + data[o + 4] * 0.71f) * 0.6f; r = (r + data[o + 2] * 0.71f + data[o + 5] * 0.71f) * 0.6f; if (channels >= 8) { l += data[o + 6] * 0.42f; r += data[o + 7] * 0.42f; } }
                    else if (channels == 4) { l = (l + data[o + 2] * 0.71f) * 0.7f; r = (r + data[o + 3] * 0.71f) * 0.7f; }
                    both[count++] = l; both[count++] = r; peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
                }
                Peak = peak;
            }
        }

        /// <summary>A piece for the file, left and right in turn, at another rate.</summary>
        /// <param name="from">The first sample, counted at the rate of the file.</param>
        /// <param name="lead">Seconds by which everything comes too late on the tape.</param>
        public short[] Cut(long from, int samples, int to, float lead = 0f)
        {
            var o = new short[samples * 2]; double step = rate / (double)to;
            lock (door)
            {
                int have = count / 2; float S(int i, int side) => i < 0 || i >= have ? 0f : both[i * 2 + side];
                for (int n = 0; n < samples; n++)
                {
                    double at = (from + n) * step + lead * rate; int i = (int)Math.Floor(at); float u = (float)(at - i);
                    for (int s = 0; s < 2; s++)
                    {
                        // A soft curve through four samples.
                        float a = S(i - 1, s), b = S(i, s), c = S(i + 1, s), d = S(i + 2, s), v = u == 0f ? b : b + 0.5f * u * (c - a + u * (2f * a - 5f * b + 4f * c - d + u * (3f * (b - c) + d - a)));
                        o[n * 2 + s] = (short)Math.Max(-32768, Math.Min(32767, (int)Math.Round(v * 32767f)));
                    }
                }
            }
            return o;
        }
    }
}
