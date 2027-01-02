using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SuperDestroyer;
using Verse;
using K=SuperDestroyer.StratagemKind;

namespace Patriot {
    // SD writes this contract's keyed stamp in CommitRelease, only after it
    // spawns the ball. The Patriot has zero delay, so the stamp is the actual
    // throw tick. Presence alone spends the hire's delivery. It survives call
    // cleanup and save/load, even for a suit that has since been destroyed.
    [HarmonyPatch(typeof(SDService),nameof(SDService.UsesStoredCooldown))]
    static class PatriotCharge {
        internal static string SpentReason(K kind)=>Exosuits.Name(VehicleStratagems.Model(kind))+" has already been delivered for this hire.";
        internal static bool Spent(ContractRecord contract,K kind)=>
            contract?.sentryReadyTicks?.ContainsKey(kind)==true;
        internal static string Stock(ContractRecord contract,K kind)=>Spent(contract,kind)?"0/1":"1/1";
        static void Postfix(K __0,ref bool __result){
            if(PatriotCall.Is(__0))__result=true;
        }
    }

    // AvailableCore guards normal selection, queueing and reservation. Recheck
    // release itself in case a previously prepared order is replayed.
    [HarmonyPatch(typeof(GameComponent_SD),nameof(GameComponent_SD.CommitRelease))]
    static class PatriotRelease {
        // Use the committed call's map even when its operator is aboard a suit.
        // On release, give VF another chance if its worker wasn't ready at activation.
        static void Postfix(ContractRecord __1,K __2,CallRecord __5,bool __result){
            if(!__result||__5==null)return;
            bool inbound=PatriotCall.Is(__2);
            if(inbound||(__2==K.Activate&&ArrivalWarmup.Equipped(__1)))
                ArrivalWarmup.ReadyOn(__5.map,inbound);
        }
        static bool Prefix(GameComponent_SD __instance,Pawn __0,ContractRecord __1,K __2,
                           ref CallRecord __5,ref string __6,ref bool __result){
            if(!PatriotCall.Is(__2)||!PatriotCharge.Spent(__1,__2))return true;
            if(__1.preparedKind==__2)__instance.ReleaseReservation(__1,__0);
            __5=null;__6=PatriotCharge.SpentReason(__2);__result=false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Dialog_SDContract),nameof(Dialog_SDContract.StatisticsText))]
    static class PatriotTerms {
        static void Postfix(StratagemDef __0,ref string __result){
            if(!PatriotCall.Is(__0.kind))return;
            string load=VehicleStratagems.Model(__0.kind) switch{
                49=>"100 rounds per arm",
                51=>"25 shells, 500 flame fuel",
                55=>"6 loaded, 64 in reserve",
                _=>"1,000 rounds, 14 rockets"
            };
            __result="Call-in "+SDService.Seconds(__0.callInTicks)+"\n1 delivery per hire\n"+load;
        }
    }

    [HarmonyPatch(typeof(StratagemPhases),nameof(StratagemPhases.For),new[]{typeof(ContractRecord),typeof(K),typeof(Map)})]
    static class PatriotAvailability {
        static void Postfix(ContractRecord __0,K __1,ref SDStratagemPresentation __result){
            if(!PatriotCall.Is(__1)||!PatriotCharge.Spent(__0,__1))return;
            // Preserve the actual activation, descent and impact clocks.
            if(__result.Phase is SDStratagemPhase.Ready or SDStratagemPhase.Cooldown)
                __result=new SDStratagemPresentation(SDStratagemPhase.Unavailable,0f,0,0,__result.CallId);
        }
    }

    [HarmonyPatch(typeof(SDCommands),"AvailabilityStatus")]
    static class PatriotBadge {
        // Super Destroyer 0.4.95 added a leading caller. Both signatures retain c and kind.
        static void Postfix(ContractRecord c,K kind,ref SDCommands.Status __result){
            if(!PatriotCall.Is(kind)||!PatriotCharge.Spent(c,kind))return;
            __result.ready=false;__result.badge="USED";
            __result.duration=__result.remaining=0;
        }
    }

    // Use the native top-right stock field. The adjacent queue command may
    // display the same icon, so match the delivery label as well.
    [HarmonyPatch(typeof(SDCommands),nameof(SDCommands.Gizmos))]
    static class PatriotStock {
        static void Postfix(Pawn __0,ref IEnumerable<Gizmo> __result){
            var hire=SDService.Registry?.Active(__0);
            if(hire?.loadout?.Any(PatriotCall.Is)==true)__result=WithStock(__result,hire);
        }
        static IEnumerable<Gizmo> WithStock(IEnumerable<Gizmo> items,ContractRecord hire){
            foreach(var g in items){
                if(g is Command_SDStatus cmd)foreach(var kind in hire.loadout){
                    if(!PatriotCall.Is(kind)||cmd.defaultLabel!=SDCommands.ShortLabel(kind)||cmd.icon!=SDCommands.Icon(kind))continue;
                    cmd.stock=()=>PatriotCharge.Stock(hire,kind);
                    break;
                }
                yield return g;
            }
        }
    }
}
