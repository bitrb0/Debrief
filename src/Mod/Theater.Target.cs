using System;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    internal sealed partial class Theater
    {
        private Seeker seeker; private string noSeeker;

        /// <summary>Aims the target camera of the followed aircraft, when its picture is on the screen somewhere.</summary>
        private void Seek(Vector3 origin)
        {
            var k = rig.Subject; bool wanted = Settings.TargetCamera.Value && k != null && k.IsFlyer && (InCockpit || rig.Kind == CameraKind.Nose && rig.Strike == null && !Lost(out _)) && k.ExistsAt(time) && !(time >= k.DestroyedAt);
            var of = wanted ? analysis.TargetOf(rec, k, time) : null; if (of == null || of == k || k.ModelKey == noSeeker) { seeker?.Rest(); mirror?.Watch(null); return; }
            try
            {
                if (seeker == null || !seeker.Belongs(k)) { seeker?.Destroy(); seeker = Seeker.For(k, puppets.Models.TryGetValue(k.ModelKey, out var m) ? m : null); if (seeker == null) { noSeeker = k.ModelKey; mirror?.Watch(null); return; } Plugin.Log.LogInfo("Target camera of " + k.TypeLabel + " is on."); }
                var p = k.At(time); var q = of.At(time); var way = U.V(q.Pos - p.Pos); var ahead = way.normalized; bool neutral = of.Side == "";
                seeker.Show(time, of, new Sighting
                {
                    Name = of.TypeLabel, Pilot = of.IsFlyer ? of.Player : "", Grid = GameBridge.GridOf(U.V(q.Pos)), Friend = of.Side == k.Side, Neutral = neutral, Flies = of.IsFlyer || of.Kind == UnitKind.Missile, Heading = U.Q(q.Rot).eulerAngles.y, Height = q.Pos.Y,
                    Above = way.y, Speed = q.Vel.Length, Closing = Vector3.Dot(U.V(p.Vel), ahead) - Vector3.Dot(U.V(q.Vel), ahead), Size = Mathf.Max(2f, of.Size), Hour = rec.Skies.Count > 0 ? rec.SkyAt(time).Hour : float.NaN, Light = GameBridge.Daylight, At = U.V(q.Pos) + origin
                }, U.V(p.Pos) + origin, U.Q(p.Rot));
                mirror?.Watch(InCockpit ? seeker.Picture : null);
            }
            catch (Exception e) { noSeeker = k.ModelKey; seeker?.Destroy(); seeker = null; mirror?.Watch(null); Plugin.Log.LogWarning("The target camera is off for " + k.TypeLabel + ": " + e); }
        }
        private void NoSeeker() { seeker?.Destroy(); seeker = null; noSeeker = null; }

        /// <summary>The same picture in a corner of the nose camera.</summary>
        private void Inset()
        {
            var picture = rig.Kind == CameraKind.Nose && rig.Strike == null ? seeker?.Picture : null; if (picture == null) return;
            const float Wide = 396f, High = 264f; var r = new Rect(28f, viewH - 150f - High, Wide, High);
            Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(0f, 0f, 0f, 0.75f)); GUI.DrawTexture(r, picture, ScaleMode.StretchToFill, false);
            var c = new Color(0.88f, 1f, 0.88f, 0.55f); Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, 1.5f), c); Fill(new Rect(r.x - 2, r.yMax + 0.5f, r.width + 4, 1.5f), c); Fill(new Rect(r.x - 2, r.y - 2, 1.5f, r.height + 4), c); Fill(new Rect(r.xMax + 0.5f, r.y - 2, 1.5f, r.height + 4), c);
            Write(new Rect(r.x, r.y - 28, r.width, 22), "TARGET CAMERA", Skin.Hud, new Color(0.88f, 1f, 0.88f, 0.75f));
        }
    }
}
