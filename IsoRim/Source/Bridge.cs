using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyInformationalVersion("0.2.0-experimental")]

namespace SEAF.PatriotIsoRim
{
    [StaticConstructorOnStartup]
    internal static class Bridge
    {
        internal const string Id = "mow.seafvehicles.patriot.isorim";
        private static readonly HashSet<string> disabled = new();
        private static bool enabled;
        private static Walker model;
        private static Effects effects;
        internal static Effects FX => effects ??= new Effects();
        internal static bool Active => enabled && Api.ModelsOn;
        internal static bool CameraActive => enabled && Api.ViewReady && Supports("controls");
        internal static Walker Model => model ??= new Walker(Stock.Mesh());
        internal static Walker Cached => model;
        internal static bool Supports(string feature) => !disabled.Contains(feature);

        internal static void Disable(string feature, Exception error)
        {
            if (disabled.Add(feature))
                Log.Warning($"[Patriot IsoRim] Skipping {feature} for this session. {error.GetBaseException().Message}");
        }

        private static void Optional(string feature, Action setup)
        {
            try { setup(); }
            catch (Exception e) { Disable(feature, e); }
        }

        private static void Fallback(Exception error)
        {
            enabled = false;
            Log.Warning("[Patriot IsoRim] Restoring the stock renderer for this session. " + error);
        }

        static Bridge()
        {
            try
            {
                if (Api.Version < 66) throw new NotSupportedException("IsoRim API 66 or newer required");
                var harmony = new Harmony(Id);
                void Bind(Type type, string name, Type hook, string handler, bool after = false)
                {
                    var patch = new HarmonyMethod(Stock.Method(hook, handler));
                    harmony.Patch(Stock.Method(type, name), prefix: after ? null : patch, postfix: after ? patch : null);
                }
                void Filter(Type type, string name, Type hook, string handler) =>
                    harmony.Patch(Stock.Method(type, name), transpiler: new HarmonyMethod(Stock.Method(hook, handler)));

                // The pose, the pre-paint refresh and the draw interception form one contract.
                // Every hook below is inert until these targets have all succeeded.
                RuntimeHelpers.RunClassConstructor(typeof(Stock).TypeHandle);
                if (Stock.Factory) RuntimeHelpers.RunClassConstructor(typeof(Fittings).TypeHandle);
                Bind(Stock.Driver, "Draw", typeof(Bridge), nameof(Draw));
                Bind(Stock.Driver, "QueuePaint", typeof(Bridge), nameof(StockOnly));
                if (Stock.Factory)
                    Optional("paint cleanup", () => Bind(Stock.Scene, "ReleaseFleet", typeof(Bridge), nameof(Release), true));
                Optional("shadows", () => Bind(Stock.Scene, "Shadows", typeof(Bridge), nameof(Shadow)));
                Optional("controls", () =>
                {
                    RuntimeHelpers.RunClassConstructor(typeof(Pilot).TypeHandle);
                    Bind(Stock.Scene, "PilotFrame", typeof(Pilot), nameof(Pilot.Steer), true);
                    Bind(Stock.Scene, "get_MouseTile", typeof(Pilot), nameof(Pilot.Resolve), true);
                    Bind(Stock.Scene, "LeavePilot", typeof(Pilot), nameof(Pilot.Clear), true);
                    Bind(Stock.Scene, "HoveredPawn", typeof(Pilot), nameof(Pilot.Hover));
                    Bind(Stock.Scene, "OnCursor", typeof(Pilot), nameof(Pilot.UnderPointer));
                });
                Optional("selection", () =>
                {
                    RuntimeHelpers.RunClassConstructor(typeof(Selection).TypeHandle);
                    harmony.Patch(Stock.Method(typeof(GenUI), "ThingsUnderMouse"),
                        postfix: new HarmonyMethod(Stock.Method(typeof(Selection), nameof(Selection.Pick)))
                        { after = new[] { "isorim.core" } });
                });
                Optional("flight", () => Bind(Stock.Scene, "DropDraw", typeof(Delivery), nameof(Delivery.Draw)));
                Optional("touchdown", () => Bind(Stock.TypeOf("GroundLayers"), "Draw", typeof(Bridge), nameof(Touchdown), true));
                Optional("weapons", () => Bind(Stock.Scene, "FireView", typeof(Bridge), nameof(FireView)));
                Optional("trails", () => Bind(Stock.TypeOf("AirEffects"), "Wake", typeof(Bridge), nameof(Wake)));
                Optional("debris", () => Bind(Stock.TypeOf("AirEffects"), "ShatterPart", typeof(Bridge), nameof(Shatter)));
                Optional("vents", () => Bind(Stock.Scene, "WeaponTick", typeof(Bridge), nameof(CaptureVent), true));
                Optional("rockets", () => Bind(Stock.Scene, "Fired", typeof(Bridge), nameof(CaptureRocket), true));
                if (Stock.Factory)
                {
                    Optional("cannon", () => Bind(Stock.Driver, "Blast", typeof(Bridge), nameof(CaptureHeavy), true));
                    Optional("bash", () => Bind(Stock.Scene, "ShieldStrike", typeof(Bridge), nameof(ShieldStrike), true));
                }

                // Do not intercept explosions in CE, Super Destroyer or other CCE consumers.
                Optional("cloud", () => Filter(Stock.TypeOf("MapComponent_Patriot"), "DrawFuses",
                    typeof(Detonation), nameof(Detonation.Cloud)));
                Optional("countdown", () => Filter(Stock.TypeOf("MapComponent_Patriot"), "MapComponentOnGUI",
                    typeof(Detonation), nameof(Detonation.Label)));
                Optional("beacons", () =>
                {
                    RuntimeHelpers.RunClassConstructor(typeof(ExoCalls).TypeHandle);
                    Bind(Stock.Scene, "BeaconLaunched", typeof(Signals), nameof(Signals.Mounted), true);
                    Bind(typeof(SuperDestroyer.Thing_SDSignalBall), "DrawAt", typeof(Signals), nameof(Signals.Flight));
                    Bind(typeof(SuperDestroyer.Effects), "DrawCall", typeof(Signals), nameof(Signals.Column));
                    Bind(typeof(SuperDestroyer.Effects), "BeaconLabelRects", typeof(Signals), nameof(Signals.Label));
                });
                enabled = true;
                Log.Message($"[Patriot IsoRim] 0.2.0 experimental ready on API {Api.Version}. " +
                    $"Profile {(Stock.Factory ? "factory" : "stable")}, {disabled.Count} skipped.");
            }
            catch (Exception e) { Fallback(e); }
        }

        private static void Release()
        {
            if (!Supports("paint cleanup")) return;
            try { model?.Trim(true); }
            catch (Exception e) { Disable("paint cleanup", e); }
        }

        private static bool StockOnly() => !Active;
        private static bool Wake() => !Active || !Supports("weapons");
        private static bool Shadow() => !Active || !Api.ScreenShadingOn;

        private static void CaptureVent(object __0)
        {
            if (!Active || !Supports("vents")) return;
            try { FX.CaptureVent(__0); }
            catch (Exception e) { Disable("vents", e); }
        }

        private static void CaptureRocket(Thing __0)
        {
            if (!Active || !Supports("rockets")) return;
            try { FX.CaptureRocket(__0); }
            catch (Exception e) { Disable("rockets", e); }
        }

        private static void CaptureHeavy(object __instance, int __0, int __1, int __3)
        {
            if (!Active || !Supports("cannon")) return;
            try { FX.CaptureHeavy(__instance, __0, __1, __3); }
            catch (Exception e) { Disable("cannon", e); }
        }

        private static void ShieldStrike(object __0)
        {
            if (!Active || !Supports("bash")) return;
            try { FX.ShieldStrike(__0); }
            catch (Exception e) { Disable("bash", e); }
        }

        private static bool Shatter(object __0, int __1)
        {
            if (!Active || !Supports("debris")) return true;
            try { FX.Shatter(__0, __1); return false; }
            catch (Exception e) { Disable("debris", e); return true; }
        }

        private static void Touchdown(Map __0, object __1)
        {
            if (!Active || !Supports("touchdown") || __0 != Find.CurrentMap) return;
            try { FX.Touchdown(__0, __1); }
            catch (Exception e) { Disable("touchdown", e); }
        }

        private static bool FireView()
        {
            if (!Active || !Supports("weapons")) return true;
            try { FX.Weapons(); return false; }
            catch (Exception e) { Disable("weapons", e); return true; }
        }

        private static bool Draw(object __instance)
        {
            if (!Active) return true;
            object pose;
            Vector3 center;
            bool submitted = false;
            try
            {
                if (Stock.Factory) Fittings.Refresh(__instance);
                pose = Stock.Pose(__instance);
                center = Stock.Center(Stock.VehicleInput(__instance));
                Model.Draw(pose, center, ref submitted);
                Stock.GroundDrawn.SetValue(__instance, true);
            }
            catch (Exception e) { Fallback(e); return !submitted; }

            if (Supports("attachments"))
            {
                try { FX.Attached(__instance, pose, center); }
                catch (Exception e) { Disable("attachments", e); }
            }
            return false;
        }
    }
}
