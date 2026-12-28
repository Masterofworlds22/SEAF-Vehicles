using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using CH4AcKO3.VehicleTurretStabilizer;
using RimWorld;
using UnityEngine;
using Vehicles;
using Vehicles.World;
using Verse;

namespace Patriot {
    // Only the orbital def carries this comp. A locally built hull can use
    // ordinary CompFueledTravel and keep VF's service and resupply paths.
    public sealed class SealedTank:CompFueledTravel {
        const string Dry="E-710 depleted. Super Earth keeps the formula a trade secret. This tank cannot be refilled.";
        bool commissioned;
        bool enlarged;
        internal bool automaticGun=true,automaticRockets;
        internal int automaticOrder=-1;
        internal static bool Orbital(VehiclePawn v)=>v?.def?.defName=="SEAF_EXO45_Patriot";
        internal static bool Unavailable(VehiclePawn v)=>Orbital(v)&&
            (v.CompFueledTravel?.EmptyTank==true||v.AllPawnsAboard.Count==0&&MapComponent_Patriot.Armed(v));
        internal static string Reason(VehiclePawn v)=>MapComponent_Patriot.Armed(v)?"Self-destruct armed. Leave the blast area.":Dry;
        internal string Readout=>"E-710  "+Mathf.CeilToInt(FuelPercent*100f)+"%";
        void Commission(){
            allowAutoRefuel=false;
            if(commissioned)return;
            commissioned=enlarged=true;
            base.Refuel(FuelCapacity);
        }
        public override void PostGeneration(){
            base.PostGeneration();
            Commission();
        }
        public override void PostExposeData(){
            base.PostExposeData();
            // A pre-tank save has no commissioning flag. The flag persists
            // even when VF omits the default zero fuel value on a dry hull.
            Scribe_Values.Look(ref commissioned,"seafE710Commissioned");
            Scribe_Values.Look(ref enlarged,"seafE710Expanded");
            Scribe_Values.Look(ref automaticGun,"seafAutoGun",true);
            Scribe_Values.Look(ref automaticRockets,"seafAutoRockets",false);
            Scribe_Values.Look(ref automaticOrder,"seafAutoOrder",-1);
            if(Scribe.mode==LoadSaveMode.PostLoadInit){
                // VF serializes an absolute amount. Normalize pre-0.1.7 tanks
                // once. Zero stays zero even when VF omitted the fuel field.
                if(commissioned&&!enlarged){
                    float addition=Mathf.Clamp01(Fuel/100f)*FuelCapacity-Fuel;
                    if(addition>0f&&Fuel>0f)base.Refuel(addition);
                    enlarged=true;
                }
                Commission();
            }
        }
        public override void Refuel(float amount){}
        public override void Refuel(List<Thing> fuelThings){}
        public override Thing ClosestFuelAvailable(Pawn pawn)=>null;
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)=>Array.Empty<FloatMenuOption>();
        public override IEnumerable<Gizmo> CompCaravanGizmos()=>Array.Empty<Gizmo>();
        public override IEnumerable<Gizmo> CompGetGizmosExtra()=>Array.Empty<Gizmo>();
        public override IEnumerable<Gizmo> DevModeGizmos()=>Array.Empty<Gizmo>();
        public override string CompInspectStringExtra()=>Readout+(EmptyTank?"  ·  depleted, cannot refuel":"  ·  sealed");
        public override void CompCaravanInspectString(StringBuilder text)=>text.AppendLine(CompInspectStringExtra());
        public override AcceptanceReport CanMove(FloatMenuContext context)=>Unavailable(Vehicle)?new AcceptanceReport(Reason(Vehicle)):base.CanMove(context);
        public override AcceptanceReport CanDraft()=>Unavailable(Vehicle)?new AcceptanceReport(Reason(Vehicle)):base.CanDraft();
        public override void ConsumeFuelWorld(){
            if(Vehicle.GetVehicleCaravan()?.vehiclePather.MovingNow==true)base.ConsumeFuelWorld();
        }
        public override void ConsumeFuel(float amount){
            if(amount<=0||EmptyTank)return;
            float before=FuelPercent;
            base.ConsumeFuel(amount);
            if(!Vehicle.Spawned||Vehicle.Faction!=Faction.OfPlayer)return;
            if(EmptyTank){
                if(Vehicle.Drafted)Vehicle.ignition.Drafted=false;
                Messages.Message("Patriot out of E-710. Disembark the pilot.",Vehicle,MessageTypeDefOf.NegativeEvent,false);
            }else if(before>.2f&&FuelPercent<=.2f)
                Messages.Message("Patriot low on E-710. 20% remaining.",Vehicle,MessageTypeDefOf.CautionInput,false);
        }
    }

    sealed class FuelCommand:Command_Action {
        internal VehiclePawn hull;
        public override string TopRightLabel=>(hull.CompFueledTravel as SealedTank)?.Readout;
    }

    // Feed the actual walker state into the multiplier used by BOTH the
    // VP inspector and the VF consumption hook. VP still owns engine power.
    [HarmonyPatch]
    static class WalkerFuelRate {
        static readonly AccessTools.FieldRef<object,float> Rate=AccessTools.FieldRefAccess<object,float>(
            AccessTools.Field(AccessTools.TypeByName("CH4AcKO3.VehicleTurretStabilizer.VehiclePhysicsBody"),"FuelBurnMultiplier"));
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(VehiclePhysicsEngine),"UpdateStationaryEnginePower");
            yield return AccessTools.Method(typeof(VehiclePhysicsEngine),"UpdateMovingEnginePower");
        }
        static void Postfix(VehiclePawn __0,object __1){
            if(__1!=null&&SealedTank.Orbital(__0)&&__0.Spawned)
                Rate(__1)=__0.Drafted&&!__0.CompFueledTravel.EmptyTank?(VehicleInput.Walking(__0)?1f:.25f):0f;
        }
    }
    [HarmonyPatch(typeof(HealthUtility),nameof(HealthUtility.GetGeneralConditionLabel))]
    static class HullCondition {
        static void Postfix(Pawn __0,ref string __result){
            if(__0 is not VehiclePawn v||!SealedTank.Orbital(v))return;
            bool damaged=__result=="VF_healthLabel_Injured".TranslateSimple();
            if(!damaged&&__result!="VF_healthLabel_Healthy".TranslateSimple())return;
            if(MapComponent_Patriot.Armed(v))__result="Armed";
            else if(v.Spawned&&v.CompFueledTravel?.EmptyTank==true)__result="Out of E-710";
            else if(damaged)__result="Damaged";
        }
    }

    [HarmonyPatch(typeof(CompFueledTravel),"get_Refunds")]
    static class NoFuelSalvage {
        static bool Prefix(CompFueledTravel __instance,ref IEnumerable<(ThingDef,float)> __result){
            if(__instance is not SealedTank)return true;
            __result=Array.Empty<(ThingDef,float)>();
            return false;
        }
    }
    [HarmonyPatch]
    static class NoTankTransfer {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(CompFueledTravel),"EjectFuel");
            yield return AccessTools.Method(typeof(CompFueledTravel),"ConsumeFuelFromInventory");
            yield return AccessTools.PropertyGetter(typeof(CompFueledTravel),"CanEjectFuel");
        }
        static bool Prefix(CompFueledTravel __instance)=>__instance is not SealedTank;
    }
    [HarmonyPatch]
    static class NoResupplyJobs {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(WorkGiver_RefuelVehicle),"CanRefuel");
            yield return AccessTools.Method(typeof(WorkGiver_RefuelVehicleTurret),"JobAvailable");
        }
        static bool Prefix(VehiclePawn __1)=>!SealedTank.Orbital(__1);
    }
    [HarmonyPatch(typeof(VehicleStatHandler),"get_NeedsRepairs")]
    static class NoRepairJobs {
        static bool Prefix(VehiclePawn ___vehicle)=>!SealedTank.Orbital(___vehicle);
    }
    // World caravans bypass VehicleStatHandler.NeedsRepairs and directly
    // scan every component, which otherwise advertises a perpetual repair job.
    [HarmonyPatch(typeof(VehicleCaravan),nameof(VehicleCaravan.RecacheStatAverages))]
    static class CaravanService {
        static readonly Action<VehicleCaravan,bool> SetRepairFlag=
            AccessTools.PropertySetter(typeof(VehicleCaravan),nameof(VehicleCaravan.VehiclesNeedRepairs))
                .CreateDelegate<Action<VehicleCaravan,bool>>();
        static void Postfix(VehicleCaravan __instance){
            if(!__instance.VehiclesNeedRepairs)return;
            var vehicles=__instance.VehiclesListForReading;
            if(!vehicles.Exists(SealedTank.Orbital))return;
            foreach(var v in vehicles){
                if(SealedTank.Orbital(v))continue;
                foreach(var c in v.statHandler.ComponentsPrioritized)if(c.HealthPercent<1)return;
            }
            SetRepairFlag(__instance,false);
        }
    }
    [HarmonyPatch(typeof(VehicleComponent),"HealComponent")]
    static class NoFieldRepairs {
        static bool Prefix(VehicleComponent __instance)=>!SealedTank.Orbital(__instance.vehicle);
    }
    // VF's inventory, caravan, chamber unloading and automatic reload APIs
    // can all bypass the usual reload button. The landing code supplies the
    // initial magazines directly and never runs again on a load or re-entry.
    [HarmonyPatch]
    static class FixedMagazines {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(VehicleTurret),"Reload",new[]{typeof(ThingDef),typeof(bool)});
            foreach(var method in new[]{"AutoReload","ReloadInternal","TryClearChamber","SetMagazineCount"})
                yield return AccessTools.Method(typeof(VehicleTurret),method);
        }
        static bool Prefix(VehicleTurret __instance)=>!SealedTank.Orbital(__instance.vehicle);
    }
    [HarmonyPatch]
    static class LockedHull {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.PropertyGetter(typeof(VehiclePawn),"CanMove");
            yield return AccessTools.Method(typeof(VehiclePawn),"BoardPawn");
            yield return AccessTools.Method(typeof(VehiclePawn),"TryAddPawn",new[]{typeof(Pawn),typeof(VehicleRoleHandler)});
            yield return AccessTools.Method(typeof(VehiclePawn),"PromptToBoardVehicle");
        }
        static bool Prefix(VehiclePawn __instance)=>!__instance.Spawned||!SealedTank.Unavailable(__instance);
    }
}
