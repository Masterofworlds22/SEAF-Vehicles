using System;
using System.Buffers;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;

namespace SEAF.PatriotIsoRim
{
    // No permanent IsoRim handles per paint job. Keep only the immutable source
    // and a small working set of textures in addition to currently visible ones.
    internal sealed class Skins
    {
        private readonly int width;
        private readonly ushort[] map;
        private readonly Ink[] palette;
        private readonly List<Look> recent = new();
        internal readonly Texture2D original;
        internal int Count => recent.Count + 1;
        internal int uploads { get; private set; }
        private static int optionsFrame = -1;
        private static bool textured = true;
        private static bool Textured
        {
            get
            {
                int now = Time.frameCount;
                if (now == optionsFrame) return textured;
                optionsFrame = now;
                return textured = Api.GetOption("texturedModels") is not false;
            }
        }
        private static readonly List<FigureMeshPart> meshes = new(4);

        internal Skins(int width, ushort[] map, Ink[] palette)
        {
            this.width = width; this.map = map; this.palette = palette;
            original = Upload(default);
            if (!Stock.Factory) { this.map = null; this.palette = null; }
        }

        private Texture2D Upload(in Finish paint)
        {
            var colors = ArrayPool<uint>.Shared.Rent(palette.Length);
            var pixels = ArrayPool<uint>.Shared.Rent(map.Length);
            try
            {
                for (int i = 0; i < palette.Length; i++) colors[i] = palette[i].Resolve(paint);
                for (int i = 0; i < map.Length; i++) pixels[i] = colors[map[i]];
                var texture = new Texture2D(width, map.Length / width, TextureFormat.RGBA32, false, false)
                {
                    name = "PatriotIsoRimLivery", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                texture.SetPixelData(pixels, 0, 0);
                // Only the shared source is read back by IsoRim for outlines.
                texture.Apply(false, !paint.Equals(default));
                uploads++;
                return texture;
            }
            finally
            {
                ArrayPool<uint>.Shared.Return(colors);
                ArrayPool<uint>.Shared.Return(pixels);
            }
        }

        internal sealed class Look
        {
            internal readonly Finish paint;
            internal int last;
            private readonly Texture2D texture;
            private Material source, material;
            internal Look(in Finish paint, Texture2D texture)
            {
                this.paint = paint; this.texture = texture;
            }

            internal Material For(Material template)
            {
                if (material != null && source == template) return material;
                Release();
                source = template;
                material = new Material(template) { mainTexture = texture };
                Api.ConfigureFigureMaterial(material, FigureMaterialKind.Textured);
                return material;
            }

            private void Release()
            {
                if (material == null) return;
                Api.ReleaseFigureMaterial(material);
                UnityEngine.Object.Destroy(material);
                material = null;
            }

            internal void Retire()
            {
                Release();
                UnityEngine.Object.Destroy(texture);
            }
        }

        internal void Trim(int frame, bool all = false)
        {
            for (int i = recent.Count - 1; i >= 0; i--)
            {
                int age = frame - recent[i].last;
                if (!all && (age <= 6 || (recent.Count <= 4 && age < 900))) continue;
                recent[i].Retire();
                recent.RemoveAt(i);
            }
        }

        internal Look Choose(in Finish key)
        {
            if (key.Equals(default) || !Textured) return null;
            int frame = Time.frameCount;
            foreach (var look in recent)
                if (look.paint.Equals(key)) { look.last = frame; return look; }
            if (recent.Count >= 4) Trim(frame);
            var added = new Look(key, Upload(key)) { last = frame };
            recent.Add(added);
            return added;
        }

        internal void Draw(ModelHandle handle, Look look, Vector3 center, Matrix4x4 local)
        {
            // ModelParts belongs to IsoRim. In particular a settings change can
            // invalidate all its meshes, so ask each frame and retain none.
            try
            {
                Api.ModelParts(handle, Color.white, null, meshes);
                if (meshes.Count == 0)
                    throw new InvalidOperationException("IsoRim returned an empty model. Check model preparation in the log.");
                if (look == null)
                {
                    Api.DrawModel(handle, center, 0, local, Color.white);
                    return;
                }
                var transform = Matrix4x4.Translate(center) * local;
                foreach (var p in meshes)
                {
                    var material = p.Material;
                    if (!p.Outline && material.mainTexture == original) material = look.For(material);
                    Api.SubmitFigureMesh(p.Mesh, material, transform, null,
                        p.Outline ? FigureMeshFlags.Outline : FigureMeshFlags.LightPass);
                }
            }
            finally { meshes.Clear(); }
        }
    }
}
