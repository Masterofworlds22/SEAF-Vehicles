using System;
using System.Linq.Expressions;
using System.Reflection;
using V = System.Numerics.Vector3;
using Matrix = System.Numerics.Matrix4x4;

namespace SEAF.PatriotIsoRim
{
    // Only touched on the factory branch. The stock stride is the same source of
    // truth for flying, parked, crewed, damaged and recently refitted vehicles.
    internal static class Fittings
    {
        internal delegate bool ShowRange(object section, object pose, int mirror, out int side);
        internal delegate uint SteelPaint(object patch, bool fixedShell, int joint, byte detail,
            V p, byte part, uint stock, int finish, out uint flags);
        internal delegate void ArmPaint(object arm, int part, int face, object triangle, float u, float v,
            int finish, object mask, ref uint color, ref byte layer);
        internal delegate uint StockPaint(object mask, int side, int joint, byte detail,
            V p, byte tag, uint original, uint finish);

        private static Type T(string name) => Stock.TypeOf("Walker." + name);
        private static readonly Type Stride = Stock.Stride, Section = T("DisplayMesh+Section"),
            Plate = T("PlateLayout"), Range = T("PlateLayout+Section"), Triangle = T("PlateLayout+Triangle"),
            Model = T("ArmModel"), Steel = T("SteelLayout"), Scheme = T("PaintScheme"), Mask = T("PaintMask");
        internal static readonly Type Arm = T("ArmRig");
        internal static readonly Action<object> Refresh =
            Stock.Bind<Action<object>>(Stock.TypeOf("ExosuitAPI"), "RefreshVisualState");
        internal static readonly ShowRange Show = Stock.Bind<ShowRange>(Section, "Show");
        internal static readonly Func<object, object, int, bool> Cap =
            Stock.Bind<Func<object, object, int, bool>>(Section, "Cap");
        internal static readonly Func<object, int> Donor = Stock.Property<int>(Section, "Donor");
        internal static readonly Func<object, bool> Shoulder = Stock.Read<bool>(Section, "shoulder");
        internal static readonly Func<object, bool> Aft = Stock.Read<bool>(T("DisplayMesh+Vertex"), "Aft");
        internal static readonly Func<object, bool> Tank = Stock.Read<bool>(Stride, "Chemfuel");
        internal static readonly Func<object, (bool installed, sbyte stroke)> Supply =
            Stock.Property<(bool, sbyte)>(Stride, "Supply");
        internal static readonly int Lid = Stock.Number(T("Access"), "Lid"),
            Box = Stock.Number(T("Loader"), "Box"), Tray = Stock.Number(T("Loader"), "Tray"),
            FirstModule = Stock.Number(Stock.TypeOf("ArmWeapon"), "Autocannon");
        internal static readonly byte Socket = (byte)Stock.Number(T("Loader"), "Socket"),
            LeftBarrel = (byte)Stock.Number(T("Raster"), "LeftBarrel");
        internal static readonly Func<int, int> Spindle = Stock.Bind<Func<int, int>>(Stride, "Spindle");
        internal static V Recess()
        {
            var rig = Stock.Rig();
            var bind = (V[])Stock.Field(rig.GetType(), "Bind").GetValue(rig);
            return V.Normalize(bind[27]) * (float)Stock.Field(T("Loader"), "Recess").GetRawConstantValue();
        }

        internal static readonly Func<object, int> Plates = Stock.Read<int>(Stride, "Plates");
        internal static readonly Func<object, object[]> Arms = Stock.Read<object[]>(Stride, "Arms");
        internal static readonly Func<object, int, int> Kit = KitReader();
        private static Func<object, int, int> KitReader()
        {
            var arg = Expression.Parameter(typeof(object));
            var side = Expression.Parameter(typeof(int));
            var kits = Expression.Field(Expression.Convert(arg, Stride), Stock.Field(Stride, "Kits"));
            return Expression.Lambda<Func<object, int, int>>(
                Expression.Convert(Expression.ArrayIndex(kits, side), typeof(int)), arg, side).Compile();
        }

        internal static readonly Func<object, int, object> Armor =
            Stock.Bind<Func<object, int, object>>(T("DisplayMesh"), "Plates");
        internal static readonly FieldInfo ArmModel = Stock.Field(Arm, "model");
        internal static readonly Func<object, object> Installed = Stock.Read<object>(Arm, "model"),
            Body = Stock.Read<object>(Model, "body");
        internal static readonly Func<object, int, object> Cover = Stock.Bind<Func<object, int, object>>(Model, "Cap");
        internal static readonly Func<object, int, object, bool, Matrix> Part =
            Stock.Bind<Func<object, int, object, bool, Matrix>>(Arm, "Part");
        internal static readonly Func<object, int, bool> Visible = Stock.Bind<Func<object, int, bool>>(Arm, "Show");
        internal static readonly Func<object, object, bool> Worn = Stock.Bind<Func<object, object, bool>>(Range, "Show");
        internal static readonly Func<object, V[]> Vertices = Stock.Read<V[]>(Plate, "vertices");
        internal static readonly Func<object, Array> Ranges = Stock.Read<Array>(Plate, "sections"),
            Faces = Stock.Read<Array>(Plate, "triangles");
        internal static readonly Func<object, int> Joint = Stock.Read<int>(Range, "joint"),
            From = Stock.Read<int>(Range, "index"), End = Stock.Read<int>(Range, "end"),
            A = Stock.Read<int>(Triangle, "a"), B = Stock.Read<int>(Triangle, "b"), C = Stock.Read<int>(Triangle, "c");
        internal static readonly Func<object, uint> Color = Stock.Read<uint>(Triangle, "color");
        internal static readonly Func<object, byte> Layer = Stock.Read<byte>(Triangle, "layer");

        internal static readonly Func<object, object> FinishMap = Stock.Bind<Func<object, object>>(Steel, "For");
        internal static readonly Func<object, Array> Coating = Stock.Read<Array>(Steel, "coating");
        internal static readonly Func<object, bool[]> Fixed = Stock.Read<bool[]>(Steel, "body");
        internal static readonly Func<object, int> Zone = Stock.Read<int>(T("SteelLayout+Patch"), "part");
        internal static readonly Func<int, byte, bool> IsArmor = Stock.Bind<Func<int, byte, bool>>(T("Livery"), "Armor");
        internal static readonly SteelPaint Weld = Stock.Bind<SteelPaint>(Steel, "Paint");
        internal static readonly ArmPaint Shade = Stock.Bind<ArmPaint>(Arm, "Shade");
        internal static readonly StockPaint Main = Stock.Bind<StockPaint>(Mask, "Stock");
        internal static readonly Func<object, int, byte, uint, uint> Panel =
            Stock.Bind<Func<object, int, byte, uint, uint>>(Mask, "Plate");
        internal static readonly Func<int, uint, int, uint> Tint =
            Stock.Bind<Func<int, uint, int, uint>>(Mask, "Tint");
        internal static readonly Func<object, int> Finish = Stock.Read<int>(Stride, "Finish");
        internal static readonly Func<object, int, int> Resolve = PaintReader();
        private static Func<object, int, int> PaintReader()
        {
            var arg = Expression.Parameter(typeof(object));
            var zone = Expression.Parameter(typeof(int));
            var paint = Expression.Field(Expression.Convert(arg, Stride), Stock.Field(Stride, "Paint"));
            var call = Expression.Call(paint, Stock.Method(Scheme, "Resolve"), Expression.Convert(zone, T("PaintZone")));
            return Expression.Lambda<Func<object, int, int>>(call, arg, zone).Compile();
        }

        // Each painted zone has a different combination of RGB channels. At
        // 128 the stock Tint routine returns its exact shade level per channel.
        internal static readonly object Markers = MakeMarkers(), NoPaint = Activator.CreateInstance(Mask);
        private static object MakeMarkers()
        {
            var colors = new object[7];
            for (int i = 1; i <= colors.Length; i++)
                colors[i - 1] = Stock.Number(Scheme, "Explicit") |
                    ((i & 1) != 0 ? 0x800000 : 0) | ((i & 2) != 0 ? 0x8000 : 0) | ((i & 4) != 0 ? 0x80 : 0);
            var scheme = Activator.CreateInstance(Scheme, colors);
            return Activator.CreateInstance(Mask, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { scheme }, null);
        }
    }
}
