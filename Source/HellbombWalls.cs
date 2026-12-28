using System.Collections.Generic;
using HarmonyLib;
using Verse;
#if SD_CE
using CombatExtended;
#endif

namespace Patriot {
#if SD_CE
    // CE can transfer a blast to an adjacent, projectile-less explosion.
    // Keep this payload's center, damage and queued breaches on its own wave.
    [HarmonyPatch(typeof(ExplosionCE),nameof(ExplosionCE.MergeWith))]
    static class HellbombMerge {
        static bool Prefix(ExplosionCE __instance,ExplosionCE __0)=>
            __instance.projectile?.defName!=PatriotFuse.Payload&&__0?.projectile?.defName!=PatriotFuse.Payload;
    }
#endif

    // Both engines build a visibility snapshot before damage starts. Extend
    // the actual queue so the native wave still owns damage, fire, timing,
    // single-hit tracking and save/load. Never spawn a secondary explosion.
#if SD_CE
    [HarmonyPatch(typeof(ExplosionCE),nameof(ExplosionCE.StartExplosionCE))]
#else
    [HarmonyPatch(typeof(Explosion),nameof(Explosion.StartExplosion))]
#endif
    static class HellbombWalls {
        static readonly AccessTools.FieldRef<Explosion,List<IntVec3>> Pending=
            AccessTools.FieldRefAccess<Explosion,List<IntVec3>>("cellsToAffect");

        static void Postfix(Explosion __instance){
            if(__instance.projectile?.defName!=PatriotFuse.Payload||!__instance.Spawned)return;
            var cells=Pending(__instance);
            int count=GenRadial.NumCellsInRadius(__instance.radius);
            if(cells.Count==0||cells.Count>=count)return;
            var center=__instance.Position;
            var map=__instance.Map;
            var visible=new HashSet<IntVec3>(cells);
            int original=cells.Count;
            for(int i=1;i<count;i++){
                var target=center+GenRadial.RadialPattern[i];
                if(!target.InBounds(map)||visible.Contains(target))continue;
                // Each 500 HP of cover costs 2.4 cells for the 5000/24
                // payload. Charge only intervening walls, never the target.
                float budget=__instance.damAmount*(1f-center.DistanceTo(target)/__instance.radius);
                if(CanBreach(center,target,map,budget))cells.Add(target);
            }
            // Both engines consume the list from the end. For oblique rays
            // two successive cells can be due on the same tick. Hit the nearer
            // wall first, otherwise its intact state may block the next cell.
            if(cells.Count!=original)
                cells.Sort((a,b)=>center.DistanceToSquared(b).CompareTo(center.DistanceToSquared(a)));
        }

        static bool CanBreach(IntVec3 center,IntVec3 target,Map map,float budget){
            bool covered=false;
            foreach(var cell in GenSight.PointsOnLineOfSight(center,target)){
                if(cell==center||cell==target)continue;
                var wall=cell.GetEdifice(map);
                if(wall==null||wall.CanBeSeenOver())continue;
                if(!wall.def.destroyable||!wall.def.useHitPoints)return false;
                budget-=wall.HitPoints;
                if(budget<=0f)return false;
                covered=true;
            }
            return covered;
        }
    }

    // Predicted penetration is conditional. Armor, other mods or a newly
    // closed door can leave cover in place when the wave actually arrives.
    [HarmonyPatch(typeof(Explosion),"AffectCell")]
    static class HellbombBreachCheck {
        static bool Prefix(Explosion __instance,IntVec3 __0)=>
            __instance.projectile?.defName!=PatriotFuse.Payload||
            GenSight.LineOfSight(__instance.Position,__0,__instance.Map,true);
    }
}
