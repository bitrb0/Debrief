using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>What the instruments of an aircraft show at one moment. NaN and negative numbers: not known.</summary>
    internal struct Reading
    {
        public float Speed, Height, OverGround, Climb, Heading, Pitch, Roll, Angle, Heat, Mass, Push, Load, MostLoad, Mach, Throttle, Brake, Axis, Fuel, Hour, Clock, SinceGear;
        public Vector3 Drift;   // sideways and forward, for a hover
        public bool GearDown;
        /// <summary>Whether <see cref="Push"/> is power for each kilogram, as for propellers, and not thrust against weight.</summary>
        public bool Shaft;
        public string Weapon; public int Rounds, Flares; public Sight Sight;
        /// <summary>For each weapon set: 0 nothing there, 1 used up, 2 ready.</summary>
        public Dictionary<int, int> Sets;
        /// <summary>What the radar shows: to the right and ahead in metres, and whether it is a missile.</summary>
        public List<(Vector2 At, bool Missile)> Contacts;
    }

    /// <summary>
    /// The game's own head-up display and cockpit screen. Copies of both are put up without the scripts behind them, because those need
    /// a living aircraft, and are then set from the recording. So they look exactly as the game made them.
    /// </summary>
    internal sealed class Mirror
    {
        private readonly GameObject off = new GameObject("Debrief instruments (off)");
        private GameObject glass, panel; private Canvas canvas; private Transform center, pitchCenter; private Component compass, pitch, flightPath;
        private readonly List<Action<Reading, float>> hud = new List<Action<Reading, float>>(), screen = new List<Action<Reading, float>>();
        private readonly List<Transform> upright = new List<Transform>();
        private float lensNow = 60f; private bool renew = true; private int lastTenth = int.MinValue;
        private Camera lens; private Material surface; private Color surfaceBefore;
        private readonly Dictionary<Component, string> written = new Dictionary<Component, string>();
        private readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
        private readonly Color clear, warning, alert;
        private readonly string model;

        /// <summary>Whether the game's own display is there. Without it the drawn one takes its place.</summary>
        public bool HasHud { get; private set; }
        public bool Belongs(Track k) => k != null && k.ModelKey == model;

        public Mirror(Track k, GameObject from)
        {
            model = k.ModelKey; off.SetActive(false); clear = GameBridge.Theme("AllClear", Color.green); warning = GameBridge.Theme("Warning", new Color(1f, 0.6f, 0.16f)); alert = GameBridge.Theme("Alert", new Color(1f, 0.24f, 0.16f));
            if (from == null) return;
            try { Glass(from); } catch (Exception e) { Drop(ref glass); hud.Clear(); Plugin.Log.LogWarning("The game's own head-up display is not available for " + k.TypeLabel + ", so a drawn one is used: " + e); }
            try { Panel(from); } catch (Exception e) { Drop(ref panel); screen.Clear(); Plugin.Log.LogWarning("The cockpit screen of " + k.TypeLabel + " stays dark: " + e); }
            HasHud = glass != null;
            Plugin.Log.LogInfo("Instruments of " + k.TypeLabel + ": head-up display " + (HasHud ? "with " + hud.Count + " parts" : "drawn") + ", screen " + (panel != null ? "with " + screen.Count + " parts" : "dark") + ".");
        }

        private static void Drop(ref GameObject o) { if (o != null) Object.Destroy(o); o = null; }

        public void Destroy()
        {
            if (surface != null) surface.SetColor(Emission, surfaceBefore);
            Drop(ref glass); Drop(ref panel); Object.Destroy(off); hud.Clear(); screen.Clear();
        }

        private GameObject window; private Component view; private Texture seen;
        /// <summary>Puts the picture of the target camera on the cockpit screen, or takes it off again.</summary>
        public void Watch(Texture picture)
        {
            if (window == null || view == null) return;
            if (picture != null && !ReferenceEquals(seen, picture)) Set(view, "texture", picture); seen = picture; if (window.activeSelf != (picture != null)) window.SetActive(picture != null);
        }

        /// <summary>Nobody is in the seat now.</summary>
        public void Rest() { if (glass != null && glass.activeSelf) glass.SetActive(false); if (panel != null && panel.activeSelf) panel.SetActive(false); }

        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        /// <param name="middle">Where the nose points, in dots from the lower left corner of the picture. Null when that is behind the camera.</param>
        /// <param name="path">Where the aircraft really goes, in the same way.</param>
        /// <param name="lean">How far the aircraft leans in the picture, in degrees. This is 0 when nobody turns their head.</param>
        /// <param name="level">How far the horizon leans in the picture, in degrees.</param>
        public void Show(Reading r, float t, bool withHud, Vector2? middle, Vector2? path, float lean, float level, float lensAngle)
        {
            // Numbers that change sixty times a second cannot be read and seem to flicker. Ten times is what a real display does.
            int tenth = Mathf.FloorToInt(t * 10f); renew = tenth != lastTenth; lastTenth = tenth;
            if (panel != null)
            {
                if (!panel.activeSelf) panel.SetActive(true);
                bool dark = !float.IsNaN(r.Hour) && (r.Hour < 6f || r.Hour > 18f); if (surface != null) surface.SetColor(Emission, Color.white * (dark ? 1f : 2f)); Rear.Refresh(Color.white * (dark ? 1f : 2f));
                foreach (var a in screen) a(r, t);
            }
            if (glass == null) return;
            bool on = withHud && middle != null; if (glass.activeSelf != on) glass.SetActive(on);
            if (!on) return;
            lensNow = lensAngle; canvas.scaleFactor = Screen.width / 1920f;
            center.position = middle.Value; center.eulerAngles = new Vector3(0, 0, lean);
            foreach (var u in upright) u.eulerAngles = center.eulerAngles;
            if (compass != null) Set(compass, "uvRect", new Rect((r.Heading + 135f) / 360f, 0f, 0.25f, 1f));
            if (pitch != null)
            {
                pitchCenter.eulerAngles = new Vector3(0, 0, level); pitch.transform.localScale = Vector3.one * (50f / lensAngle);
                Set(pitch, "uvRect", new Rect(1f, r.Pitch / 180f + 0.437f, 1f, 0.126f));
            }
            if (flightPath != null) { bool moving = path != null && r.Speed > 10f; flightPath.gameObject.SetActive(moving); if (moving) flightPath.transform.position = path.Value; }
            foreach (var a in hud) a(r, t);
            if (HasSight) try { Symbols(r, t); } catch (Exception e) { HasSight = false; Drop(ref symbols); if (waterline != null) waterline.SetActive(true); Plugin.Log.LogWarning("The drawn gunsight is used: " + e); }
        }

        // ---- making the copies ----

        /// <summary>Takes out everything that thinks. The parts that only show something belong to Unity and stay.</summary>
        internal static void Strip(GameObject g)
        {
            for (int pass = 0; pass < 6; pass++)
            {
                var own = g.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null && b.GetType().Assembly.GetName().Name == "Assembly-CSharp").ToList(); if (own.Count == 0) break;
                foreach (var b in own) if (b != null && !own.Any(o => o != null && o != b && o.gameObject == b.gameObject && o.GetType().GetCustomAttributes(typeof(RequireComponent), true).Cast<RequireComponent>().Any(n => n.m_Type0 != null && n.m_Type0.IsInstanceOfType(b)))) Object.DestroyImmediate(b);
            }
            foreach (var b in g.GetComponentsInChildren<Behaviour>(true)) if (b != null && (b.GetType().Name == "GraphicRaycaster" || b.GetType().Name == "VideoPlayer" || b is AudioSource)) Object.DestroyImmediate(b);
        }

        /// <summary>The player's own colors, where the maker of the display left the standard green.</summary>
        private void Tint(GameObject g)
        {
            foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (c == null || !(Get(c, "color") is Color was)) continue;
                if (was.g > 0.95f && was.r < 0.55f && Mathf.Abs(was.r - was.b) < 0.05f) { var to = clear; to.a = was.a; Set(c, "color", to); }
            }
        }

        private GameObject Copy(GameObject of, Transform under)
        {
            var g = Object.Instantiate(of, off.transform, false); Strip(g); Tint(g); g.transform.SetParent(under, false); g.SetActive(true); return g;
        }

        private void Glass(GameObject from)
        {
            var extras = GameBridge.HudOf(from); var flight = GameBridge.FlightHud; if (extras == null || flight == null) throw new InvalidOperationException("the game has none here");
            glass = new GameObject("Debrief HUD", typeof(RectTransform)); glass.SetActive(false); canvas = glass.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = -10;
            var middle = new GameObject("Center", typeof(RectTransform)); middle.transform.SetParent(glass.transform, false); center = middle.transform;
            GameObject Part(string name) { var o = GameBridge.Read(flight, name); return o is GameObject g ? g : o is Component c && c != null ? c.gameObject : null; }
            Component Graphic(GameObject g, string type) => g.GetComponentsInChildren<Component>(true).FirstOrDefault(c => c != null && c.GetType().Name == type);
            if (Part("compass") is GameObject a) compass = Graphic(Copy(a, center), "RawImage");
            if (Part("pitchCompassCenter") is GameObject b) { var g = Copy(b, center); pitchCenter = g.transform; pitch = Graphic(g, "RawImage"); 
                // The game keeps an old ladder without an end switched off below this one. Only the one it really shows is wanted.
                if (pitch != null) pitch.gameObject.SetActive(true); }
            if (Part("waterline") is GameObject w) waterline = Copy(w, center);
            if (Part("velocityVector") is GameObject v) flightPath = Graphic(Copy(v, glass.transform), "Image");
            // The scripts tell which part is which, so they are read before they go.
            var all = Object.Instantiate(extras, off.transform, false); Read(all); Strip(all); Tint(all); all.transform.SetParent(center, false); all.transform.localPosition = Vector3.zero; all.SetActive(true);
        }

        private void Panel(GameObject from)
        {
            var original = GameBridge.ScreenOf(from); if (original == null) return;
            panel = Object.Instantiate(original, off.transform, false); panel.name = "Debrief cockpit screen";
            var script = GameBridge.Find(panel, "TacScreen").FirstOrDefault(); if (script == null) throw new InvalidOperationException("it has no screen script");
            lens = GameBridge.Read(script, "cam") as Camera; surface = GameBridge.Read(script, "screenMaterial") as Material; if (lens == null) throw new InvalidOperationException("it has no camera");
            if (surface != null) surfaceBefore = surface.GetColor(Emission);
            var time = Of(script, "timeDisplay"); if (time != null) screen.Add((r, t) => Say(time, float.IsNaN(r.Hour) ? "--:--:--" : GameBridge.HourText(r.Hour, true)));
            foreach (var n in new[] { "targetCamDisplay", "landingCamDisplay" }) if (GameBridge.Read(script, n) is GameObject g && g != null) g.SetActive(false);
            if (GameBridge.Read(script, "targetCamDisplay") is GameObject shows && shows != null) { window = shows; view = shows.GetComponentsInChildren<Component>(true).FirstOrDefault(c => c != null && c.GetType().Name == "RawImage"); }
            if (GameBridge.Read(script, "timeObject") is GameObject clock && clock != null) clock.SetActive(true);
            Radar(script); Flight(); Engines(); Gauges(); Stores(); Pylons();
            foreach (var g in panel.GetComponentsInChildren<Transform>(true)) if (g.name == "BootScreen") g.gameObject.SetActive(false);
            foreach (var g in panel.GetComponentsInChildren<CanvasGroup>(true)) g.alpha = 1f;
            Strip(panel); Tint(panel);
            // If the player is still flying, their own screen is drawn first and this one over it.
            lens.depth = 5f; lens.enabled = true;
            panel.SetActive(false); panel.transform.SetParent(null, false); panel.transform.position = new Vector3(0f, -20000f, 0f);
        }

        // ---- the head-up display ----

        private static Component Of(object script, string name) => GameBridge.Read(script, name) is Component c && c != null ? c : null;
        private static bool Blink(float t, float pace = 16f) => Mathf.Sin(t * pace) > 0f;
        private static string N(float v, string how) => v.ToString(how, CultureInfo.InvariantCulture);
        private Color Between(float v, float low, float high) { v = Mathf.InverseLerp(low, high, v); return v < 0.5f ? Color.Lerp(alert, warning, v * 2f) : Color.Lerp(warning, clear, v * 2f - 1f); }

        private void Read(GameObject all)
        {
            void Each(string type, Action<Component> how) { foreach (var s in GameBridge.Find(all, type).ToList()) try { s.gameObject.SetActive(true); how(s); } catch (Exception e) { s.gameObject.SetActive(false); Plugin.Log.LogInfo("Left out of the head-up display: " + type + " (" + e.Message + ")"); } }
            void Hide(string type) { foreach (var s in GameBridge.Find(all, type).ToList()) s.gameObject.SetActive(false); }
            Each("Altitude", s => { var up = Must(s, "radarAlt"); var sea = Must(s, "absAlt"); hud.Add((r, t) => { Say(up, "R[" + GameBridge.UnitText("AltitudeReading", r.OverGround) + "]"); Say(sea, GameBridge.UnitText("AltitudeReading", r.Height)); }); });
            Each("Climbrate", s => { var c = Must(s, "climbRate"); hud.Add((r, t) => Say(c, GameBridge.UnitText("ClimbRateReading", r.Climb))); });
            Each("SpeedGauge", s =>
            {
                var c = Must(s, "airspeedDisplay"); var over = Must(s, "overspeedDisplay"); float limit = GameBridge.Value(s, "overspeedThreshold"); if (limit <= 0f) limit = float.MaxValue;
                hud.Add((r, t) => { Say(c, GameBridge.UnitText("SpeedReading", r.Speed)); bool fast = r.Speed > limit; On(over, fast && Blink(t)); Paint(c, fast ? alert : r.GearDown ? clear : Between(r.Speed, 5f, 60f)); });
            });
            Each("AoADisplay", s => { var c = Must(s, "AoAText"); var stall = Must(s, "stallText"); float horn = GameBridge.Value(s, "hornThreshold"); hud.Add((r, t) => { On(c, r.Speed > 10f); Say(c, N(r.Angle, "F1") + "°"); bool bad = horn > 0f && r.Angle > horn && r.Speed > 10f; Paint(c, bad ? alert : horn > 0f && r.Angle > horn * 0.75f ? warning : clear); On(stall, bad && Blink(t)); }); });
            Each("Bearing", s => { var c = Must(s, "bearing"); hud.Add((r, t) => Say(c, N(Mathf.Repeat(r.Heading, 360f), "F0") + "°")); });
            Each("MachIndicator", s => { var c = Must(s, "machDisplay"); hud.Add((r, t) => Say(c, N(r.Mach, "F2"))); });
            Each("GIndicators", s => { var c = Must(s, "gForceLabel"); var most = Must(s, "gMaxForceLabel"); hud.Add((r, t) => { Say(c, N(r.Load, "F1")); Say(most, "[" + N(r.MostLoad, "F1") + "]"); }); });
            Each("GameTime", s => { var c = Must(s, "gameTimeValue"); hud.Add((r, t) => Say(c, float.IsNaN(r.Hour) ? "--:--" : GameBridge.HourText(r.Hour, false))); });
            Each("otherTime", s => { var name = Must(s, "otherTimeLabel"); var c = Must(s, "otherTimeValue"); hud.Add((r, t) => { Say(name, "Replay"); Say(c, GameBridge.HourText(r.Clock / 3600f, true)); }); });
            Each("GearIndicator", s =>
            {
                var icon = Must(s, "gearIcon"); var brake = Must(s, "brakeIcon"); var lower = Must(s, "lowerGearText"); On(lower, false); float limit = GameBridge.Value(s, "speedLimit") / 3.6f;
                hud.Add((r, t) => { bool moving = r.SinceGear < 4f; On(icon, moving ? Blink(t) : r.GearDown); Paint(icon, r.GearDown && limit > 0f && r.Speed > limit ? alert : clear); On(brake, r.GearDown && !moving && (r.Brake > 0.02f || r.Speed < 1f && r.Throttle < 0.1f)); });
            });
            Each("ThrottleGauge", s =>
            {
                var bar = Must(s, "throttleBar"); var c = Must(s, "throttleReading"); var pivot = Must(s, "throttleReadingPivot").transform; upright.Add(c.transform); bool burner = GameBridge.Read(s, "afterburner") is bool b && b, air = GameBridge.Read(s, "airbrake") is bool d && d;
                var parts = GameBridge.List(s, "throttleRegions").Select(p => (From: GameBridge.Value(p, "start"), To: GameBridge.Value(p, "end"), Name: GameBridge.Read(p, "showName") is bool n && n ? GameBridge.Read(p, "name") as string : "", Percent: GameBridge.Read(p, "showPercent") is bool q && q)).ToList();
                if (parts.Count > 0 && burner && Of(s, "throttleBoundaryPivot") is Component edge) edge.transform.localEulerAngles = new Vector3(0, 0, (parts[parts.Count - 1].From + 0.01f) * 26f - 13f);
                hud.Add((r, t) =>
                {
                    float v = Mathf.Clamp01(r.Throttle); pivot.localEulerAngles = new Vector3(0, 0, v * 26f - 13f); Set(bar, "fillAmount", v); string text = N(v * 100f, "F0") + "%"; var color = Color.Lerp(clear, warning, parts.Count > 0 ? (v > parts[parts.Count - 1].From ? 1f : 0f) : v);
                    if (parts.Count > 0) { foreach (var p in parts) if (v >= p.From && v <= p.To) text = p.Name + (p.Percent ? N(Mathf.Clamp01((v - p.From) / Mathf.Max(0.001f, p.To - p.From)) * 100f, "0") + "%" : ""); }
                    else if (burner && v > 0.995f) text = "AFTERBURNER"; else if (air && v < 0.005f) text = "AIRBRAKE";
                    Say(c, text); Paint(c, color); Paint(bar, color);
                });
            });
            Each("FuelGauge", s =>
            {
                var bar = Must(s, "fuelBar"); var c = Must(s, "fuelReading"); var pivot = Must(s, "fuelReadingPivot").transform; var tip = Must(s, "fuelPointer"); var label = Must(s, "fuelLabel"); var gauge = s.gameObject; upright.Add(c.transform);
                // Recordings from before 0.7.9 do not hold the fuel. Then the gauge is not there, instead of showing something made up.
                hud.Add((r, t) => { if (gauge.activeSelf != r.Fuel >= 0f) gauge.SetActive(r.Fuel >= 0f); if (r.Fuel < 0f) return; pivot.localEulerAngles = new Vector3(0, 0, 14f - r.Fuel * 28f); Set(bar, "fillAmount", r.Fuel); Say(c, N(r.Fuel * 100f, "F0") + "%"); var color = r.Fuel < 0.1f ? alert : r.Fuel < 0.34f ? warning : clear; foreach (var g in new[] { bar, c, tip, label }) Paint(g, color); });
            });
            Each("WeaponIndicator", s => { var name = Must(s, "weaponName"); var ammo = Must(s, "weaponAmmo"); var image = Must(s, "weaponImage"); hud.Add((r, t) => Weapon(r, name, ammo, image, clear, alert)); });
            Each("CountermeasureIndicator", s => { var name = Must(s, "counterName"); var ammo = Must(s, "counterAmmo"); var image = Must(s, "counterImage"); hud.Add((r, t) => { bool known = r.Flares >= 0; On(image, false); On(name, known); On(ammo, known); if (!known) return; Say(name, "FLARE"); Say(ammo, r.Flares.ToString()); var color = r.Flares > 0 ? clear : Color.grey; Paint(name, color); Paint(ammo, color); }); });
            Each("AoAIndexer", s =>
            {
                var all4 = new[] { Must(s, "outline"), Must(s, "slowArrow"), Must(s, "fastArrow"), Must(s, "onSpeedCircle") }; bool indexed = false; float want = GameBridge.Value(s, "targetAoA"), range = Mathf.Max(0.1f, GameBridge.Value(s, "AoARange")); var others = GameBridge.List(s, "hideWhenActive").OfType<GameObject>().Where(g => g != null).ToList();
                Paint(all4[1], clear); Paint(all4[2], alert); Paint(all4[3], warning);
                hud.Add((r, t) => { bool on = r.GearDown && r.OverGround > (indexed ? 2f : 3f) && r.Throttle <= (indexed ? 0.78f : 0.7f); indexed = on; float v = (r.Angle - want) / range; On(all4[0], on); On(all4[1], on && v > 0.3333f); On(all4[2], on && v < -0.3333f); On(all4[3], on && Mathf.Abs(v) < 0.6667f); foreach (var g in others) if (g.activeSelf == on) g.SetActive(!on); });
            });
            Each("HoverIndicator", s =>
            {
                var image = Must(s, "indicatorImage"); var line = Must(s, "indicatorLine").transform; float top = Mathf.Max(1f, GameBridge.Value(s, "maxSpeed")), reach = GameBridge.Value(s, "maxLineLength");
                hud.Add((r, t) => { bool on = r.Speed * 3.6f < top; On(image, on); if (!on) return; var v = new Vector2(-r.Drift.x, -r.Drift.z) * 3.6f * reach / top; line.localEulerAngles = new Vector3(0, 0, 180f - Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg); line.localScale = new Vector3(1f, v.magnitude, 1f); });
            });
            Each("CustomAxis1Gauge", s => { var less = Must(s, "negativeBar"); var more = Must(s, "positiveBar"); float split = GameBridge.Value(s, "axisSplitPosition"), idle = GameBridge.Value(s, "idleZone"); hud.Add((r, t) => { float a = split + idle, b = split - idle; Set(more, "fillAmount", Mathf.Clamp01((r.Axis - a) / Mathf.Max(0.01f, 1f - a))); Set(less, "fillAmount", Mathf.Clamp01((b - r.Axis) / Mathf.Max(0.01f, b))); }); });
            // These need to know things about the living aircraft that no recording holds.
            foreach (var n in new[] { "RadarWarning", "TurretAutoIndicator", "AutopilotIndicator", "VRSWarning", "RPMGauge", "PropGauge", "NozzleGauge", "WingAngleGauge", "ReverseThrustGauge", "MissileWarningLight", "AoABracket", "ArtificialHorizon" }) Hide(n);
            foreach (var t in all.GetComponentsInChildren<Transform>(true)) if (t.name == "RPMWarning") t.gameObject.SetActive(false);
        }

        private static Component Must(object script, string name) => Of(script, name) ?? throw new InvalidOperationException("no " + name);

        private void Weapon(Reading r, Component name, Component ammo, Component image, Color ready, Color empty)
        {
            bool known = r.Weapon != ""; On(name, known); On(ammo, known && r.Rounds >= 0); if (!known) { On(image, false); return; }
            var color = r.Rounds == 0 ? empty : ready; Say(name, r.Weapon); Say(ammo, r.Rounds.ToString()); Paint(name, color); Paint(ammo, color);
            if (!icons.TryGetValue(r.Weapon, out var icon)) icons[r.Weapon] = icon = GameBridge.WeaponIcon(r.Weapon);
            On(image, icon != null); if (icon != null && !ReferenceEquals(Get(image, "sprite"), icon)) Set(image, "sprite", icon); Paint(image, color);
        }

        // ---- the sight of the selected weapon ----

        /// <summary>Whether the game's own symbols for aiming can be shown. Otherwise drawn ones are.</summary>
        public bool HasSight { get; private set; } = true;
        private GameObject symbols, waterline; private GameBridge.ArmKind symbolsFor; private Action<Reading, float> aims;

        private void Symbols(Reading r, float t)
        {
            var s = r.Sight; var kind = s.Arm?.Kind ?? GameBridge.ArmKind.Other;
            if (kind != symbolsFor)
            {
                symbolsFor = kind; aims = null; Drop(ref symbols); var like = GameBridge.SymbolsOf(kind);
                if (like != null)
                {
                    symbols = Object.Instantiate(like, off.transform, false); aims = Reads(kind, symbols); Strip(symbols); Tint(symbols); symbols.transform.SetParent(center, false); symbols.transform.localPosition = Vector3.zero; symbols.SetActive(true);
                }
                else if (kind != GameBridge.ArmKind.Other) throw new InvalidOperationException("the game has no symbols for " + kind);
            }
            bool gun = kind == GameBridge.ArmKind.Gun && !r.GearDown; if (waterline != null && waterline.activeSelf == gun) waterline.SetActive(!gun);
            aims?.Invoke(r, t);
        }

        private static float Turn(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;

        /// <summary>Finds out which part is which, and says what each of them does. The rules are those of the game.</summary>
        private Action<Reading, float> Reads(GameBridge.ArmKind kind, GameObject g)
        {
            string type = kind == GameBridge.ArmKind.Gun ? "HUDBoresightState" : kind == GameBridge.ArmKind.Turret ? "HUDTurretState" : kind == GameBridge.ArmKind.Bomb ? "HUDBombingState" : kind == GameBridge.ArmKind.Lased ? "HUDLaserGuidedState" : "HUDMissileState";
            var s = GameBridge.Find(g, type).FirstOrDefault(); if (s == null) throw new InvalidOperationException("no " + type); Component P(string n) => Must(s, n); Transform T(string n) => GameBridge.Place(s, n) ?? throw new InvalidOperationException("no " + n);
            Vector3 At(Vector2 v) => new Vector3(v.x, v.y, 0f); var hint = P(kind == GameBridge.ArmKind.Bomb ? "dropCountdown" : "hint");
            switch (kind)
            {
                case GameBridge.ArmKind.Gun:
                {
                    Component bore = P("boresight"), lead = P("projectedPosition"), line = P("line"), foe = Of(s, "targetPosition");
                    return (r, t) =>
                    {
                        var a = r.Sight; bool on = a.BoreAt != null && !r.GearDown, leads = on && a.HasLead && a.LeadAt != null; On(bore, on); if (on) bore.transform.position = At(a.BoreAt.Value); Paint(bore, !leads ? Color.grey : a.Good ? clear : warning);
                        Say(hint, r.GearDown ? "" : a.Hint); On(lead, leads); if (!leads) { On(line, false); return; } lead.transform.position = At(a.LeadAt.Value); if (foe != null && a.FoeAt != null) foe.transform.position = At(a.FoeAt.Value);
                        // The line runs from the target to the place to aim at, and stops at the edge of the circle there.
                        if (a.FoeAt == null || foe == null) { On(line, false); return; } Vector2 from = foe.transform.localPosition, to = lead.transform.localPosition; float far = (from - to).magnitude; On(line, far > 14f); if (far <= 14f) return;
                        line.transform.localPosition = (from + to) / 2f; line.transform.localRotation = Quaternion.Euler(0f, 0f, Turn(from - to)); line.transform.localScale = new Vector3(far - 14f, 1f, 1f);
                    };
                }
                case GameBridge.ArmKind.Turret:
                {
                    if (!(GameBridge.Read(s, "turretCrosshairPrefab") is GameObject like) || like == null) throw new InvalidOperationException("no crosshair"); var cross = Object.Instantiate(like, s.transform, false); var c = GameBridge.Find(cross, "HUDTurretCrosshair").FirstOrDefault() ?? throw new InvalidOperationException("no crosshair");
                    Component mark = Must(c, "crosshair"), ring = Must(c, "circle"), ready = Of(c, "readinessCircle"); On(ready, false); var place = cross.transform;
                    return (r, t) => { var a = r.Sight; bool on = a.BoreAt != null && r.Rounds != 0; On(mark, on); if (on) place.position = At(a.BoreAt.Value); On(ring, on && a.FoeAt != null && (a.FoeAt.Value - a.BoreAt.Value).magnitude < Screen.height * 0.02f); Say(hint, a.Hint); };
                }
                case GameBridge.ArmKind.Bomb:
                {
                    Component bar = P("alignmentBar"), fall = P("ccipFallTime"), flies = P("ccrpFallTime"), up = P("upperMarker"), down = P("lowerMarker"), pip = P("ccipPipper"), line = P("ccipLine"), circle = P("ccrpCircle");
                    return (r, t) =>
                    {
                        var a = r.Sight; bool drops = a.Release > -10f && a.Release < 100f && a.FoeAt != null, falls = !drops && a.HasImpact && a.ImpactAt != null; if (bar.gameObject.activeSelf != drops) bar.gameObject.SetActive(drops); On(hint, drops); On(flies, drops); On(circle, drops); On(pip, falls); On(fall, falls); On(line, falls);
                        if (drops)
                        {
                            float left = Mathf.Clamp(a.Release, -10f, 10f); bar.transform.position = At(a.FoeAt.Value); var color = Mathf.Abs(a.Release) < 2f ? clear : a.Release < 0f ? alert : warning; Say(hint, "REL " + N(a.Release, "F1")); hint.transform.localPosition = Vector3.right * (a.Release < 0f ? -30f : 30f); Say(flies, "ToF " + N(a.Fall, "F1"));
                            up.transform.localPosition = new Vector3(0f, left * 15f, 0f); down.transform.localPosition = new Vector3(0f, left * -15f, 0f); Set(circle, "fillAmount", Mathf.Clamp01(1f - Mathf.Abs(left / 10f))); foreach (var p in new[] { hint, flies, circle }) Paint(p, color);
                        }
                        if (!falls) return; pip.transform.position = At(a.ImpactAt.Value); Say(fall, "ToF " + N(a.Fall, "F1")); if (flightPath == null) { On(line, false); return; }
                        Vector2 path = flightPath.transform.position, run = path - a.ImpactAt.Value; float num = 1080f / Screen.height, far = run.magnitude - 30f / num; On(line, far > 0f); if (far <= 0f) return;
                        line.transform.position = At(a.ImpactAt.Value + run.normalized * 22f / num); line.transform.eulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(run.x, run.y) * Mathf.Rad2Deg); line.transform.localScale = new Vector3(1f, far * num, 1f);
                    };
                }
                case GameBridge.ArmKind.Lased:
                {
                    Component outer = P("outerCircle"), inner = P("innerCircle"), no = P("noShoot"), most = P("maxRangeText"); var anchor = T("textAnchor");
                    return (r, t) =>
                    {
                        var a = r.Sight; bool on = a.Aimed && r.Rounds != 0; foreach (var c in new[] { outer, inner, hint, most }) On(c, on); On(no, on && !a.Good); if (!on) return; float arc = Mathf.Min(a.Arm.Align, Mathf.Max(a.Far, a.Arm.Min) * 0.002f);
                        outer.transform.localScale = 50f / Mathf.Max(1f, lensNow) * (arc / 8f) * Vector3.one; Set(inner, "fillAmount", Mathf.Clamp01(a.Max / Mathf.Max(1f, a.Far))); hint.transform.position = most.transform.position = anchor.position; Say(hint, a.Hint); Say(most, a.Max < a.Far * 2f ? "MAX " + GameBridge.UnitText("DistanceReading", a.Max) : "");
                    };
                }
                default:
                {
                    Component no = P("noShoot"), sureMark = P("noEscapeMark"), farMark = P("maxDistImage"), nearMark = P("minDistImage"), span = P("distSpanImage"), most = P("maxRangeText"), least = P("minRangeText"), sure = P("noEscapeRangeText"), target = P("targetText");
                    Transform top = T("rMaxTransform"), low = T("rMinTransform"), mid = T("rNETransform"), a1 = T("maxTargetDistTransform"), a2 = T("minTargetDistTransform"), stretch = T("targetDistSpan"), middle = T("avgDistTransform"), over = T("outRangeTransform"); var ladder = GameBridge.List(s, "ladderImages").OfType<Component>().ToList();
                    return (r, t) =>
                    {
                        var a = r.Sight; bool on = a.Aimed && r.Rounds != 0; foreach (var c in new[] { farMark, nearMark, span, most, least, target }) On(c, on); foreach (var c in ladder) On(c, on); On(no, on && !a.Good); bool safe = on && a.Sure < a.Max * 0.9f; On(sureMark, safe); On(sure, safe); On(hint, on && a.Hint != "IN RANGE"); if (!on) return;
                        float min = a.Arm.Min, max = Mathf.Max(min + 1f, a.Max); mid.position = Vector3.Lerp(low.position, top.position, Mathf.Max((a.Sure - min) / (max - min), 0.1f)); a1.position = a2.position = middle.position = a.Far < max ? Vector3.Lerp(low.position, top.position, (a.Far - min) / (max - min)) : Vector3.Lerp(top.position, over.position, (a.Far - max) / max);
                        stretch.localScale = new Vector3(stretch.localScale.x, 0f, 1f); Say(most, "MAX \n" + GameBridge.UnitText("DistanceReading", max)); Say(least, "MIN \n" + GameBridge.UnitText("DistanceReading", min)); Say(sure, "NEZ \n" + GameBridge.UnitText("DistanceReading", a.Sure)); Say(hint, a.Hint);
                    };
                }
            }
        }

        // ---- the screen in front of the pilot ----

        private void Radar(object script)
        {
            var layer = Of(script, "iconLayer") as Transform; var sweep = Of(script, "scanLine"); var cone = Of(script, "radarCone"); float reach = GameBridge.Value(script, "displaySize"); if (cone != null) { On(cone, true); On(sweep, true); }
            if (sweep != null) screen.Add((r, t) => sweep.transform.localEulerAngles = new Vector3(0, 0, cone != null ? Mathf.Sin(t * 0.5f * Mathf.PI) * 26f : Mathf.Repeat(t * -180f, 360f)));
            if (!(layer is RectTransform area) || reach < 1f || !(GameBridge.Read(script, "iconPrefab") is GameObject dot) || dot == null) return;
            var missile = GameBridge.Read(script, "missilePrefab") as GameObject; float scale = Mathf.Max(1f, area.sizeDelta.y) / reach; var hostile = GameBridge.Theme("MapIconHostile", Color.red);
            var dots = new List<GameObject>(); var darts = new List<GameObject>();
            GameObject Next(List<GameObject> of, GameObject like, int i)
            {
                if (i < of.Count) return of[i];
                var g = Object.Instantiate(like, off.transform, false); Strip(g); g.transform.SetParent(layer, false); of.Add(g);
                if (like == missile) foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true)) if (c.GetType().Name == "Image") Paint(c, hostile);
                return g;
            }
            screen.Add((r, t) =>
            {
                int a = 0, b = 0;
                foreach (var c in r.Contacts)
                {
                    if (c.At.magnitude > reach / 2f || a + b > 60) continue;
                    var g = c.Missile && missile != null ? Next(darts, missile, b++) : Next(dots, dot, a++); if (!g.activeSelf) g.SetActive(true); g.transform.localPosition = new Vector3(c.At.x * scale, c.At.y * scale, 0f);
                }
                for (int i = a; i < dots.Count; i++) if (dots[i].activeSelf) dots[i].SetActive(false);
                for (int i = b; i < darts.Count; i++) if (darts[i].activeSelf) darts[i].SetActive(false);
            });
        }

        private void Flight()
        {
            foreach (var s in GameBridge.Find(panel, "BasicFlightInstruments").ToList())
            {
                Component speed = Must(s, "airspeedDisplay"), high = Must(s, "altitudeDisplay"), climb = Must(s, "climbRateDisplay"), way = Must(s, "headingDisplay"), ground = Must(s, "horizonDisplay"), sky = Must(s, "skyDisplay"), rise = Must(s, "verticalSpeedIndicator"), angle = Must(s, "AoAIndicator");
                screen.Add((r, t) =>
                {
                    Say(speed, GameBridge.UnitText("SpeedReading", r.Speed)); Say(high, GameBridge.UnitText("AltitudeReading", r.OverGround)); Say(climb, GameBridge.UnitText("ClimbRateReading", r.Climb)); Say(way, N(Mathf.Repeat(r.Heading, 360f), "F0") + "°");
                    rise.transform.localPosition = new Vector3(0, Mathf.Clamp(r.Climb, -50f, 50f), 0); angle.transform.localPosition = new Vector3(0, r.Speed > 10f ? 1.6f * Mathf.Clamp(r.Angle, -30f, 30f) : 0f, 0);
                    ground.transform.localEulerAngles = new Vector3(0, 0, -r.Roll); Set(ground, "fillAmount", Mathf.Clamp01(0.5f - r.Pitch / 180f)); Set(sky, "fillAmount", Mathf.Clamp01(0.5f + r.Pitch / 180f));
                });
            }
        }

        private void Engines()
        {
            foreach (var s in GameBridge.Find(panel, "EngineTelemetry").ToList())
            {
                // The recording holds the throttle only, so the needles follow that.
                void Dial(string name, Func<Reading, float> part, Func<float, float, string> text)
                {
                    var g = GameBridge.Read(s, name); var c = Of(g, "reading"); var needle = Of(g, "needle"); float most = GameBridge.Value(g, "maxValue"); if (c == null || needle == null) return;
                    screen.Add((r, t) => { float v = Mathf.Clamp01(part(r)); Say(c, text(v, most)); needle.transform.localEulerAngles = new Vector3(0, 0, v * -300f); });
                }
                Dial("thrustGauge", r => r.Throttle * 0.85f, (v, most) => N(v * most * (most > 5000f ? 0.001f : 1f), "F1")); Dial("rpmGauge", r => 0.6f + 0.4f * r.Throttle, (v, most) => N(v * 100f, "F0") + "%"); Dial("throttleGauge", r => r.Throttle, (v, most) => N(v * 100f, "F0"));
                if (Of(s, "statusDisplay") is Component status) Say(status, "NOMINAL");
            }
        }

        private void Gauges()
        {
            foreach (var s in GameBridge.Find(panel, "StatusGauges").ToList())
            {
                var fuel = Must(s, "fuelLevelDisplay"); var gas = Must(s, "throttleLevelDisplay"); var weight = Of(s, "massValue"); var push = Of(s, "twrValue");
                var heat = GameBridge.Read(s, "irLevelGauge"); var hot = Of(heat, "reading"); var ring = Of(heat, "circle"); var hand = Of(heat, "needle"); float most = Mathf.Max(1f, GameBridge.Value(heat, "maxValue"));
                screen.Add((r, t) =>
                {
                    if (weight != null) Say(weight, r.Mass > 0f ? GameBridge.UnitText("WeightReading", r.Mass) : "---");
                    if (push != null) Say(push, r.Push <= 0f ? "---" : r.Shaft ? GameBridge.UnitText("PowerToWeightReading", r.Push) : N(r.Push, "F2"));
                    float part = Mathf.Clamp(r.Heat, 0f, 12f) / most; if (hot != null) Say(hot, N(Mathf.Clamp(r.Heat, 0f, 12f), "F1")); if (hand != null) hand.transform.localEulerAngles = new Vector3(0, 0, part * -300f);
                    if (ring != null) { Set(ring, "fillAmount", 0.84f * part); Paint(ring, Between(1f - part, 0f, 1f)); }
                });
                screen.Add((r, t) => { ((RectTransform)gas.transform).sizeDelta = new Vector2(25f, 200f * Mathf.Clamp01(r.Throttle)); ((RectTransform)fuel.transform).sizeDelta = new Vector2(25f, 200f * Mathf.Max(0f, r.Fuel)); Paint(fuel, Between(r.Fuel, 0f, 1f)); });
            }
        }

        private void Stores()
        {
            foreach (var s in GameBridge.Find(panel, "WeaponCMStatus").ToList())
            {
                var name = Must(s, "weaponName"); var ammo = Must(s, "weaponAmmo"); var image = Must(s, "weaponImage"); var flares = Of(s, "flaresValue"); var label = Of(s, "flaresToggleLabel"); if (label != null) Paint(label, Color.black);
                if (Of(s, "jammerValue") is Component j) { Say(j, "--"); Paint(j, Color.gray); } if (Of(s, "jammerValueBar") is Component bar) bar.gameObject.SetActive(false); if (Of(s, "jammerToggleImage") is Component box) Paint(box, Color.gray);
                screen.Add((r, t) => { Weapon(r, name, ammo, image, clear, alert); if (flares != null) { Say(flares, r.Flares < 0 ? "--" : r.Flares.ToString()); Paint(flares, r.Flares == 0 ? alert : clear); } });
            }
            foreach (var s in GameBridge.Find(panel, "SystemIcons").ToList()) { if (Of(s, "flightAssistFrame") is Component f) Paint(f, clear); if (Of(s, "radarFrame") is Component d) Paint(d, clear); if (Of(s, "radarText") is Component w) Say(w, "RDR"); if (Of(s, "designatorFrame") is Component l) Paint(l, Color.grey); }
        }

        private void Pylons()
        {
            foreach (var s in GameBridge.Find(panel, "PylonIndicator").ToList())
            {
                int i = 0;
                foreach (var set in GameBridge.List(s, "pylonElementSets"))
                {
                    int n = i++; var parts = GameBridge.List(set, "pylonImages").Concat(GameBridge.List(set, "pylonTexts")).OfType<Component>().Where(c => c != null).ToList(); int was = -1;
                    screen.Add((r, t) => { r.Sets.TryGetValue(n, out int now); if (now == was) return; was = now; foreach (var c in parts) { var to = now == 0 ? Color.gray : now == 1 ? alert : clear; to.a = ((Color)Get(c, "color")).a; Set(c, "color", to); } });
                }
            }
        }

        // ---- the parts that show something ----

        // Debrief is built without the game's libraries for text and pictures, so it finds their properties by name.
        private static readonly Dictionary<(Type, string), PropertyInfo> properties = new Dictionary<(Type, string), PropertyInfo>();
        private static PropertyInfo Property(Component c, string name)
        {
            var key = (c.GetType(), name); if (properties.TryGetValue(key, out var p)) return p;
            for (var t = c.GetType(); t != null && p == null; t = t.BaseType) p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            return properties[key] = p;
        }
        internal static object Get(Component c, string name) => Property(c, name)?.GetValue(c, null);
        internal static void Set(Component c, string name, object to) => Property(c, name)?.SetValue(c, to, null);
        private static void On(Component c, bool on) { if (c is Behaviour b && b.enabled != on) b.enabled = on; }
        internal static void Paint(Component c, Color to) { if (Get(c, "color") is Color was) { to.a = was.a; if (was != to) Set(c, "color", to); } }
        private void Say(Component c, string text) { if (written.TryGetValue(c, out var was) && (was == text || !renew)) return; written[c] = text; Set(c, "text", text); }
    }
}
