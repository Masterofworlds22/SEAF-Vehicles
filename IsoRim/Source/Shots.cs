using System;
using System.Collections;
using IsoRim;
using UnityEngine;
using Verse;
using V = System.Numerics.Vector3;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        // Both combat backends hide the sprites of managed projectiles.
        // Consume the simulation's actual shots. Flak and roof rounds also
        // enter this collection, without going through Scene.Fired.
        private sealed class Projectiles
        {
            private static readonly Type Shot = Stock.TypeOf("Scene+Shot");
            internal readonly Func<object, IDictionary> shots = Stock.Read<IDictionary>(Stock.Scene, "flights");
            internal readonly Func<object, int> fired = Stock.Read<int>(Shot, "tick");
            internal readonly Func<object, int> end = Stock.Read<int>(Shot, "end");
            internal readonly Func<object, int> arm = Stock.Read<int>(Shot, "arm");
            internal readonly Func<object, object> shooter = Stock.Read<object>(Shot, "source");
            internal readonly Func<object, Thing> actor = Stock.Read<Thing>(Shot, "actor");
            internal readonly Func<object, Vector3> exact = Stock.Property<Vector3>(Stock.Field(Shot, "actor").FieldType, "ExactPosition");
            internal readonly Func<object, Vector3> dest = Stock.Read<Vector3>(Shot, "dest");
            internal readonly Func<object, Vector3> ground = Stock.Read<Vector3>(Shot, "ground");
            internal readonly Func<object, Vector3> screen = Stock.Read<Vector3>(Shot, "screen");
            internal readonly Func<object, Vector3> contact = Stock.Read<Vector3>(Shot, "point");
            internal readonly Func<object, bool> rocket = Stock.Factory ? Stock.Read<bool>(Shot, "rocket") : null;
            internal readonly Func<object, bool> heavy = Stock.Factory ? Stock.Read<bool>(Shot, "heavy") : null;
            internal readonly Action<CellRect, Color> wind = Stock.Method(Stock.Scene, "Wind").CreateDelegate<Action<CellRect, Color>>();
            internal bool IsRocket(object shot, int side) => rocket == null ? side == 1 : rocket(shot);
        }

        private sealed class LauncherData
        {
            internal readonly Func<object, V> signal = Stock.Property<V>(Stock.Stride, "SignalExit");
            internal readonly Func<object, int> launched = Stock.Read<int>(Stock.Scene, "launchTick");
            internal readonly Func<object, object> driver = Stock.Read<object>(Stock.TypeOf("Launcher"), "driver");
            internal readonly Func<object, IntVec3> drop = Stock.Read<IntVec3>(Stock.Scene, "Drop");
        }

        private static class Projection
        {
            internal static readonly float rise = (float)Stock.Field(Stock.Stride, "Rise").GetRawConstantValue();
        }
        private static float rise => Projection.rise;
        private LauncherData launcher;
        private Projectiles projectiles;
        private Func<object, int, V> vent;
        private Func<object, object> caller => (launcher ??= new LauncherData()).driver;
        private Func<object, V> signal => (launcher ??= new LauncherData()).signal;

        private static bool Visible(Map map, Vector3 p)
        {
            var cell = new IntVec3(Mathf.FloorToInt(p.x), 0, Mathf.FloorToInt(p.z));
            return map != null && cell.InBounds(map) && !cell.Fogged(map) && Api.FloorShown(p);
        }

        internal void CaptureRocket(Thing projectile)
        {
            if (!Bridge.Supports("backblast") || !Bridge.Supports("weapons")) return;
            try
            {
                var data = projectiles ??= new Projectiles();
                var shot = data.shots(null)[projectile.thingIDNumber];
                if (shot == null) return;
                int side = data.arm(shot);
                if ((uint)side >= 2 || !data.IsRocket(shot, side)) return;
                var driver = data.shooter(shot);
                var pose = Stock.Pose(driver);
                var release = origins.GetOrCreateValue(shot);
                var outlet = (vent ??= Socket("Vent"))(pose, side);
                release.position = Point(Stock.Center(Stock.VehicleInput(driver)), outlet);
                release.axis = Axis(Stock.Rays(pose)[side]);
            }
            catch (Exception e) { Bridge.Disable("backblast", e); }
        }

        internal void Weapons()
        {
            var map = Find.CurrentMap;
            var view = Find.CameraDriver.CurrentViewRect.ExpandedBy(5);
            var data = projectiles ??= new Projectiles();
            data.wind(view, SuperDestroyer.SDMapLighting.AmbientTintFor(map));
            int tick = Find.TickManager.TicksGame;
            var active = data.shots(null);
            if (active.Count > 0)
                foreach (object shot in active.Values) DrawShot(data, shot, tick, view, map);
            if (Stock.Factory) Streams(map, tick, view);
            if (!Bridge.Supports("launcher flash")) return;
            try
            {
                var reader = launcher ??= new LauncherData();
                int begin = reader.launched(null), age = tick - begin;
                if (begin < 0 || (uint)age >= 28 || reader.driver(null) is not object driver) return;
                var center = Stock.Center(Stock.VehicleInput(driver));
                var p = Point(center, reader.signal(Stock.Pose(driver)));
                if (!Visible(map, p)) return;
                var axis = ((reader.drop(null).ToVector3Shifted() - center).Yto0().normalized + .82f * Vector3.up).normalized;
                if (age < 4) Flare(p, axis, 1.05f - .12f * age, true);
                cards.Stamp(cards.smoke, p + Vector3.up * (.022f * age), cards.Up, .4f + .03f * age,
                    .6f + .025f * age, Color.white, .35f * (1 - age / 28f));
            }
            catch (Exception e) { Bridge.Disable("launcher flash", e); }
        }

        private void DrawShot(Projectiles data, object shot, int now, CellRect view, Map map)
        {
            int side = data.arm(shot), age = now - data.fired(shot);
            if (age < 0) return;
            bool rocket = data.IsRocket(shot, side);
            var from = data.ground(shot).Yto0();
            // Each release stores both the ground and flat sprite origin.
            // Their difference is the height projected onto the north axis.
            from.y = (data.screen(shot).z - from.z) / rise;
            if (age < (rocket ? 24 : 2) && view.Contains(from.ToIntVec3()))
            {
                // In the factory build "heavy" also suppresses duplicate
                // flashes on eleven of the twelve Breakthrough fragments.
                if (age < (rocket ? 4 : 2) && data.heavy?.Invoke(shot) != true)
                {
                    var driver = data.shooter(shot);
                    var input = Stock.VehicleInput(driver);
                    var source = Stock.Vehicle(input);
                    if (source.Spawned && source.Map == map && !source.Position.Fogged(map))
                    {
                        var pose = Stock.Pose(driver);
                        var center = Stock.Center(input);
                        Vector3 point, forward;
                        float size;
                        if ((uint)side < 2)
                        {
                            point = Point(center, Stock.Muzzles(pose)[side]);
                            forward = Axis(Stock.Rays(pose)[side]);
                            size = rocket ? 1.54f : 1.06f;
                        }
                        else
                        {
                            // Roof rounds have no arm index. Retain the exact
                            // recorded release if an optional roof reader fails.
                            point = from;
                            forward = (data.dest(shot).WithY(.225f) - from).normalized;
                            size = .72f;
                            RoofFlare(pose, center, ref point, ref forward);
                        }
                        if (Visible(map, point)) Flare(point, forward, size * (1 - .18f * age), false);
                    }
                }
                if (rocket && origins.TryGetValue(shot, out var release) && Visible(map, release.position))
                {
                    var p = release.position - release.axis * (.56f + .064f * age);
                    cards.Stamp(cards.haze, p, -release.axis, .68f + age * .035f, 1.09f + age * .1f,
                        new Color(.86f, .76f, .65f), .48f * (1 - age / 24f));
                    if (age < 6) Flare(p, -release.axis, 1.5f - age * .18f, false);
                }
            }
            int hit = data.end(shot);
            if (hit >= 0)
            {
                if (!rocket && (uint)(now - hit) < 4 && Visible(map, data.contact(shot)))
                    cards.Halo(data.contact(shot).WithY(.25f), .53f, Gold, .63f - .16f * (now - hit));
                return;
            }
            var projectile = data.actor(shot);
            if (!projectile.Spawned || projectile.Map != map) return;
            var p0 = data.exact(projectile).Yto0();
            if (!view.Contains(p0.ToIntVec3()) || !Visible(map, p0)) return;
            var travel = (data.dest(shot) - from).Yto0();
            var fraction = Mathf.Clamp01(Vector3.Dot(p0 - from, travel) / Mathf.Max(.001f, travel.sqrMagnitude));
            p0.y = Mathf.Lerp(from.y, .225f, fraction);
            var delta = p0 - from;
            float length = delta.magnitude;
            if (length < .02f) return;
            var direction = delta / length;
            if (!rocket)
            {
                var streak = direction * Mathf.Min(length, side >= 2 ? .78f : .98f);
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
