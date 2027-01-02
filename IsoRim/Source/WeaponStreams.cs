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
        // These members exist only on the factory build. Bind the two
        // optional systems separately so either can use its stock draw.
        private sealed class Roof
        {
            internal readonly Func<object, V> tip = Stock.Property<V>(Stock.Stride, "RoofTip");
            internal readonly Func<object, V> bore = Stock.Property<V>(Stock.Stride, "RoofBore");
        }

        private Roof roof;
        private void RoofFlare(object pose, Vector3 center, ref Vector3 p, ref Vector3 forward)
        {
            if (!Bridge.Supports("roof flash")) return;
            try
            {
                var r = roof ??= new Roof();
                p = Point(center, r.tip(pose));
                forward = Axis(r.bore(pose));
            }
            catch (Exception e) { Bridge.Disable("roof flash", e); }
        }

        private sealed class Beams
        {
            private static readonly Type Ray = Stock.TypeOf("LaserTrace");
            internal readonly Func<object, object[]> arms = Stock.Path<object[]>(Stock.Driver, "Fire", "arms");
            internal readonly Func<object, object> beam = Stock.Read<object>(Stock.TypeOf("ArmAction"), "beam");
            internal readonly Func<object, object> roofRay = Stock.Path<object>(Stock.Driver, "Roof", "ray");
            internal readonly Func<object, bool> enabled = Stock.Path<bool>(Stock.Driver, "Fire", "orders", "roofEnabled");
            internal readonly Func<object, int, bool> lit = Stock.WithTick<bool>(Ray, "Lit");
            internal readonly Func<object, int> tick = Stock.Read<int>(Ray, "tick");
            internal readonly Func<object, Thing> struck = Stock.Read<Thing>(Ray, "struck");
            internal readonly Func<object, Vector3> contact = Stock.Read<Vector3>(Ray, "contact");
            internal readonly Func<object, int, int> kind = Stock.Bind<Func<object, int, int>>(Stock.Input, "Kind");
            internal readonly Func<object, int, bool> working = Stock.WithTick<bool>(Stock.Input, "Working");
            internal readonly Func<object, int> installed = Stock.Property<int>(Stock.Stride, "Roof");
            internal readonly int armLaser = Stock.Number(Stock.TypeOf("ArmWeapon"), "GatlingLaser");
            internal readonly int roofLaser = Stock.Number(Stock.TypeOf("Walker.RoofKit"), "Laser");
        }

        private sealed class Jets
        {
            private static readonly Type Trail = Stock.TypeOf("JetTrail"), Pulse = Stock.TypeOf("JetTrail+Pulse");
            internal readonly Func<object, object> roofStream = Stock.Path<object>(Stock.Driver, "Roof", "jet");
            internal readonly Func<object, int, bool> working = Stock.WithTick<bool>(Stock.Input, "Working");
            internal readonly Func<object, int, int> kind = Stock.Bind<Func<object, int, int>>(Stock.Input, "Kind");
            internal readonly Func<object, int> installed = Stock.Property<int>(Stock.Stride, "Roof");
            internal readonly int torch = Stock.Number(Stock.TypeOf("ArmWeapon"), "Torch");
            internal readonly int flamer = Stock.Number(Stock.TypeOf("Walker.RoofKit"), "Flamer");
            internal readonly int period = Stock.Number(Stock.TypeOf("SealedTank"), "JetPeriod");
            internal readonly Func<object, object[]> hands;
            internal readonly Func<object, object> left;
            internal readonly Func<object, int, bool> open = Stock.WithTick<bool>(Trail, "Open");
            internal readonly Func<object, int> last = Stock.Read<int>(Trail, "last"), latest = Stock.Read<int>(Trail, "latest");
            internal readonly Func<object, object[]> packets = Stock.Read<object[]>(Trail, "shots");
            internal readonly Func<object, Vector3[]> path = Stock.Read<Vector3[]>(Pulse, "path");
            internal readonly Func<object, float[]> travel = Stock.Read<float[]>(Pulse, "travel");
            internal readonly Func<object, int[]> stamps = Stock.Read<int[]>(Pulse, "tick");
            internal readonly Func<object, Vector3> offset = Stock.Read<Vector3>(Pulse, "offset");
            internal readonly Func<object, float> limit = Stock.Read<float>(Pulse, "limit");
            internal readonly Func<object, int> head = Stock.Read<int>(Pulse, "head"), count = Stock.Read<int>(Pulse, "count"),
                birth = Stock.Read<int>(Pulse, "birth"), burst = Stock.Read<int>(Pulse, "burst"), id = Stock.Read<int>(Pulse, "id");
            private readonly Func<object, Material[]> lobes = Stock.Read<Material[]>(Stock.Scene, "lobes");
            private readonly Func<object, Material[]> tongues = Stock.Read<Material[]>(Stock.Scene, "tongues");
            private readonly Action prepare = Stock.Method(Stock.Scene, "JetMaterials").CreateDelegate<Action>();
            internal Material[] outer, inner;

            internal Jets()
            {
                if (HarmonyLib.AccessTools.Field(Stock.Driver, "armJets") != null)
                    hands = Stock.Read<object[]>(Stock.Driver, "armJets");
                else left = Stock.Read<object>(Stock.Driver, "armJet");
            }

            internal void Materials()
            {
                if (outer != null) return;
                if (lobes(null) == null) prepare();
                outer = lobes(null);
                inner = tongues(null);
            }
        }

        private Func<object, IDictionary> fleet;
        private Beams beams;
        private Jets jets;
        private Action<float, float, CellRect> flatBeams;
        private Action<float, CellRect> flatJets;

        private void Streams(Map map, int now, CellRect view)
        {
            var all = (fleet ??= Stock.Read<IDictionary>(Stock.Scene, "fleet"))(null);
            bool laser = Bridge.Supports("beam"), flame = Bridge.Supports("jet");
            foreach (object driver in all.Values)
            {
                var input = Stock.VehicleInput(driver);
                var source = Stock.Vehicle(input);
                if (!source.Spawned || source.Map != map || source.Position.Fogged(map)) continue;
                var pose = Stock.Pose(driver);
                var center = Stock.Center(input);
                if (laser)
                {
                    try { DrawBeams(beams ??= new Beams(), driver, pose, center, now, view, map); }
                    catch (Exception e) { laser = false; Bridge.Disable("beam", e); }
                }
                if (flame && view.ExpandedBy(11).Contains(source.Position))
                {
                    try { DrawJets(jets ??= new Jets(), driver, pose, center, now, view, map); }
                    catch (Exception e) { flame = false; Bridge.Disable("jet", e); }
                }
            }
            float y = AltitudeLayer.Pawn.AltitudeFor() + .008f;
            if (!laser && Bridge.Supports("flat beam"))
            {
                try
                {
                    flatBeams ??= Stock.Method(Stock.Scene, "DrawLasers").CreateDelegate<Action<float, float, CellRect>>();
                    flatBeams(y, Find.CameraDriver.RootSize / 450f, view);
                }
                catch (Exception e) { Bridge.Disable("flat beam", e); }
            }
            if (!flame && Bridge.Supports("flat jet"))
            {
                try
                {
                    flatJets ??= Stock.Method(Stock.Scene, "DrawJets").CreateDelegate<Action<float, CellRect>>();
                    flatJets(y, view);
                }
                catch (Exception e) { Bridge.Disable("flat jet", e); }
            }
        }

        private void DrawBeams(Beams data, object driver, object pose, Vector3 center, int now, CellRect view, Map map)
        {
            var input = Stock.VehicleInput(driver);
            var actions = data.arms(driver);
            for (int side = 0; side < 2; side++)
            {
                var ray = data.beam(actions[side]);
                if (ray == null || !data.lit(ray, now) || now - data.tick(ray) >= 3 ||
                    !data.working(input, side) || data.kind(input, side) != data.armLaser) continue;
                Beam(data, ray, Point(center, Stock.Muzzles(pose)[side]), now, view, map);
            }
            var top = data.roofRay(driver);
            if (top != null && data.lit(top, now) && data.installed(pose) == data.roofLaser && data.enabled(driver))
                Beam(data, top, Point(center, (roof ??= new Roof()).tip(pose)), now, view, map);
        }

        private void Beam(Beams data, object ray, Vector3 a, int now, CellRect view, Map map)
        {
            // The native trace already resolved cover, shields and pawns.
            // Only a hit on a live moving pawn follows it on subsequent frames.
            var hit = data.struck(ray);
            var b = hit is Pawn pawn && pawn.Spawned && pawn.Map == map ?
                pawn.DrawPos.WithY(.225f) : data.contact(ray).WithY(.225f);
            if (!Visible(map, a) || !Visible(map, b) || (b - a).sqrMagnitude < .0025f ||
                !(view.Contains(a.ToIntVec3()) || view.ExpandedBy(48).Contains(b.ToIntVec3()))) return;
            cards.Line(a, b, .115f, Ember, .36f);
            cards.Line(a, b, .063f, Gold, .89f);
            cards.Line(a, b, .027f, new Color(1, 1, .8f), 1f);
            cards.Halo(a, .40f, Gold, .82f);
            int age = now - data.tick(ray);
            cards.Halo(b, .67f - .04f * age, Gold, .81f);
            if (hit == null) return;
            for (int i = 0; i < 4; i++)
            {
                float phase = (age + i * 2) % 6;
                float angle = 2.4f * i + (now - phase) * .19f;
                var dir = new Vector3(Mathf.Sin(angle), .52f, Mathf.Cos(angle));
                var tip = b + dir * (.105f + phase * .046f);
                cards.Line(tip - dir * .09f, tip, .025f, Gold, 1);
            }
        }

        private void DrawJets(Jets data, object driver, object pose, Vector3 center, int now, CellRect view, Map map)
        {
            var stream = data.roofStream(driver);
            if (stream != null && now - data.last(stream) <= 48)
                Jet(data, stream, data.installed(pose) == data.flamer, Point(center, (roof ??= new Roof()).tip(pose)), now, view, map);
            var input = Stock.VehicleInput(driver);
            var hands = data.hands?.Invoke(driver);
            for (int i = hands == null ? 1 : 0; i < 2; i++)
            {
                stream = hands == null ? data.left(driver) : hands[i];
                if (stream == null || now - data.last(stream) > 48) continue;
                bool fitted = data.kind(input, i) == data.torch && data.working(input, i);
                Jet(data, stream, fitted, Point(center, Stock.Muzzles(pose)[i]), now, view, map);
            }
        }

        // JetTrail stores the flat projection. Reverse its interpolated
        // release offset per sample. Old packets stay at their true world
        // positions when the walker or nozzle has since changed direction.
        private Vector3 Sample(Jets data, object pulse, int index)
        {
            var p = data.path(pulse)[index];
            float fraction = data.travel(pulse)[index] / Mathf.Max(.001f, data.limit(pulse));
            var offset = Vector3.Lerp(data.offset(pulse), Vector3.forward * (.225f * rise), fraction);
            return (p - offset).WithY(offset.z / rise);
        }

        private void Jet(Jets data, object stream, bool fitted, Vector3 nozzle, int now, CellRect view, Map map)
        {
            data.Materials();
            bool open = fitted && data.open(stream, now) && Visible(map, nozzle);
            var packets = data.packets(stream);
            int latest = data.latest(stream);
            if (open) cards.Halo(nozzle, .56f, Gold, .84f);
            for (int i = 0; i < packets.Length; i++)
            {
                var pulse = packets[i];
                if (pulse == null || data.count(pulse) < 2) continue;
                int head = data.head(pulse), age = now - data.stamps(pulse)[head];
                if ((uint)age > 14) continue;
                var end = Sample(data, pulse, head);
                if (!view.Contains(end.ToIntVec3()) || !Visible(map, end)) continue;
                int life = now - data.birth(pulse);
                float curl = Mathf.Sin(data.id(pulse) % 839 * 1.819f + .31f * life);
                float size = .37f + .72f * Mathf.Clamp01(data.travel(pulse)[head] / 6.5f);
                if (age > 0)
                {
                    var mist = end + new Vector3(.14f * curl, age * .079f, 0);
                    var width = .66f + .077f * age;
                    cards.Stamp(cards.smoke, mist, cards.Up, width, width, new Color(.32f, .27f, .24f),
                        .56f * (1 - Smooth(age / 14f)));
                }
                if (age >= 8) continue;
                int j = (i + 1) % packets.Length;
                var next = packets[j];
                bool joined = next != null && data.burst(pulse) == data.burst(next) &&
                    data.birth(next) - data.birth(pulse) == data.period;
                bool feed = open && (i == latest || (joined && j == latest && data.count(next) < 2));
                int depth = Mathf.Min(data.count(pulse) - 1, Mathf.Min(4, 7 - age));
                int length = data.path(pulse).Length;
                var start = feed ? nozzle : joined ? Sample(data, next, data.head(next)) :
                    Sample(data, pulse, (head + length - depth) % length);
                var advance = (end - Sample(data, pulse, (head + length - 1) % length)).normalized;
                if (!feed && joined && Vector3.Dot(end - start, advance) < .12f) start = end - advance * .12f;
                float fade = 1 - age / 8f;
                var line = end - start;
                var axis = line.sqrMagnitude > .001f ? line.normalized : Vector3.up;
                var side = Vector3.Cross(axis, cards.Look).normalized;
                int frame = (int)((uint)(data.id(pulse) + life / 3) % (uint)data.outer.Length);
                var middle = (start + end) * .5f;
                float span = line.magnitude + .74f * size;
                cards.Stamp(data.outer[frame], middle, axis, size, span, Color.white, fade);
                cards.Stamp(data.inner[frame], middle, axis, size * .56f, span * .94f, Color.white, fade);
                var roll = end + (Vector3.up * .19f + side * (.15f * curl)) * size;
                cards.Stamp(data.outer[(frame + 1) % data.outer.Length], roll, cards.Up, size * .91f, size, Color.white, fade * .82f);
                cards.Halo(end, size * 1.32f, Ember, .57f * fade);
            }
        }
    }
}
