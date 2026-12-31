using System;

namespace Debrief.Core
{
    /// <summary>
    /// What a kilometre of open air does to a sharp sound: the high tones go first, the blow gets round, and the land answers. Without it a cannon far away
    /// is only a quiet cannon, and sounds as if it stood beside the camera.
    /// </summary>
    public sealed class Outdoors
    {
        // Odd lengths, so that the echoes never fall together and ring.
        private static readonly int[] delays = { 1687, 2203, 2711, 3331, 4099, 5003 };
        private readonly int rate; private float[][] lines; private float[] damp, low1, low2; private int[] at; private int channels; private float cut, wet;

        public Outdoors(int rate) { this.rate = Math.Max(8000, rate); }

        /// <summary>The highest tones that are left, in Hz: all of them up to 150 m, about 3 kHz at one kilometre, 1 kHz at three.</summary>
        public static float Cutoff(float distance) { float x = Math.Max(0f, distance - 150f) / 1000f; return !(x > 0f) ? 20000f : Math.Max(450f, 20000f / (1f + 5f * x + 1.2f * x * x)); }
        /// <summary>How much of what is heard is echo, 0 to 1.</summary>
        public static float Echo(float distance) => !(distance > 200f) ? 0f : 0.62f * (1f - (float)Math.Exp(-(distance - 200f) / 1300f));

        /// <summary>Works on the sound in place. Changes of distance are followed smoothly.</summary>
        public void Work(float[] data, int count, float distance)
        {
            if (count != channels) Fresh(count); int frames = data.Length / count; float want = 1f - (float)Math.Exp(-2.0 * Math.PI * Math.Min(Cutoff(distance), rate * 0.45f) / rate), echo = Echo(distance); if (cut <= 0f) { cut = want; wet = echo; } float slope = 1f / Math.Max(1, frames), stepC = (want - cut) * slope, stepW = (echo - wet) * slope;
            for (int i = 0; i < frames; i++)
            {
                cut += stepC; wet += stepW;
                for (int c = 0; c < count; c++)
                {
                    int n = i * count + c; low1[c] += (data[n] - low1[c]) * cut; low2[c] += (low1[c] - low2[c]) * cut; float dry = low2[c], sum = 0f;
                    for (int k = 0; k < delays.Length; k++)
                    {
                        // The two ears hear a slightly different echo, so it surrounds the listener.
                        var line = lines[k * count + c]; int p = at[k * count + c]; float back = line[p]; int d = k * count + c; damp[d] += (back - damp[d]) * 0.32f; line[p] = dry + damp[d] * 0.72f; if (++p >= line.Length) p = 0; at[d] = p; sum += (k & 1) == 0 ? back : -back;
                    }
                    if (Math.Abs(low1[c]) < 1e-15f) low1[c] = 0f; if (Math.Abs(low2[c]) < 1e-15f) low2[c] = 0f; data[n] = dry * (1f - 0.55f * wet) + sum * 0.42f * wet;
                }
            }
        }
        public void Reset() { channels = 0; cut = 0f; }
        private void Fresh(int count)
        {
            channels = count; lines = new float[delays.Length * count][]; at = new int[lines.Length]; damp = new float[lines.Length]; low1 = new float[count]; low2 = new float[count]; cut = 0f;
            for (int k = 0; k < delays.Length; k++) for (int c = 0; c < count; c++) lines[k * count + c] = new float[(int)((delays[k] + c * 37L) * rate / 44100L) + 1];
        }
    }
}
