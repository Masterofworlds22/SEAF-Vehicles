using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Verse;
using Matrix = System.Numerics.Matrix4x4;
using Point = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    // Bind only to the shipped Patriot assembly. Neither combat backend needs
    // to grant access to its internals or ship a second set of model assets.
    internal static class Stock
    {
        private static readonly Assembly Source = Array.Find(AppDomain.CurrentDomain.GetAssemblies(),
            a => a.GetName().Name == "SEAFVehicles") ?? throw new TypeLoadException("SEAFVehicles");

        internal static Type Optional(string name) => Source.GetType("Patriot." + name, false);
        internal static readonly bool Factory = Optional("Walker.ArmRig") != null;
        internal static Type TypeOf(string name) => Source.GetType("Patriot." + name, true);
        internal static readonly Type Driver = TypeOf("LiveDriver"), Scene = TypeOf("Scene"),
            Stride = TypeOf("Walker.Stride"), Input = TypeOf("VehicleInput");
        internal static FieldInfo Field(Type t, string field) =>
            AccessTools.Field(t, field) ?? throw new MissingFieldException(t.FullName, field);
        internal static MethodInfo Method(Type t, string name) =>
            AccessTools.Method(t, name) ?? throw new MissingMethodException(t.FullName, name);

        // Build typed open delegates for internal types once. Structs used as
        // "in" parameters are unboxed, not passed to MethodInfo.Invoke in pixel loops.
        internal static T Bind<T>(Type type, string name) where T : Delegate
        {
            var signature = typeof(T).GetMethod("Invoke");
            var pars = signature.GetParameters();
            var inputs = pars.Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
            var candidates = type.GetMethods(BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.Public | BindingFlags.NonPublic).Where(m => m.Name == name &&
                m.GetParameters().Length + (m.IsStatic ? 0 : 1) == inputs.Length).ToArray();
            if (candidates.Length != 1)
                throw new MissingMethodException(type.FullName, name + " (" + inputs.Length + " delegate arguments)");
            var method = candidates[0];
            int offset = method.IsStatic ? 0 : 1;
            var parameters = method.GetParameters();
            var args = new Expression[parameters.Length];
            for (int i = 0; i < args.Length; i++)
            {
                var desired = parameters[i].ParameterType;
                var input = inputs[i + offset];
                if (desired.IsByRef) desired = desired.GetElementType();
                if (parameters[i].IsOut && !input.IsByRef)
                    throw new InvalidOperationException(name + " expects an out parameter");
                args[i] = desired == input.Type ? input : Expression.Convert(input, desired);
            }
            Expression call = Expression.Call(method.IsStatic ? null : Expression.Convert(inputs[0], type), method, args);
            if (method.ReturnType != signature.ReturnType) call = Expression.Convert(call, signature.ReturnType);
            return Expression.Lambda<T>(call, inputs).Compile();
        }

        internal static Func<object, T> Path<T>(Type type, params string[] names)
        {
            var arg = Expression.Parameter(typeof(object));
            Expression e = Expression.Convert(arg, type);
            foreach (var name in names) e = Expression.Field(e, Field(e.Type, name));
            return Expression.Lambda<Func<object, T>>(Expression.Convert(e, typeof(T)), arg).Compile();
        }

        internal static int Number(Type type, string name) => Convert.ToInt32(Field(type, name).GetRawConstantValue());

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
        // Optional presentation data must not participate in core initialization.
        private static class Owner { internal static readonly Func<object, Thing> Get = Read<Thing>(Input, "Vehicle"); }
        private static class Tips { internal static readonly Func<object, Point[]> Get = Read<Point[]>(Stride, "Muzzles"); }
        private static class Axes { internal static readonly Func<object, Point[]> Get = Read<Point[]>(Stride, "Rays"); }
        internal static Thing Vehicle(object input) => Owner.Get(input);
        internal static Point[] Muzzles(object pose) => Tips.Get(pose);
        internal static Point[] Rays(object pose) => Axes.Get(pose);
        internal static readonly Func<object, Matrix[]> Bones = Read<Matrix[]>(Stride, "Joints");
        internal static readonly Func<object, byte> Damage = Read<byte>(Stride, "Damage");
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

}
