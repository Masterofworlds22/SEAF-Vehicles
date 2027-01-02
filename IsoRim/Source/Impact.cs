using System;
using UnityEngine;
using Verse;
using SuperDestroyer;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        private static class Breakage
        {
            private static readonly Type Burst = Stock.TypeOf("PartBreak");
            internal static readonly Func<object, int> seed = Stock.Read<int>(Burst, "seed");
            internal static readonly Func<object, Vector3> projected = Stock.Read<Vector3>(Burst, "point");
            internal static readonly Func<object, Vector3> outward = Stock.Read<Vector3>(Burst, "axis");
            internal static readonly Func<object, float> lift = Stock.Read<float>(Burst, "rise");
            internal static readonly Func<object, byte> loss = Stock.Read<byte>(Burst, "part");
        }

        private static class Landing
        {
            private static readonly Type Contact = Stock.TypeOf("GroundImpact");
            internal static readonly Func<object, int> landed = Stock.Read<int>(Contact, "tick");
            internal static readonly Func<object, int> delivery = Stock.Read<int>(Contact, "id");
            internal static readonly Func<object, IntVec3> site = Stock.Read<IntVec3>(Contact, "cell");
        }

        // Keep the SD ground mark and pressure ring. Only lift short-lived
        // dust and chips at the outside of the footprint.
        internal void Touchdown(Map map, object impact)
        {
            int age = SDService.Tick - Landing.landed(impact);
            if ((uint)age >= 49) return;
            var cell = Landing.site(impact);
            if (!cell.InBounds(map) || cell.Fogged(map) ||
                !Find.CameraDriver.CurrentViewRect.ExpandedBy(5).Contains(cell)) return;
            var center = cell.ToVector3Shifted();
            int id = Landing.delivery(impact);
            var dust = new Color(.73f, .64f, .52f) * Color.Lerp(SDMapLighting.AmbientTintFor(map), Color.white, .35f);
            for (int i = 0; i < 14; i++)
            {
                float k = grain(unchecked(id + 117 * i));
                float u = (age + .5f) / (33 + 16 * k);
                if (u >= 1) continue;
                var dir = Radial((i + .54f * k) * .4488f);
                var p = center + dir * (.77f + (2.14f + 1.42f * k) * u * (2 - u));
                float width = .47f + u * (1.41f + .83f * k);
                cards.Stamp(cards.ash, p + Vector3.up * (.15f * width), cards.Up, width, width * .62f,
                    dust, .66f * (1 - Smooth(u)));
                float t = u * 1.56f;
                if (t >= 1) continue;
                var chip = p + dir * (.5f + t) + Vector3.up * (.04f + (2.2f + k) * t * (1 - t));
                cards.Stamp(cards.chip, chip, Vector3.Lerp(dir, Vector3.up, t), .092f, .15f,
                    dust * .6f, 1 - Smooth(t));
            }
        }

        // The stock queue already limits burst count, duration and visibility.
        // Undo the 2D projection once per burst. All of its fragments then
        // share a world-space anchor, even if the suit turns or walks away.
        internal void Shatter(object burst, int age)
        {
            if ((uint)age >= 46) return;
            var p = Breakage.projected(burst);
            float height = Breakage.lift(burst);
            p.z -= height;
            p.y = height / rise;
            var normal = Breakage.outward(burst);
            float scale = Breakage.loss(burst) >= 16 ? 1.2f : 1f;
            float spin = (Breakage.seed(burst) & 1023) * .006136f;
            float t = age + .5f;
            if (age < 11)
            {
                float power = 1 - t * t / 121;
                float size = (.62f + 1.17f * Smooth(t / 4.2f)) * scale;
                cards.Halo(p, size * 1.85f, Ember, power * 1.55f);
                cards.Halo(p, size, Gold, power * power * 2.2f);
                cards.Stamp(cards.flame, p, cards.Up, size, size, Color.white, power);
            }
            for (int i = 0; i < 21; i++)
            {
                float angle = spin + i * 2.39996f;
                float k = .5f + .5f * Mathf.Sin(3.41f * angle);
                var ray = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) + normal * .68f;
                if (i < 6)
                {
                    float a = t / (29 + 17 * k);
                    if (a < 1)
                    {
                        float width = scale * (.38f + a * (1.5f + k));
                        var center = p + ray * (scale * a * (2 - a)) + Vector3.up * (a * (.48f + .48f * k));
                        cards.Stamp(cards.smoke, center, cards.Up, width, width,
                            new Color(.39f, .37f, .35f), .83f * (1 - Smooth(a)));
                    }
                }
                bool spark = i < 15;
                float u = t / (spark ? 12 + 11 * k : 23 + 9 * k);
                if (u >= 1) continue;
                ray *= scale * (1.1f + k);
                float energy = .78f + 2.2f * k;
                var position = p + ray * (u * (2 - u)) + Vector3.up * (energy * u * (1 - u) - p.y * u * u);
                float fade = 1 - Smooth((u - .53f) / .47f);
                if (spark)
                {
                    var v = ray * (2 - 2 * u) + Vector3.up * (energy * (1 - 2 * u) - 2 * p.y * u);
                    float length = Mathf.Clamp(v.magnitude * .15f, .12f, .62f) * (1 - .38f * u);
                    cards.Stamp(cards.spark, position, v, .100f, length, new Color(1, .41f, .045f), fade);
                    cards.Stamp(cards.spark, position, v, .048f, length * .84f, new Color(1, .97f, .68f), fade);
                }
                else
                {
                    var axis = (ray.normalized * Mathf.Sin(t * .38f) + Vector3.up * Mathf.Cos(t * .38f)).normalized;
                    cards.Stamp(cards.chip, position, axis, .113f, .14f + k * .14f,
                        new Color(.26f, .28f, .31f), fade);
                }
            }
        }
    }
}
