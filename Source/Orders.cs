using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Vehicles;
using UnityEngine;
using SuperDestroyer;

namespace Patriot {
    static partial class Scene {
        static void Reject(string reason)=>Messages.Message(reason,MessageTypeDefOf.RejectInput,false);
        static bool Aim(LocalTargetInfo target,bool quiet=false){
            if(!Launcher.Seated||!target.IsValid||!target.Cell.InBounds(Map)||target.Thing==vehicle)return false;
            // The first open tile beside a 3x3 suit is only two cells from
            // its center. Keep the muzzle and order out of the suit itself.
            if(vehicle.OccupiedRect().Contains(target.Cell)&&!(target.Thing is Pawn victim&&
               !vehicle.OccupiedRect().Contains(victim.DrawPos.ToIntVec3()))){
                if(!quiet)Reject("Choose a target outside the Patriot's footprint.");
                return false;
            }
            if(!unit.Fire.Automatic&&Busy&&!(quiet&&SteeringDuringSpin)){if(!quiet)Reject("Finish the current burst before changing targets.");return false;}
#if SD_CE
            if(quiet&&Piloting)SetPoint(target);
#endif
            if(!input.Accepts(target)){
                if(!quiet)Reject(input.Armed?"The working weapons need a clear shot within 48 cells.":"Both weapon arms are destroyed.");return false;
            }
            RelinquishAuto(unit);
            if(quiet&&input.Targeted&&input.Lead.targetInfo==target)return true;
            var last=input.Targeted?input.Point:input.Center+Vector3.right*12;
            permits[0]=permits[1]=0;
            input.Assign(target);unit.Retarget(last);
            return true;
        }
        static void TrackOrders(){
            // VF clears the mount that ran dry. Keep it tracking the other
            // mount's valid order without authorizing a shot or undoing Cancel.
            if(!input.Targeted&&input.GunOK&&input.PodOK&&Launcher.Seated&&input.Gun.HasAmmo!=input.Pod.HasAmmo){
                var live=input.Gun.HasAmmo?input.Gun:input.Pod;
                var dry=live==input.Gun?input.Pod:input.Gun;
                if(!dry.targetInfo.IsValid&&live.targetInfo.IsValid&&!dry.TurretDisabled&&
                   TargetingHelper.TargetMeetsRequirements(dry,live.targetInfo,out _)){
                    dry.SetTarget(live.targetInfo);
                    input.ReadTarget();
                }
            }
            if(!input.Targeted){
                permits[0]=permits[1]=0;
            }
        }
        static bool MoveTo(IntVec3 destination){
            if(!Playing||!Launcher.Seated||!vehicle.CanMoveFinal)return false;
            return vehicle.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,destination),JobTag.Misc);
        }
        static void Stop(){
            if(Playing&&vehicle.CurJob?.def==JobDefOf.Goto)vehicle.jobs.StopAll();
        }
        static bool aimPicking;
        static bool CanClearAim=>!unit.Fire.Automatic&&(aimPicking||input.Gun.targetInfo.IsValid||input.Pod.targetInfo.IsValid||
            permits[0]>0||permits[1]>0||Busy);
        static void ClearAim(){
            RelinquishAuto(unit);
            if(aimPicking&&Find.Targeter.IsTargeting)Find.Targeter.StopTargeting();
            CancelPulls();
            input.Gun.SetTarget(LocalTargetInfo.Invalid);
            input.Pod.SetTarget(LocalTargetInfo.Invalid);
            input.ReadTarget();
        }
        internal static void AimKey(Event e){
            if(e?.type!=EventType.KeyDown||e.keyCode!=KeyCode.Escape||!Current.Game.PlayerHasControl||
               Find.Selector.SingleSelectedThing!=vehicle||!WalkerPhysics.KeysFree()||
               Find.WindowStack.AnyWindowAbsorbingAllInput||Find.Targeter.IsTargeting||!CanClearAim)return;
            ClearAim();e.Use();
        }
        static void PickAim(){
            RelinquishAuto(unit);
            Find.Targeter.BeginTargeting(new TargetingParameters{
                canTargetBuildings=true,canTargetPawns=true,canTargetLocations=true,canTargetSelf=false,
                mapObjectTargetsMustBeAutoAttackable=false
            },target=>Aim(target),caster:vehicle,actionWhenFinished:()=>aimPicking=false);
            aimPicking=true;
        }
        static Command_Action CancelAimCommand()=>new Command_Action{
            Order=-79.5f,defaultLabel="Cancel aim",icon=TexCommand.ClearPrioritizedWork,
            defaultDesc="Release both targets and cancel pending shots. Esc also clears a locked aim.",action=ClearAim
        };
        static Command_Action AimCommand()=>new Command_Action{
            Order=-80,defaultLabel=input.GunOK&&input.PodOK?"Aim both":input.GunOK?"Aim minigun":"Aim rockets",defaultDesc="Select a building, pawn or map cell. Each trigger fires separately.",
            icon=TexCommand.Attack,
            action=PickAim
        };
        internal static IEnumerable<Gizmo> Controls(IEnumerable<Gizmo> normal){
            if(Playing){
                yield return DestructCommand(vehicle);
                // Keep the second click in the same slot, including in Pilot mode.
                yield return SeatCommand();
            }
            if(Playing&&Launcher.Seated){
                yield return PilotCommand();
                if(!Piloting){
                    if(input.Armed)yield return AimCommand();
                    if(CanClearAim)yield return CancelAimCommand();
                    yield return ArmCommand(0);
                    yield return ArmCommand(1);
                    yield return AutoCommand(unit,false);
                    yield return AutoCommand(unit,true);
                }
                foreach(var command in SupportCommands())yield return command;
                if(Piloting)yield break;
            }
            foreach(var g in normal)yield return g;
        }
        static Command_Action ArmCommand(int i){
            var arm=i==0?input.Gun:input.Pod;
            var cmd=new Command_Action {
                defaultLabel=(i==0?"Burst  ":"Rocket  ")+(input.Working(i)?arm.shellCount.ToString():"--"),
                defaultDesc=i==0?"Fire eight rounds from the right arm at the tracked target.":
                    "Launch a single explosive rocket at the tracked target.",
                icon=i==0?TD("Gun_Minigun").uiIcon:TD("SEAF_EXO45_Rocket").uiIcon,
                Order=-79+i,action=()=>Pull(i)
            };
            if(!input.Working(i))cmd.Disable("Weapon arm destroyed.");
            else if(!CanPull(i))cmd.Disable(SupportBusy?"Stratagem launcher in use.":!arm.HasAmmo?"Magazine empty.":
                !LockForFire?"Waiting for arm alignment.":"Weapon cycling.");
            return cmd;
        }
    }
    [HarmonyPatch(typeof(VehiclePawn),nameof(VehiclePawn.GetGizmos))]
    static class PilotGizmos {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(VehiclePawn __instance,ref IEnumerable<Gizmo> __result){
            if(Scene.Active&&Scene.InFleet(__instance))__result=Scene.VehicleCommands(__instance,__result);
        }
    }
}
