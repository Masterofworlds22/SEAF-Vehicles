using System.Collections.Generic;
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
        internal const string SpentReason="The only Patriot delivery for this hire has been used.";
        internal static bool Spent(ContractRecord contract)=>
            contract?.sentryReadyTicks?.ContainsKey(PatriotCall.Kind)==true;
        internal static string Stock(ContractRecord contract)=>Spent(contract)?"0/1":"1/1";
        static void Postfix(K __0,ref bool __result){
            if(__0==PatriotCall.Kind)__result=true;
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
            bool inbound=__2==PatriotCall.Kind;
            if(inbound||(__2==K.Activate&&ArrivalWarmup.Equipped(__1)))
                ArrivalWarmup.ReadyOn(__5.map,inbound);
        }
        static bool Prefix(GameComponent_SD __instance,Pawn __0,ContractRecord __1,K __2,
                           ref CallRecord __5,ref string __6,ref bool __result){
            if(__2!=PatriotCall.Kind||!PatriotCharge.Spent(__1))return true;
            if(__1.preparedKind==__2)__instance.ReleaseReservation(__1,__0);
            __5=null;__6=PatriotCharge.SpentReason;__result=false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Dialog_SDContract),nameof(Dialog_SDContract.StatisticsText))]
    static class PatriotTerms {
        static void Postfix(StratagemDef __0,ref string __result){
            if(__0.kind==PatriotCall.Kind)
                __result="Call-in "+SDService.Seconds(__0.callInTicks)+"\n1 delivery per hire";
        }
    }

    [HarmonyPatch(typeof(StratagemPhases),nameof(StratagemPhases.For),new[]{typeof(ContractRecord),typeof(K),typeof(Map)})]
    static class PatriotAvailability {
        static void Postfix(ContractRecord __0,K __1,ref SDStratagemPresentation __result){
            if(__1!=PatriotCall.Kind||!PatriotCharge.Spent(__0))return;
            // Preserve the actual activation, descent and impact clocks.
            if(__result.Phase is SDStratagemPhase.Ready or SDStratagemPhase.Cooldown)
                __result=new SDStratagemPresentation(SDStratagemPhase.Unavailable,0f,0,0,__result.CallId);
        }
    }

    [HarmonyPatch(typeof(SDCommands),"AvailabilityStatus")]
    static class PatriotBadge {
        // Super Destroyer 0.4.95 added a leading caller. Both signatures retain c and kind.
        static void Postfix(ContractRecord c,K kind,ref SDCommands.Status __result){
            if(kind!=PatriotCall.Kind||!PatriotCharge.Spent(c))return;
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
            if(hire?.loadout?.Contains(PatriotCall.Kind)==true)__result=WithStock(__result,hire);
        }
        static IEnumerable<Gizmo> WithStock(IEnumerable<Gizmo> items,ContractRecord hire){
            foreach(var g in items){
                if(g is Command_SDStatus cmd&&cmd.defaultLabel==SDCommands.ShortLabel(PatriotCall.Kind)&&
                   cmd.icon==SDCommands.Icon(PatriotCall.Kind))
                    cmd.stock=()=>PatriotCharge.Stock(hire);
                yield return g;
            }
        }
    }
}
