using System;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;
using Matrix = System.Numerics.Matrix4x4;
using Point = System.Numerics.Vector3;

[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0-experimental")]

namespace SEAF.PatriotIsoRim
{
    // Bind only to the shipped Patriot assembly. Neither combat backend needs
    // to grant access to its internals or ship a second set of model assets.
    internal static class Stock
    {
        private static readonly Assembly Source = Array.Find(AppDomain.CurrentDomain.GetAssemblies(),
            a => a.GetName().Name == "SEAFVehicles") ?? throw new TypeLoadException("SEAFVehicles");

        internal static Type TypeOf(string name) => Source.GetType("Patriot." + name, true);
        internal static readonly Type Driver = TypeOf("LiveDriver"), Scene = TypeOf("Scene"),
            Stride = TypeOf("Walker.Stride"), Input = TypeOf("VehicleInput");
        internal static FieldInfo Field(Type t, string field) =>
            AccessTools.Field(t, field) ?? throw new MissingFieldException(t.FullName, field);
        internal static MethodInfo Method(Type t, string name) =>
            AccessTools.Method(t, name) ?? throw new MissingMethodException(t.FullName, name);

        // Compile checked reads once. In particular, the per-joint loop only
        // consumes the game's Matrix4x4[] and never reflects or boxes matrices.
        internal static Func<object, T> Read<T>(Type t, string name)
        {
            var obj = Expression.Parameter(typeof(object));
            var field = Field(t, name);
            var value = Expression.Field(field.IsStatic ? null : Expression.Convert(obj, t), field);
            return Expression.Lambda<Func<object, T>>(Expression.Convert(value, typeof(T)), obj).Compile();
        }

        internal static Func<object, T> Property<T>(Type type, string name)
        {
            var obj = Expression.Parameter(typeof(object));
            var value = Expression.Call(Expression.Convert(obj, type), Method(type, "get_" + name));
            return Expression.Lambda<Func<object, T>>(Expression.Convert(value, typeof(T)), obj).Compile();
        }

        internal static readonly Func<object, object> Pose = Read<object>(Driver, "Pose");
        internal static Func<object, int, T> WithTick<T>(Type type, string name)
        {
            var obj = Expression.Parameter(typeof(object));
            var index = Expression.Parameter(typeof(int));
            var call = Expression.Call(Expression.Convert(obj, type), Method(type, name), index);
            return Expression.Lambda<Func<object, int, T>>(call, obj, index).Compile();
        }
        internal static readonly Func<object, object> VehicleInput = Read<object>(Driver, "Input");
        internal static readonly Func<object, Vector3> Center = Read<Vector3>(Input, "Center");
        internal static readonly Func<object, Thing> Vehicle = Read<Thing>(Input, "Vehicle");
        internal static readonly Func<object, Matrix[]> Bones = Read<Matrix[]>(Stride, "Joints");
        internal static readonly Func<object, byte> Damage = Read<byte>(Stride, "Damage");
        internal static readonly Func<object, Point[]> Muzzles = Read<Point[]>(Stride, "Muzzles");
        internal static readonly Func<object, Point[]> Rays = Read<Point[]>(Stride, "Rays");
        internal static readonly FieldInfo GroundDrawn = Field(Driver, "groundDrawn");
        internal static readonly Func<float> Unit = Method(Stride, "get_Unit").CreateDelegate<Func<float>>();
        internal static readonly float Floor = (float)Field(Stride, "Floor").GetRawConstantValue();
        internal static readonly float Depth = (float)Field(Stride, "Depth").GetRawConstantValue();

        internal static object Rig()
        {
            var data = Field(Driver, "sharedRig").GetValue(null);
            if (data != null) return data;
            var root = Field(Scene, "Root").GetValue(null);
            if (root == null) throw new InvalidOperationException("No Patriot model directory");
            return Method(Driver, "Rig").Invoke(null, new[] { root });
        }

        internal static object Mesh()
        {
            var canvas = Method(Driver, "PainterFor").Invoke(null, new[] { Rig() });
            return Field(canvas.GetType(), "rig").GetValue(canvas);
        }
    }

    [StaticConstructorOnStartup]
    internal static class Bridge
    {
        internal const string Id = "mow.seafvehicles.patriot.isorim";
        private static bool enabled;
        private static Walker model;
        private static Effects effects;
        internal static Effects FX => effects ??= new Effects();
        internal static bool Active => enabled && Api.ModelsOn;
        internal static bool CameraActive => enabled && Api.ViewReady;
        internal static Walker Model => model ??= new Walker(Stock.Mesh());

        static Bridge()
        {
            try
            {
                if (Api.Version < 66) throw new NotSupportedException("IsoRim API 66 or newer required");
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Pilot).TypeHandle);
                var harmony = new Harmony(Id);
                void Bind(Type type, string name, Type hook, string handler, bool after = false)
                {
                    var patch = new HarmonyMethod(Stock.Method(hook, handler));
                    harmony.Patch(Stock.Method(type, name), prefix: after ? null : patch, postfix: after ? patch : null);
                }
                Bind(Stock.Driver, "Draw", typeof(Bridge), nameof(Draw));
                Bind(Stock.Driver, "QueuePaint", typeof(Bridge), nameof(StockOnly));
                Bind(Stock.Scene, "Shadows", typeof(Bridge), nameof(Shadow));
                Bind(Stock.Scene, "PilotFrame", typeof(Pilot), nameof(Pilot.Steer), true);
                Bind(Stock.Scene, "get_MouseTile", typeof(Pilot), nameof(Pilot.Resolve), true);
                Bind(Stock.Scene, "LeavePilot", typeof(Pilot), nameof(Pilot.Clear), true);
                Bind(Stock.Scene, "HoveredPawn", typeof(Pilot), nameof(Pilot.Hover));
                Bind(Stock.Scene, "OnCursor", typeof(Pilot), nameof(Pilot.UnderPointer));
                Bind(Stock.Scene, "DropDraw", typeof(Delivery), nameof(Delivery.Draw));
                Bind(Stock.TypeOf("GroundLayers"), "Draw", typeof(Bridge), nameof(Touchdown), true);
                Bind(Stock.Scene, "FireView", typeof(Bridge), nameof(FireView));
                Bind(Stock.TypeOf("AirEffects"), "Wake", typeof(Bridge), nameof(StockOnly));
                Bind(Stock.TypeOf("AirEffects"), "ShatterPart", typeof(Bridge), nameof(Shatter));
                Bind(Stock.TypeOf("AirEffects"), "Hellbomb", typeof(Detonation), nameof(Detonation.Draw));
                harmony.Patch(Stock.Method(Stock.TypeOf("MapComponent_Patriot"), "MapComponentOnGUI"),
                    transpiler: new HarmonyMethod(Stock.Method(typeof(Detonation), nameof(Detonation.Label))));
                Bind(Stock.Scene, "WeaponTick", typeof(Bridge), nameof(CaptureVent), true);
                Bind(Stock.Scene, "Fired", typeof(Bridge), nameof(CaptureRocket), true);
                Bind(Stock.Scene, "BeaconLaunched", typeof(Signals), nameof(Signals.Mounted), true);
                Bind(typeof(SuperDestroyer.Thing_SDSignalBall), "DrawAt", typeof(Signals), nameof(Signals.Flight));
                Bind(typeof(SuperDestroyer.Effects), "DrawCall", typeof(Signals), nameof(Signals.Column));
                Bind(typeof(SuperDestroyer.Effects), "BeaconLabelRects", typeof(Signals), nameof(Signals.Label));
                harmony.Patch(Stock.Method(typeof(GenUI), "ThingsUnderMouse"),
                    postfix: new HarmonyMethod(Stock.Method(typeof(Selection), nameof(Selection.Pick)))
                    { after = new[] { "isorim.core" } });
                enabled = true;
                Log.Message($"[Patriot IsoRim] 0.1.0 experimental ready on API {Api.Version}.");
            }
            catch (Exception e) { Fallback(e); }
        }

        internal static void Fallback(Exception error)
        {
            enabled = false;
            Log.Warning("[Patriot IsoRim] Restoring the stock renderer for this session. " + error);
        }

        private static bool StockOnly() => !Active;
        internal static Walker Cached => model;
        private static bool Shadow() => !Active || !Api.ScreenShadingOn;

        private static void CaptureVent(object __0)
        {
            if (!Active || effects == null) return;
            try { effects.CaptureVent(__0); }
            catch (Exception e) { Fallback(e); }
        }

        private static void CaptureRocket(Thing __0, int __2)
        {
            if (!Active || __2 != 1 || effects == null) return;
            try { effects.CaptureRocket(__0); }
            catch (Exception e) { Fallback(e); }
        }

        private static bool Shatter(object __0, int __1)
        {
            if (!Active) return true;
            try { FX.Shatter(__0, __1); return false; }
            catch (Exception e) { Fallback(e); return true; }
        }

        private static void Touchdown(Map __0, object __1)
        {
            if (!Active || __0 != Find.CurrentMap) return;
            try { FX.Touchdown(__0, __1); }
            catch (Exception e) { Fallback(e); }
        }

        private static bool FireView()
        {
            if (!Active) return true;
            try { FX.Weapons(); return false; }
            catch (Exception e) { Fallback(e); return true; }
        }

        private static bool Draw(object __instance)
        {
            if (!Active) return true;
            bool submitted = false;
            try
            {
                var pose = Stock.Pose(__instance);
                var center = Stock.Center(Stock.VehicleInput(__instance));
                var fx = FX;
                Model.Draw(pose, center);
                submitted = true;
                Stock.GroundDrawn.SetValue(__instance, true);
                fx.Attached(__instance, pose, center);
                return false;
            }
            catch (Exception e) { Fallback(e); return !submitted; }
        }
    }
}
