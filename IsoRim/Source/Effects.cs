using System;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using IsoRim;
using UnityEngine;
using Verse;
using V = System.Numerics.Vector3;
using Matrix = System.Numerics.Matrix4x4;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        private readonly Cards cards = new();
        private readonly Material[] fire = new Material[90];
        private readonly Func<int, uint[]> flame = Stock.Method(Stock.TypeOf("Walker.LimbEffects"), "Flame")
            .CreateDelegate<Func<int, uint[]>>();
        private readonly Func<int, int, int, int> phase = Stock.Method(Stock.TypeOf("Walker.LimbEffects"), "Phase")
            .CreateDelegate<Func<int, int, int, int>>();
        private readonly Func<int, int, int, bool, int> spark = Stock.Method(Stock.TypeOf("Walker.LimbEffects"), "SparkFrame")
            .CreateDelegate<Func<int, int, int, bool, int>>();
        private readonly Func<object, int, V> wound = Stock.WithTick<V>(Stock.Stride, "BurnPoint");
        private readonly Func<object, byte> failed = Stock.Property<byte>(Stock.Input, "Failed");
        private readonly Func<object, byte> worn = Stock.Read<byte>(Stock.Stride, "Worn");
        private readonly Func<object, bool> heated = Stock.Read<bool>(Stock.Stride, "Heated");
        private readonly Func<object, V> barrel = Stock.Property<V>(Stock.Stride, "BarrelBase");
        private readonly Func<object, V> tip = Stock.Property<V>(Stock.Stride, "BarrelTip");
        private readonly Func<object, object> gun = Stock.Read<object>(Stock.Driver, "Fire");
        private readonly Func<object, int> ventTick = Stock.Read<int>(Stock.TypeOf("Gunnery"), "ventTick");
        private readonly Func<object, float> ventHeat = Stock.Read<float>(Stock.TypeOf("Gunnery"), "ventHeat");
        private readonly Func<object, Thing, byte> lamps = LampReader();
        private readonly Func<object, int, float> heat = HeatReader();
        private sealed class Origin { internal Vector3 position, axis; internal int tick = -1; }
        private readonly ConditionalWeakTable<object, Origin> origins = new();

        internal void CaptureVent(object driver)
        {
            var state = gun(driver);
            int started = ventTick(state);
            if (started < 0 || started != Find.TickManager.TicksGame) return;
            var at = origins.GetOrCreateValue(state);
            at.tick = started;
            at.position = Point(Stock.Center(Stock.VehicleInput(driver)), tip(Stock.Pose(driver)));
        }

        private static Func<object, Thing, byte> LampReader()
        {
            var pose = Expression.Parameter(typeof(object));
            var vehicle = Expression.Parameter(typeof(Thing));
            var power = Stock.Method(Stock.Scene, "LampsPowered");
            var on = Expression.Call(power, Expression.Convert(vehicle, power.GetParameters()[0].ParameterType));
            var value = Expression.Call(Expression.Convert(pose, Stock.Stride), Stock.Method(Stock.Stride, "LightsFor"), on);
            return Expression.Lambda<Func<object, Thing, byte>>(Expression.Convert(value, typeof(byte)), pose, vehicle).Compile();
        }

        private static Func<object, int, float> HeatReader()
        {
            var driver = Expression.Parameter(typeof(object));
            var tick = Expression.Parameter(typeof(int));
            var cab = Expression.Field(Expression.Convert(driver, Stock.Driver), Stock.Field(Stock.Driver, "Cab"));
            var value = Expression.Field(cab, Stock.Field(cab.Type, "heat"));
            var at = Expression.Call(value, Stock.Method(value.Type, "At"), tick);
            return Expression.Lambda<Func<object, int, float>>(at, driver, tick).Compile();
        }

        internal void Attached(object driver, object pose, Vector3 center)
        {
            var input = Stock.VehicleInput(driver);
            var vehicle = Stock.Vehicle(input);
            if (!vehicle.Spawned || vehicle.Position.Fogged(vehicle.Map) || !Api.FloorShown(center)) return;
            var joints = Stock.Bones(pose);
            int tick = Find.TickManager.TicksGame;
            byte state = lamps(pose, vehicle);
            if ((state & 1) != 0) Lenses(in joints[1], center, true, false);
            if ((state & 2) != 0) Lenses(in joints[0], center, false, (state & 4) != 0);
            if ((Stock.Damage(pose) & 1) == 0)
            {
                var gunner = gun(driver);
                int vent = ventTick(gunner);
                if (heated(pose)) Heat(pose, center, heat(driver, tick));
                if (vent >= 0 && tick - vent < 75 && origins.TryGetValue(gunner, out var source) && source.tick == vent)
                    Vent(source.position, tick - vent, ventHeat(gunner));
            }
            int broken = failed(input), sparks = worn(pose);
            if ((broken | sparks) == 0) return;
            for (int slot = 0; slot < Sites.Length; slot++)
            {
                var (mask, pitch) = Sites[slot];
                bool burn = (broken & mask) != 0;
                if (!burn && (slot > 3 || (sparks & mask) == 0)) continue;
                var pos = Point(center, wound(pose, slot));
                if (burn) Burn(pos, phase(tick, vehicle.thingIDNumber, slot), pitch);
                int arc = spark(tick, vehicle.thingIDNumber, slot, burn);
                if (arc >= 0) Shower(pos, arc);
            }
        }

        private void Lenses(in Matrix joint, Vector3 center, bool front, bool stop)
        {
            var outward = Axis(V.TransformNormal(front ? V.UnitY : -V.UnitY, joint));
            float face = -Vector3.Dot(cards.Look, outward);
            if (face < .03f) return;
            var up = Axis(V.TransformNormal(V.UnitZ, joint));
            var glass = front ? new Color(1, .99f, .89f) :
                stop ? new Color(1, .31f, .12f) : new Color(.73f, .14f, .07f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                V lens = front ? new V(.58f * sign - .0343f, sign < 0 ? .934f : .9323f, 3.3486f)
                              : new V(.248f * sign, -.944f, 2.485f);
                var p = Point(center, V.Transform(lens, joint)) + outward * .018f;
                cards.Stamp(cards.solid, p, up, front ? .103f : .125f, front ? .046f : .076f, glass, 1f, outward);
                cards.Halo(p + outward * .012f, front ? .25f : .23f, front ? Gold : glass, face * (stop ? .8f : .37f));
            }
        }

        private void Heat(object pose, Vector3 center, float amount)
        {
            var a = Point(center, barrel(pose));
            var b = Point(center, tip(pose));
            var axis = (b - a).normalized;
            var toEye = Vector3.Cross(Vector3.Cross(axis, cards.Look), axis);
            if (toEye.sqrMagnitude > .01f)
            {
                var lift = -toEye.normalized * .105f;
                cards.Line(Vector3.Lerp(a, b, .4f) + lift, b + lift - axis * .04f, .063f,
                    new Color(1, .29f, .073f), amount * .66f);
            }
            cards.Halo(b + axis * .035f, .42f, Ember, amount * .61f);
        }

        private void Vent(Vector3 origin, int age, float amount)
        {
            for (int i = 0; i < 7; i++)
            {
                float u = (age - 4 * i) / 51f;
                if (u < 0 || u >= 1) continue;
                float size = .125f + .51f * u;
                var p = origin + new Vector3(.23f * u, u * (1 + .08f * i), .06f * Mathf.Sin(8 * u + i));
                cards.Stamp(cards.smoke, p, cards.Up, size, size * 1.7f, new Color(.78f, .81f, .84f),
                    (.24f + .32f * amount) * Smooth(u * 7) * (1 - Smooth((u - .23f) / .77f)));
            }
        }

        // Slot 4 is the rotary heat mask. Slots 5 & 6 burn alongside their
        // respective knees. Hull and hips only ignite at zero component HP.
        private static readonly (int mask, float pitch)[] Sites =
            { (1,.026f), (2,.026f), (4,.024f), (8,.024f), (0,0), (4,.021f), (8,.021f), (16,.020f), (32,.018f) };

        private void Burn(Vector3 source, int index, float pitch)
        {
            if (fire[index] == null)
            {
                var tex = new Texture2D(64, 80, TextureFormat.RGBA32, false, false)
                    { name = "PatriotIsoRimFlame", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixelData(flame(index), 0, 0);
                tex.Apply(false, true);
                fire[index] = Surface(tex);
            }
            var up = Vector3.Lerp(Vector3.up, cards.Up, .75f).normalized;
            var basePoint = source - cards.Look * .045f;
            cards.Stamp(fire[index], basePoint + up * (pitch * 31), up, pitch * 64, pitch * 80, Color.white, 1);
            cards.Halo(basePoint, .48f, Ember, .42f);
        }

        private void Shower(Vector3 source, int frameKey)
        {
            int age = frameKey & 31;
            for (int i = 0; i < 5; i++)
            {
                float t = (age - i * 1.6f) / 13f;
                if (t <= 0 || t >= 1) continue;
                float angle = ((frameKey >> 5) & 255) + i * 2.39f;
                var v = new Vector3(.46f * Mathf.Cos(angle), .44f + i * .08f, .46f * Mathf.Sin(angle));
                var p = source + t * v - Vector3.up * (.73f * t * t);
                cards.Line(p, p + (v - Vector3.up * (1.46f * t)) * .13f, .019f, Gold, 1 - t * t);
            }
        }
    }
}
