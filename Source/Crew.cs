using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Vehicles;
using UnityEngine;

namespace Patriot {
    static partial class Scene {
        // The VF seat is authoritative, including transfers through its own UI.
        // VF owns the pawn and magazines. Super Destroyer owns the pilot contract.
        static readonly AccessTools.FieldRef<CompVehicleTurrets,List<CompVehicleTurrets.TurretData>> NativeQueue=
            AccessTools.FieldRefAccess<CompVehicleTurrets,List<CompVehicleTurrets.TurretData>>("turretQueue");
        static Pawn Entering;
        static bool heldControls;
        static Pawn Occupant(VehiclePawn v)=>v.AllPawnsAboard.Count==1?v.AllPawnsAboard[0]:null;
        static bool CanOperateCab(Pawn p)=>p!=null&&!p.Dead&&!p.Downed&&!p.InMentalState&&p.Faction==Faction.OfPlayer&&
            p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);
        internal static bool LampsPowered(VehiclePawn v)=>CanOperateCab(Occupant(v))&&v.CompFueledTravel?.EmptyTank!=true;
        static bool Fit(Pawn p)=>CanOperateCab(p)&&!p.WorkTagIsDisabled(WorkTags.Violent);
        static void ReleaseSystems(bool stopWalking=true){
            LeavePilot();
            CancelBeacon();
            ResetInput();
            if(stopWalking)Stop();
            if(input==null||!vehicle.Spawned||!stopWalking&&unit.Fire.Automatic)return;
            if(Busy)CancelVolley(unit);
            ClearAim();
            unit.Fire.firstInBurst=false;
        }
        static void CrewUpdate(){
            DriveCockpit(unit);
            var current=Occupant(vehicle);
            bool changed=Launcher.Pilot!=current;
            if(changed||heldControls&&!Launcher.Seated){
                ReleaseSystems();
                Launcher.Bind(unit,current);
                if(changed&&current!=null){
                    if(current==Entering&&Find.Selector.SingleSelectedThing!=vehicle)SelectSuit();
                    Entering=null;
                }else if(!Fit(current)&&vehicle.Drafted)vehicle.ignition.Drafted=false;
            }
            heldControls=Launcher.Seated;
            if(Entering?.Destroyed==true)Entering=null;
        }
        static string BoardReason(Pawn p,VehiclePawn v){
            if(!Playing||v==null||!v.Spawned||v.Map!=Map||v.Faction!=Faction.OfPlayer||v.def.defName!="SEAF_EXO45_Patriot")
                return "Choose a friendly Patriot on this map.";
            if(SealedTank.Unavailable(v))return SealedTank.Reason(v);
            if(v.AllPawnsAboard.Count!=0)return "There is already a pilot aboard.";
            if(!Fit(p)||!p.Spawned||p.Map!=Map||!p.IsColonistPlayerControlled||p.drafter==null)
                return "Choose an able colonist who can fight and operate the controls.";
            var role=v.GetHandler("pilot");
            if(role==null||!role.AreSlotsAvailableAndReservable)return "Another pawn has reserved this seat.";
            if(!role.CanOperateRole(p)||!v.IdeoAllowsBoarding(p))return "This pawn cannot operate this vehicle.";
            if(!p.CanReach(v,PathEndMode.Touch,Danger.Deadly))return "No clear route to the hatch.";
            return null;
        }
        static bool Board(Pawn p,VehiclePawn v){
            var reason=BoardReason(p,v);
            if(reason!=null){Reject(reason);return false;}
            Entering=p;
            v.PromptToBoardVehicle(p,v.GetHandler("pilot"));
            // VF can finish the job synchronously when already beside the hatch.
            if(Occupant(v)==p){if(v!=vehicle)ActivateSuit(v);CrewUpdate();return true;}
            if(p.CurJob?.targetA.Thing!=v){Entering=null;Reject("The boarding order was interrupted.");return false;}
            return true;
        }
        static void PickCrew(){
            var hull=vehicle;
            Find.Targeter.BeginTargeting(new TargetingParameters{
                canTargetBuildings=false,canTargetPawns=true,canTargetLocations=false,canTargetSelf=false,
                canTargetAnimals=false,canTargetMechs=false,mapObjectTargetsMustBeAutoAttackable=false
            },choice=>Board(choice.Thing as Pawn,hull),caster:hull);
        }
        static void PickSuit(Pawn chosen){
            Find.Targeter.BeginTargeting(new TargetingParameters{
                canTargetBuildings=false,canTargetPawns=true,canTargetLocations=true,canTargetSelf=false,
                mapObjectTargetsMustBeAutoAttackable=false
            },choice=>{
                var target=choice.Thing as VehiclePawn;
                if(target==null&&choice.Cell.InBounds(Map))target=choice.Cell.GetThingList(Map).OfType<VehiclePawn>().FirstOrDefault();
                Board(chosen,target);
            },caster:chosen);
        }
        static string ExitReason(){
            if(!Playing||Occupant(vehicle)==null)return "The cockpit is empty.";
            if(input.Moving||input.Delta.sqrMagnitude>.000001f)return "Bring the Patriot to a stop before leaving.";
            if(Busy&&!unit.Fire.Automatic)return "Finish the burst before leaving.";
            foreach(var cell in GenAdj.OccupiedRect(vehicle).ExpandedBy(1).EdgeCells)
                if(cell.InBounds(Map)&&cell.Standable(Map)&&cell.GetFirstPawn(Map)==null&&!cell.ContainsTrap(Map))return null;
            return "Clear an adjacent cell for the pilot.";
        }
        static void Dismount(){
            var reason=ExitReason();
            if(reason!=null){Reject(reason);return;}
            Pawn pilot=Occupant(vehicle);
            ReleaseSystems();
            if(vehicle.Drafted)vehicle.ignition.Drafted=false;
            vehicle.DisembarkPawn(pilot);
            CrewUpdate();
            if(!pilot.Spawned||pilot.Map!=Map||vehicle.AllPawnsAboard.Contains(pilot)){
                Reject("The pilot could not disembark.");return;
            }
            if(Fit(pilot)&&pilot.drafter!=null)pilot.drafter.Drafted=true;
            Find.Selector.ClearSelection();
            Find.Selector.Select(pilot,false,false);
        }
        static Command_Action SeatCommand(){
            var pilot=Occupant(vehicle);
            var cmd=new Command_Action{
                Order=-82,icon=vehicle.def.uiIcon,defaultLabel=pilot==null?"Board Patriot":"Disembark",
                defaultDesc=pilot==null?"Choose a colonist. They will walk to the hatch and take the pilot seat.":
                    "Put "+pilot.LabelShort+" on foot. Cancels uncommitted calls and releases both triggers.",
                action=pilot==null?PickCrew:Dismount
            };
            string warning=pilot!=null?ExitReason():SealedTank.Unavailable(vehicle)?SealedTank.Reason(vehicle):null;
            if(warning!=null)cmd.Disable(warning);
            return cmd;
        }
        internal static IEnumerable<Gizmo> OnFoot(Pawn p,IEnumerable<Gizmo> vanilla){
            if(Playing&&p!=null&&p.Spawned&&p.Map==Map&&p.RaceProps.Humanlike&&p.IsColonistPlayerControlled&&Fit(p)&&
                fleet.Keys.Any(v=>LocalHull(v)&&v.AllPawnsAboard.Count==0&&!SealedTank.Unavailable(v))){
                yield return new Command_Action{Order=-82,icon=vehicle.def.uiIcon,defaultLabel="Board Patriot",
                    defaultDesc="Pick an empty EXO-45 to board. The pilot keeps their own Super Destroyer contract.",
                    action=()=>PickSuit(p)};
            }
            foreach(var g in vanilla)yield return g;
        }
    }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.GetGizmos))]
    static class PilotOnFoot {
        static void Postfix(Pawn __instance,ref IEnumerable<Gizmo> __result){
            if(Scene.Playing&&__instance.RaceProps.Humanlike)__result=Scene.OnFoot(__instance,__result);
        }
    }
}
