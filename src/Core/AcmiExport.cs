using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Debrief.Core
{
    /// <summary>Writes a recording as a Tacview file (ACMI 2.2 text), so it also opens in the real Tacview.</summary>
    public static class AcmiExport
    {
        private const double MetresPerDegree = 111319.49;

        public static void Write(Recording rec, Stream to, float hz = 5f)
        {
            var inv = CultureInfo.InvariantCulture;
            var w = new StreamWriter(to, new UTF8Encoding(true)) { NewLine = "\n" };
            w.WriteLine("FileType=text/acmi/tacview");
            w.WriteLine("FileVersion=2.2");
            w.WriteLine("0,ReferenceTime=" + rec.StartedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", inv));
            w.WriteLine("0,DataSource=Nuclear Option,DataRecorder=Debrief " + Escape(rec.ModVersion));
            w.WriteLine("0,Title=" + Escape(string.IsNullOrEmpty(rec.Mission) ? rec.Map : rec.Mission));
            w.WriteLine("0,ReferenceLongitude=0,ReferenceLatitude=0");
            var sides = new List<string>();
            var state = new byte[rec.Tracks.Count];   // 0 not seen yet, 1 there, 2 gone
            var lastPose = new Pose[rec.Tracks.Count];
            var down = new bool[rec.Tracks.Count];
            int frames = (int)Math.Ceiling(rec.Duration * hz);
            for (int f = 0; f <= frames; f++)
            {
                float t = Math.Min(rec.Duration, f / hz);
                w.WriteLine("#" + t.ToString("0.00", inv));
                for (int i = 0; i < rec.Tracks.Count; i++)
                {
                    var k = rec.Tracks[i];
                    if (state[i] == 2 || k.Samples.Count == 0 || t < k.Start) continue;
                    string id = (i + 1).ToString("X");
                    if (!down[i] && t >= k.DestroyedAt)
                    {
                        down[i] = true;
                        if (state[i] == 1) w.WriteLine("0,Event=Destroyed|" + id + "|");
                    }
                    if (t > k.End) { if (state[i] == 1) w.WriteLine("-" + id); state[i] = 2; continue; }
                    var p = k.At(t);
                    bool first = state[i] == 0;
                    if (!first && Vec3.Distance(p.Pos, lastPose[i].Pos) < 0.05f && Quat.AngleDegrees(p.Rot, lastPose[i].Rot) < 0.5f) continue;
                    lastPose[i] = p; state[i] = 1;
                    p.Rot.ToAttitude(out float pitch, out float roll, out float heading);
                    var line = new StringBuilder(id).Append(",T=")
                        .Append((p.Pos.X / MetresPerDegree).ToString("0.0000000", inv)).Append('|').Append((p.Pos.Z / MetresPerDegree).ToString("0.0000000", inv)).Append('|')
                        .Append(p.Pos.Y.ToString("0.0", inv)).Append('|').Append(roll.ToString("0.0", inv)).Append('|').Append(pitch.ToString("0.0", inv)).Append('|')
                        .Append(heading.ToString("0.0", inv)).Append('|').Append(p.Pos.X.ToString("0.0", inv)).Append('|').Append(p.Pos.Z.ToString("0.0", inv)).Append('|')
                        .Append(heading.ToString("0.0", inv));
                    if (first)
                    {
                        line.Append(",Type=").Append(TypeTags(k.Kind)).Append(",Name=").Append(Escape(k.TypeLabel));
                        if (k.Player != "") line.Append(",Pilot=").Append(Escape(k.Player));
                        if (k.Side != "")
                        {
                            if (!sides.Contains(k.Side)) sides.Add(k.Side);
                            line.Append(",Coalition=").Append(Escape(k.Side)).Append(",Color=").Append(sides.IndexOf(k.Side) == 0 ? "Blue" : sides.IndexOf(k.Side) == 1 ? "Red" : "Green");
                        }
                        if (k.Owner >= 0) line.Append(",Parent=").Append((k.Owner + 1).ToString("X"));
                    }
                    w.WriteLine(line.ToString());
                }
            }
            w.Flush();
        }

        private static string TypeTags(UnitKind k)
        {
            switch (k)
            {
                case UnitKind.Aircraft: return "Air+FixedWing";
                case UnitKind.Helicopter: return "Air+Rotorcraft";
                case UnitKind.Missile: return "Weapon+Missile";
                case UnitKind.Ship: return "Sea+Watercraft+Warship";
                case UnitKind.Vehicle: return "Ground+Vehicle";
                case UnitKind.Building: return "Ground+Static+Building";
                default: return "Misc";
            }
        }

        private static string Escape(string s) => (s ?? "").Replace("\\", "\\\\").Replace(",", "\\,").Replace("\r", " ").Replace("\n", " ");
    }
}
