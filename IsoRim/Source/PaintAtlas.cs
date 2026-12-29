using System;
using System.Collections.Generic;
using UnityEngine;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    // Sample the same bind-space paint function as the map rasterizer, once
    // for the entire fleet. Keep lettering off shared UV seams. A uniform
    // triangle needs just one swatch, even on an enormous armour panel.
    internal sealed class PaintAtlas
    {
        private delegate uint Paint(int joint, V p, byte detail, out byte part);
        private readonly Paint paint = Stock.Method(Stock.TypeOf("Walker.Livery"), "Paint").CreateDelegate<Paint>();
        private const int Width = 2048, MaxHeight = 2048, Border = 1;
        private const float Density = 96f;
        private readonly Dictionary<uint, Vector2> swatches = new();
        private readonly List<Shelf> shelves = new();
        private sealed class Shelf { public int y, x, height; }
        private uint[] sheet = new uint[Width * 256], scratch = Array.Empty<uint>();
        private int used;

        private Vector2 Pack(int w, int h)
        {
            if (w > Width) throw new InvalidOperationException("Oversize livery island");
            Shelf best = null;
            // Don't let tiny swatches consume all the space between tall
            // hull panels. First fit within a 25% height band uses 1,672
            // of 2,048 rows for the 0.1.15 stock and damage geometry.
            foreach (var row in shelves)
                if (row.x + w <= Width && row.height >= h && row.height < h * 1.25f &&
                    (best == null || row.height < best.height))
                    best = row;
            if (best == null)
            {
                best = new Shelf { y = used, height = h };
                used += h;
                if (used > MaxHeight) throw new InvalidOperationException("Patriot livery exceeds atlas budget");
                if (used * Width > sheet.Length) Array.Resize(ref sheet, Mathf.NextPowerOfTwo(used) * Width);
                shelves.Add(best);
            }
            int x = best.x;
            best.x += w;
            for (int i = 0; i < h; i++)
                Array.Copy(scratch, i * w, sheet, (best.y + i) * Width + x, w);
            return new Vector2(x + Border + .5f, best.y + Border + .5f);
        }

        private Vector2 Swatch(uint value)
        {
            if (!swatches.TryGetValue(value, out var at))
            {
                const int n = 2 * Border + 1;
                Array.Fill(scratch, value, 0, n * n);
                swatches.Add(value, at = Pack(n, n));
            }
            return at;
        }

        // Put the longest edge along U. Row samples beyond either side of
        // the triangle are clamped to its edge for bilinear filtering.
        internal Color Chart(int bone, byte detail, V a, V b, V c,
            out Vector2 ua, out Vector2 ub, out Vector2 uc)
        {
            float ab = V.DistanceSquared(a, b), bc = V.DistanceSquared(b, c), ca = V.DistanceSquared(c, a);
            int turn = bc > ab && bc >= ca ? 1 : ca > ab && ca > bc ? 2 : 0;
            if (turn == 1) (a, b, c) = (b, c, a);
            if (turn == 2) (a, b, c) = (c, a, b);
            var edge = b - a;
            float span = edge.Length();
            float foot = Math.Clamp(V.Dot(c - a, edge) / (span * span), 0, 1);
            float climb = (c - a - foot * edge).Length();
            int nx = Math.Max(1, (int)MathF.Ceiling(span * Density));
            int ny = Math.Max(1, (int)MathF.Ceiling(climb * Density));
            int w = nx + 1 + 2 * Border, h = ny + 1 + 2 * Border;
            if (w > Width || h > MaxHeight) throw new InvalidOperationException("Unexpected Patriot scale");
            if (scratch.Length < w * h) scratch = new uint[Mathf.NextPowerOfTwo(w * h)];
            uint mid = paint(bone, (a + b + c) / 3f, detail, out _);
            bool solid = true;
            for (int y = 0; y < h; y++)
            {
                float v = Math.Clamp((y - Border) / (float)ny, 0, 1);
                V start = V.Lerp(a, c, v);
                for (int x = 0; x < w; x++)
                {
                    float u = Math.Clamp((x - Border) / (float)nx - foot * v, 0, 1 - v);
                    uint pixel = paint(bone, start + edge * u, detail, out _);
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
            // IsoRim also requests a plain material when textures are disabled.
            return new Color((mid & 255) / 255f, ((mid >> 8) & 255) / 255f, ((mid >> 16) & 255) / 255f);
        }

        internal Texture2D Upload()
        {
            int height = sheet.Length / Width;
            var texture = new Texture2D(Width, height, TextureFormat.RGBA32, false, false)
            {
                name = "PatriotIsoRimLivery",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixelData(sheet, 0, 0);
            texture.Apply(false, false);
            return texture;
        }
    }
}
