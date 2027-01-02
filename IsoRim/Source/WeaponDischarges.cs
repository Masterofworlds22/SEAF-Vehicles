using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using V = System.Numerics.Vector3;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        // Release positions stay fixed even after a turn, a new target,
        // an equipment change or a point-blank impact. Do not retain a
        // driver's map after the Patriot unregisters it.
        private struct Discharge
        {
            internal Vector3 origin, axis, lateral;
            internal int end, seed;
        }

        private sealed class Releases
        {
            internal readonly Discharge[] cannon = new Discharge[2];
            internal Discharge bash;
        }

        private readonly ConditionalWeakTable<object, Releases> releases = new();
        private Func<object, float> heading;

        internal void CaptureHeavy(object driver, int arm, int tick, int seed)
        {
            if ((uint)arm >= 2) return;
            var pose = Stock.Pose(driver);
            var center = Stock.Center(Stock.VehicleInput(driver));
            releases.GetOrCreateValue(driver).cannon[arm] = new Discharge
            {
                origin = Point(center, Stock.Muzzles(pose)[arm]),
                axis = Axis(Stock.Rays(pose)[arm]),
                lateral = Axis(V.TransformNormal(V.UnitX, Stock.Bones(pose)[2 + arm])),
                end = tick + 25, seed = seed
            };
        }

        // Respond only to the existing contact event. The factory rig
        // owns the lunge and the simulation determines all actual hits.
        internal void ShieldStrike(object driver)
        {
            var input = Stock.VehicleInput(driver);
            float angle = (heading ??= Stock.Property<float>(Stock.Stride, "ModelHeading"))(Stock.Pose(driver)) * Mathf.Deg2Rad;
            var forward = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            int tick = Find.TickManager.TicksGame;
            releases.GetOrCreateValue(driver).bash = new Discharge
            {
                origin = Stock.Center(input) + forward * 1.72f,
                axis = forward, lateral = Vector3.Cross(Vector3.up, forward),
                seed = unchecked(tick + Stock.Vehicle(input).thingIDNumber * 17), end = tick + 18
            };
        }

        private void FactoryEffects(object driver, object pose, Vector3 center, int now)
        {
            if (Bridge.Supports("laser vents"))
            {
                try { Steam(driver, pose, center, now); }
                catch (Exception e) { Bridge.Disable("laser vents", e); }
            }
            if (!releases.TryGetValue(driver, out var effects)) return;
            if (Bridge.Supports("cannon"))
            {
                try
                {
                    for (int i = 0; i < 2; i++)
                    {
                        ref var shot = ref effects.cannon[i];
                        int age = now - shot.end + 25;
                        if ((uint)age >= 25 || !Visible(Find.CurrentMap, shot.origin)) continue;
                        if (age < 8 && (Stock.Damage(pose) & (1 << i)) == 0)
                        {
                            float flash = Mathf.Exp(-age * age / 11f);
                            var muzzle = Point(center, Stock.Muzzles(pose)[i]);
                            if (Visible(Find.CurrentMap, muzzle))
                            {
                                Flare(muzzle, Axis(Stock.Rays(pose)[i]), 2.3f * flash, false);
                                cards.Halo(muzzle, 3.1f, Ember, .85f * flash);
                            }
                        }
                        float bloom = 1 - Mathf.Exp(-.188f * (age + 1));
                        float fade = 1 - Smooth(age / 25f);
                        var tint = Color.Lerp(new Color(.60f, .56f, .50f), Color.white, Mathf.Exp(-age * age / 31f));
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            var line = (shot.lateral * sign - shot.axis * .24f).normalized;
                            var at = shot.origin + line * (bloom * (1.06f + .1f * Mathf.Sin(shot.seed + sign))) +
                                Vector3.up * (.018f * age);
                            cards.Stamp(cards.haze, at, line, .7f + 1.24f * bloom, 1.95f * bloom, tint, .74f * fade);
                            cards.Stamp(cards.smoke, at, cards.Up, 1.26f * bloom, 1.43f * bloom, tint, .54f * fade);
                        }
                    }
                }
                catch (Exception e) { Bridge.Disable("cannon", e); }
            }
            var bash = effects.bash;
            if (!Bridge.Supports("bash") || now >= bash.end) return;
            try
            {
                float t = 1 - (bash.end - now) / 18f;
                float travel = t * (2 - t);
                for (int i = -3; i <= 3; i++)
                {
                    float k = Mathf.Cos(bash.seed + 39 * i);
                    var p = bash.origin + bash.lateral * (i * (.28f + .17f * travel)) +
                        bash.axis * ((1.04f - .055f * i * i + .13f * k) * travel) + Vector3.up * (.12f + .41f * t);
                    if (!Visible(Find.CurrentMap, p)) continue;
                    float size = (.38f + .52f * travel) * (1 + .18f * k);
                    cards.Stamp(cards.ash, p, cards.Up, size, .84f * size, new Color(.69f, .60f, .48f), .70f * (1 - Smooth(t)));
                    if (t < .7f)
                        cards.Stamp(cards.chip, p + Vector3.up * (1.6f * t * (.7f - t)), bash.axis, .08f, .13f,
                            new Color(.53f, .44f, .34f), 1 - t);
                }
            }
            catch (Exception e) { Bridge.Disable("bash", e); }
        }
    }
}
