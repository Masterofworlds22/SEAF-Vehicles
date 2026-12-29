using System;
using System.Collections;
using UnityEngine;
using Verse;
using V = System.Numerics.Vector3;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        // Both stock backends already hide their managed projectile sprites.
        // Read the shots they actually emitted. Never advance them, acquire
        // targets, change a trajectory or spend ammunition while drawing.
        private static readonly Type Shot = Stock.TypeOf("Scene+Shot");
        private readonly Func<object, IDictionary> shots = Stock.Read<IDictionary>(Stock.Scene, "flights");
        private readonly Func<object, int> fired = Stock.Read<int>(Shot, "tick");
        private readonly Func<object, int> end = Stock.Read<int>(Shot, "end");
        private readonly Func<object, int> arm = Stock.Read<int>(Shot, "arm");
        private readonly Func<object, object> shooter = Stock.Read<object>(Shot, "source");
        private readonly Func<object, Thing> actor = Stock.Read<Thing>(Shot, "actor");
        private readonly Func<object, Vector3> exact = Stock.Property<Vector3>(Stock.Field(Shot, "actor").FieldType, "ExactPosition");
        private readonly Func<object, Vector3> dest = Stock.Read<Vector3>(Shot, "dest");
        private readonly Func<object, Vector3> ground = Stock.Read<Vector3>(Shot, "ground");
        private readonly Func<object, Vector3> screen = Stock.Read<Vector3>(Shot, "screen");
        private readonly Func<object, Vector3> contact = Stock.Read<Vector3>(Shot, "point");
        private readonly Func<object, V> vent = Stock.Property<V>(Stock.Stride, "Vent");
        private readonly Func<object, V> signal = Stock.Property<V>(Stock.Stride, "SignalExit");
        private readonly Func<object, int> launched = Stock.Read<int>(Stock.Scene, "launchTick");
        private readonly Func<object, object> caller = Stock.Read<object>(Stock.TypeOf("Launcher"), "driver");
        private readonly Func<object, IntVec3> drop = Stock.Read<IntVec3>(Stock.Scene, "Drop");
        private readonly Action<CellRect, Color> wind = Stock.Method(Stock.Scene, "Wind").CreateDelegate<Action<CellRect, Color>>();
        private readonly float rise = (float)Stock.Field(Stock.Stride, "Rise").GetRawConstantValue();

        internal void CaptureRocket(Thing projectile)
        {
            var shot = shots(null)[projectile.thingIDNumber];
            if (shot == null) return;
            var driver = shooter(shot);
            var pose = Stock.Pose(driver);
            var release = origins.GetOrCreateValue(shot);
            release.position = Point(Stock.Center(Stock.VehicleInput(driver)), vent(pose));
            release.axis = Axis(Stock.Rays(pose)[1]);
        }

        internal void Weapons()
        {
            var map = Find.CurrentMap;
            var view = Find.CameraDriver.CurrentViewRect.ExpandedBy(5);
            wind(view, SuperDestroyer.SDMapLighting.AmbientTintFor(map)); // footprints, breaches and contact dust
            int tick = Find.TickManager.TicksGame;
            var active = shots(null);
            if (active.Count > 0)
                foreach (object shot in active.Values) DrawShot(shot, tick, view);
            int begin = launched(null);
            int age = tick - begin;
            if (begin >= 0 && (uint)age < 28 && caller(null) is object driver)
            {
                var center = Stock.Center(Stock.VehicleInput(driver));
                var p = Point(center, signal(Stock.Pose(driver)));
                var axis = ((drop(null).ToVector3Shifted() - center).Yto0().normalized + .82f * Vector3.up).normalized;
                if (age < 4) Flare(p, axis, 1.05f - .12f * age, true);
                cards.Stamp(cards.smoke, p + Vector3.up * (.022f * age), cards.Up, .4f + .03f * age,
                    .6f + .025f * age, Color.white, .35f * (1 - age / 28f));
            }
        }

        private void DrawShot(object shot, int now, CellRect view)
        {
            int side = arm(shot), age = now - fired(shot);
            bool rocket = side == 1;
            var from = ground(shot).Yto0();
            // The release frame stores the muzzle twice, once as a ground
            // point and once as a stock sprite point. Only elevation differs.
            from.y = (screen(shot).z - from.z) / rise;
            if (age < (rocket ? 17 : 2) && view.Contains(from.ToIntVec3()))
            {
                var source = shooter(shot);
                var pose = Stock.Pose(source);
                var center = Stock.Center(Stock.VehicleInput(source));
                var forward = Axis(Stock.Rays(pose)[side]);
                if (age < (rocket ? 4 : 2))
                    Flare(Point(center, Stock.Muzzles(pose)[side]), forward,
                        (rocket ? 1.54f : 1.06f) * (1 - .18f * age), false);
                if (rocket && origins.TryGetValue(shot, out var release))
                {
                    forward = release.axis;
                    var p = release.position - forward * (.56f + .064f * age);
                    cards.Stamp(cards.haze, p, -forward, .68f + age * .035f, 1.09f + age * .1f,
                        new Color(.86f, .76f, .65f), .48f * (1 - age / 17f));
                    if (age < 6) Flare(p, -forward, 1.5f - age * .18f, false);
                }
            }
            int hit = end(shot);
            if (hit >= 0)
            {
                if (!rocket && now - hit < 4)
                    cards.Halo(contact(shot).WithY(.25f), .53f, Gold, .63f - .16f * (now - hit));
                return;
            }
            var projectile = actor(shot);
            if (!projectile.Spawned) return;
            var p0 = exact(projectile).Yto0();
            if (!view.Contains(p0.ToIntVec3())) return;
            var travel = (dest(shot) - from).Yto0();
            var fraction = Mathf.Clamp01(Vector3.Dot(p0 - from, travel) / Mathf.Max(.001f, travel.sqrMagnitude));
            p0.y = Mathf.Lerp(from.y, .225f, fraction);
            var delta = p0 - from;
            float length = delta.magnitude;
            if (length < .02f) return;
            var direction = delta / length;
            if (!rocket)
            {
                var streak = direction * Mathf.Min(length, .98f);
                cards.Line(p0 - streak, p0, .045f, Ember, .73f);
                cards.Line(p0 - .66f * streak, p0, .026f, new Color(1, .91f, .53f), .97f);
                return;
            }
            var tail = p0 - direction * .22f;
            cards.Line(tail, p0 + direction * .19f, .14f, new Color(.32f, .33f, .35f), 1);
            cards.Line(p0 + direction * .13f, p0 + direction * .24f, .097f, Ember, 1);
            cards.Stamp(cards.flame, tail - direction * .42f, -direction, .53f, 1.24f, Gold, .95f);
            cards.Halo(tail, .91f, Ember, 1.15f);
            for (int i = 1; i <= 8 && i * .37f < length; i++)
            {
                float radius = .22f + .074f * i;
                var pos = tail - direction * (.37f * i) + Vector3.up * (.022f * i);
                cards.Stamp(cards.smoke, pos, cards.Up, radius, radius, Color.white, .43f - .046f * i);
            }
        }

        private void Flare(Vector3 p, Vector3 axis, float size, bool beacon)
        {
            Color color = beacon ? new Color(.28f, .83f, 1) : Gold;
            var start = p + axis * (.045f * size);
            var flare = axis * (.49f * size);
            cards.Halo(start + flare * .38f, size * 1.23f, color, .85f);
            cards.Line(start, start + flare, .106f * size, color, .97f);
            cards.Line(start, start + flare * .76f, .052f * size, Color.white, 1);
        }
    }
}
