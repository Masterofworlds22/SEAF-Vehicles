using System;
using System.Collections.Generic;
using UnityEngine;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    // Transient chart packer. One chart layout serves every finish and colour.
    internal sealed class PaintAtlas
    {
        private const int Border = 1, MaxHeight = 4096;
        private readonly int width;
        private readonly float density;
        private readonly Dictionary<Ink, ushort> indices = new();
        private readonly List<Ink> palette = new();
        private readonly Dictionary<ushort, Vector2> swatches = new();
        private readonly List<Shelf> shelves = new();
        private sealed class Shelf { public int y, x, height; }
        private ushort[] sheet, scratch = new ushort[16];
        private int used;

        internal PaintAtlas(bool small = false)
        {
            width = small ? 1024 : 2048;
            density = Stock.Factory ? (small ? 56 : 72) : 96;
            sheet = new ushort[width * 16];
            Index(new Ink(0xff505050u));
        }

        private ushort Index(in Ink color)
        {
            if (indices.TryGetValue(color, out ushort id)) return id;
            id = checked((ushort)palette.Count);
            palette.Add(color);
            indices.Add(color, id);
            return id;
        }

        private Vector2 Pack(int w, int h)
        {
            if (w > width) throw new InvalidOperationException("Oversize livery island");
            Shelf best = null;
            foreach (var row in shelves)
                if (row.x + w <= width && row.height >= h && row.height < h * 1.25f &&
                    (best == null || row.height < best.height))
                    best = row;
            if (best == null)
            {
                best = new Shelf { y = used, height = h };
                used += h;
                if (used > MaxHeight) throw new InvalidOperationException("Patriot livery exceeds atlas budget");
                if (used * width > sheet.Length) Array.Resize(ref sheet, Mathf.NextPowerOfTwo(used) * width);
                shelves.Add(best);
            }
            int x = best.x;
            best.x += w;
            for (int i = 0; i < h; i++)
                Array.Copy(scratch, i * w, sheet, (best.y + i) * width + x, w);
            return new Vector2(x + Border + .5f, best.y + Border + .5f);
        }

        private Vector2 Swatch(ushort value)
        {
            if (!swatches.TryGetValue(value, out var at))
            {
                const int n = 2 * Border + 1;
                Array.Fill(scratch, value, 0, n * n);
                swatches.Add(value, at = Pack(n, n));
            }
            return at;
        }

        internal Color Chart(Brush brush, V a, V b, V c, out Vector2 ua, out Vector2 ub, out Vector2 uc)
        {
            var center = brush.flat ? brush.panel : brush.At((a + b + c) / 3f, 1f / 3, 1f / 3);
            var mid = Index(center);
            if (brush.flat) ua = ub = uc = Swatch(mid);
            else
            {
                float ab = V.DistanceSquared(a, b), bc = V.DistanceSquared(b, c), ca = V.DistanceSquared(c, a);
                int turn = bc > ab && bc >= ca ? 1 : ca > ab && ca > bc ? 2 : 0;
                if (turn == 1) (a, b, c) = (b, c, a);
                if (turn == 2) (a, b, c) = (c, a, b);
                var edge = b - a;
                float span = edge.Length();
                float foot = Math.Clamp(V.Dot(c - a, edge) / (span * span), 0, 1);
                float climb = (c - a - foot * edge).Length();
                int nx = Math.Max(1, (int)MathF.Ceiling(span * density));
                int ny = Math.Max(1, (int)MathF.Ceiling(climb * density));
                int w = nx + 1 + 2 * Border, h = ny + 1 + 2 * Border;
                if (w > width || h > MaxHeight) throw new InvalidOperationException("Unexpected Patriot scale");
                if (scratch.Length < w * h) scratch = new ushort[Mathf.NextPowerOfTwo(w * h)];
                bool solid = true;
                for (int y = 0; y < h; y++)
                {
                    float v = Math.Clamp((y - Border) / (float)ny, 0, 1);
                    V start = V.Lerp(a, c, v);
                    for (int x = 0; x < w; x++)
                    {
                        float u = Math.Clamp((x - Border) / (float)nx - foot * v, 0, 1 - v);
                        ushort pixel = Index(brush.At(start + edge * u, turn == 1 ? 1-u-v : turn == 2 ? v : u,
                            turn == 1 ? u : turn == 2 ? 1-u-v : v));
                        scratch[y * w + x] = pixel;
                        solid &= pixel == mid;
                    }
                }
                if (solid) ua = ub = uc = Swatch(mid);
                else
                {
                    ua = Pack(w, h);
                    ub = ua + new Vector2(nx, 0);
                    uc = ua + new Vector2(foot * nx, ny);
                    if (turn == 1) (ua, ub, uc) = (uc, ua, ub);
                    if (turn == 2) (ua, ub, uc) = (ub, uc, ua);
                }
            }
            uint color = center.Plain;
            return new Color((color & 255) / 255f, ((color >> 8) & 255) / 255f, ((color >> 16) & 255) / 255f);
        }

        internal Skins Upload()
        {
            Array.Resize(ref sheet, width * Math.Max(4, (used + 3) & ~3));
            return new Skins(width, sheet, palette.ToArray());
        }
    }
}
