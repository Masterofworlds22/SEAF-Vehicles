using System;
using System.Reflection;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    internal readonly struct Finish : IEquatable<Finish>
    {
        internal readonly int metal;
        private readonly int chassis, panels, accent, left, leftTrim, right, rightTrim;
        internal Finish(object pose)
        {
            metal = Fittings.Finish(pose);
            chassis = Fittings.Resolve(pose, 0);
            panels = Fittings.Resolve(pose, 1);
            accent = Fittings.Resolve(pose, 2);
            left = Fittings.Resolve(pose, 3);
            leftTrim = Fittings.Resolve(pose, 4);
            right = Fittings.Resolve(pose, 5);
            rightTrim = Fittings.Resolve(pose, 6);
        }
        internal int Zone(int zone) => zone switch
        {
            1 => chassis, 2 => panels, 3 => accent, 4 => left, 5 => leftTrim, 6 => right, 7 => rightTrim,
            _ => 0
        };
        public bool Equals(Finish f) => metal == f.metal && chassis == f.chassis &&
            panels == f.panels && accent == f.accent && left == f.left && leftTrim == f.leftTrim &&
            right == f.right && rightTrim == f.rightTrim;
    }

    // A texel stores a palette index. Each entry captures the three metal
    // treatments and, where applicable, the owning paint zone and shade.
    // Read these once from the real livery rules, even on optional arm skins.
    internal readonly struct Ink : IEquatable<Ink>
    {
        private readonly ulong standard, welded, seamless;
        internal Ink(uint flat) => standard = welded = seamless = flat;
        internal Ink(ulong original, ulong weld, ulong smooth)
        {
            standard = original; welded = weld; seamless = smooth;
        }
        public bool Equals(Ink c) => standard == c.standard && welded == c.welded && seamless == c.seamless;
        public override int GetHashCode() => HashCode.Combine(standard, welded, seamless);
        internal uint Plain => (uint)standard;
        internal static ulong Sample(uint original, uint marker)
        {
            if (original == marker) return original;
            uint r = marker & 255, g = (marker >> 8) & 255, b = (marker >> 16) & 255;
            uint level = Math.Max(r, Math.Max(g, b));
            if (level == 0 || level > 128 || (r != 0 && r != level) ||
                (g != 0 && g != level) || (b != 0 && b != level))
                throw new InvalidOperationException("Unexpected Patriot paint mask");
            int zone = (r == 0 ? 0 : 1) | (g == 0 ? 0 : 2) | (b == 0 ? 0 : 4);
            return original | ((ulong)level << 32) | ((ulong)zone << 40);
        }
        internal uint Resolve(in Finish f)
        {
            var code = f.metal == 1 ? welded : f.metal == 2 ? seamless : standard;
            int rgb = f.Zone((int)(code >> 40));
            return rgb == 0 ? (uint)code : Fittings.Tint(rgb, (uint)code, (byte)(code >> 32));
        }
    }

    // Mutable, private to one mesh bake. Pass barycentric coordinates in the
    // original triangle order, independently of mirroring and UV packing.
    internal sealed class Brush
    {
        private delegate uint Paint(int joint, V p, byte detail, out byte part);
        private static readonly Paint Livery = Stock.Method(Stock.TypeOf("Walker.Livery"), "Paint").CreateDelegate<Paint>();
        private readonly Array coating;
        private readonly bool[] fixedSurface;
        private readonly object arm;
        private readonly int slot;
        private object patch, tri;
        private bool steel, fixedShell, mirrored;
        private int side, face, joint;
        private byte detail, layer;
        private uint baseColor;
        internal readonly bool flat;
        internal Ink panel;

        internal Brush(object mesh)
        {
            slot = -1;
            if (!Stock.Factory) return;
            var layout = Fittings.FinishMap(mesh);
            coating = Fittings.Coating(layout);
            fixedSurface = Fittings.Fixed(layout);
        }

        internal Brush(int slot, object model)
        {
            this.slot = slot;
            flat = slot % 2 == 0;
            if (flat) return;
            // Never bake a live transient recoil, heat, lens or firing frame.
            arm = Activator.CreateInstance(Fittings.Arm, BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance, null, new object[] { (slot - 1) / 2 }, null);
            Fittings.ArmModel.SetValue(arm, model);
        }

        internal void Main(int index, int bone, byte tag, int owner, bool mirror)
        {
            joint = bone; detail = tag; side = owner; mirrored = mirror;
            if (coating == null || index < 0) { steel = false; return; }
            patch = coating.GetValue(index / 3);
            steel = Fittings.IsArmor(joint, tag) || Fittings.Zone(patch) != 0;
            fixedShell = fixedSurface[index / 3];
        }

        internal void Extra(int bone, int index, object triangle)
        {
            joint = bone; face = index; tri = triangle;
            baseColor = Fittings.Color(tri); layer = Fittings.Layer(tri);
            if (!flat) return;
            var value = Ink.Sample(baseColor, Fittings.Panel(Fittings.Markers, slot, layer, baseColor));
            panel = new Ink(value, value, value);
        }

        private ulong Body(V p, byte part, uint color, int finish)
        {
            uint flags = 0;
            var surface = finish == 0 ? color :
                Fittings.Weld(patch, fixedShell, joint, detail, p, part, color, finish, out flags);
            if ((flags & 255) != 0) return surface;
            return Ink.Sample(surface, Fittings.Main(Fittings.Markers, side, joint, detail, p, part, color, surface));
        }

        private ulong Arm(float u, float v, int metal)
        {
            uint c = baseColor, next = c;
            byte id = layer;
            Fittings.Shade(arm, joint, face, tri, u, v, metal, Fittings.NoPaint, ref c, ref id);
            id = layer;
            Fittings.Shade(arm, joint, face, tri, u, v, metal, Fittings.Markers, ref next, ref id);
            return Ink.Sample(c, next);
        }

        internal Ink At(V p, float u, float v)
        {
            if (arm != null) return new Ink(Arm(u, v, 0), Arm(u, v, 1), Arm(u, v, 2));
            var color = Livery(joint, p, detail, out byte part);
            if (!Stock.Factory) return new Ink(color);
            if (mirrored && part == 26) part = Fittings.LeftBarrel;
            var raw = Body(p, part, color, 0);
            return steel ? new Ink(raw, Body(p, part, color, 1), Body(p, part, color, 2)) : new Ink(raw, raw, raw);
        }
    }
}
