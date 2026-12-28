using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// A player who leaves an aircraft or loses it comes back in another one, and the recording holds each of them as a unit of its own.
    /// To whoever watches it is still the same player.
    /// </summary>
    public static class Lives
    {
        /// <summary>How long the picture stays with a wreck, in seconds.</summary>
        public const float Mourned = 8f;
        /// <summary>How long after an aircraft was left behind there is nothing more to see of it.</summary>
        private const float Left = 3f;

        /// <summary>Every aircraft this player flew, in order. For anything without a player only the unit itself.</summary>
        public static List<Track> Of(Recording rec, Track k) => k == null || !k.IsFlyer || k.Player == "" ? new List<Track> { k } : rec.Tracks.Where(x => x == k || x.IsFlyer && x.Player == k.Player && x.Samples.Count > 0).OrderBy(x => x.Start).ToList();

        /// <summary>The one to look at now. A wreck is still looked at for a moment when the next one is already there.</summary>
        public static Track Now(List<Track> lives, float t)
        {
            int i = lives.Count - 1; while (i > 0 && lives[i].Start > t) i--;
            return i > 0 && t < lives[i - 1].DestroyedAt + Mourned ? lives[i - 1] : lives[i];
        }

        /// <summary>Whether there is nothing left to see: the wreck has come to rest, or the pilot got out and the aircraft is gone.</summary>
        public static bool Over(Track k, float t) => float.IsNaN(k.DestroyedAt) ? t > k.LastSample + Left : t > k.DestroyedAt + Mourned && !(t < k.LastSample && k.At(t).Vel.Length > 8f);

        /// <summary>When the next one takes over in the picture. Infinity when there is none.</summary>
        public static float Next(List<Track> lives, float t)
        {
            for (int i = 1; i < lives.Count; i++) { float at = lives[i].Start; if (lives[i - 1].DestroyedAt + Mourned > at) at = lives[i - 1].DestroyedAt + Mourned; if (at > t) return at; }
            return float.PositiveInfinity;
        }
    }
}
