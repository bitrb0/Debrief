using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Debrief
{
    /// <summary>The few places where Debrief hooks into the game's own code instead of only reading from it.</summary>
    internal static class Patches
    {
        public static Recorder Recorder;
        /// <summary>While true, the game's camera script stands still. False when that hook could not be placed.</summary>
        public static bool CameraHeld;
        public static bool CanHoldCamera { get; private set; }

        public static void Apply()
        {
            var harmony = new Harmony(Plugin.Id);
            // Switching the camera script off and on again makes the game set it up twice, which fails half way. So it stays on and is skipped.
            CanHoldCamera = Hook(harmony, GameBridge.MethodOf("CameraStateManager", "Update"), nameof(BeforeCamera), null)
                & Hook(harmony, GameBridge.MethodOf("CameraStateManager", "LateUpdate"), nameof(BeforeCamera), null)
                & Hook(harmony, GameBridge.MethodOf("CameraStateManager", "FixedUpdate"), nameof(BeforeCamera), null);
            // Water, trees and clouds move with a clock that stands still during a replay.
            Hook(harmony, GameBridge.ShaderClock, nameof(BeforeShaderClock), null);
            Hook(harmony, GameBridge.MethodOf("BulletSim", "AddBullet"), null, nameof(AfterRound));
            Hook(harmony, GameBridge.MethodOf("BulletSim", "Remove", "Bullet"), nameof(BeforeRoundEnds), null);
            Hook(harmony, GameBridge.MethodOf("UnitPart", "InvokeDamage"), null, nameof(AfterHit));
            Hook(harmony, GameBridge.MethodOf("UnitPart", "Break"), null, nameof(AfterBreak));
            Hook(harmony, GameBridge.MethodOf("UnitPart", "UnitPart_OnParentDetach"), null, nameof(AfterBreak));
            Hook(harmony, GameBridge.MethodOf("UnitPart", "SpawnFragments"), null, nameof(AfterBurst));
            Hook(harmony, GameBridge.MethodOf("DamageParticles", "Awake"), null, nameof(AfterFire));
            Hook(harmony, GameBridge.MethodOf("IRFlare", "LaunchFlare"), null, nameof(AfterFlare));
            Hook(harmony, GameBridge.MethodOf("MountedJATO", "Fire"), nameof(BeforeRocket), null);
            // These two run on every player's computer in a multiplayer match, so a guest records the same explosions as the host.
            Hook(harmony, GameBridge.MethodOf("Missile", "Detonate", "Warhead"), nameof(BeforeBlast), null);
            Hook(harmony, GameBridge.MethodOf("MapBuilding", "Destruct"), nameof(BeforeRazed), null);
        }

        private static bool Hook(Harmony harmony, MethodInfo target, string before, string after)
        {
            if (target == null) { Plugin.Log.LogWarning("A hook is missing: " + (before ?? after)); return false; }
            HarmonyMethod Mine(string name) => name == null ? null : new HarmonyMethod(typeof(Patches).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
            try { harmony.Patch(target, Mine(before), Mine(after)); return true; }
            catch (Exception e) { Plugin.Log.LogWarning("Could not hook " + target.Name + ": " + e.Message); return false; }
        }

        private static void Tell(Action what)
        {
            if (Recorder == null || !Recorder.Recording || Recorder.Paused) return;
            try { what(); } catch (Exception e) { Recorder.DamageTrouble(e); }
        }
        private static void AfterHit(Component __instance) => Tell(() => Recorder.PartChanged(__instance, false, false));
        private static void AfterBreak(Component __instance) => Tell(() => Recorder.PartChanged(__instance, true, false));
        private static void AfterBurst(Component __instance) => Tell(() => Recorder.PartChanged(__instance, false, true));
        private static void AfterFire(Component __instance) => Tell(() => Recorder.FireStarted(__instance));

        private static void AfterFlare(Component __instance, Component __0, Vector3 __2) => Tell(() => Recorder.FlareThrown(__instance, __0, __2));

        private static void BeforeRocket(Component __instance) => Tell(() => { if (!(GameBridge.Read(__instance, "fired") is bool over && over)) Recorder.RocketFired(__instance); });

        private static void BeforeBlast(object __instance, Rigidbody __0, Vector3 __2, Vector3 __3, bool __4, bool __6, bool __7) =>
            Tell(() => { if (!(GameBridge.Read(__instance, "detonated") is bool over && over)) Recorder.Detonated(__0, __2, __3, __4, __6, __7); });
        private static void BeforeRazed(Component __instance)
        {
            try { Remains.Keep(__instance); } catch (Exception e) { Remains.Trouble(e); }
            Tell(() => Recorder.HouseFell(__instance.transform.position));
        }

        private static bool BeforeCamera() => !CameraHeld;

        /// <summary>The time of the replay that is open, or NaN.</summary>
        public static float Clock = float.NaN;
        private static void BeforeShaderClock(ref float __1) { if (!float.IsNaN(Clock)) __1 = Clock + 100f; }

        // An error in here would stop guns from working, so nothing may get out.
        private static void AfterRound(object __instance, Transform muzzle, bool tracer, float tracerSize, Color tracerColor)
        {
            if (!tracer || Recorder == null || !Recorder.Recording) return;
            try { Recorder.RoundFired(__instance, muzzle.position, tracerSize, tracerColor); } catch (Exception e) { Recorder.RoundTrouble(e); }
        }

        private static void BeforeRoundEnds(object __instance)
        {
            if (Recorder == null || !Recorder.Recording) return;
            try { Recorder.RoundEnded(__instance); } catch (Exception e) { Recorder.RoundTrouble(e); }
        }
    }
}
