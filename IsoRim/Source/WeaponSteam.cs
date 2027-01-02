using System;
using System.Linq.Expressions;
using UnityEngine;
using Verse;
using V = System.Numerics.Vector3;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        private SteamData steam;
        private readonly record struct Puff(Vector3 origin, Vector3 velocity, int birth, float size,
            float alpha, float height, float rise);

        private sealed class SteamData
        {
            private static readonly Type Arm = Stock.TypeOf("Walker.ArmRig"), Cloud = Stock.TypeOf("VentCloud");
            internal readonly Func<object, object[]> mounts = Stock.Read<object[]>(Stock.Stride, "Arms");
            internal readonly Func<object, object[]> actions = Stock.Path<object[]>(Stock.Driver, "Fire", "arms");
            internal readonly Func<object, object> cloud = Stock.Read<object>(Stock.TypeOf("ArmAction"), "steam");
            internal readonly Func<object, int> end = Stock.Read<int>(Cloud, "end");
            internal readonly Func<object, Array> puffs = Stock.Read<Array>(Cloud, "puffs");
            internal readonly Func<object, int, Puff> read = PuffReader();
            internal readonly Func<object, int, float> opening = Stock.WithTick<float>(Arm, "Open");
            internal readonly Func<object, int> heat = ReadFrame("Heat"),
                lens = ReadFrame("Lens"), advance = ReadFrame("Advance");
            internal readonly Func<object, int, int> kind = Stock.Bind<Func<object, int, int>>(Stock.Input, "Kind");
            internal readonly int laser = Stock.Number(Stock.TypeOf("ArmWeapon"), "GatlingLaser");

            private static Func<object, int> ReadFrame(string name)
            {
                var arm = Expression.Parameter(typeof(object));
                var frame = Expression.Field(Expression.Convert(arm, Arm), Stock.Field(Arm, "frame"));
                return Expression.Lambda<Func<object, int>>(Expression.Property(frame, name), arm).Compile();
            }

            // VentCloud.Puff is a value type. Read its fields straight out
            // of the ring buffer without reflection boxing per particle.
            private static Func<object, int, Puff> PuffReader()
            {
                var array = Expression.Parameter(typeof(object));
                var index = Expression.Parameter(typeof(int));
                var item = Expression.ArrayIndex(Expression.Convert(array, Stock.Field(Cloud, "puffs").FieldType), index);
                var ctor = typeof(Puff).GetConstructors()[0];
                var args = Array.ConvertAll(ctor.GetParameters(), p => Expression.Field(item, Stock.Field(item.Type, p.Name)));
                return Expression.Lambda<Func<object, int, Puff>>(Expression.New(ctor, args), array, index).Compile();
            }
        }

        // The six lens faces sit on the rotating emitter, not on the socket.
        // Follow the live part matrix and pulse the advancing lens only.
        private void LensHeat(object arm, object pose, Vector3 center, SteamData data)
        {
            int age = data.advance(arm);
            float heat = Mathf.Clamp01(data.heat(arm) / 75f);
            float pulse = age <= 0 ? 0 : 1 - Smooth((age - 1) * .25f);
            if (heat <= 0 && pulse <= 0) return;
            int active = (6 - data.lens(arm)) % 6;
            for (int i = 0; i < 6; i++)
            {
                var m = Fittings.Part(arm, 20 + i, pose, false);
                var face = Axis(V.TransformNormal(V.UnitY, m));
                float facing = -Vector3.Dot(face, cards.Look);
                if (facing <= .025f) continue;
                float angle = i * MathF.PI / 3;
                var local = new V(.262f * MathF.Sin(angle), 1.908f, .262f * MathF.Cos(angle));
                var point = Point(center, V.Transform(local, m));
                var up = Axis(V.TransformNormal(V.UnitZ, m));
                float flash = i == active ? pulse : 0;
                cards.Stamp(cards.glow, point, up, .25f, .25f, Color.Lerp(Ember, Color.white, flash),
                    facing * (.39f * heat + .94f * flash), face);
            }
        }

        private void Steam(object driver, object pose, Vector3 center, int tick)
        {
            var data = steam ??= new SteamData();
            var input = Stock.VehicleInput(driver);
            var actions = data.actions(driver);
            for (int i = 0; i < 2; i++)
            {
                if ((Stock.Damage(pose) & (1 << i)) == 0 && data.kind(input, i) == data.laser)
                {
                    var arm = data.mounts(pose)[i];
                    LensHeat(arm, pose, center, data);
                    float heat = Smooth(data.heat(arm) / 23f);
                    if (heat > 0)
                    {
                        var joint = Stock.Bones(pose)[i + 2];
                        var face = Axis(V.TransformNormal(V.UnitX, joint));
                        float facing = -Vector3.Dot(face, cards.Look);
                        if (facing > .03f)
                        {
                            var up = Axis(V.TransformNormal(V.UnitZ, joint));
                            for (int flap = 0; flap < 3; flap++)
                            {
                                float open = data.opening(arm, flap);
                                if (open <= .02f) continue;
                                var vent = new V(1.908f, -.689f + .178f * flap, 2.656f);
                                var at = Point(center, V.Transform(vent, joint));
                                cards.Stamp(cards.glow, at, up, .16f, .39f, Ember, heat * open * facing, face);
                            }
                        }
                    }
                }
                // Already-released steam retains its world position even
                // when the arm changes direction or loses its heat sink.
                var cloud = data.cloud(actions[i]);
                if (cloud == null || data.end(cloud) <= tick) continue;
                var puffs = data.puffs(cloud);
                for (int j = 0; j < puffs.Length; j++)
                {
                    var puff = data.read(puffs, j);
                    float t = (tick - puff.birth) / 38f;
                    if (t < 0 || t >= 1 || puff.alpha <= 0) continue;
                    float progress = t * (1.8f - .8f * t);
                    float lift = .41f * progress + .65f * t * t;
                    float h = (puff.height + puff.rise * progress - Stock.Floor) * Stock.Unit();
                    var p = puff.origin + puff.velocity * progress;
                    p.z -= h * rise;
                    p.y = h + lift / rise;
                    if (!Visible(Find.CurrentMap, p)) continue;
                    float opacity = puff.alpha * Smooth((t + .02f) / .143f) * (1 - Smooth((t - .18f) / .82f));
                    float size = .108f + puff.size * t;
                    cards.Stamp(cards.smoke, p, cards.Up, size * .92f, size * 1.62f,
                        new Color(.86f, .88f, .91f), opacity);
                }
            }
        }
    }
}
