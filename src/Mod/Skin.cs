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
        public static readonly Color Ink = Hex(0xDFE7EE), Muted = Hex(0x8C9BA9), Accent = Hex(0x5CC3F2), Base = Hex(0x0C1117, 0.96f), Edge = Hex(0x2B3642), Well = Hex(0x05080B), Card = Hex(0x151C24),
            CardLit = Hex(0x1E2A35), Amber = Hex(0xFFC861), Red = Hex(0xF0806A), Chosen = Hex(0x17394B), ChosenEdge = Hex(0x3289B2);

        public static GUISkin Own;
        public static GUIStyle Tag, TagSmall, Text, Small, Right, SmallRight, SmallMiddle, Middle, Title, Big, Caption, Button, Lit, Primary, Danger, Tab, TabLit, Row, Field, Wrap, WrapSmall, Panel, Sheet, Inset, Tile, Track, Thumb, Knob, None, Hud, HudRight, HudMiddle;
        private static readonly Dictionary<string, Texture2D> signs = new Dictionary<string, Texture2D>();
        public static Texture2D White;

        public static Texture2D Sign(string name) => signs[name];
        public static bool Ready => White != null && Own != null && Text != null;

        /// <summary>
        /// A color as the game's screen needs it. It takes the colors of pictures and shapes for light, not for what they are on a
        /// screen, and so shows them much too bright. Measured: (21, 28, 36) came out as (81, 93, 105). Letters are not affected.
        /// </summary>
        public static Color True(Color c) => new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a);

        private static Color Hex(int c, float a = 1f) => new Color((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, a);

        public static void Make()
        {
            White = Picture(1, (x, y) => Color.white);
            Font plain = Letters("Segoe UI", "Arial"), strong = Letters("Segoe UI Semibold", "Segoe UI", "Arial");
            GUIStyle Words(int size, Color c, Font f, TextAnchor at) { var s = new GUIStyle { fontSize = size, font = f, alignment = at, wordWrap = false, clipping = TextClipping.Clip }; s.normal.textColor = c; return s; }
            Text = Words(16, Ink, plain, TextAnchor.UpperLeft); Right = Words(16, Ink, plain, TextAnchor.UpperRight); Middle = Words(15, Ink, plain, TextAnchor.MiddleCenter);
            Small = Words(13, Ink, plain, TextAnchor.UpperLeft); Tag = Words(14, Color.white, strong, TextAnchor.MiddleLeft); TagSmall = Words(13, Color.white, plain, TextAnchor.MiddleLeft); SmallRight = Words(13, Ink, plain, TextAnchor.UpperRight); SmallMiddle = Words(13, Ink, plain, TextAnchor.MiddleCenter);
            Title = Words(19, Ink, strong, TextAnchor.UpperLeft); Big = Words(24, Ink, strong, TextAnchor.UpperLeft); Caption = Words(12, Muted, strong, TextAnchor.UpperLeft);
            Wrap = new GUIStyle(Text) { wordWrap = true }; WrapSmall = new GUIStyle(Small) { wordWrap = true };
            None = new GUIStyle();
            var stencil = Letters("Consolas", "Lucida Console", "Segoe UI Semibold", "Arial"); GUIStyle Glass(TextAnchor at) { var s = Words(18, Color.white, stencil, at); s.clipping = TextClipping.Overflow; return s; }
            Hud = Glass(TextAnchor.MiddleLeft); HudMiddle = Glass(TextAnchor.MiddleCenter); HudRight = Glass(TextAnchor.MiddleRight);

            GUIStyle Press(Color fill, Color edge, Color over, Color down, Color words, Font f, int round)
            {
                var s = Words(15, words, f, TextAnchor.MiddleCenter); s.border = new RectOffset(round + 1, round + 1, round + 1, round + 1); s.padding = new RectOffset(6, 6, 0, 1);
                s.normal.background = Round(round, fill, edge); s.hover.background = Round(round, over, edge); s.active.background = Round(round, down, edge);
                s.hover.textColor = s.active.textColor = Color.Lerp(words, Color.white, 0.5f);
                return s;
            }
            var clear = new Color(1, 1, 1, 0);
            Button = Press(Hex(0x1B242D), Hex(0x2B3743), Hex(0x283543), Hex(0x35475A), Ink, plain, 6);
            Lit = Press(Chosen, ChosenEdge, Hex(0x1E4A61), Hex(0x27607E), Hex(0xBDE8FC), plain, 6);
            Primary = Press(Accent, Accent, Hex(0x86D5F8), Hex(0xB4E6FC), Hex(0x06131B), strong, 6); Primary.hover.textColor = Primary.active.textColor = Hex(0x06131B);
            Danger = Press(Hex(0x4A1F1A), Hex(0x9C4537), Hex(0x6B2B23), Hex(0x8A382D), Hex(0xFFD3CA), plain, 6);
            Tab = Press(clear, clear, Hex(0x1B242D), Hex(0x283543), Muted, plain, 5); TabLit = Press(Hex(0x2A3947), Hex(0x3B4D5E), Hex(0x2A3947), Hex(0x2A3947), Color.white, plain, 5);
            Row = Words(15, Ink, plain, TextAnchor.MiddleLeft); Row.padding = new RectOffset(12, 4, 0, 1); Row.border = new RectOffset(5, 5, 5, 5); Row.normal.background = null;
            Row.hover.background = Round(4, Hex(0x1E2833), Hex(0x1E2833)); Row.active.background = Round(4, Hex(0x283543), Hex(0x283543)); Row.hover.textColor = Row.active.textColor = Color.white;
            Field = Words(15, Color.white, plain, TextAnchor.MiddleLeft); Field.padding = new RectOffset(10, 10, 0, 1); Field.border = new RectOffset(7, 7, 7, 7);
            Field.normal.background = Field.hover.background = Field.focused.background = Round(6, Well, ChosenEdge); Field.hover.textColor = Field.focused.textColor = Color.white;

            GUIStyle Shape(int round, Color fill, Color edge) { var s = new GUIStyle { border = new RectOffset(round + 1, round + 1, round + 1, round + 1) }; s.normal.background = Round(round, fill, edge); return s; }
            Panel = Shape(10, Base, Edge); Sheet = Shape(10, Hex(0x0C1117), Hex(0x3A4957)); Inset = Shape(7, Well, Hex(0x1A222B)); Tile = Shape(6, Color.white, Color.white); Track = Shape(2, Color.white, Color.white);
            Knob = Shape(7, Color.white, Hex(0x0C1117)); Knob.border = new RectOffset(0, 0, 0, 0);
            Thumb = new GUIStyle(Knob) { fixedWidth = 16, fixedHeight = 16 };

            // The lists take their scroll bars from the skin.
            Own = Object.Instantiate(GUI.skin); Own.hideFlags = HideFlags.HideAndDontSave;
            Own.verticalScrollbar = new GUIStyle { name = "verticalscrollbar", fixedWidth = 8, margin = new RectOffset(4, 0, 0, 0), border = new RectOffset(4, 4, 4, 4) }; Own.verticalScrollbar.normal.background = Round(3, Well, Well);
            var grip = new GUIStyle { name = "verticalscrollbarthumb", fixedWidth = 8, border = new RectOffset(4, 4, 4, 4) };
            grip.normal.background = Round(3, Hex(0x3A4957), Hex(0x3A4957)); grip.hover.background = grip.active.background = Round(3, Hex(0x5A7084), Hex(0x5A7084)); Own.verticalScrollbarThumb = grip;
            Own.verticalScrollbarUpButton = new GUIStyle { name = "verticalscrollbarupbutton" }; Own.verticalScrollbarDownButton = new GUIStyle { name = "verticalscrollbardownbutton" };
            Own.settings.cursorColor = Color.white; Own.settings.selectionColor = new Color(0.2f, 0.5f, 0.7f, 0.8f);
            Own.font = plain;
            Signs();
        }

        private static Font Letters(params string[] names)
        {
            try
            {
                var here = new HashSet<string>(Font.GetOSInstalledFontNames(), StringComparer.OrdinalIgnoreCase);
                foreach (var n in names) if (here.Contains(n)) { var f = Font.CreateDynamicFontFromOSFont(n, 16); if (f != null) { f.hideFlags = HideFlags.HideAndDontSave; return f; } }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Using the game's plain letters: " + e.Message); }
            return GUI.skin.font;
        }

        // ---- shapes ----

        private static Texture2D Picture(int size, Func<int, int, Color> at)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var all = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) all[y * size + x] = at(x, y);
            for (int i = 0; i < all.Length; i++) all[i] = True(all[i]);
            t.SetPixels(all); t.Apply();
            return t;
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
            Add("next", Tip(0.1f, 0.48f), Tip(0.46f, 0.84f), Box(0.84f, 0.2f, 0.93f, 0.8f));
            Add("plus", Box(0.2f, 0.44f, 0.8f, 0.56f), Box(0.44f, 0.2f, 0.56f, 0.8f)); Add("minus", Box(0.2f, 0.44f, 0.8f, 0.56f));
            Add("check", Stroke(P(0.2f, 0.52f), P(0.44f, 0.76f), 0.13f), Stroke(P(0.4f, 0.76f), P(0.82f, 0.26f), 0.13f));
            Add("closed", Stroke(P(0.36f, 0.22f), P(0.66f, 0.52f), 0.11f), Stroke(P(0.66f, 0.48f), P(0.36f, 0.78f), 0.11f));
            Add("open", Stroke(P(0.22f, 0.36f), P(0.52f, 0.66f), 0.11f), Stroke(P(0.48f, 0.66f), P(0.78f, 0.36f), 0.11f));
            Add("cross", Stroke(P(0.24f, 0.24f), P(0.76f, 0.76f), 0.11f), Stroke(P(0.76f, 0.24f), P(0.24f, 0.76f), 0.11f));
            Add("pin", Box(0.28f, 0.1f, 0.72f, 0.22f), Box(0.37f, 0.22f, 0.63f, 0.5f), new[] { P(0.37f, 0.42f), P(0.63f, 0.42f), P(0.8f, 0.6f), P(0.2f, 0.6f) }, Box(0.46f, 0.6f, 0.54f, 0.92f));
            // The views of Tactical.
            Vector2[] Dart(float x, float y, float way, float s) { var c = P(x, y); Vector2 T(float a, float b) { float q = way * Mathf.Deg2Rad; return c + new Vector2(a * Mathf.Cos(q) - b * Mathf.Sin(q), a * Mathf.Sin(q) + b * Mathf.Cos(q)) * s; } return new[] { T(1f, 0f), T(-0.8f, 0.75f), T(-0.8f, -0.75f) }; }
            Vector2[] Ring(float x, float y, float r) { var all = new Vector2[14]; for (int i = 0; i < 14; i++) all[i] = P(x + Mathf.Cos(i * 0.4488f) * r, y + Mathf.Sin(i * 0.4488f) * r); return all; }
            Add("duel", Dart(0.24f, 0.32f, 35f, 0.2f), Dart(0.76f, 0.68f, 215f, 0.2f), Ring(0.5f, 0.5f, 0.055f)); Add("above", Stroke(P(0.1f, 0.12f), P(0.34f, 0.12f), 0.07f), Stroke(P(0.12f, 0.1f), P(0.12f, 0.34f), 0.07f), Stroke(P(0.66f, 0.12f), P(0.9f, 0.12f), 0.07f), Stroke(P(0.88f, 0.1f), P(0.88f, 0.34f), 0.07f), Stroke(P(0.1f, 0.88f), P(0.34f, 0.88f), 0.07f), Stroke(P(0.12f, 0.66f), P(0.12f, 0.9f), 0.07f), Stroke(P(0.66f, 0.88f), P(0.9f, 0.88f), 0.07f), Stroke(P(0.88f, 0.66f), P(0.88f, 0.9f), 0.07f), Dart(0.5f, 0.52f, -90f, 0.24f));
            Add("group", Dart(0.5f, 0.24f, -90f, 0.17f), Dart(0.22f, 0.5f, -90f, 0.17f), Dart(0.78f, 0.5f, -90f, 0.17f), Dart(0.5f, 0.76f, -90f, 0.17f)); Add("shot", Stroke(P(0.08f, 0.8f), P(0.5f, 0.5f), 0.07f), Dart(0.54f, 0.47f, -36f, 0.16f), new[] { P(0.82f, 0.1f), P(0.94f, 0.24f), P(0.82f, 0.38f), P(0.7f, 0.24f) });
            Add("side", Stroke(P(0.08f, 0.88f), P(0.92f, 0.88f), 0.07f), Stroke(P(0.28f, 0.34f), P(0.28f, 0.8f), 0.05f), Stroke(P(0.72f, 0.62f), P(0.72f, 0.8f), 0.05f), Dart(0.3f, 0.24f, 0f, 0.18f), Dart(0.72f, 0.54f, 180f, 0.18f));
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
