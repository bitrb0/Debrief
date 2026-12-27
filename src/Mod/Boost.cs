using System;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Makes a source louder than Unity allows, where the volume ends at 1. What would go over the edge is pressed together softly, the way
    /// a microphone next to a gun hears it, so it gets dense and heavy and does not crackle.
    /// </summary>
    internal sealed class Boost : MonoBehaviour
    {
        private volatile float gain = 1f;
        public float Gain { set { gain = value; bool on = value > 1.01f; if (enabled != on) enabled = on; } }

        // Unity calls this by name on the thread that mixes the sound, so there is nothing in here but arithmetic.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float g = gain; if (g <= 1.01f) return;
            for (int i = 0; i < data.Length; i++) { float x = data[i] * g; data[i] = x > 0.5f ? 1f - 0.25f / x : x < -0.5f ? -1f - 0.25f / x : x; }
        }
    }
}
