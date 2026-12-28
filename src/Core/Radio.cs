using System;

namespace Debrief.Core
{
    /// <summary>
    /// What a sound is like that was taped from an intercom: no lows, no highs, slightly too loud for the wire, and a little fizz that is only there
    /// while somebody speaks.
    /// </summary>
    public sealed class Radio
    {
        private readonly float[] low = new float[8], lower = new float[8], high = new float[8]; private float level; private uint seed = 77;

        /// <param name="data">Samples of all channels in turn. Changed in place.</param>
        /// <param name="fizz">0 for the clean sound, 1 for an old radio.</param>
        public void Work(float[] data, int channels, int rate, float fizz)
        {
            if (channels < 1 || channels > 8 || rate < 8000) return; float a = Pass(380f, rate), b = Pass(3400f, rate), hiss = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                int c = i % channels; float x = data[i]; if (float.IsNaN(x)) x = 0f;
                if (c == 0) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; hiss = seed / 2147483648f - 1f; float peak = Math.Abs(x); level += (peak - level) * (peak > level ? 0.02f : 0.0006f); }
                low[c] += a * (x - low[c]); float mid = x - low[c]; lower[c] += b * (mid - lower[c]); high[c] += b * (lower[c] - high[c]);
                float v = high[c] * 3.2f; v /= 1f + Math.Abs(v) * 0.55f;
                v += hiss * level * 0.16f; data[i] = x + (v * 0.95f - x) * fizz;
            }
        }
        private static float Pass(float hertz, int rate) => 1f - (float)Math.Exp(-2 * Math.PI * hertz / rate);
    }
}
