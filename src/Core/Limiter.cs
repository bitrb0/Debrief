using System;

namespace Debrief.Core
{
    /// <summary>
    /// Makes sound louder without ever going over the edge, where it would crackle. It looks five milliseconds ahead: what is about to be
    /// too loud is turned down smoothly before it arrives, and up again afterwards. The shape of the sound itself stays as it is.
    /// </summary>
    public sealed class Limiter
    {
        private readonly float ceiling, back; private readonly int ahead;
        private float[] line = new float[0]; private int channels, at;
        private readonly float[] needs; private readonly int[] when; private int head, count, now;   // the lowest gains of the last moments, in rising order
        private readonly float[] steps; private double sum; private float eased = 1f;

        /// <param name="ceiling">The loudest that comes out, 0 to 1.</param>
        /// <param name="ahead">How many moments it looks ahead.</param>
        /// <param name="recover">In how many moments it goes most of the way back up.</param>
        public Limiter(float ceiling = 0.95f, int ahead = 240, int recover = 4800)
        {
            this.ceiling = ceiling; this.ahead = ahead; back = 1f / recover; needs = new float[ahead]; when = new int[ahead]; steps = new float[ahead]; Clear();
        }

        private void Clear() { for (int i = 0; i < ahead; i++) steps[i] = 1f; sum = ahead; eased = 1f; head = count = now = at = 0; Array.Clear(line, 0, line.Length); }

        /// <summary>For another sound: nothing of the one before is left in the line, where it would come out as a click.</summary>
        public void Reset() => Clear();

        public void Work(float[] data, int channels, float gain)
        {
            if (channels < 1) return;
            if (channels != this.channels) { this.channels = channels; line = new float[ahead * channels]; Clear(); }
            for (int i = 0; i + channels <= data.Length; i += channels)
            {
                float peak = 0f; for (int c = 0; c < channels; c++) { float x = data[i + c] * gain; if (float.IsNaN(x)) x = 0f; data[i + c] = x; peak = Math.Max(peak, Math.Abs(x)); }
                float need = peak > ceiling ? ceiling / peak : 1f;
                // The lowest gain that any moment in the line needs.
                while (count > 0 && needs[(head + count - 1) % ahead] >= need) count--;
                if (count > 0 && when[head] <= now - ahead) { head = (head + 1) % ahead; count--; }
                int last = (head + count) % ahead; needs[last] = need; when[last] = now; count++;
                float low = needs[head]; eased = low < eased ? low : eased + (low - eased) * back;
                // And the way there is a straight line, so it is not heard.
                sum += eased - steps[at]; steps[at] = eased; float turn = (float)(sum / ahead);
                int oldest = (at + 1) % ahead;
                for (int c = 0; c < channels; c++) { line[at * channels + c] = data[i + c]; data[i + c] = Math.Max(-ceiling, Math.Min(ceiling, line[oldest * channels + c] * turn)); }
                at = oldest;
                if (++now == int.MaxValue) Clear();
            }
        }
    }
}
