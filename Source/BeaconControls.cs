using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using UnityEngine;
using SuperDestroyer;

namespace Patriot {
    static partial class Scene {
        static bool choosingBeacon;
        static bool SupportBusy=>choosingBeacon||Launcher.Armed;
        static IEnumerable<Command_Action> SupportCommands(){
            var hire=SDService.Registry?.Active(Launcher.Pilot);
            if(hire==null)yield break;
            foreach(var kind in EquipmentCatalogue.CommandKinds(hire).Distinct())
                yield return SupportCommand(hire,kind);
            if(!Launcher.Armed)yield break;
            var head=SDSequencer.Inspect(Launcher.Pilot);
            if(head.Count>0)yield return QueueCommand(Launcher.Pilot,head);
        }
        // Same progress meter and ordering as the on-foot queue. Keep the
        // mounted picker and cancel path, which also release the arm controls.
        static Command_SDStatus QueueCommand(Pawn pilot,StratagemQueueSnapshot head){
            return new Command_SDStatus{
                Order=-77,defaultLabel="Stratagem queue ("+head.Count+")",
                defaultDesc=SDSequencer.QueueDescription(pilot)+
                    "\nClick to cancel all unthrown calls. Airborne beacons continue to their targets.",
                icon=SDCommands.Icon(head.Kind),whiteIcon=SDCommands.WhiteIcon(head.Kind),
                frameColor=SDCommands.IconFrameColor(head.Kind),
                action=()=>{if(Launcher.Pilot==pilot)CancelBeacon();},
                status=()=>QueueProgress(SDSequencer.Inspect(pilot))
            };
        }
        static SDCommands.Status QueueProgress(StratagemQueueSnapshot head){
            bool handling=head.Phase==StratagemPreparationPhase.Handling;
            int duration=handling?SDSequencer.HandlingTicks:head.EntryTicks;
            int left=Math.Max(0,duration-(handling?head.HandlingElapsed:head.EntryElapsed));
            return new SDCommands.Status{
                badge=head.Count==0?"CLEAR":head.Phase==StratagemPreparationPhase.Queued?"QUEUED":
                    handling?"THROWING":"CODE "+head.InputAudioCursor+"/"+StratagemDef.For(head.Kind).InputCount,
                remaining=left,duration=duration,
                presentation=new SDStratagemPresentation(head.Count==0?SDStratagemPhase.Ready:SDStratagemPhase.Activating,
                    duration<=0?0f:1f-Mathf.Clamp01(left/(float)duration),left,duration)
            };
        }

        static string Unavailable(StratagemKind kind){
            if(choosingBeacon)return "Choose or cancel the current landing point first.";
            if(!Launcher.Armed&&!unit.Fire.Automatic&&(Busy||permits[0]>0||permits[1]>0))return "Finish the volley first.";
            return Launcher.Ready(kind,out var reason)?null:reason??"Stratagem unavailable.";
        }
        static string BeaconHelp(StratagemKind kind)=>PatriotCall.Is(kind)?
            Exosuits.Name(VehicleStratagems.Model(kind))+". One delivery per hire. Throwing the beacon spends the charge. Crushes everything in the 3 × 3 landing zone, including friendlies. Right-click to cancel.":
            SDCommands.ShortLabel(kind)+". Left-click a cell to queue this call. Right-click to cancel targeting.";
        // Match the stock readout on SD's on-foot buttons. The mounted EXO
        // call also has a single, non-replenishing charge per contract.
        static string SupportStock(ContractRecord hire,StratagemKind kind){
            if(PatriotCall.Is(kind))return PatriotCharge.Stock(hire,kind);
            if(kind==StratagemKind.Laser)return hire.laserCharges+"/3";
            if(EagleService.IsEagle(kind))return EagleService.Stock(hire,kind)+"/"+EagleService.MaximumStock(kind);
            if(EquipmentCatalogue.IsRepeatableWeapon(kind))return "\u221e";
            if(EquipmentCatalogue.IsWeapon(kind))return EquipmentCatalogue.WeaponSpent(hire,kind)?"0/1":"1/1";
            if(EquipmentCatalogue.IsResupply(kind))return EquipmentCatalogue.ResupplySpent(hire,kind)?"0/1":"1/1";
            return null;
        }
        static SDCommands.Status QueueBadge(SDCommands.Status state){
            // SD has already assigned the queue position. A disabled Ready
            // button would render as BLOCKED and conceal that position.
            if(state.presentation.Phase==SDStratagemPhase.Ready&&
               state.badge?.StartsWith("QUEUED ",StringComparison.Ordinal)==true)
                state.presentation=new SDStratagemPresentation(SDStratagemPhase.Activating,0f,0,0);
            return state;
        }
        static Command_SDStatus SupportCommand(ContractRecord hire,StratagemKind kind){
            var cmd=new Command_SDStatus{
                defaultLabel=SDCommands.ShortLabel(kind),defaultDesc=BeaconHelp(kind),
                icon=SDCommands.Icon(kind),whiteIcon=SDCommands.WhiteIcon(kind),
                frameColor=SDCommands.IconFrameColor(kind),
                status=()=>QueueBadge(SDCommands.SupportStatus(hire,kind)),stock=()=>SupportStock(hire,kind),
                action=()=>PickBeacon(kind)
            };
            cmd.Order=-77;
            string reason=Unavailable(kind);
            if(reason!=null)cmd.Disable(reason);
            return cmd;
        }
        static void PickBeacon(StratagemKind kind){
            string blocked=Unavailable(kind);
            if(blocked!=null){Reject(blocked);return;}
            RelinquishAuto(unit);
            Find.Targeter.BeginTargeting(SDCommands.BeaconTargetParameters(),target=>Dispatch(kind,target.Cell),
            highlightAction:target=>Launcher.Preview(kind,target.Cell),targetValidator:target=>{
                if(Launcher.Legal(kind,target.Cell,out var why))return true;
                Reject(why??"Invalid beacon position.");return false;
            },caster:vehicle,actionWhenFinished:()=>choosingBeacon=false,mouseAttachment:SDCommands.Icon(kind),
                playSoundOnAction:true,onGuiAction:null,onUpdateAction:null);
            choosingBeacon=true;
            if(Piloting)SuspendWeapons();
        }
        static void Dispatch(StratagemKind kind,IntVec3 cell){
            if(!Launcher.Request(kind,cell,out var why))Reject(why??"Launch unavailable.");
        }
        static void CancelPicker(){
            if(choosingBeacon&&Find.Targeter.IsTargeting)Find.Targeter.StopTargeting();
            choosingBeacon=false;
        }
        static void CancelBeacon(){
            CancelPicker();
            Launcher.Cancel();
        }
    }
}
