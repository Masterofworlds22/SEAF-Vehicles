using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using IsoRim;
using UnityEngine;
using Verse;
using Matrix = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Walker
    {
        private static readonly Matrix Flip = Matrix.CreateScale(-1, 1, 1);
        private readonly object source;
        private readonly Assembly body;
        private readonly Dictionary<(object layout, int slot), Assembly> fittings = new();
        private readonly ConditionalWeakTable<object, View> displayed = new();

        // Use the exact same articulation for picking as was submitted to IsoRim.
        // Views own neither a vehicle nor a mesh, and disappear with their pose.
        private sealed class View
        {
            internal int frame = -1;
            internal readonly List<(Section section, Matrix4x4 matrix, Skins skins, Skins.Look paint)> parts = new(128);
        }

        private sealed class Section
        {
            internal object range;
            internal int joint, mirror, supply = -1;
            internal bool isCap, shoulder, reflect;
            internal byte mask;
            internal bool torn;
            internal ModelHandle handle;
            internal Surface surface;

            internal bool BodyVisible(object pose, byte damage, bool loader)
            {
                if (range == null) return ((damage & mask) != 0) == torn;
                if (supply >= 0 && loader != (supply != 0)) return false;
                if (shoulder && Fittings.Cap(range, pose, mirror)) return isCap;
                return !isCap && Fittings.Show(range, pose, mirror, out _);
            }
        }

        private sealed class Assembly
        {
            internal readonly Section[] parts;
            internal readonly Skins skins;
            internal readonly int triangles;
            internal Assembly(PaintAtlas atlas, IEnumerable<Batch> batches)
            {
                skins = atlas.Upload();
                var ready = new List<Section>();
                foreach (var batch in batches)
                {
                    if (batch.points.Count == 0) continue;
                    var section = batch.section;
                    var positions = batch.points.ToArray();
                    section.handle = batch.Create(skins.original, positions);
                    section.surface = new Surface(positions);
                    ready.Add(section);
                    triangles += positions.Length / 3;
                }
                if (ready.Count == 0) throw new InvalidOperationException("Empty Patriot mesh");
                parts = ready.ToArray();
            }
        }

        internal Walker(object mesh)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            source = mesh;
            body = Hull(mesh);
            var texture = body.skins.original;
            Log.Message($"[Patriot IsoRim] Cached {body.parts.Length} sections, {body.triangles} triangles, " +
                $"{texture.width}x{texture.height} paint in {timer.ElapsedMilliseconds} ms.");
        }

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

        private int nextSweep;
        internal void Trim(bool all)
        {
            int frame = Time.frameCount;
            if (!all && frame < nextSweep) return;
            nextSweep = frame + 120;
            body.skins.Trim(frame, all);
            foreach (var group in fittings.Values) group.skins.Trim(frame, all);
        }

        internal void Draw(object pose, Vector3 center, ref bool submitted)
        {
            if (Stock.Factory) Trim(false);
            var view = displayed.GetOrCreateValue(pose);
            view.frame = Time.frameCount;
            view.parts.Clear();
            var bones = Stock.Bones(pose);
            byte damage = Stock.Damage(pose);
            float unit = Stock.Unit();
            var finish = Stock.Factory ? new Finish(pose) : default;
            bool loader = Stock.Factory && Fittings.Supply(pose).installed;
            bool lid = Stock.Factory && Fittings.Tank(pose);

            void Prepare(Assembly group, int slot, object arm)
            {
                var skin = group.skins.Choose(finish);
                foreach (var part in group.parts)
                {
                    int joint = part.joint;
                    Matrix matrix;
                    if (slot < 0)
                    {
                        if (!part.BodyVisible(pose, damage, loader)) continue;
                        if (Stock.Factory && joint == Fittings.Lid && !lid) joint = 1;
                        matrix = bones[joint];
                    }
                    else if (slot == 0)
                    {
                        if (!Fittings.Worn(part.range, pose)) continue;
                        matrix = bones[joint];
                    }
                    else
                    {
                        bool cap = (slot & 1) == 0;
                        if (!cap && !Fittings.Visible(arm, joint)) continue;
                        matrix = Fittings.Part(arm, joint, pose, cap);
                    }
                    // Reflection was baked into these vertices and their winding.
                    // Remove the corresponding reflection from the solved bone.
                    if (part.reflect) matrix = Flip * matrix;
                    var local = Local(in matrix, unit);
                    view.parts.Add((part, local, group.skins, skin));
                }
            }

            void Extra(object layout, int slot, object arm, object model)
            {
                if (layout == null) return;
                var key = (layout, slot);
                if (!fittings.TryGetValue(key, out var group))
                    fittings.Add(key, group = Module(layout, slot, model));
                Prepare(group, slot, arm);
            }

            Prepare(body, -1, null);
            if (Stock.Factory)
            {
                int armor = Fittings.Plates(pose);
                Extra(Fittings.Armor(source, armor), 0, null, null);
                var arms = Fittings.Arms(pose);
                for (int side = 0; side < 2; side++)
                {
                    if ((damage & (1 << side)) != 0 || Fittings.Kit(pose, side) < Fittings.FirstModule) continue;
                    var arm = arms[side];
                    var model = Fittings.Installed(arm);
                    Extra(Fittings.Body(model), 1 + 2 * side, arm, model);
                    Extra(Fittings.Cover(model, armor), 2 + 2 * side, arm, model);
                }
            }
            // Resolve the complete loadout before the first draw. Do not put a
            // second flat hull over an already submitted 3D one on an error.
            foreach (var part in view.parts)
            {
                part.skins.Draw(part.section.handle, part.paint, center, part.matrix);
                submitted = true;
            }
        }
    }
}
