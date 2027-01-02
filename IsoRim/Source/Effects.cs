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
        private sealed class Origin { internal Vector3 position, axis; internal int tick = -1; }
        private readonly ConditionalWeakTable<object, Origin> origins = new();

        // Construct optional readers independently. A future change to a gun
        // or a limb mask must not take down the lights, walker or flight.
        private DamageArt damageArt;
        private Rotary rotary;
        private Func<object, Thing, byte> lamps;

        private sealed class DamageArt
        {
            private static readonly Type Art = Stock.TypeOf("Walker.LimbEffects");
            internal readonly Material[] fire = new Material[90];
            internal readonly Func<int, uint[]> flame = Stock.Method(Art, "Flame").CreateDelegate<Func<int, uint[]>>();
            internal readonly Func<int, int, int, int> phase = Stock.Method(Art, "Phase").CreateDelegate<Func<int, int, int, int>>();
            internal readonly Func<int, int, int, bool, int> spark = Stock.Method(Art, "SparkFrame")
                .CreateDelegate<Func<int, int, int, bool, int>>();
            internal readonly Func<object, int, V> wound = Stock.WithTick<V>(Stock.Stride, "BurnPoint");
            internal readonly Func<object, byte> failed = Stock.Property<byte>(Stock.Input, "Failed");
            internal readonly Func<object, byte> worn = Stock.Read<byte>(Stock.Stride, "Worn");
        }

        // The original EXO-45 has a single rotary. Factory conversions
        // keep their own heat, spindle and vent clock per physical socket.
        private static Func<object, int, V> Socket(string name)
        {
            if (Stock.Factory) return Stock.WithTick<V>(Stock.Stride, name);
            var read = Stock.Property<V>(Stock.Stride, name);
            return (pose, _) => read(pose);
        }

        private sealed class Rotary
        {
            private static readonly Type Action = Stock.TypeOf(Stock.Factory ? "ArmAction" : "Gunnery");
            private readonly Func<object, object> gun = Stock.Read<object>(Stock.Driver, "Fire");
            private readonly Func<object, object[]> arms = Stock.Factory ? Stock.Path<object[]>(Stock.Driver, "Fire", "arms") : null;
            private readonly Func<object, int> heated = Stock.Factory ? Stock.Read<int>(Stock.Stride, "Heated") : null;
            private readonly Func<object, bool> single = Stock.Factory ? null : Stock.Read<bool>(Stock.Stride, "Heated");
            internal readonly Func<object, int, V> barrel = Socket("BarrelBase"), tip = Socket("BarrelTip");
            internal readonly Func<object, int> ventTick = Stock.Read<int>(Action, "ventTick");
            internal readonly Func<object, float> ventHeat = Stock.Read<float>(Action, "ventHeat");
            internal readonly Func<object, int, int, float> heat = HeatReader();

            internal object State(object driver, int side) => arms == null ? gun(driver) : arms(driver)[side];
            internal int Active(object pose) => heated != null ? heated(pose) : single(pose) ? 1 : 0;

            private static Func<object, int, int, float> HeatReader()
            {
                var driver = Expression.Parameter(typeof(object));
                var side = Expression.Parameter(typeof(int));
                var tick = Expression.Parameter(typeof(int));
                var cab = Expression.Field(Expression.Convert(driver, Stock.Driver), Stock.Field(Stock.Driver, "Cab"));
                Expression value = Expression.Field(cab, Stock.Field(cab.Type, "heat"));
                if (Stock.Factory) value = Expression.ArrayIndex(value, side);
                var at = Expression.Call(value, Stock.Method(value.Type, "At"), tick);
                return Expression.Lambda<Func<object, int, int, float>>(at, driver, side, tick).Compile();
            }
        }

        internal void CaptureVent(object driver)
        {
            if (!Bridge.Supports("rotary")) return;
            try
            {
                var data = rotary ??= new Rotary();
                int now = Find.TickManager.TicksGame;
                for (int i = 0; i < (Stock.Factory ? 2 : 1); i++)
                {
                    var gun = data.State(driver, i);
                    if (data.ventTick(gun) != now) continue;
                    var at = origins.GetOrCreateValue(gun);
                    at.tick = now;
                    at.position = Point(Stock.Center(Stock.VehicleInput(driver)), data.tip(Stock.Pose(driver), i));
                }
            }
            catch (Exception e) { Bridge.Disable("rotary", e); }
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

        internal void Attached(object driver, object pose, Vector3 center)
        {
            var input = Stock.VehicleInput(driver);
            var vehicle = Stock.Vehicle(input);
            if (!vehicle.Spawned || vehicle.Position.Fogged(vehicle.Map) || !Api.FloorShown(center)) return;
            int tick = Find.TickManager.TicksGame;
            if (Bridge.Supports("lights"))
            {
                try
                {
                    byte state = (lamps ??= LampReader())(pose, vehicle);
                    var joints = Stock.Bones(pose);
                    if ((state & 1) != 0) Lenses(in joints[1], center, true, false);
                    if ((state & 2) != 0) Lenses(in joints[0], center, false, (state & 4) != 0);
                }
                catch (Exception e) { Bridge.Disable("lights", e); }
            }
            if (Bridge.Supports("rotary"))
            {
                try
                {
                    var data = rotary ??= new Rotary();
                    int hot = data.Active(pose) & ~Stock.Damage(pose);
                    for (int i = 0; i < (Stock.Factory ? 2 : 1); i++)
                    {
                        if ((hot & (1 << i)) != 0)
                            Heat(Point(center, data.barrel(pose, i)), Point(center, data.tip(pose, i)), data.heat(driver, i, tick));
                        var gun = data.State(driver, i);
                        int vent = data.ventTick(gun);
                        if (vent >= 0 && (uint)(tick - vent) < 75 && origins.TryGetValue(gun, out var source) &&
                            source.tick == vent && Visible(vehicle.Map, source.position))
                            Vent(source.position, tick - vent, data.ventHeat(gun));
                    }
                }
                catch (Exception e) { Bridge.Disable("rotary", e); }
            }
            if (Stock.Factory) FactoryEffects(driver, pose, center, tick);
            if (!Bridge.Supports("damage")) return;
            try
            {
                var art = damageArt ??= new DamageArt();
                int broken = art.failed(input), sparks = art.worn(pose);
                if ((broken | sparks) == 0) return;
                for (int slot = 0; slot < Sites.Length; slot++)
                {
                    var (mask, pitch) = Sites[slot];
                    bool burn = (broken & mask) != 0;
                    if (!burn && (slot > 3 || (sparks & mask) == 0)) continue;
                    var pos = Point(center, art.wound(pose, slot));
                    if (burn) Burn(art, pos, art.phase(tick, vehicle.thingIDNumber, slot), pitch);
                    int arc = art.spark(tick, vehicle.thingIDNumber, slot, burn);
                    if (arc >= 0) Shower(pos, arc);
                }
            }
            catch (Exception e) { Bridge.Disable("damage", e); }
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

        private void Heat(Vector3 a, Vector3 b, float amount)
        {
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

        // The rotary masks (4 and factory 9) use the spindle path above.
        private static readonly (int mask, float pitch)[] Sites =
            { (1,.026f), (2,.026f), (4,.024f), (8,.024f), (0,0), (4,.021f), (8,.021f), (16,.020f), (32,.018f) };

        private void Burn(DamageArt art, Vector3 source, int index, float pitch)
        {
            if (art.fire[index] == null)
            {
                var tex = new Texture2D(64, 80, TextureFormat.RGBA32, false, false)
                    { name = "PatriotIsoRimFlame", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixelData(art.flame(index), 0, 0);
                tex.Apply(false, true);
                art.fire[index] = Surface(tex);
            }
            var up = Vector3.Lerp(Vector3.up, cards.Up, .75f).normalized;
            var basePoint = source - cards.Look * .045f;
            cards.Stamp(art.fire[index], basePoint + up * (pitch * 31), up, pitch * 64, pitch * 80, Color.white, 1);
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
