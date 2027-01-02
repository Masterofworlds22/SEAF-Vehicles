using System;
using IsoRim;
using UnityEngine;
using Verse;
using V = System.Numerics.Vector3;

namespace SEAF.PatriotIsoRim
{
    // Draw with the parent mods' existing materials. Cards have real depth,
    // including at shallow pitches. Do not pull them in front of the chassis.
    internal sealed class Cards
    {
        private readonly MaterialPropertyBlock colors = new();
        private static Material Get(string name)
        {
            try { return (Material)Stock.Field(Stock.TypeOf("AirEffects"), name).GetValue(null); }
            catch (Exception e) { Bridge.Disable("material " + name, e); return null; }
        }
        internal readonly Material flame = Get("fire"), glow = Get("glow"), smoke = Get("smoke"),
            ash = Get("ash"), coal = Get("coal"), shock = Get("shock"), shard = Get("slab"),
            spark = Get("tracer"), chip = Get("chip"),
            trail = Get("wake"), bow = Get("bow"), haze = Get("gas"), light = Get("light");
        internal readonly Material solid = Surface(BaseContent.WhiteTex);
        internal static Material Surface(Texture texture) => new Material(ShaderDatabase.TransparentPostLight)
            { mainTexture = texture, color = Color.white, renderQueue = 3100 };
        internal static readonly Color Gold = new(1f, .65f, .17f), Ember = new(1f, .25f, .024f);
        private int frame = -1;
        private Vector3 sight;
        private Vector3 upright;
        private Matrix4x4 squash;
        internal Vector3 Look
        {
            get
            {
                if (frame != Time.frameCount)
                {
                    frame = Time.frameCount;
                    float yaw = Api.ViewYaw * Mathf.Deg2Rad, pitch = Api.ViewPitch * Mathf.Deg2Rad;
                    sight = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch),
                        Mathf.Cos(yaw) * Mathf.Cos(pitch));
                    upright = new Vector3(Mathf.Sin(yaw) * Mathf.Sin(pitch), Mathf.Cos(pitch),
                        Mathf.Cos(yaw) * Mathf.Sin(pitch));
                    squash = Matrix4x4.Scale(new Vector3(1, 1 / Api.HeightSquash, 1));
                }
                return sight;
            }
        }

        internal Vector3 Up
        {
            get { _ = Look; return upright; }
        }

        internal static Vector3 Point(Vector3 center, V p) => center +
            new Vector3(p.X, p.Z - Stock.Floor, p.Y * Stock.Depth) * Stock.Unit();
        internal static Vector3 Axis(V ray) => new Vector3(ray.X, ray.Z, ray.Y * Stock.Depth).normalized;
        internal static float Smooth(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));

        internal void Stamp(Material material, Vector3 pos, Vector3 along, float width, float length,
            Color color, float alpha, Vector3 face = default)
        {
            if (material == null || alpha < .007f || width <= 0 || length <= 0 || !Api.FloorShown(pos)) return;
            var toEye = -Look;
            if (face == Vector3.zero) face = toEye;
            if (along.sqrMagnitude < 1e-7f) along = Vector3.up;
            along.Normalize();
            if (Mathf.Abs(Vector3.Dot(face, along)) > .998f)
                face = Mathf.Abs(along.y) < .9f ? Vector3.up : Vector3.forward;
            var m = squash * Matrix4x4.TRS(Vector3.zero, Quaternion.LookRotation(along, face),
                new Vector3(width, 1, length));
            var pivot = Api.DrawnPosition(pos);
            m.m03 = pivot.x; m.m13 = pivot.y; m.m23 = pivot.z;
            if (material == glow || material == light)
                color = new Color(color.r * alpha, color.g * alpha, color.b * alpha, 1);
            else color.a = Mathf.Clamp01(alpha);
            colors.Clear();
            colors.SetColor("_Color", color);
            Graphics.DrawMesh(MeshPool.plane10, m, material, 0, null, 0, colors);
        }

        internal void Line(Vector3 a, Vector3 b, float width, Color tint, float alpha)
        {
            var delta = b - a;
            Stamp(solid, (a + b) * .5f, delta, width, delta.magnitude, tint, alpha);
        }

        internal void Halo(Vector3 p, float size, Color tint, float amount)
        {
            Stamp(glow, p, Up, size, size, tint, amount);
        }
    }
}
