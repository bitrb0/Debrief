using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Makes a source louder than Unity allows, where the volume ends at 1. Its loudest moments are turned down smoothly instead of being
    /// cut off, so it gets dense and heavy and does not crackle.
    /// </summary>
    internal sealed class Boost : MonoBehaviour
    {
        private readonly Limiter limiter = new Limiter(); private volatile float gain = 1f;
        private volatile bool stale;
        public float Gain { get => gain; set { gain = value; stale = true; bool on = value > 1.01f; if (enabled != on) enabled = on; } }

        /// <summary>A small change while it plays.</summary>
        public void Ease(float to) { gain = to; bool on = to > 1.01f; if (enabled != on) enabled = on; }

        // Unity calls this by name on the thread that mixes the sound, so there is nothing in here but arithmetic.
        private void OnAudioFilterRead(float[] data, int channels) { float g = gain; if (stale) { stale = false; limiter.Reset(); } if (g > 1.01f) limiter.Work(data, channels, g); }
    }

    /// <summary>Puts a source into the open air at its distance: dull, and with an echo.</summary>
    internal sealed class Faraway : MonoBehaviour
    {
        private Outdoors air; private volatile float distance; private volatile bool stale;
        public float Distance { set { distance = value; bool on = value > 150f; if (enabled != on) enabled = on; } }
        private void Awake() { air = new Outdoors(AudioSettings.outputSampleRate); }
        public void Clear() { stale = true; Distance = 0f; }
        private void OnAudioFilterRead(float[] data, int channels) { if (stale) { stale = false; air.Reset(); } float d = distance; if (air != null && d > 150f) air.Work(data, channels, d); }
    }

    /// <summary>The last stop before the loudspeaker. Many loud sounds at once add up to more than it can play, and here they are fitted in.</summary>
    internal sealed class Guard : MonoBehaviour
    {
        private readonly Limiter limiter = new Limiter(0.92f, 240, 9600); private volatile float loudest;
        /// <summary>The loudest it would have been without this. Above 1 it would have crackled.</summary>
        public float Loudest => loudest;
        private volatile float lately;
        /// <summary>How loud it was over the last second.</summary>
        public float Lately() => lately;
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float peak = loudest; foreach (float x in data) { float y = x < 0f ? -x : x; if (y > peak) peak = y; }
            loudest = peak; if (peak > 0f) { float now = 0f; foreach (float x in data) { float y = x < 0f ? -x : x; if (y > now) now = y; } lately += (now - lately) * 0.03f; } limiter.Work(data, channels, 1f);
        }
    }
}
