using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Walker
    {
        private readonly struct Vertex
        {
            internal readonly V p;
            internal readonly int joint;
            internal readonly byte detail;
            internal readonly bool aft;
            internal Vertex(V p, int joint, byte detail, bool aft = false)
            {
                this.p = p; this.joint = joint; this.detail = detail; this.aft = aft;
            }
        }

        private sealed class Batch
        {
            internal readonly Section section;
            internal readonly List<Vector3> points = new();
            private readonly List<Vector2> uv = new();
            private readonly List<Color> colors = new();
            internal Batch(Section section) => this.section = section;

            internal void Add(PaintAtlas atlas, Brush brush, in Vertex a, in Vertex b, in Vertex c,
                V recess = default)
            {
                if (V.Cross(b.p - a.p, c.p - a.p).LengthSquared() < 1e-16f) return;
                var color = atlas.Chart(brush, a.p, b.p, c.p, out var x, out var y, out var z);
                bool mirror = section.mirror != 0;
                void Corner(in Vertex vertex, Vector2 coord)
                {
                    var p = vertex.aft ? vertex.p + recess : vertex.p;
                    points.Add(new Vector3(mirror ? -p.X : p.X, p.Z, p.Y));
                    uv.Add(coord);
                    colors.Add(color);
                }
                // Z up to Y up flips winding. A second flip cancels the first.
                // Both IsoRim solid materials are two-sided. Adding a reverse
                // copy cancels the normals used to grow the outline shell.
                Corner(a, x);
                if (mirror) { Corner(b, y); Corner(c, z); }
                else { Corner(c, z); Corner(b, y); }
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

        private static Assembly Hull(object mesh)
        {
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
            var bind = new Vertex[vertices.Length];
            for (int i = 0; i < bind.Length; i++)
            {
                var v = vertices.GetValue(i);
                bind[i] = new Vertex(pos(v), bone(v), detail(v), Stock.Factory && Fittings.Aft(v));
            }

            var atlas = new PaintAtlas();
            var brush = new Brush(mesh);
            var batches = new List<Batch>();
            var recess = Stock.Factory ? Fittings.Recess() : default;
            foreach (var range in sections)
            {
                var mask = region(range);
                var torn = damaged(range);
                int donor = Stock.Factory ? Fittings.Donor(range) : -1;
                bool shoulder = Stock.Factory && Fittings.Shoulder(range);
                int first = from(range), end = until(range);
                for (int mirror = 0; mirror <= (donor < 0 ? 0 : 1); mirror++)
                {
                    int side = donor < 0 ? -1 : donor ^ mirror;
                    var group = new Dictionary<(int joint, int loader, bool cap), Batch>();
                    for (int i = first; i < end; i += 3)
                    {
                        ref readonly var a = ref bind[indices[i]];
                        ref readonly var b = ref bind[indices[i + 1]];
                        ref readonly var c = ref bind[indices[i + 2]];
                        if (a.joint != b.joint || a.joint != c.joint || a.joint < 0)
                            throw new InvalidOperationException("Unexpected Patriot articulation");
                        int joint = a.joint;
                        int paintJoint = Stock.Factory && joint == Fittings.Lid ? 1 : joint;
                        if (mirror != 0)
                        {
                            if (joint is 2 or 3) joint = 2 + side;
                            else if (joint == 25) joint = Fittings.Spindle(side);
                            else if (joint == Fittings.Box || joint == Fittings.Tray) joint = Fittings.Box + side;
                        }
                        bool aft = a.aft || b.aft || c.aft;
                        for (int supply = aft ? 0 : -1; supply <= (aft ? 1 : -1); supply++)
                        for (int cap = 0; cap <= (shoulder ? 1 : 0); cap++)
                        {
                            var key = (joint, supply, cap != 0);
                            if (!group.TryGetValue(key, out var batch))
                            {
                                batch = new Batch(new Section {
                                    range = Stock.Factory ? range : null, joint = joint, mirror = mirror,
                                    supply = supply, shoulder = shoulder, isCap = cap != 0,
                                    reflect = mirror != 0 && joint != 1, mask = mask, torn = torn
                                });
                                batches.Add(batch);
                                group.Add(key, batch);
                            }
                            byte tag = cap != 0 && a.detail == 14 ? (byte)13 :
                                supply == 1 && a.aft && a.detail == 3 ? Fittings.Socket : a.detail;
                            brush.Main(i, paintJoint, tag, side, mirror != 0);
                            batch.Add(atlas, brush, a, b, c, supply == 1 ? recess : default);
                        }
                    }
                }
            }

            var foot = bind[^2].p;
            var top = bind[^1].p;
            if (bind[^2].joint != 1 || bind[^1].joint != 1 || top.Z <= foot.Z)
                throw new InvalidOperationException("Unrecognized Patriot aerial");
            var antenna = new Batch(new Section { joint = 1 });
            batches.Add(antenna);
            V Ring(int i) => new V(MathF.Cos(i * MathF.PI / 3), MathF.Sin(i * MathF.PI / 3), 0) * .018f;
            Vertex Tip(V p) => new Vertex(p, 1, 12);
            brush.Main(-1, 1, 12, -1, false);
            for (int i = 0; i < 6; i++)
            {
                var a = Ring(i); var b = Ring(i + 1);
                antenna.Add(atlas, brush, Tip(foot + a), Tip(foot + b), Tip(top + a));
                antenna.Add(atlas, brush, Tip(top + a), Tip(foot + b), Tip(top + b));
                antenna.Add(atlas, brush, Tip(top), Tip(top + a), Tip(top + b));
            }
            return new Assembly(atlas, batches);
        }

        private static Assembly Module(object layout, int slot, object model)
        {
            var vertices = Fittings.Vertices(layout);
            var triangles = Fittings.Faces(layout);
            var atlas = new PaintAtlas(true);
            var brush = new Brush(slot, model);
            var batches = new List<Batch>();
            // Left ArmRig bodies are reflected in Part. In the base plate
            // layout only the right-hand rocket saddle uses a reflected bone.
            foreach (var range in Fittings.Ranges(layout))
            {
                int joint = Fittings.Joint(range);
                bool mirror = slot == 3 || (slot == 0 && joint == 2);
                var batch = new Batch(new Section {
                    joint = joint, range = range, reflect = mirror, mirror = mirror ? 1 : 0
                });
                batches.Add(batch);
                int end = Fittings.End(range);
                for (int i = Fittings.From(range); i < end; i++)
                {
                    var face = triangles.GetValue(i);
                    brush.Extra(joint, i, face);
                    var a = new Vertex(vertices[Fittings.A(face)], joint, 0);
                    var b = new Vertex(vertices[Fittings.B(face)], joint, 0);
                    var c = new Vertex(vertices[Fittings.C(face)], joint, 0);
                    batch.Add(atlas, brush, a, b, c);
                }
            }
            return new Assembly(atlas, batches);
        }
    }
}
