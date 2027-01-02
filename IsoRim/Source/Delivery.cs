using System;
using System.Reflection;
using System.Collections.Generic;
using SuperDestroyer;
using UnityEngine;
using Verse;
using Matrix = System.Numerics.Matrix4x4;
using Rotation = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    // The base game still owns the call, beacon, timing, damage and spawn.
    // Reuse its serialized arc and folded pose. Only change how they are shown.
    internal static class ExoCalls
    {
        private delegate bool Identify(StratagemKind kind, out int id);
        private static readonly Type Hooks = Stock.Optional("ExosuitAPI");
        private static readonly Identify Resolve = Stock.Factory && Hooks != null
            ? Stock.Method(Hooks, "TryGetFactoryId").CreateDelegate<Identify>() : null;
        private static readonly StratagemKind Single = Stock.Factory ? default
            : (StratagemKind)Stock.Number(Stock.TypeOf("PatriotCall"), "Kind");

        internal static bool Is(CallRecord call) => call != null && TryGet(call.kind, out _);

        internal static bool TryGet(StratagemKind kind, out int id)
        {
            id = 0;
            if (!Stock.Factory) return kind == Single;
            // A vehicle model number is not a Super Destroyer slot. Let the installed
            // provider translate it, or leave an unfamiliar call entirely to its owner.
            return Resolve != null && Resolve(kind, out id);
        }
    }

    internal static class Delivery
    {
        private sealed class Flight
        {
            private static readonly Type Rig = Stock.TypeOf("Walker.FlightRig");
            private static readonly Type Arc = Stock.TypeOf("Walker.Approach");
            private static readonly Type Call = Stock.Method(Stock.Scene, "DropDraw").GetParameters()[0].ParameterType;
            private readonly object rig;
            internal Flight(int modelId)
            {
                object[] args = Stock.Factory ? new object[] { Stock.Rig(), modelId } : new[] { Stock.Rig() };
                rig = Activator.CreateInstance(Rig, BindingFlags.Instance | BindingFlags.NonPublic |
                    BindingFlags.Public, null, args, null);
            }
            private readonly Func<object, int> start = Stock.Read<int>(Call, "startTick");
            private readonly Func<object, int> emission = Stock.Read<int>(Call, "emissionCursor");
            private readonly Func<object, int> facing = Stock.Read<int>(Arc, "Facing");
            private readonly Func<object, float> curve = Stock.Read<float>(Arc, "Curve");
            private readonly Func<object, object> pose = Stock.Read<object>(Rig, "Pose");
            private readonly MethodInfo at = Stock.Method(Stock.Scene, "FlightAt");
            private readonly MethodInfo path = Stock.Method(Stock.Scene, "PathFor");
            private readonly MethodInfo velocity = Stock.Method(Arc, "Velocity");
            private readonly MethodInfo apply = Stock.Method(Rig, "Apply");
            private readonly MethodInfo hull = Stock.Method(Stock.Scene, "HullFor");
            private readonly FieldInfo last = Stock.Field(Stock.TypeOf("Scene+Airframe"), "lastDraw");
            private readonly V pivot = (V)Stock.Field(Arc, "Pivot").GetValue(null);
            private readonly int duration = (int)Stock.Field(Stock.TypeOf("PatriotCall"), "Descent").GetRawConstantValue();
            private readonly int brace = (int)Stock.Field(Arc, "BraceTicks").GetRawConstantValue();
            private readonly float rise = (float)Stock.Field(Stock.Stride, "Rise").GetRawConstantValue();

            internal void Submit(object call, ref bool submitted)
            {
                if (emission(call) != 1) return;
                int age = Find.TickManager.TicksGame - start(call);
                float t = Mathf.Clamp01(age / (float)duration);
                var args = new object[] { call, (float)age, null, null };
                at.Invoke(null, args);
                var root = (Vector3)args[2];
                root.y = (float)args[3] / rise;
                var arc = path.Invoke(null, new[] { call });
                var v = (V)velocity.Invoke(arc, new object[] { t });
                // Follow the true tangent, without the stock fixed-camera
                // foreshortening correction. Brace into the actual spawn yaw.
                float speed = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
                float pitch = Pitch(speed, v.Z, .17f * curve(arc) / rise);
                float yaw = MathF.Atan2(v.X, v.Y);
                Rotation air = Rotation.CreateFromAxisAngle(V.UnitZ, -yaw) *
                               Rotation.CreateFromAxisAngle(V.UnitX, pitch);
                Rotation rest = Rotation.CreateFromAxisAngle(V.UnitZ, -facing(arc) * (MathF.PI / 2));
                float tilt = Mathf.SmoothStep(0, 1, (duration - age) / (float)brace);
                var attitude = Matrix.CreateFromQuaternion(Rotation.Slerp(rest, air, tilt));
                attitude.Translation = pivot - V.TransformNormal(pivot, attitude);
                apply.Invoke(rig, new object[] { attitude });
                var body = hull.Invoke(null, new[] { call });
                Bridge.Model.Draw(pose(rig), root, ref submitted);
                // Preserve the last airborne / first grounded frame handoff
                // even when a simulation tick lands the suit before presentation.
                last.SetValue(body, Time.frameCount);
                try
                {
                    if (Bridge.Supports("reentry")) Bridge.FX.Reentry(root + Vector3.up * ((pivot.Z - Stock.Floor) * Stock.Unit()),
                        Cards.Axis(v), age, duration);
                }
                catch (Exception e) { Bridge.Disable("reentry", e); }
            }
        }

        private static readonly Dictionary<int, Flight> flights = new();
        // A vertical lob has no tangent at its apex. Match Approach's
        // smoothing through zero speed without applying its 2D camera bias.
        internal static float Pitch(float speed, float up, float band)
        {
            if (speed < band && MathF.Abs(up) < band)
            {
                float t = up / band, ease = 1 - t * t;
                speed += .45f * (band - speed) * ease * ease;
            }
            return MathF.Atan2(speed, -up);
        }

        internal static bool Draw(CallRecord __0, Map __1)
        {
            if (!Bridge.Active || !Bridge.Supports("flight") || __1 != Find.CurrentMap) return true;
            bool submitted = false;
            try
            {
                if (__0 == null || !ExoCalls.TryGet(__0.kind, out var id)) return true;
                if (!flights.TryGetValue(id, out var flight)) flights.Add(id, flight = new Flight(id));
                flight.Submit(__0, ref submitted);
                return false;
            }
            catch (Exception e) { Bridge.Disable("flight", e); return !submitted; }
        }
    }
}
