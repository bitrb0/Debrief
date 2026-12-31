using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>Where one part of a model was at a moment, as the part it hangs on sees it.</summary>
    public struct PartPose { public float T; public Vec3 Pos; public Quat Rot; public bool Shown; }

    /// <summary>
    /// A moving part that the game itself knows nothing about: the arm of a folding gun, the cover of a launcher, the fins of a missile from a mod. Debrief can't know
    /// how a mod moves it, so what was seen is written down, and only while it moves.
    /// </summary>
    public sealed class PartTrack
    {
        /// <summary>What it belongs to and how to find it in there.</summary>
        public string Name = ""; public readonly List<PartPose> Poses = new List<PartPose>();
        /// <summary>Between two snapshots that are further apart than this it stood still.</summary>
        public const float Step = 0.13f;
        /// <param name="built">How it was built. It stays that way until something was seen.</param>
        public PartPose At(float t, PartPose built)
        {
            int lo = 0, hi = Poses.Count; while (lo < hi) { int mid = (lo + hi) / 2; if (Poses[mid].T <= t) lo = mid + 1; else hi = mid; }
            var now = lo > 0 ? Poses[lo - 1] : built; if (lo >= Poses.Count) return now; var next = Poses[lo]; float from = Math.Max(lo > 0 ? now.T : next.T - Step, next.T - Step); if (t <= from || next.T - from < 1e-4f) return now;
            float u = (t - from) / (next.T - from); now.Pos = now.Pos + (next.Pos - now.Pos) * u; now.Rot = Quat.Slerp(now.Rot, next.Rot, u); return now;
        }
    }
}
