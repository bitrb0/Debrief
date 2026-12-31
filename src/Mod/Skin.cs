using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// How the screens look: colors, fonts, rounded shapes and symbols, all made in code. The game blends in linear light, where a
    /// see-through white becomes much brighter than expected, so buttons and panels have (nearly) solid colors.
    /// </summary>
    internal static class Skin
    {
        /// <summary>The look that is on now.</summary>
        public static Theme Now { get; private set; } = Theme.Of(ThemeKind.Original);
        /// <summary>Text, stronger text, what matters less, and so on. Strong is white on dark looks and black on paper.</summary>
        public static Color Ink => Now.Ink; public static Color Strong => Now.Strong; public static Color Muted => Now.Muted; public static Color Accent => Now.Accent; public static Color OnAccent => Now.OnAccent; public static Color Base => Now.Base; public static Color Edge => Now.Edge; public static Color Well => Now.Well; public static Color Card => Now.Card;
        public static Color CardLit => Now.CardLit; public static Color Amber => Now.Amber; public static Color Red => Now.Red; public static Color Chosen => Now.Chosen; public static Color ChosenEdge => Now.ChosenEdge;

        public static GUISkin Own;
        public static GUIStyle Tag, TagSmall, Text, Small, Right, SmallRight, SmallMiddle, Middle, Title, Big, Caption, Button, Lit, Primary, Danger, Tab, TabLit, Row, Field, Wrap, WrapSmall, Panel, Sheet, Inset, Tile, Track, Thumb, Knob, None, Plain, Hud, HudRight, HudMiddle;
        private static readonly Dictionary<string, Texture2D> signs = new Dictionary<string, Texture2D>();
        public static Texture2D White;

        public static Texture2D Sign(string name) => signs[name];
        public static bool Ready => White != null && Own != null && Text != null && Now.Kind == Settings.Theme.Value;

        /// <summary>
        /// A color as the game's screen needs it. It takes the colors of pictures and shapes for light, not for what they are on a
        /// screen, and so shows them much too bright. Measured: (21, 28, 36) came out as (81, 93, 105). Letters are not affected.
        /// </summary>
        public static Color True(Color c) => new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a);

        private static Color Hex(int c, float a = 1f) => new Color((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, a);

        public static void Make() => Make(Settings.Theme.Value);

        private static readonly List<Object> made = new List<Object>(); private static bool lasting;
        private static void Make(ThemeKind kind)
        {
            foreach (var o in made) if (o != null) Object.Destroy(o); made.Clear(); if (Own != null) Object.Destroy(Own); var t = Now = Theme.Of(kind);
            if (White == null) { lasting = true; White = Picture(1, (x, y) => Color.white); Signs(); lasting = false; }
            Font plain = Letters(t.Plain), strong = Letters(t.Bold), figures = t.Numbers != null ? Letters(t.Numbers) : strong; Color ink = t.Ink;
            GUIStyle Words(int size, Color c, Font f, TextAnchor at) { var s = new GUIStyle { fontSize = size - t.Smaller, font = f, alignment = at, wordWrap = false, clipping = TextClipping.Clip }; s.normal.textColor = c; return s; }
            Text = Words(16, ink, plain, TextAnchor.UpperLeft); Right = Words(16, ink, plain, TextAnchor.UpperRight); Middle = Words(15, ink, plain, TextAnchor.MiddleCenter);
            Small = Words(13, ink, plain, TextAnchor.UpperLeft); Tag = Words(14, Color.white, strong, TextAnchor.MiddleLeft); TagSmall = Words(13, Color.white, plain, TextAnchor.MiddleLeft); SmallRight = Words(13, ink, plain, TextAnchor.UpperRight); SmallMiddle = Words(13, ink, plain, TextAnchor.MiddleCenter);
            Title = Words(19, ink, strong, TextAnchor.UpperLeft); Big = Words(24, ink, figures, TextAnchor.UpperLeft); Caption = Words(12, t.Muted, strong, TextAnchor.UpperLeft);
            Wrap = new GUIStyle(Text) { wordWrap = true }; WrapSmall = new GUIStyle(Small) { wordWrap = true };
            None = new GUIStyle(); Plain = Words(15, Color.white, plain, TextAnchor.MiddleCenter);
            var stencil = Letters("Consolas", "Lucida Console", "Segoe UI Semibold", "Arial"); GUIStyle Glass(TextAnchor at) { var s = Words(18 + t.Smaller, Color.white, stencil, at); s.clipping = TextClipping.Overflow; return s; }
            Hud = Glass(TextAnchor.MiddleLeft); HudMiddle = Glass(TextAnchor.MiddleCenter); HudRight = Glass(TextAnchor.MiddleRight);

            RectOffset Border(Theme.Corners c, int round) { int n = Reach(c, round); return new RectOffset(n, n, n, n); }
            GUIStyle Press(Color fill, Color edge, Color over, Color down, Color words, Font f, int round)
            {
                var s = Words(15, words, f, TextAnchor.MiddleCenter); s.border = Border(t.Buttons, round); s.padding = new RectOffset(6, 6, 0, 1);
                s.normal.background = Frame(t.Buttons, round, fill, edge, edge); s.hover.background = Frame(t.Buttons, round, over, edge, edge); s.active.background = Frame(t.Buttons, round, down, edge, edge);
                s.hover.textColor = s.active.textColor = Color.Lerp(words, t.Strong, 0.5f);
                return s;
            }
            var clear = new Color(1, 1, 1, 0); int r = t.ButtonRound;
            Button = Press(t.Press, t.PressEdge, t.PressOver, t.PressDown, ink, plain, r);
            Lit = Press(t.Lit, t.LitEdge, t.LitOver, t.LitDown, t.LitWords, plain, r);
            Primary = Press(t.Prime, t.Prime, t.PrimeOver, t.PrimeDown, t.PrimeWords, strong, r); Primary.hover.textColor = Primary.active.textColor = t.PrimeWords;
            Danger = Press(t.Harm, t.HarmEdge, t.HarmOver, t.HarmDown, t.HarmWords, plain, r); if (t.Light) Danger.hover.textColor = Danger.active.textColor = t.HarmWords;
            Tab = Press(clear, clear, t.TabOver, t.TabDown, t.Muted, plain, t.TabRound); TabLit = Press(t.TabLit, t.TabEdge, t.TabLit, t.TabLit, t.TabWords, plain, t.TabRound); TabLit.hover.textColor = TabLit.active.textColor = t.TabWords;
            Row = Words(15, ink, plain, TextAnchor.MiddleLeft); Row.padding = new RectOffset(12, 4, 0, 1); Row.border = new RectOffset(5, 5, 5, 5); Row.normal.background = null;
            Row.hover.background = Round(Mathf.Min(4, t.TileRound), t.CardLit, t.CardLit); Row.active.background = Round(Mathf.Min(4, t.TileRound), t.PressOver, t.PressOver); Row.border = Border(Theme.Corners.Round, Mathf.Min(4, t.TileRound)); Row.hover.textColor = Row.active.textColor = t.Strong;
            Field = Words(15, t.Strong, plain, TextAnchor.MiddleLeft); Field.padding = new RectOffset(10, 10, 0, 1); Field.border = Border(t.Buttons, r);
            Field.normal.background = Field.hover.background = Field.focused.background = Frame(t.Buttons, r, t.Light ? t.Card : t.Well, t.ChosenEdge, t.ChosenEdge); Field.hover.textColor = Field.focused.textColor = t.Strong;

            GUIStyle Shape(Theme.Corners c, int round, Color fill, Color edge, Color mark) { var s = new GUIStyle { border = Border(c, round) }; s.normal.background = Frame(c, round, fill, edge, mark); return s; }
            var full = Theme.Corners.Round; Panel = Shape(t.Frames, t.FrameRound, t.Base, t.Edge, t.Light ? t.Ink : t.Mark); Sheet = Shape(t.Frames, t.FrameRound, t.Sheet, t.SheetEdge, t.Light ? t.Ink : t.Mark); Inset = Shape(t.Buttons, r + 1, t.Well, t.WellEdge, t.WellEdge); Tile = Shape(full, t.TileRound, Color.white, Color.white, Color.white); Track = Shape(full, 2, Color.white, Color.white, Color.white);
            Knob = Shape(full, 7, t.Light ? t.Ink : Color.white, t.Light ? t.OnAccent : t.Sheet, Color.white); Knob.border = new RectOffset(0, 0, 0, 0);
            Thumb = new GUIStyle(Knob) { fixedWidth = 16, fixedHeight = 16 };

            // The lists take their scroll bars from the skin.
            Own = Object.Instantiate(GUI.skin); Own.hideFlags = HideFlags.HideAndDontSave;
            Own.verticalScrollbar = new GUIStyle { name = "verticalscrollbar", fixedWidth = 8, margin = new RectOffset(4, 0, 0, 0), border = new RectOffset(4, 4, 4, 4) }; Own.verticalScrollbar.normal.background = Round(3, t.Well, t.Well);
            var grip = new GUIStyle { name = "verticalscrollbarthumb", fixedWidth = 8, border = new RectOffset(4, 4, 4, 4) };
            grip.normal.background = Round(3, t.Grip, t.Grip); grip.hover.background = grip.active.background = Round(3, t.GripLit, t.GripLit); Own.verticalScrollbarThumb = grip;
            Own.verticalScrollbarUpButton = new GUIStyle { name = "verticalscrollbarupbutton" }; Own.verticalScrollbarDownButton = new GUIStyle { name = "verticalscrollbardownbutton" };
            Own.settings.cursorColor = t.Strong; Own.settings.selectionColor = new Color(0.2f, 0.5f, 0.7f, t.Light ? 0.35f : 0.8f);
            Own.font = plain;
        }

        /// <summary>What a screen in one of the looks is made of, to show them all beside each other.</summary>
        public sealed class Sample { public Theme Look; public GUIStyle Panel, Tab, TabLit, Button, Primary, Tile, Inset, Knob, Title, Big, Small, Text; }
        private static Sample[] samples;
        public static Sample[] Samples
        {
            get
            {
                if (samples != null && samples[0].Panel.normal.background != null) return samples; var all = new Sample[Theme.Names.Length]; lasting = true;
                try { for (int i = 0; i < all.Length; i++) { Make((ThemeKind)i); all[i] = new Sample { Look = Now, Panel = Sheet, Tab = Tab, TabLit = TabLit, Button = Button, Primary = Primary, Tile = Tile, Inset = Inset, Knob = Knob, Title = Title, Big = Big, Small = Small, Text = Text }; } } finally { lasting = false; Make(); GUI.skin = Own; }
                return samples = all;
            }
        }

        /// <summary>The color of text that somebody asked for, as it can be read on this look. Light colors are made for dark panels.</summary>
        public static Color Readable(Color c)
        {
            if (!Now.Light) return c; if (c.r > 0.97f && c.g > 0.97f && c.b > 0.97f) return new Color(Now.Strong.r, Now.Strong.g, Now.Strong.b, c.a);
            foreach (var own in new[] { Now.Muted, Now.Amber, Now.Red, Now.PlateMore, Now.Ink, Now.LitWords }) if (Mathf.Abs(c.r - own.r) + Mathf.Abs(c.g - own.g) + Mathf.Abs(c.b - own.b) < 0.01f) return c;   // made for this look already
            float bright = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b, less = bright > 0.36f ? 0.36f / bright : 1f; return Theme.Inky(new Color(c.r * less, c.g * less, c.b * less, c.a));
        }
        /// <summary>Whether a style has the ink of this look, and not a color of its own.</summary>
        public static bool Inked(GUIStyle s) => s.normal.textColor == Now.Ink;

        private static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        private static Font Letters(params string[] names)
        {
            string key = string.Join("/", names); if (fonts.TryGetValue(key, out var known) && known != null) return known;
            try
            {
                var here = new HashSet<string>(Font.GetOSInstalledFontNames(), StringComparer.OrdinalIgnoreCase);
                foreach (var n in names) if (here.Contains(n)) { var f = Font.CreateDynamicFontFromOSFont(n, 16); if (f != null) { f.hideFlags = HideFlags.HideAndDontSave; fonts[key] = f; return f; } }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Using the game's plain letters: " + e.Message); }
            return GUI.skin.font;
        }

        // ---- shapes ----

        private static Texture2D Picture(int size, Func<int, int, Color> at)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; if (!lasting) made.Add(t);
            var all = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) all[y * size + x] = at(x, y);
            for (int i = 0; i < all.Length; i++) all[i] = True(all[i]);
            t.SetPixels(all); t.Apply();
            return t;
        }

        /// <summary>How much of a picture belongs to its corners, which are not stretched.</summary>
        private static int Reach(Theme.Corners c, int round) => c == Theme.Corners.Square ? 2 : c == Theme.Corners.Bar ? 5 : c == Theme.Corners.Brackets ? 18 : round + 1;
        private static Texture2D Frame(Theme.Corners c, int round, Color fill, Color edge, Color mark)
        {
            if (c == Theme.Corners.Round) return Round(round, fill, edge); int n = Reach(c, round), size = n * 2 + 2;
            // The first row of a picture is its lowest one.
            return Picture(size, (x, y) =>
            {
                int left = x, right = size - 1 - x, low = y, high = size - 1 - y, rim = Mathf.Min(Mathf.Min(left, right), Mathf.Min(low, high)); var inside = rim == 0 ? edge : fill;
                if (c == Theme.Corners.Bar) return high < 4 ? mark : inside; if (c == Theme.Corners.Square) return inside;
                if (c == Theme.Corners.Brackets) return (left < 2 || high < 2) && left < n - 2 && high < n - 2 || (right < 2 || low < 2) && right < n - 2 && low < n - 2 ? mark : inside;
                // Cut off at the upper right and the lower left.
                float a = right + high - round + 1, b = left + low - round + 1, away = Mathf.Min(a, b); if (away <= -1f) return new Color(edge.r, edge.g, edge.b, 0f); var q = away < 1f ? edge : inside; if (away < 0f) q.a *= 1f + away; return q;
            });
        }

        /// <summary>A square with round corners and a thin edge, made to be stretched from its middle.</summary>
        private static Texture2D Round(int round, Color fill, Color edge)
        {
            int size = round * 2 + 4; float half = size / 2f;
            return Picture(size, (x, y) =>
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - half) - (half - round)), dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - half) - (half - round)), out1 = Mathf.Sqrt(dx * dx + dy * dy) - round;
                // Straight sides: how far inside.
                if (dx <= 0f || dy <= 0f) out1 = Mathf.Max(Mathf.Abs(x + 0.5f - half), Mathf.Abs(y + 0.5f - half)) - half;
                float cover = Mathf.Clamp01(0.5f - out1), inner = Mathf.Clamp01(-0.5f - out1);
                var c = Color.Lerp(edge, fill, inner); c.a *= cover; return c;
            });
        }

        // ---- symbols ----

        private static void Signs()
        {
            signs.Clear();
            Vector2 P(float x, float y) => new Vector2(x, y);
            void Add(string name, params Vector2[][] shapes) => signs[name] = Drawn(shapes);
            Vector2[] Box(float x0, float y0, float x1, float y1) => new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };
            Vector2[] Tip(float x0, float x1) => new[] { P(x0, 0.2f), P(x1, 0.5f), P(x0, 0.8f) };
            Vector2[] Stroke(Vector2 a, Vector2 b, float thick) { var d = b - a; var n = new Vector2(-d.y, d.x).normalized * (thick / 2); return new[] { a + n, b + n, b - n, a - n }; }
            Add("play", Tip(0.27f, 0.8f)); Add("reverse", Tip(0.73f, 0.2f)); Add("pause", Box(0.25f, 0.2f, 0.42f, 0.8f), Box(0.58f, 0.2f, 0.75f, 0.8f));
            Add("forward", Tip(0.2f, 0.62f), Box(0.68f, 0.2f, 0.8f, 0.8f)); Add("back", Tip(0.8f, 0.38f), Box(0.2f, 0.2f, 0.32f, 0.8f));
            Add("first", Tip(0.9f, 0.5f), Tip(0.56f, 0.16f), Box(0.07f, 0.2f, 0.16f, 0.8f)); Add("last", Tip(0.1f, 0.5f), Tip(0.44f, 0.84f), Box(0.84f, 0.2f, 0.93f, 0.8f));
            Add("cutback", Stroke(P(0.8f, 0.2f), P(0.5f, 0.51f), 0.11f), Stroke(P(0.5f, 0.49f), P(0.8f, 0.8f), 0.11f), Box(0.2f, 0.08f, 0.31f, 0.92f)); Add("cuton", Stroke(P(0.2f, 0.2f), P(0.5f, 0.51f), 0.11f), Stroke(P(0.5f, 0.49f), P(0.2f, 0.8f), 0.11f), Box(0.69f, 0.08f, 0.8f, 0.92f));
            Add("flag", Box(0f, 0.05f, 0.12f, 1f), new[] { P(0.12f, 0.08f), P(0.95f, 0.32f), P(0.12f, 0.58f) });
            Add("tipleft", With(Bow(0.55f, 0.62f, 0.34f, 180f, 320f, 0.1f), new[] { P(0.06f, 0.5f), P(0.38f, 0.5f), P(0.22f, 0.82f) })); Add("tipright", With(Bow(0.45f, 0.62f, 0.34f, 220f, 360f, 0.1f), new[] { P(0.62f, 0.5f), P(0.94f, 0.5f), P(0.78f, 0.82f) }));
            Add("next", Tip(0.1f, 0.48f), Tip(0.46f, 0.84f), Box(0.84f, 0.2f, 0.93f, 0.8f));
            Add("plus", Box(0.2f, 0.44f, 0.8f, 0.56f), Box(0.44f, 0.2f, 0.56f, 0.8f)); Add("minus", Box(0.2f, 0.44f, 0.8f, 0.56f));
            Add("check", Stroke(P(0.2f, 0.52f), P(0.44f, 0.76f), 0.13f), Stroke(P(0.4f, 0.76f), P(0.82f, 0.26f), 0.13f));
            Add("closed", Stroke(P(0.36f, 0.22f), P(0.66f, 0.52f), 0.11f), Stroke(P(0.66f, 0.48f), P(0.36f, 0.78f), 0.11f));
            Add("open", Stroke(P(0.22f, 0.36f), P(0.52f, 0.66f), 0.11f), Stroke(P(0.48f, 0.66f), P(0.78f, 0.36f), 0.11f));
            Add("cross", Stroke(P(0.24f, 0.24f), P(0.76f, 0.76f), 0.11f), Stroke(P(0.76f, 0.24f), P(0.24f, 0.76f), 0.11f));
            Add("pin", Box(0.28f, 0.1f, 0.72f, 0.22f), Box(0.37f, 0.22f, 0.63f, 0.5f), new[] { P(0.37f, 0.42f), P(0.63f, 0.42f), P(0.8f, 0.6f), P(0.2f, 0.6f) }, Box(0.46f, 0.6f, 0.54f, 0.92f));
            signs["cog"] = Picture(48, (x, y) =>
            {
                float hit = 0f; for (int i = 0; i < 9; i++) { float u = (x + (i % 3 + 0.5f) / 3f) / 24f - 1f, v = (y + (i / 3 + 0.5f) / 3f) / 24f - 1f, r = Mathf.Sqrt(u * u + v * v), tooth = Mathf.Cos(Mathf.Atan2(v, u) * 8f); if (r > 0.30f && r < 0.68f + 0.22f * Mathf.Clamp01(tooth * 2.4f + 0.5f)) hit += 1f / 9f; }
                return new Color(1, 1, 1, hit);
            });
            // The tools of the editor.
            Vector2[] Dot(float x, float y, float r) { var all = new Vector2[20]; for (int i = 0; i < 20; i++) all[i] = P(x + Mathf.Cos(i * 0.314159f) * r, y + Mathf.Sin(i * 0.314159f) * r); return all; }
            Vector2[][] Bow(float x, float y, float r, float from, float to, float thick) { const int n = 14; var all = new Vector2[n][]; Vector2 Q(int i) { float a = Mathf.Lerp(from, to, i / (float)n) * Mathf.Deg2Rad; return P(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r); } for (int i = 0; i < n; i++) all[i] = Stroke(Q(i), Q(i + 1), thick); return all; }
            Vector2[][] With(Vector2[][] a, params Vector2[][] b) { var all = new Vector2[a.Length + b.Length][]; a.CopyTo(all, 0); b.CopyTo(all, a.Length); return all; }
            Vector2[][] Frame4(float x0, float y0, float x1, float y1, float t) => new[] { Box(x0, y0, x1, y0 + t), Box(x0, y1 - t, x1, y1), Box(x0, y0, x0 + t, y1), Box(x1 - t, y0, x1, y1) };
            Add("record", Dot(0.5f, 0.5f, 0.32f)); Add("stop", Box(0.24f, 0.24f, 0.76f, 0.76f));
            Add("film", With(Frame4(0.08f, 0.18f, 0.92f, 0.82f, 0.08f), Box(0.27f, 0.18f, 0.34f, 0.82f), Box(0.66f, 0.18f, 0.73f, 0.82f), Box(0.08f, 0.46f, 0.3f, 0.54f), Box(0.7f, 0.46f, 0.92f, 0.54f)));
            Add("camera", With(Frame4(0.08f, 0.26f, 0.64f, 0.74f, 0.085f), new[] { P(0.68f, 0.44f), P(0.93f, 0.28f), P(0.93f, 0.72f), P(0.68f, 0.56f) }));
            Add("move", With(Bow(0.8f, 0.92f, 0.66f, 180f, 262f, 0.09f), Stroke(P(0.58f, 0.08f), P(0.84f, 0.27f), 0.09f), Stroke(P(0.84f, 0.25f), P(0.62f, 0.48f), 0.09f)));
            Add("clock", With(Bow(0.5f, 0.5f, 0.36f, 0f, 360f, 0.09f), Stroke(P(0.5f, 0.28f), P(0.5f, 0.52f), 0.08f), Stroke(P(0.5f, 0.52f), P(0.66f, 0.6f), 0.08f)));
            Add("gauge", With(Bow(0.5f, 0.62f, 0.38f, 180f, 360f, 0.09f), Stroke(P(0.5f, 0.64f), P(0.68f, 0.38f), 0.09f), Dot(0.5f, 0.64f, 0.085f)));
            Add("cut", With(Bow(0.24f, 0.26f, 0.13f, 0f, 360f, 0.08f), With(Bow(0.24f, 0.74f, 0.13f, 0f, 360f, 0.08f), Stroke(P(0.33f, 0.36f), P(0.9f, 0.8f), 0.085f), Stroke(P(0.33f, 0.64f), P(0.9f, 0.2f), 0.085f))));
            Add("copy", With(Frame4(0.34f, 0.34f, 0.88f, 0.88f, 0.085f), Box(0.12f, 0.12f, 0.66f, 0.205f), Box(0.12f, 0.12f, 0.205f, 0.66f), Box(0.575f, 0.12f, 0.66f, 0.27f), Box(0.12f, 0.575f, 0.27f, 0.66f)));
            Add("bin", Box(0.14f, 0.22f, 0.86f, 0.3f), Box(0.36f, 0.1f, 0.64f, 0.18f), Box(0.36f, 0.1f, 0.44f, 0.28f), Box(0.56f, 0.1f, 0.64f, 0.28f), Stroke(P(0.24f, 0.28f), P(0.28f, 0.9f), 0.085f), Stroke(P(0.76f, 0.28f), P(0.72f, 0.9f), 0.085f), Box(0.26f, 0.82f, 0.74f, 0.9f));
            Vector2[][] Bent(bool right) { var all = With(Bow(0.6f, 0.62f, 0.24f, -90f, 90f, 0.09f), Box(0.2f, 0.335f, 0.62f, 0.425f), Box(0.36f, 0.815f, 0.62f, 0.905f), Stroke(P(0.16f, 0.4f), P(0.38f, 0.16f), 0.09f), Stroke(P(0.16f, 0.36f), P(0.38f, 0.6f), 0.09f)); if (right) foreach (var s in all) for (int i = 0; i < s.Length; i++) s[i].x = 1f - s[i].x; return all; }
            Add("undo", Bent(false)); Add("redo", Bent(true));
            { var star = new Vector2[5][]; for (int i = 0; i < 5; i++) { float a = (-90f + i * 72f) * Mathf.Deg2Rad, l = a - 0.628f, r = a + 0.628f; star[i] = new[] { P(0.5f, 0.53f), P(0.5f + Mathf.Cos(l) * 0.19f, 0.53f + Mathf.Sin(l) * 0.19f), P(0.5f + Mathf.Cos(a) * 0.46f, 0.53f + Mathf.Sin(a) * 0.46f), P(0.5f + Mathf.Cos(r) * 0.19f, 0.53f + Mathf.Sin(r) * 0.19f) }; } Add("star", star); }
            // The views of Tactical.
            Vector2[] Dart(float x, float y, float way, float s) { var c = P(x, y); Vector2 T(float a, float b) { float q = way * Mathf.Deg2Rad; return c + new Vector2(a * Mathf.Cos(q) - b * Mathf.Sin(q), a * Mathf.Sin(q) + b * Mathf.Cos(q)) * s; } return new[] { T(1f, 0f), T(-0.8f, 0.75f), T(-0.8f, -0.75f) }; }
            Vector2[] Ring(float x, float y, float r) { var all = new Vector2[14]; for (int i = 0; i < 14; i++) all[i] = P(x + Mathf.Cos(i * 0.4488f) * r, y + Mathf.Sin(i * 0.4488f) * r); return all; }
            Add("duel", Dart(0.24f, 0.32f, 35f, 0.2f), Dart(0.76f, 0.68f, 215f, 0.2f), Ring(0.5f, 0.5f, 0.055f)); Add("above", Stroke(P(0.1f, 0.12f), P(0.34f, 0.12f), 0.07f), Stroke(P(0.12f, 0.1f), P(0.12f, 0.34f), 0.07f), Stroke(P(0.66f, 0.12f), P(0.9f, 0.12f), 0.07f), Stroke(P(0.88f, 0.1f), P(0.88f, 0.34f), 0.07f), Stroke(P(0.1f, 0.88f), P(0.34f, 0.88f), 0.07f), Stroke(P(0.12f, 0.66f), P(0.12f, 0.9f), 0.07f), Stroke(P(0.66f, 0.88f), P(0.9f, 0.88f), 0.07f), Stroke(P(0.88f, 0.66f), P(0.88f, 0.9f), 0.07f), Dart(0.5f, 0.52f, -90f, 0.24f));
            Add("group", Dart(0.5f, 0.24f, -90f, 0.17f), Dart(0.22f, 0.5f, -90f, 0.17f), Dart(0.78f, 0.5f, -90f, 0.17f), Dart(0.5f, 0.76f, -90f, 0.17f)); Add("shot", Stroke(P(0.08f, 0.8f), P(0.5f, 0.5f), 0.07f), Dart(0.54f, 0.47f, -36f, 0.16f), new[] { P(0.82f, 0.1f), P(0.94f, 0.24f), P(0.82f, 0.38f), P(0.7f, 0.24f) });
            Add("diamond", new[] { P(0.5f, 0.06f), P(0.94f, 0.5f), P(0.5f, 0.94f), P(0.06f, 0.5f) });
        }

        /// <summary>Convex shapes on a square from 0 to 1, y down, with smooth edges.</summary>
        private static Texture2D Drawn(Vector2[][] shapes)
        {
            const int size = 32, fine = 4;
            return Picture(size, (x, y) =>
            {
                int hit = 0;
                for (int i = 0; i < fine; i++)
                    for (int j = 0; j < fine; j++)
                    {
                        // A picture's first row is its lowest one.
                        var p = new Vector2((x + (i + 0.5f) / fine) / size, 1f - (y + (j + 0.5f) / fine) / size);
                        foreach (var s in shapes) if (Inside(s, p)) { hit++; break; }
                    }
                return new Color(1, 1, 1, hit / (float)(fine * fine));
            });
        }

        private static bool Inside(Vector2[] s, Vector2 p)
        {
            bool left = false, right = false;
            for (int i = 0; i < s.Length; i++)
            {
                Vector2 a = s[i], b = s[(i + 1) % s.Length]; float side = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (side > 0f) left = true; else if (side < 0f) right = true;
            }
            return !(left && right);
        }
    }
}
