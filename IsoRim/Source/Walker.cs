using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;
using Matrix = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Walker
    {
        private readonly struct Section
        {
            internal readonly int joint;
            internal readonly byte mask;
            internal readonly bool torn;
            internal readonly ModelHandle handle;
            internal readonly Surface surface;
            internal Section(int joint, byte mask, bool torn, ModelHandle handle, Vector3[] vertices)
            {
                this.joint = joint; this.mask = mask; this.torn = torn; this.handle = handle;
                surface = new Surface(vertices);
            }
            internal bool Visible(byte damage) => ((damage & mask) != 0) == torn;
        }
        private readonly Section[] parts;

        private sealed class Batch
        {
            internal readonly List<Vector3> points = new();
            internal readonly List<Vector2> uv = new();
            internal readonly List<Color> colors = new();

            internal void Add(PaintAtlas atlas, int joint, byte detail, V a, V b, V c)
            {
                if (V.Cross(b - a, c - a).LengthSquared() < 1e-16f) return;
                // Swapping Z-up to Y-up changes handedness. Restore the face winding.
                var color = atlas.Chart(joint, detail, a, c, b, out var x, out var y, out var z);
                points.Add(new Vector3(a.X, a.Z, a.Y));
                points.Add(new Vector3(c.X, c.Z, c.Y));
                points.Add(new Vector3(b.X, b.Z, b.Y));
                uv.Add(x); uv.Add(y); uv.Add(z);
                colors.Add(color); colors.Add(color); colors.Add(color);
            }

            internal ModelHandle Create(Texture2D texture, Vector3[] positions)
            {
                var coords = uv.ToArray();
                for (int i = 0; i < coords.Length; i++)
                    coords[i] = new Vector2(coords[i].x / texture.width, coords[i].y / texture.height);
                return Api.CreateModel(new ModelData
                {
                    Positions = positions, Colours = colors.ToArray(), UVs = coords,
                    Material = new int[points.Count],
                    Materials = new[] { new ModelDataMaterial { Name = "Patriot", Texture = texture } }
                });
            }
        }

        internal Walker(object mesh)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var type = mesh.GetType();
            var vertices = (Array)Stock.Field(type, "Vertices").GetValue(mesh);
            var indices = (int[])Stock.Field(type, "Indices").GetValue(mesh);
            var sections = (Array)Stock.Field(type, "Sections").GetValue(mesh);
            var vt = vertices.GetType().GetElementType();
            var pos = Stock.Read<V>(vt, "P");
            var bone = Stock.Read<int>(vt, "Joint");
            var detail = Stock.Read<byte>(vt, "Detail");
            var st = sections.GetType().GetElementType();
            var from = Stock.Read<int>(st, "index");
            var until = Stock.Read<int>(st, "end");
            var region = Stock.Read<byte>(st, "region");
            var damaged = Stock.Read<bool>(st, "damaged");
            var bind = new (V p, int bone, byte detail)[vertices.Length];
            for (int i = 0; i < bind.Length; i++)
            {
                var v = vertices.GetValue(i);
                bind[i] = (pos(v), bone(v), detail(v));
            }
            var atlas = new PaintAtlas();
            var batches = new Dictionary<(int joint, byte mask, bool torn), Batch>();
            Batch For(int joint, byte mask, bool torn)
            {
                var key = (joint, mask, torn);
                if (!batches.TryGetValue(key, out var value)) batches.Add(key, value = new Batch());
                return value;
            }
            foreach (var section in sections)
            {
                var mask = region(section);
                var torn = damaged(section);
                int end = until(section);
                for (int i = from(section); i < end; i += 3)
                {
                    var a = bind[indices[i]];
                    var b = bind[indices[i + 1]];
                    var c = bind[indices[i + 2]];
                    if (a.bone != b.bone || a.bone != c.bone || (uint)a.bone >= 28)
                        throw new InvalidOperationException("Unexpected Patriot articulation");
                    For(a.bone, mask, torn).Add(atlas, a.bone, a.detail, a.p, b.p, c.p);
                }
            }
            // The last two points are a single non-triangulated aerial in 0.1.15.
            var foot = bind[^2].p;
            var top = bind[^1].p;
            if (bind[^2].bone != 1 || bind[^1].bone != 1 || top.Z <= foot.Z)
                throw new InvalidOperationException("Unrecognized Patriot aerial");
            var antenna = For(1, 0, false);
            V Ring(int i) => new V(MathF.Cos(i * MathF.PI / 3), MathF.Sin(i * MathF.PI / 3), 0) * .018f;
            for (int i = 0; i < 6; i++)
            {
                var a = Ring(i); var b = Ring(i + 1);
                antenna.Add(atlas, 1, 12, foot + a, foot + b, top + a);
                antenna.Add(atlas, 1, 12, top + a, foot + b, top + b);
                antenna.Add(atlas, 1, 12, top, top + a, top + b);
            }
            var texture = atlas.Upload();
            var ready = new List<Section>();
            int triangles = 0;
            foreach (var pair in batches)
            {
                if (pair.Value.points.Count == 0) continue;
                var key = pair.Key;
                var points = pair.Value.points.ToArray();
                ready.Add(new Section(key.joint, key.mask, key.torn, pair.Value.Create(texture, points), points));
                triangles += pair.Value.points.Count / 3;
            }
            if (ready.Count == 0) throw new InvalidOperationException("Empty Patriot mesh");
            parts = ready.ToArray();
            Log.Message($"[Patriot IsoRim] Cached {parts.Length} sections, {triangles} triangles, " +
                $"{texture.width}x{texture.height} paint in {timer.ElapsedMilliseconds} ms.");
        }

        // The Patriot solves row-vector matrices in metres (east, north, up).
        // Apply its north-axis conversion to preserve planted feet and shot
        // origins. IsoRim is responsible for apparent height, pitch and yaw.
        internal static Matrix4x4 Local(in Matrix b, float unit)
        {
            float north = unit * Stock.Depth;
            return new Matrix4x4
            {
                m00 = unit * b.M11, m01 = unit * b.M31, m02 = unit * b.M21, m03 = unit * b.M41,
                m10 = unit * b.M13, m11 = unit * b.M33, m12 = unit * b.M23, m13 = unit * (b.M43 - Stock.Floor),
                m20 = north * b.M12, m21 = north * b.M32, m22 = north * b.M22, m23 = north * b.M42,
                m33 = 1
            };
        }

        internal void Draw(object pose, Vector3 center)
        {
            var bones = Stock.Bones(pose);
            byte damage = Stock.Damage(pose);
            float unit = Stock.Unit();
            foreach (ref readonly var part in parts.AsSpan())
            {
                if (!part.Visible(damage)) continue;
                Api.DrawModel(part.handle, center, 0, Local(in bones[part.joint], unit), Color.white);
            }
        }
    }
}
