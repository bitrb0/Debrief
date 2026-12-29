using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>A camera of the player's own that is fixed to an aircraft: where it sits and which way it looks, as the aircraft sees it.</summary>
    public sealed class Mount
    {
        public string Name = "", MadeOn = ""; public Vec3 At; public Quat Turn = Quat.Identity; public float Lens = 50f;
        /// <summary>Whether the director may use it.</summary>
        public bool Use = true;
    }

    /// <summary>The saved ones. One line each in a text file, so that they can be copied to a friend.</summary>
    public static class Mounts
    {
        private const string Head = "# Debrief cameras: name, made on, place (metres right, up, forward), rotation, field of view, for the director";
        public static List<Mount> Read(IEnumerable<string> lines)
        {
            var found = new List<Mount>();
            foreach (var line in lines)
            {
                if (line.StartsWith("#")) continue; var p = line.Split('\t'); if (p.Length < 10 || p[0].Trim() == "") continue;
                var n = new float[8]; bool good = true; for (int i = 0; i < 8; i++) good &= float.TryParse(p[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) && !float.IsNaN(n[i]) && !float.IsInfinity(n[i]);
                if (!good || n[3] * n[3] + n[4] * n[4] + n[5] * n[5] + n[6] * n[6] < 0.5f) continue;
                found.Add(new Mount { Name = p[0].Trim(), MadeOn = p[1], At = new Vec3(n[0], n[1], n[2]), Turn = new Quat(n[3], n[4], n[5], n[6]).Normalized, Lens = Math.Max(5f, Math.Min(100f, n[7])), Use = p.Length < 11 || p[10].Trim() != "no" });
            }
            return found;
        }

        public static string[] Write(IEnumerable<Mount> all)
        {
            string N(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
            return new[] { Head }.Concat(all.Select(m => string.Join("\t", Plain(m.Name), Plain(m.MadeOn), N(m.At.X), N(m.At.Y), N(m.At.Z), N(m.Turn.X), N(m.Turn.Y), N(m.Turn.Z), N(m.Turn.W), N(m.Lens), m.Use ? "yes" : "no"))).ToArray();
        }
        private static string Plain(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

        public static List<Mount> Load(string path) => File.Exists(path) ? Read(File.ReadAllLines(path)) : new List<Mount>();

        /// <summary>A name that nobody else has: the wished one, or with a number behind it.</summary>
        public static string Unused(IEnumerable<Mount> all, string wish, Mount but = null)
        {
            wish = Plain(wish); if (wish.StartsWith("#")) wish = wish.TrimStart('#').Trim(); if (wish == "") wish = "Camera"; if (wish.Length > 40) wish = wish.Substring(0, 40).Trim();
            string name = wish; for (int n = 2; all.Any(m => m != but && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)); n++) name = wish + " " + n; return name;
        }
    }
}
