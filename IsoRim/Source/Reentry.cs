using UnityEngine;
using static SEAF.PatriotIsoRim.Cards;

namespace SEAF.PatriotIsoRim
{
    internal sealed partial class Effects
    {
        // The stock sheet is framed quite tightly for the map view. Leave
        // more transparent space around the curved front against open sky.
        private Material bow;
        private Material BuildBow()
        {
            const int n = 144;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false)
                { name = "PatriotIsoRimBow", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (2f * x / (n - 1)) - 1, v = (2f * y / (n - 1)) - 1;
                float head = Mathf.Max(0, 1.23f * v - .075f);
                float edge = Mathf.Sqrt(u * u + head * head) - .61f - .14f * Smooth(.18f - v);
                edge += .012f * Mathf.Sin(u * 23 + v * 16) + .008f * Mathf.Cos(28 * v - 13 * u);
                float d = edge * edge;
                float tail = Smooth((v + 1) * .87f);
                float fade = tail * (1 - Smooth((Mathf.Abs(u) - .62f) / .35f)) * (1 - Smooth((v - .58f) / .37f));
                var color = Color.Lerp(Ember, new Color(1, .99f, .75f), Mathf.Exp(-135 * d) * tail);
                color.a = Mathf.Clamp01((.93f * Mathf.Exp(-32 * d) + .27f * Mathf.Exp(-8 * d)) * fade);
                pixels[y * n + x] = color;
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return new Material(cards.bow) { mainTexture = tex };
        }

        internal void Reentry(Vector3 pivot, Vector3 axis, int age, int duration)
        {
            // Preserve the stock fade from the halfway point to 18 ticks
            // later. The atmosphere follows velocity, even under a camera turn.
            float change = Smooth((age - duration * .5f) / 18);
            float intensity = Smooth(age / 10f) * (1 - change);
            if (intensity < .001f || axis.sqrMagnitude < .001f) return;
            float trail = (1.65f + 4.7f * Smooth(age / 28f)) * (1 - .36f * change);
            var face = pivot - cards.Look * 1.35f;
            float pulse = .92f + .08f * Mathf.Sin(age * 1.121f);
            cards.Stamp(cards.trail, pivot + axis * (.73f - trail * .44f), axis, 4.92f, trail,
                Color.white, .93f * intensity);
            cards.Stamp(bow ??= BuildBow(), face + axis * .44f, axis, 4.96f, 4.64f, Color.white, intensity);
            cards.Stamp(cards.light, face - axis * (trail * .48f), axis, 4.8f, trail * 1.12f, Ember, .46f * intensity);
            cards.Stamp(cards.light, face, axis, 6.6f, 6.9f, Ember, .45f * intensity);
            cards.Stamp(cards.light, face + axis * 1.53f, axis, 3.57f, 1.53f, Gold, 1.49f * intensity * pulse);
            var side = Vector3.Cross(axis, cards.Look).normalized;
            for (int i = 0; i < 5; i++)
            {
                float t = (age * .051f + i * .2f) % 1;
                var shift = side * (Mathf.Sin(7 * i + age * .09f) * (.5f + t));
                cards.Stamp(cards.haze, pivot - axis * (trail * t) + shift, axis, .74f + t, .91f + t,
                    new Color(.62f, .44f, .37f), .40f * (1 - t) * intensity);
            }
        }
    }
}
