using System;
using System.Collections;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace SEAF.PatriotIsoRim
{
    // IsoRim's default picker traces a non-human pawn up to 2.4 cells
    // high. At a shallow pitch the ground below a visible cab may be on
    // the far side of the map. Keep its normal list and supplement it
    // only when the pointer actually intersects a displayed section.
    internal static class Selection
    {
        private static readonly Func<object, IDictionary> Fleet = Stock.Read<IDictionary>(Stock.Scene, "fleet");

        internal static void Pick(Vector3 __0, TargetingParameters __2, List<Thing> __result)
        {
            if (!Bridge.Active || Bridge.Cached == null || __result == null) return;
            try
            {
                var fleet = Fleet(null);
                if (fleet.Count == 0) return;
                var self = Pilot.Controlled;
                if (self != null && fleet.Count == 1) return;
                var mouse = UI.MousePositionOnUI * Prefs.UIScale;
                if ((Api.ScreenToMap(mouse) - __0).Yto0().sqrMagnitude > .01f) return;
                var camera = Api.CurrentViewPose;
                var rotation = Quaternion.Euler(camera.Pitch, camera.Yaw, 0);
                var start = Api.ScreenToHeight(mouse, 7);
                var axis = rotation * Vector3.forward;
                if (camera.Perspective)
                {
                    if (!camera.Eye.HasValue) return;
                    start = camera.Eye.Value;
                    float step = 2 * Mathf.Tan(camera.Fov * Mathf.Deg2Rad * .5f) / Screen.height;
                    axis = rotation * new Vector3((mouse.x - Screen.width * .5f) * step,
                        (mouse.y - Screen.height * .5f) * step, 1).normalized;
                }
                float nearest = float.PositiveInfinity;
                Pawn pick = null;
                foreach (DictionaryEntry entry in fleet)
                {
                    var suit = (Pawn)entry.Key;
                    if (suit == self || !suit.Spawned || suit.Map != Find.CurrentMap || suit.Dead ||
                        suit.Position.Fogged(suit.Map) || __result.Contains(suit)) continue;
                    var driver = entry.Value;
                    var center = Stock.Center(Stock.VehicleInput(driver));
                    // Leave non-base stacked rows to the floor provider.
                    if (!Api.FloorShown(center) || Api.DrawnPosition(center) != center) continue;
                    var offset = start - center;
                    var toCore = Vector3.up * 1.9f - offset;
                    float along = Mathf.Clamp(Vector3.Dot(toCore, axis), 0, nearest);
                    if ((toCore - axis * along).sqrMagnitude > 9f) continue;
                    float distance = nearest;
                    if (!Bridge.Cached.Hit(Stock.Pose(driver), offset, axis, ref distance)) continue;
                    if (__2 != null && !__2.CanTarget(new TargetInfo(suit))) continue;
                    nearest = distance;
                    pick = suit;
                }
                if (pick == null) return;
                // Preserve an overlapping pawn or full cover on the near side.
                int at = 0;
                for (int i = 0; i < __result.Count; i++)
                {
                    var t = __result[i];
                    if (t is not Pawn && t.def.Fillage != FillCategory.Full) continue;
                    var v = (t.DrawPos - start).Yto0();
                    if (Vector3.Dot(v, axis) < nearest * axis.Yto0().sqrMagnitude) at = i + 1;
                }
                __result.Insert(at, pick);
            }
            catch (Exception e) { Bridge.Fallback(e); }
        }
    }

    internal sealed partial class Walker
    {
        // Reuse the vertices handed to IsoRim. Transform the ray into bind
        // space once per visible joint. This avoids a moving collider, a
        // readback from the GPU and a second set of transformed triangles.
        private readonly struct Surface
        {
            private readonly Vector3[] triangles;
            private readonly Vector3 min, max;

            internal Surface(Vector3[] points)
            {
                triangles = points;
                min = max = points[0];
                foreach (var point in points)
                {
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }
            }

            private static bool Clip(float p, float d, float min, float max, ref float lo, ref float hi)
            {
                if (Mathf.Abs(d) < 1e-7f) return p >= min && p <= max;
                float a = (min - p) / d, b = (max - p) / d;
                lo = Mathf.Max(lo, Mathf.Min(a, b));
                hi = Mathf.Min(hi, Mathf.Max(a, b));
                return lo <= hi;
            }

            internal void Intersect(Vector3 p, Vector3 d, ref float nearest)
            {
                float lo = 0, hi = nearest;
                if (!Clip(p.x, d.x, min.x, max.x, ref lo, ref hi) ||
                    !Clip(p.y, d.y, min.y, max.y, ref lo, ref hi) ||
                    !Clip(p.z, d.z, min.z, max.z, ref lo, ref hi)) return;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = triangles[i];
                    var b = triangles[i + 1] - a;
                    var c = triangles[i + 2] - a;
                    var normal = Vector3.Cross(d, c);
                    float determinant = Vector3.Dot(b, normal);
                    if (Mathf.Abs(determinant) < 1e-8f) continue;
                    var t = p - a;
                    float u = Vector3.Dot(t, normal) / determinant;
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(t, b);
                    float v = Vector3.Dot(d, q) / determinant;
                    if (v < 0 || v + u > 1) continue;
                    float distance = Vector3.Dot(c, q) / determinant;
                    if (distance > .001f && distance < nearest) nearest = distance;
                }
            }
        }

        internal bool Hit(object pose, Vector3 start, Vector3 direction, ref float nearest)
        {
            float before = nearest;
            var bones = Stock.Bones(pose);
            byte damage = Stock.Damage(pose);
            float unit = Stock.Unit();
            foreach (ref readonly var part in parts.AsSpan())
            {
                if (!part.Visible(damage)) continue;
                var inverse = Local(in bones[part.joint], unit).inverse;
                part.surface.Intersect(inverse.MultiplyPoint3x4(start), inverse.MultiplyVector(direction), ref nearest);
            }
            return nearest < before;
        }
    }
}
