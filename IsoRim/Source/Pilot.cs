using System;
using System.Reflection;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace SEAF.PatriotIsoRim
{
    internal static class Pilot
    {
        private static readonly FieldInfo Wish = Stock.Field(Stock.TypeOf("WalkerPhysics"), "Wish");
        private static readonly Func<object, bool> Piloting = Stock.Read<bool>(Stock.Scene, "pilotMode");
        private static readonly Func<object, Pawn> Vehicle = Stock.Read<Pawn>(Stock.Scene, "vehicle");
        private static readonly Func<object, Vector3> Pointer = Stock.Read<Vector3>(Stock.Scene, "pointerWorld");
        private static readonly FieldInfo Point = Stock.Field(Stock.Scene, "pointerWorld");
        private static readonly TargetingParameters Targets = new() { canTargetPawns = true, canTargetBuildings = true };
        private static int frame = -1;
        private static Vector3 last;
        private static Thing hover;
        internal static Pawn Controlled => Piloting(null) ? Vehicle(null) : null;

        // The base frame has already applied focus, input, Shift and diagonal
        // normalization. Rotate only that fresh command, once, before VP sees it.
        internal static void Steer()
        {
            if (!Bridge.CameraActive) return;
            try
            {
                if (!Piloting(null)) return;
                var move = (Vector2)Wish.GetValue(null);
                if (move.sqrMagnitude == 0f) return;
                Wish.SetValue(null, Rotate(move, Api.ViewYaw));
            }
            catch (Exception e) { Bridge.Disable("controls", e); }
        }

        internal static Vector2 Rotate(Vector2 move, float yaw)
        {
            float angle = yaw * Mathf.Deg2Rad;
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            return new Vector2(c * move.x + s * move.y, c * move.y - s * move.x);
        }

        // IsoRim already projects UI.MouseMapPosition onto the active floor.
        // Ask its patched picker for the foreground pawn instead of applying
        // Patriot's fixed north-facing head offsets to that ground coordinate.
        internal static void Clear() { hover = null; frame = -1; }

        private static Thing Pick()
        {
            var world = Pointer(null);
            if (frame == Time.frameCount && last == world) return hover;
            frame = Time.frameCount;
            last = world;
            hover = null;
            var map = Find.CurrentMap;
            // A visible torso can project onto fog or beyond the map edge.
            // Check the actual candidate. If there's no hit, Resolve leaves
            // the original floor cell for Patriot's own bounds check.
            if (map == null) return null;
            var self = Vehicle(null);
            foreach (var thing in GenUI.ThingsUnderMouse(world, 0f, Targets))
            {
                if (thing is Building wall && wall.def.Fillage == FillCategory.Full)
                {
                    if (wall.Spawned && wall.Map == map && !wall.Position.Fogged(map)) hover = wall;
                    break;
                }
                if (thing is not Pawn pawn || pawn == self || pawn.Dead || !pawn.Spawned ||
                    pawn.Map != map || pawn.Position.Fogged(map) || InvisibilityUtility.IsHiddenFromPlayer(pawn))
                    continue;
                hover = pawn;
                break;
            }
            return hover;
        }

        // A tilted ray can meet a vertical face several cells before the
        // floor. Resolve that face before the base code selects its grid list.
        // Keep untouched ground continuous, including beyond intervening cover.
        internal static void Resolve(ref IntVec3 __result)
        {
            if (!Bridge.CameraActive || !Piloting(null)) return;
            try
            {
                var hit = Pick();
                if (hit is Pawn pawn) { __result = pawn.Position; return; }
                if (hit is not Building wall) return;
                var area = GenAdj.OccupiedRect(wall);
                if (area.Contains(__result)) return;
                var p = Pointer(null);
                last = new Vector3(Mathf.Clamp(p.x, area.minX + .2f, area.maxX + .8f), 0,
                    Mathf.Clamp(p.z, area.minZ + .2f, area.maxZ + .8f));
                __result = last.ToIntVec3();
                Point.SetValue(null, last);
            }
            catch (Exception e) { Bridge.Disable("controls", e); }
        }

        internal static bool Hover(ref Pawn __result)
        {
            if (!Bridge.CameraActive || !Piloting(null)) return true;
            try { __result = Pick() as Pawn; return false; }
            catch (Exception e) { Bridge.Disable("controls", e); return true; }
        }

        internal static bool UnderPointer(LocalTargetInfo __0, ref bool __result)
        {
            if (!Bridge.CameraActive || !Piloting(null) || __0.Thing is not Pawn pawn) return true;
            try { __result = Pick() == pawn; return false; }
            catch (Exception e) { Bridge.Disable("controls", e); return true; }
        }
    }
}
