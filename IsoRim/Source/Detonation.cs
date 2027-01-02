using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using RimWorld.Planet;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal static class Detonation
    {
        // Replace only the map projection inside Patriot's fuse label. Keep
        // the saved deadline, localized text, UI visibility and order intact.
        internal static IEnumerable<CodeInstruction> Label(IEnumerable<CodeInstruction> code)
        {
            var map = typeof(UI).GetMethod(nameof(UI.MapToUIPosition), new[] { typeof(Vector3) });
            var list = new List<CodeInstruction>(code);
            if (map == null || list.FindAll(i => i.Calls(map)).Count != 1)
            {
                Bridge.Disable("countdown", new MissingMethodException("Patriot's countdown projection changed"));
                return list;
            }
            list.Find(i => i.Calls(map)).operand = Stock.Method(typeof(Detonation), nameof(Project));
            return list;
        }

        private static Vector2 Project(Vector3 flat)
        {
            if (Bridge.Active && Bridge.Supports("countdown"))
            {
                try
                {
                    var pivot = (flat - 3.5f * Vector3.forward).WithY(4.34f);
                    var px = Api.WorldToScreen(pivot) / Prefs.UIScale;
                    return new Vector2(px.x, UI.screenHeight - px.y);
                }
                catch (Exception e) { Bridge.Disable("countdown", e); }
            }
            return UI.MapToUIPosition(flat);
        }

        // Only Patriot decides whether the optional CCE cloud is available.
        // Leave the ordinary explosion, camera shake and no-CCE flash untouched.
        internal static IEnumerable<CodeInstruction> Cloud(IEnumerable<CodeInstruction> instructions)
        {
            var hook = Stock.Method(typeof(Detonation), nameof(Present));
            var invoke = Stock.Optional("HellbombEffects+Renderer")?.GetMethod("Invoke",
                new[] { typeof(Map), typeof(IntVec3), typeof(int), typeof(int), typeof(float) });
            var list = new List<CodeInstruction>(instructions);
            if (invoke?.ReturnType != typeof(void) || list.FindAll(i => i.Calls(invoke)).Count != 1)
            {
                Bridge.Disable("cloud", new MissingMethodException("Patriot's cloud contract changed"));
                return list;
            }
            var site = list.Find(i => i.Calls(invoke));
            site.opcode = OpCodes.Call;
            site.operand = hook;
            return list;
        }

        private static Delegate source;
        private static Action<Map, IntVec3, int, int, float> flat;

        private static void Present(Delegate original, Map map, IntVec3 cell, int age, int seed, float radius)
        {
            if (Bridge.Active && Bridge.Supports("cloud"))
            {
                try
                {
                    if (map == null || map != Find.CurrentMap || !WorldRendererUtility.DrawingMap ||
                        !cell.InBounds(map) || cell.Fogged(map) || cell.y != 0 || (uint)age >= 272 ||
                        !float.IsFinite(radius) || radius <= 0f || radius > 50f) return;
                    Bridge.FX.Blast(cell.ToVector3Shifted(), age, seed, radius);
                    return;
                }
                catch (Exception e) { Bridge.Disable("cloud", e); }
            }
            if (!ReferenceEquals(source, original))
            {
                flat = original.Target == null
                    ? original.Method.CreateDelegate<Action<Map, IntVec3, int, int, float>>()
                    : original.Method.CreateDelegate<Action<Map, IntVec3, int, int, float>>(original.Target);
                source = original;
            }
            flat(map, cell, age, seed, radius);
        }
    }

    internal sealed partial class Effects
    {
        // Stateless variation preserves the paused and reloaded pose without consuming Rand.
        private static float grain(int seed)
        {
            uint x = unchecked((uint)seed);
            x ^= x >> 16; x = unchecked(x * 0x7feb352du);
            x ^= x >> 15; x = unchecked(x * 0x846ca68bu);
            x ^= x >> 16;
            return (x & 65535) / 65535f;
        }
        private static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        private static float Expand(float t) => 1 - Mathf.Exp(-Mathf.Max(0, t));

        // Presentation only. The Patriot map component owns the blast,
        // pressure damage, scorch mark, sound and aftermath lifetime.
        internal void Blast(Vector3 origin, float age, int id, float radius)
        {
            var p = origin.WithY(.08f);
            float bloom = 1 - Smooth(age / 19);
            float burn = 1 - Smooth((age - 8) / 65);
            var white = new Color(1f, .87f, .60f);
            var dark = new Color(.28f, .235f, .215f);
            var up = cards.Up;
            var right = Vector3.Cross(up, cards.Look);
            Vector3 Spin(float a) => up * Mathf.Cos(a) + right * Mathf.Sin(a);
            if (age < 116)
            {
                // Keep the pressure ring and ground illumination horizontal.
                // A camera-facing sheet here would bisect the terrain.
                float front = 2.27f * radius * (.06f + .94f * Expand(age * .088f));
                cards.Stamp(cards.shock, p, Vector3.forward, front, front, white,
                    .93f * (1 - Smooth((age - 14) / 28)), Vector3.up);
                cards.Stamp(cards.glow, p, Vector3.forward, 6 * radius, 6 * radius, white, .92f * bloom, Vector3.up);
                cards.Stamp(cards.glow, p + Vector3.up, up, 3.9f * radius, 1.3f, Color.white, 1.5f * bloom);
                cards.Stamp(cards.glow, p, Vector3.forward, 2.7f * radius, 2.7f * radius, Gold, .54f * burn, Vector3.up);
                for (int i = 0; i < 48; i++)
                {
                    int key = unchecked(id + 97 * i);
                    float u = grain(key + 1), t = age - 3 - 6 * grain(key + 2);
                    if (t < 0) continue;
                    float expansion = Expand(t * .058f);
                    var dir = Radial((i + .42f * grain(key + 3)) * .1309f);
                    float size = (2 + 5 * expansion + .011f * t) * (.68f + .45f * grain(key + 4));
                    var at = p + dir * (radius * (.71f + .21f * u) * expansion) + Vector3.up * (.15f * size);
                    float density = Smooth(t / 9) * (1 - Smooth((t - 19) / (50 + 34 * u)));
                    var tint = Color.Lerp(new Color(.48f, .42f, .35f), white, .62f * burn);
                    cards.Stamp(cards.ash, at, up, size, .72f * size, tint, .73f * density);
                }
            }

            float climb = Expand(age * .024f), spread = Expand(age * .048f);
            var column = new Vector3(age * .017f, 15 * climb + age * .023f, 0);
            for (int i = 0; i < 16; i++)
            {
                int key = unchecked(id + i * 431);
                float f = (i + .4f) / 16, phase = grain(key) * 6.28f + age * .021f;
                float size = (3.2f + 4.7f * grain(key + 1) + f * f * 3) * spread;
                var at = p + column * f + Radial(phase) * (1.85f * climb);
                float opacity = 1 - Smooth((age - 76 - 35 * f) / 139);
                cards.Stamp(cards.smoke, at, Spin(phase), size, size * 1.35f, dark, opacity * .92f);
                cards.Stamp(cards.coal, at, Spin(phase), size * .72f, size * 1.1f, white, burn * .74f);
            }

            var top = p + column;
            for (int i = 0; i < 34; i++)
            {
                int key = unchecked(id + 253 * i);
                float u = grain(key + 4), v = grain(key + 7);
                float turn = age * .026f + u * 6.28f;
                var dir = Radial(i * 2.39996f + .24f * u);
                float belt = i < 23 ? 1f : .43f;
                var roll = dir * (belt * (8.2f + age * .019f + Mathf.Sin(turn) * 1.15f) * spread);
                roll.y = (i < 23 ? 0 : 2.95f) * climb + Mathf.Cos(turn) * 1.35f;
                var at = top + roll;
                float size = (6 + 5.6f * v + age * .014f) * spread;
                float alpha = 1 - Smooth((age - 108 - 27 * u) / (98 + 36 * v));
                var shade = Color.Lerp(dark, new Color(.68f, .615f, .53f), .31f + .033f * roll.y + .4f * u);
                float hot = 1 - Smooth((age - 22 - 29 * u) / (39 + 42 * v));
                var axis = Spin(6.28f * v + age * (u - .5f) * .0305f);
                cards.Stamp(cards.smoke, at, axis, size * 1.27f, size, shade, alpha * .89f);
                cards.Stamp(cards.coal, at, axis, size * 1.13f, size * .93f, Color.white, hot * .86f);
                cards.Stamp(cards.flame, at - Vector3.up * (1.6f * climb), axis, size * .96f, size * .9f,
                    Color.white, hot * hot);
            }
            cards.Halo(top, Mathf.Min(34 * spread, 2 * top.y), Ember, burn * .71f);
            if (age > 106) return;
            for (int i = 0; i < 38; i++)
            {
                int key = unchecked(id + i * 811);
                float u = grain(key + 1), f = age / (52 + 52 * grain(key + 2));
                if (f > 1) continue;
                var at = p + Radial(i * 2.4f + grain(key)) * ((5 + 16 * u) * f) +
                    Vector3.up * ((22 + 35 * grain(key + 4)) * f * (1 - f));
                float size = .14f + u * .42f;
                cards.Stamp(cards.shard, at, Spin(i + age * .12f), size, size * 1.34f, dark, 1 - Smooth((f - .78f) * 5));
                cards.Halo(at, 2 * size, Gold, 1.2f * (1 - f));
            }
        }
    }
}
