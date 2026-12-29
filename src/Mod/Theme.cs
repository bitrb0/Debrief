using UnityEngine;

namespace Debrief
{
    public enum ThemeKind { Original, GlassCockpit, Broadcast, ClearGlass, BriefingRoom, NightOps }

    /// <summary>One look of the screens: its colors, letters and corners. Everything that is drawn takes them from here.</summary>
    internal sealed class Theme
    {
        /// <summary>What the corners of panels and buttons are like: round, plain, cut off, plain with brackets, or plain with a bar along the top.</summary>
        public enum Corners { Round, Square, Cut, Brackets, Bar }

        public ThemeKind Kind; public string Name, Does; public Color Ink, Strong, Muted, Accent, OnAccent, Base, Sheet, Edge, SheetEdge, Well, WellEdge, Card, CardLit, Amber, Red, Chosen, ChosenEdge;
        public Color Press, PressEdge, PressOver, PressDown, Lit, LitEdge, LitOver, LitDown, LitWords, Prime, PrimeOver, PrimeDown, PrimeWords, Harm, HarmEdge, HarmOver, HarmDown, HarmWords, TabOver, TabDown, TabLit, TabEdge, TabWords, Grip, GripLit, Plate, PlateStrong, PlateMore, Mark;
        public string[] Plain, Bold, Numbers; public int Smaller; public bool Caps, Light; public Corners Frames, Buttons; public int FrameRound = 10, ButtonRound = 6, TabRound = 5, TileRound = 6;

        private static Color Hex(int c, float a = 1f) => new Color((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, a);
        public static readonly string[] Names = { "Original", "Glass cockpit", "Broadcast", "Clear glass", "Briefing room", "Night ops" };

        public static Theme Of(ThemeKind kind)
        {
            // The first look of Debrief. The others say what they do differently.
            var t = new Theme
            {
                Kind = kind, Name = Names[(int)kind], Does = "The look that Debrief started with",
                Ink = Hex(0xDFE7EE), Strong = Color.white, Muted = Hex(0x8C9BA9), Accent = Hex(0x5CC3F2), OnAccent = Hex(0x05080B), Base = Hex(0x0C1117, 0.96f), Sheet = Hex(0x0C1117), Edge = Hex(0x2B3642), SheetEdge = Hex(0x3A4957), Well = Hex(0x05080B), WellEdge = Hex(0x1A222B), Card = Hex(0x151C24), CardLit = Hex(0x1E2A35),
                Amber = Hex(0xFFC861), Red = Hex(0xF0806A), Chosen = Hex(0x17394B), ChosenEdge = Hex(0x3289B2), Press = Hex(0x1B242D), PressEdge = Hex(0x2B3743), PressOver = Hex(0x283543), PressDown = Hex(0x35475A), Lit = Hex(0x17394B), LitEdge = Hex(0x3289B2), LitOver = Hex(0x1E4A61), LitDown = Hex(0x27607E), LitWords = Hex(0xBDE8FC),
                Prime = Hex(0x5CC3F2), PrimeOver = Hex(0x86D5F8), PrimeDown = Hex(0xB4E6FC), PrimeWords = Hex(0x06131B), Harm = Hex(0x4A1F1A), HarmEdge = Hex(0x9C4537), HarmOver = Hex(0x6B2B23), HarmDown = Hex(0x8A382D), HarmWords = Hex(0xFFD3CA), TabOver = Hex(0x1B242D), TabDown = Hex(0x283543), TabLit = Hex(0x2A3947), TabEdge = Hex(0x3B4D5E), TabWords = Color.white,
                Grip = Hex(0x3A4957), GripLit = Hex(0x5A7084), Plate = new Color(0.035f, 0.05f, 0.07f, 0.84f), PlateStrong = new Color(0.08f, 0.2f, 0.28f, 0.95f), PlateMore = new Color(0.74f, 0.82f, 0.88f, 1f), Mark = Hex(0x5CC3F2),
                Plain = new[] { "Segoe UI", "Arial" }, Bold = new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }
            };
            switch (kind)
            {
                case ThemeKind.GlassCockpit:
                    t.Does = "Green lines like a cockpit display"; t.Ink = Hex(0xB9F5D2); t.Strong = Hex(0xE6FFF1); t.Muted = Hex(0x6DBE97); t.Accent = t.Mark = Hex(0x7DFFBD); t.OnAccent = Hex(0x03130C); t.Base = Hex(0x03110C, 0.88f); t.Sheet = Hex(0x03110C, 0.98f); t.Edge = Hex(0x235C46); t.SheetEdge = Hex(0x2F7D5C); t.Well = Hex(0x020A07); t.WellEdge = Hex(0x1C4B39); t.Card = Hex(0x071C14); t.CardLit = Hex(0x0E3021);
                    t.Amber = Hex(0xFFD166); t.Red = Hex(0xFF7A6A); t.Chosen = Hex(0x12432F); t.ChosenEdge = Hex(0x2F9D70); t.Press = Hex(0x05170F); t.PressEdge = Hex(0x235C46); t.PressOver = Hex(0x0F3425); t.PressDown = Hex(0x175039); t.Lit = Hex(0x12432F); t.LitEdge = Hex(0x7DFFBD); t.LitOver = Hex(0x1A5A40); t.LitDown = Hex(0x237253); t.LitWords = Hex(0xD8FFE9); t.Prime = Hex(0x7DFFBD); t.PrimeOver = Hex(0xA8FFD3); t.PrimeDown = Hex(0xD2FFE8); t.PrimeWords = Hex(0x03130C);
                    t.Harm = Hex(0x240B08); t.HarmEdge = Hex(0xFF6A5A); t.HarmOver = Hex(0x451510); t.HarmDown = Hex(0x632019); t.HarmWords = Hex(0xFFB3A9); t.TabOver = Hex(0x0F3425); t.TabDown = Hex(0x175039); t.TabLit = t.TabEdge = Hex(0x7DFFBD); t.TabWords = Hex(0x03130C); t.Grip = Hex(0x2F7D5C); t.GripLit = Hex(0x7DFFBD); t.Plate = Hex(0x03110C, 0.78f); t.PlateStrong = Hex(0x12432F, 0.95f); t.PlateMore = Hex(0x8FD9B4);
                    t.Plain = t.Bold = new[] { "Consolas", "Lucida Console", "Courier New", "Arial" }; t.Smaller = 1; t.Frames = Corners.Brackets; t.Buttons = Corners.Square; t.TileRound = 0; break;
                case ThemeKind.Broadcast:
                    t.Does = "Navy and yellow like a sports channel"; t.Ink = Hex(0xF2F5FA); t.Muted = Hex(0xA9B4C4); t.Accent = t.Mark = Hex(0xFFD400); t.OnAccent = Hex(0x0C1424); t.Base = Hex(0x0C1424, 0.97f); t.Sheet = Hex(0x0C1424); t.Edge = Hex(0x2B3A58); t.SheetEdge = Hex(0x0C1424); t.Well = Hex(0x070D18); t.WellEdge = Hex(0x070D18); t.Card = Hex(0x162139); t.CardLit = Hex(0x233252);
                    t.Amber = Hex(0xFFD400); t.Red = Hex(0xFF6B62); t.Chosen = Hex(0x2F4A7D); t.ChosenEdge = Hex(0xFFD400); t.Press = t.PressEdge = Hex(0x1F2D4A); t.PressOver = Hex(0x2D4169); t.PressDown = Hex(0x3C5588); t.Lit = Hex(0x2F4A7D); t.LitEdge = Hex(0xFFFFFF); t.LitOver = Hex(0x3A5B98); t.LitDown = Hex(0x476DB4); t.LitWords = Color.white; t.Prime = Hex(0xFFD400); t.PrimeOver = Hex(0xFFE04D); t.PrimeDown = Hex(0xFFEC8C); t.PrimeWords = Hex(0x0C1424);
                    t.Harm = t.HarmEdge = Hex(0xC92A2A); t.HarmOver = Hex(0xE03C3C); t.HarmDown = Hex(0xFF5555); t.HarmWords = Color.white; t.TabOver = Hex(0x1F2D4A); t.TabDown = Hex(0x2D4169); t.TabLit = t.TabEdge = Color.white; t.TabWords = Hex(0x0C1424); t.Grip = Hex(0x4A6190); t.GripLit = Hex(0xFFD400); t.Plate = Hex(0x0C1424, 0.93f); t.PlateStrong = Hex(0x2F4A7D, 0.97f); t.PlateMore = Hex(0xC3CCDA);
                    t.Plain = new[] { "Bahnschrift SemiCondensed", "Bahnschrift", "Arial Narrow", "Arial" }; t.Bold = new[] { "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiBold", "Bahnschrift", "Arial Narrow", "Arial" }; t.Caps = true; t.Smaller = 1; t.Frames = Corners.Bar; t.Buttons = Corners.Square; t.TileRound = 0; break;
                case ThemeKind.ClearGlass:
                    t.Does = "Soft, round and see-through"; t.Ink = Hex(0xF6F9FC); t.Muted = Hex(0xB9C5D2); t.Accent = Color.white; t.Mark = Hex(0x58B7FF); t.OnAccent = Hex(0x1B2430); t.Base = Hex(0x26303E, 0.80f); t.Sheet = Hex(0x26303E, 0.95f); t.Edge = Hex(0x56657A); t.SheetEdge = Hex(0x6B7B91); t.Well = Hex(0x1A222D); t.WellEdge = Hex(0x1A222D); t.Card = Hex(0x344153); t.CardLit = Hex(0x43526A);
                    t.Amber = Hex(0xFFB765); t.Red = Hex(0xFF958D); t.Chosen = Hex(0x54657F); t.ChosenEdge = Hex(0xE8EEF5); t.Press = t.PressEdge = Hex(0x3C4A5E); t.PressOver = Hex(0x4C5C74); t.PressDown = Hex(0x60728D); t.Lit = Hex(0x5B6E8B); t.LitEdge = Hex(0xC6D2E0); t.LitOver = Hex(0x687D9C); t.LitDown = Hex(0x788EAF); t.LitWords = Color.white; t.Prime = Hex(0xFFFFFF); t.PrimeOver = Hex(0xE4EBF3); t.PrimeDown = Hex(0xC9D5E2); t.PrimeWords = Hex(0x1B2430);
                    t.Harm = t.HarmEdge = Hex(0xB5463D); t.HarmOver = Hex(0xCE554B); t.HarmDown = Hex(0xE4675C); t.HarmWords = Color.white; t.TabOver = Hex(0x344153); t.TabDown = Hex(0x43526A); t.TabLit = t.TabEdge = Hex(0xF2F5F9); t.TabWords = Hex(0x1B2430); t.Grip = Hex(0x7587A0); t.GripLit = Hex(0xB9C7D8); t.Plate = Hex(0x26303E, 0.74f); t.PlateStrong = Hex(0x4B5D79, 0.92f); t.PlateMore = Hex(0xD3DCE6);
                    t.FrameRound = 20; t.ButtonRound = 14; t.TabRound = 13; t.TileRound = 11; break;
                case ThemeKind.BriefingRoom:
                    t.Does = "Dark print on paper"; t.Light = true; t.Ink = t.Strong = Hex(0x14181B); t.Muted = Hex(0x4C5257); t.Accent = t.Mark = Hex(0x1D5FA8); t.OnAccent = Hex(0xF8F5EC); t.Base = Hex(0xEFEADD, 0.98f); t.Sheet = Hex(0xEFEADD); t.Edge = Hex(0xBDB7A7); t.SheetEdge = Hex(0x20262B); t.Well = Hex(0xE0D9C7); t.WellEdge = Hex(0xBDB7A7); t.Card = Hex(0xF8F5EC); t.CardLit = Hex(0xE2DCCB);
                    t.Amber = Hex(0x8A5200); t.Red = Hex(0xB62C1A); t.Chosen = Hex(0xC9D6E2); t.ChosenEdge = Hex(0x1D5FA8); t.Press = Hex(0xF8F5EC); t.PressEdge = Hex(0x565C61); t.PressOver = Hex(0xE4DECE); t.PressDown = Hex(0xCFC8B5); t.Lit = Hex(0xC9D6E2); t.LitEdge = Hex(0x1D5FA8); t.LitOver = Hex(0xB9CADA); t.LitDown = Hex(0xA6BBCF); t.LitWords = Hex(0x123E6E); t.Prime = Hex(0x20262B); t.PrimeOver = Hex(0x3B444B); t.PrimeDown = Hex(0x566069); t.PrimeWords = Hex(0xF8F5EC);
                    t.Harm = t.HarmEdge = Hex(0xC2321F); t.HarmOver = Hex(0xD4452F); t.HarmDown = Hex(0xE25C47); t.HarmWords = Color.white; t.TabOver = Hex(0xEFEADD); t.TabDown = Hex(0xCFC8B5); t.TabLit = t.TabEdge = Hex(0x20262B); t.TabWords = Hex(0xF8F5EC); t.Grip = Hex(0xA29C8B); t.GripLit = Hex(0x63696E); t.Plate = Hex(0xEFEADD, 0.93f); t.PlateStrong = Hex(0xFFFFFF, 0.97f); t.PlateMore = Hex(0x4C5257);
                    t.Plain = t.Bold = new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }; t.Numbers = new[] { "Consolas", "Lucida Console", "Arial" }; t.Frames = Corners.Bar; t.Buttons = Corners.Square; t.TileRound = 0; break;
                case ThemeKind.NightOps:
                    t.Does = "Near black and orange with cut corners"; t.Ink = Hex(0xF4EDE4); t.Muted = Hex(0xA99E92); t.Accent = t.Mark = Hex(0xFF8A1F); t.OnAccent = Hex(0x1A0F04); t.Base = Hex(0x120F0D, 0.95f); t.Sheet = Hex(0x151210); t.Edge = Hex(0x3A322C); t.SheetEdge = Hex(0x5A4A3D); t.Well = Hex(0x0A0807); t.WellEdge = Hex(0x2B2521); t.Card = Hex(0x1F1A17); t.CardLit = Hex(0x2E2722);
                    t.Amber = Hex(0xFFC02E); t.Red = Hex(0xFF6B5C); t.Chosen = Hex(0x4A2B10); t.ChosenEdge = Hex(0xFF8A1F); t.Press = Hex(0x2B2521); t.PressEdge = Hex(0x3F362F); t.PressOver = Hex(0x3D342D); t.PressDown = Hex(0x54473D); t.Lit = Hex(0x4A2B10); t.LitEdge = Hex(0xFF8A1F); t.LitOver = Hex(0x613816); t.LitDown = Hex(0x7A471C); t.LitWords = Hex(0xFFD0A0); t.Prime = Hex(0xFF8A1F); t.PrimeOver = Hex(0xFFA550); t.PrimeDown = Hex(0xFFC183); t.PrimeWords = Hex(0x1A0F04);
                    t.Harm = Hex(0x4A140E); t.HarmEdge = Hex(0xFF5544); t.HarmOver = Hex(0x6B1E16); t.HarmDown = Hex(0x8A2A20); t.HarmWords = Hex(0xFFC9C2); t.TabOver = Hex(0x2B2521); t.TabDown = Hex(0x3D342D); t.TabLit = t.TabEdge = Hex(0xFF8A1F); t.TabWords = Hex(0x1A0F04); t.Grip = Hex(0x5A4A3D); t.GripLit = Hex(0xFF8A1F); t.Plate = Hex(0x120F0D, 0.86f); t.PlateStrong = Hex(0x4A2B10, 0.95f); t.PlateMore = Hex(0xCDBFB0);
                    t.Plain = new[] { "Bahnschrift", "Segoe UI", "Arial" }; t.Bold = new[] { "Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Arial" }; t.Frames = t.Buttons = Corners.Cut; t.FrameRound = 14; t.ButtonRound = 7; t.TabRound = 6; t.TileRound = 0; break;
            }
            // The game mixes letters with what is behind them as light, so dark ones come out paler than they are painted. Dark ink has to be darker to begin with.
            if (kind != ThemeKind.Original) { t.Ink = Inky(t.Ink); t.Strong = Inky(t.Strong); t.OnAccent = Inky(t.OnAccent); t.PrimeWords = Inky(t.PrimeWords); t.TabWords = Inky(t.TabWords); t.LitWords = Inky(t.LitWords); t.HarmWords = Inky(t.HarmWords); if (t.Light) { t.Muted = Inky(t.Muted); t.Amber = Inky(t.Amber); t.Red = Inky(t.Red); t.PlateMore = Inky(t.PlateMore); } }
            return t;
        }
        /// <summary>A dark color for letters, as it has to be painted to look like it should. Light ones stay as they are.</summary>
        public static Color Inky(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b > 0.45f ? c : new Color(Mathf.Pow(c.r, 2.2f), Mathf.Pow(c.g, 2.2f), Mathf.Pow(c.b, 2.2f), c.a);
    }
}
