#if SD_CE
using System;
using HarmonyLib;
using UnityEngine;
using Verse;
using Vehicles;

namespace Patriot {
    // Keep the order (including an intended pawn for CE height) separate from
    // the precise map point. Never change GenSight, pawn AI or CE collision.
    static partial class Scene {
        static LocalTargetInfo pilotOrder;
        static Vector3 pilotPoint;

        internal static bool ManualPoint(VehicleTurret mount,LocalTargetInfo order,out Vector3 point){
            point=pilotPoint;
            return Piloting&&input!=null&&(mount==input.Gun||mount==input.Pod)&&
                pilotOrder.IsValid&&order==pilotOrder;
        }
        static void ReleasePoint()=>pilotOrder=LocalTargetInfo.Invalid;
        // CE uses DrawPos for both horizontal axes of a pawn's bounds.
        // Resolve collision height once at launch, outside the pointer loop.
        static Vector3 PilotFocus(LocalTargetInfo target)=>target.Thing is Pawn pawn
            ?pawn.DrawPos.Yto0():pointerWorld.Yto0();
        static int sampleTick=-1;
        static Vector3 sampledCenter,velocity;
        static bool leading;
        static void SetPoint(LocalTargetInfo target){
            var center=PilotFocus(target);
            pilotPoint=center;leading=false;
            // CE collides against DrawPos. Observe the same point per game
            // tick, ignoring camera frame rate, teleports and hit reactions.
            int dt=Now-sampleTick;
            if(target.Thing is Pawn pawn&&pawn.pather?.MovingNow==true&&!pawn.Downed){
                if(pilotOrder!=target||sampleTick<0||dt<0||dt>6)velocity=Vector3.zero;
                else if(dt>0){
                    var step=(center-sampledCenter)/dt;
                    velocity=step.sqrMagnitude>.04f?Vector3.zero:Vector3.Lerp(velocity,step,.45f);
                }
                if(dt!=0||pilotOrder!=target){sampleTick=Now;sampledCenter=center;}
                // Steer the visible gun before firing. The native turn rate,
                // bore at release, cover and CE flight still decide the hit.
                int side=held[0]&&input.GunOK?0:held[1]&&input.PodOK?1:-1;
                if(side>=0&&OnCursor(target)&&velocity.sqrMagnitude>1e-6f){
                    float speed=input.Socket(side).def.projectile.projectile.speed;
                    float range=(center-ExitFor(vehicle,side,input.Center)).magnitude;
                    // The pointer sample feeds the pose before the visible
                    // bore can fire. Allow one tick for sampling and up to
                    // two for the pose and first release (CE crossing test).
                    float ticks=range*60f/Mathf.Max(1f,speed)+3f;
                    var prediction=center+Vector3.ClampMagnitude(velocity*ticks,1.5f);
                    if(prediction.ToIntVec3().InBounds(Map)&&(!input.GunOK||SafePoint(input.Gun,prediction))&&
                       (!input.PodOK||SafePoint(input.Pod,prediction))){
                        pilotPoint=prediction;leading=true;
                    }
                }
            }else{sampleTick=-1;velocity=Vector3.zero;}
            pilotOrder=target;
        }
        // Leading across a cell edge must keep the pawn's CE elevation.
        // While sweeping past it the bore can still be pointed elsewhere.
        internal static bool AtIntercept(VehiclePawn source,Pawn pawn,Vector3 bore)=>
            source==vehicle&&Piloting&&leading&&(held[0]||held[1])&&pilotOrder.Thing==pawn&&
            (bore-pilotPoint).sqrMagnitude<=.25f*.25f;
        internal static void DirectMount(VehicleTurret mount){
            if(!ManualPoint(mount,mount.targetInfo,out var point))return;
            var delta=point-mount.TurretLocation;
            mount.TurretRotationTargeted=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
        }
        internal static bool SafePoint(VehicleTurret mount,Vector3 point){
            var delta=(point-mount.TurretLocation).Yto0();
            float near=mount.MinRange;
            return delta.sqrMagnitude>=near*near&&delta.sqrMagnitude<=mount.MaxRange*mount.MaxRange&&
                !mount.vehicle.OccupiedRect().Contains(point.ToIntVec3())&&mount.AngleBetween(point);
        }
    }

    // VF tests LOS on assignment AND when a turret ticks. Only signed-off
    // manual orders for this pilot may launch into an obstruction. The round
    // still starts at the arm and uses CE's normal trajectory and collisions.
    [HarmonyPatch]
    static class PilotFireLane {
        static System.Reflection.MethodBase TargetMethod()=>AccessTools.Method(typeof(TargetingHelper),
            nameof(TargetingHelper.TargetMeetsRequirements),new[]{typeof(VehicleTurret),typeof(IntVec3),
                typeof(LocalTargetInfo),typeof(IntVec3).MakeByRefType()});
        static bool Prefix(VehicleTurret __0,LocalTargetInfo __2,ref IntVec3 __3,ref bool __result){
            if(!Scene.ManualPoint(__0,__2,out var point))return true;
            var v=__0.vehicle;
            __3=__2.Cell;
            __result=v.Spawned&&point.ToIntVec3().InBounds(v.Map)&&__3.InBounds(v.Map)&&
                (!__2.HasThing||__2.Thing!=v&&__2.Thing.Spawned&&__2.Thing.Map==v.Map)&&
                Scene.SafePoint(__0,point);
            return false;
        }
    }

    // VF reads the desired yaw before slewing, then recomputes it on lock
    // and while warming up. Keep its rate, rotation lock and queue intact.
    [HarmonyPatch(typeof(VehicleTurret),"TurretRotationTick")]
    static class PilotSlew {
        static void Prefix(VehicleTurret __instance)=>Scene.DirectMount(__instance);
    }
    [HarmonyPatch(typeof(VehicleTurret),nameof(VehicleTurret.AlignToTargetRestricted))]
    static class PilotLock {
        static void Postfix(VehicleTurret __instance)=>Scene.DirectMount(__instance);
    }
    [HarmonyPatch(typeof(VehicleTurret),"TurretTargeterTick")]
    static class PilotWarmup {
        static void Postfix(VehicleTurret __instance)=>Scene.DirectMount(__instance);
    }
}
#endif
