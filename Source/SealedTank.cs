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
using Verse.AI;

namespace Patriot {
    // Keep one comp for the lifetime of the hull, including its saved gun orders.
    public sealed partial class SealedTank:CompFueledTravel {
        const string Dry="E-710 depleted. Super Earth keeps the formula a trade secret. This tank cannot be refilled.";
        // A bypassed E-710 reserve stays sealed. Never turn it into tradable fuel.
        float reserve=-1f;
        CompProperties_FueledTravel factory;
        internal bool steel,seamless,rearm,autoRearm=true;
        // Per hull, including unoccupied and temporarily empty sockets.
        internal Walker.PaintScheme Paint;
        void ExposePaint(){
            if(Scribe.mode is not (LoadSaveMode.Saving or LoadSaveMode.LoadingVars))return;
            int Field(string key,int value){
                Scribe_Values.Look(ref value,key);
                return Walker.PaintScheme.Valid(value);
            }
            var p=Paint;
            var loaded=new Walker.PaintScheme(Field("seafPaintChassis",p.Chassis),Field("seafPaintPanels",p.Panels),
                Field("seafPaintAccent",p.Accent),Field("seafPaintLeft",p.LeftArm),Field("seafPaintLeftAccent",p.LeftAccent),
                Field("seafPaintRight",p.RightArm),Field("seafPaintRightAccent",p.RightAccent));
            if(Scribe.mode==LoadSaveMode.LoadingVars)Paint=loaded;
        }
        // Derived from VF's installed node. The in-progress order is separate.
        internal PlateKit plates;
        internal static PlateKit Plates(VehiclePawn v)=>v?.CompFueledTravel is SealedTank tank?tank.plates:PlateKit.None;
        internal JobDriver_RearmPatriot Service;
        internal bool Chemfuel=>factory!=null;
        internal static bool Converted(VehiclePawn v)=>Orbital(v)&&v.CompFueledTravel is SealedTank { Chemfuel:true };
        internal static bool Repairable(VehiclePawn v)=>!Orbital(v)||v.CompFueledTravel is SealedTank { steel:true };
        internal static bool Serviceable(VehiclePawn v)=>!v.Drafted&&!MapComponent_Patriot.Armed(v)&&
            v.CompUpgradeTree?.Upgrading!=true&&(!v.Spawned||!VehicleInput.Walking(v));
        internal string FuelName=>Chemfuel?ThingDefOf.Chemfuel.label:"E-710";
        static readonly Func<object,object> CopyProps=AccessTools.Method(typeof(object),"MemberwiseClone").CreateDelegate<Func<object,object>>();
        internal void SwitchFuel(bool converted,bool loading){
            if(converted==Chemfuel)return;
            if(converted){
                if(!loading){
                    reserve=Fuel;
                    base.ConsumeFuel(Fuel);
                    allowAutoRefuel=true;
                    TargetFuelPercent=1;
                }
                // VF reads props per comp. Clone only this instance and change
                // scalar settings, leaving all shared defs and lists untouched.
                factory=Props;
                var local=(CompProperties_FueledTravel)CopyProps(factory);
                local.fuelType=ThingDefOf.Chemfuel;
                local.gizmoLabel=local.fuelType.LabelCap;
                local.autoRefuelPercent=1;
                local.targetFuelLevelConfigurable=true;
                props=local;
            }else{
                base.ConsumeFuel(Fuel);
                props=factory;
                factory=null;
                allowAutoRefuel=false;
                TargetFuelPercent=1;
                if(reserve>0)base.Refuel(reserve);
                reserve=-1;
            }
            GaitSpeed.SetPower(Vehicle,converted);
            if(!loading&&Vehicle.Spawned)base.CompTickRare();
        }
        bool commissioned;
        bool enlarged;
        internal bool automaticGun=true,automaticRockets;
        bool automaticAC,automaticAT,automaticLumberer,automaticFlak,automaticLaser=true;
        internal ref bool Automatic(ArmWeapon kind){
            switch(kind){
                case ArmWeapon.Rockets:return ref automaticRockets;
                case ArmWeapon.Autocannon:return ref automaticAC;
                case ArmWeapon.Lumberer:return ref automaticLumberer;
                case ArmWeapon.AntiTank:return ref automaticAT;
                case ArmWeapon.Flak:return ref automaticFlak;
                case ArmWeapon.GatlingLaser:return ref automaticLaser;
                default:return ref automaticGun;
            }
        }
        internal int automaticOrder=-1;
        internal static bool Orbital(VehiclePawn v)=>v?.def?.defName=="SEAF_EXO45_Patriot";
        internal static bool Unavailable(VehiclePawn v)=>Orbital(v)&&
            (v.CompFueledTravel?.EmptyTank==true||v.AllPawnsAboard.Count==0&&MapComponent_Patriot.Armed(v));
        internal static string Reason(VehiclePawn v)=>MapComponent_Patriot.Armed(v)?"Self-destruct armed. Leave the blast area.":
            Converted(v)?"Chemfuel depleted. Refuel the suit before boarding.":Dry;
        internal string Readout=>Props.gizmoLabel+"  "+Mathf.CeilToInt(FuelPercent*100f)+"%";
        void Commission(){
            if(reserve<0)allowAutoRefuel=false;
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
            Scribe_Values.Look(ref reserve,"seafSealedReserve",-1f);
            Scribe_Values.Look(ref autoRearm,"seafAutoRearm",true);
            Scribe_Values.Look(ref automaticGun,"seafAutoGun",true);
            Scribe_Values.Look(ref automaticAC,"seafAutoAC");
            Scribe_Values.Look(ref automaticFlak,"seafAutoFlak");
            Scribe_Values.Look(ref automaticAT,"seafAutoAT");
            Scribe_Values.Look(ref automaticLumberer,"seafAutoLumberer");
            Scribe_Values.Look(ref automaticLaser,"seafAutoLaser",true);
            Scribe_Values.Look(ref automaticRockets,"seafAutoRockets",false);
            ExposeRoofGun();
            ExposeArms();
            ExposePaint();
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
        public override void Refuel(float amount){
            if(Chemfuel&&amount>0)base.Refuel(amount);
        }
        public override void Refuel(List<Thing> fuelThings){
            if(Chemfuel&&Serviceable(Vehicle)&&FuelCountToFull>0&&fuelThings?.Count>0&&
                fuelThings.TrueForAll(t=>t?.def==ThingDefOf.Chemfuel&&!t.Destroyed))
                base.Refuel(fuelThings);
        }
        public override Thing ClosestFuelAvailable(Pawn pawn)=>Chemfuel?base.ClosestFuelAvailable(pawn):null;
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)=>
            Chemfuel&&WorkGiver_RefuelVehicle.CanRefuel(pawn,Vehicle,true)?base.CompFloatMenuOptions(pawn):Array.Empty<FloatMenuOption>();
        public override IEnumerable<Gizmo> CompCaravanGizmos()=>Chemfuel?base.CompCaravanGizmos():Array.Empty<Gizmo>();
        public override IEnumerable<Gizmo> CompGetGizmosExtra(){
            if(Chemfuel)foreach(var gizmo in base.CompGetGizmosExtra())yield return gizmo;
            if(rearm&&Vehicle.Faction==Faction.OfPlayer)yield return Rearm.Command(this);
        }
        public override IEnumerable<Gizmo> DevModeGizmos()=>Array.Empty<Gizmo>();
        public override string CompInspectStringExtra(){
            string status=Chemfuel?Readout+"  ·  80% top speed":Readout+(EmptyTank?"  ·  depleted, cannot refuel":"  ·  sealed");
            if(steel)status+="  ·  steel plating";
            if(rearm)status+="\n"+Rearm.Summary(Vehicle);
            return status;
        }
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
                Messages.Message(Exosuits.Name(factoryId)+" out of "+FuelName+". Disembark the pilot.",Vehicle,MessageTypeDefOf.NegativeEvent,false);
            }else if(before>.2f&&FuelPercent<=.2f)
                Messages.Message(Exosuits.Name(factoryId)+" low on "+FuelName+". 20% remaining.",Vehicle,MessageTypeDefOf.CautionInput,false);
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
            else if(v.Spawned&&v.CompFueledTravel?.EmptyTank==true)__result=SealedTank.Converted(v)?"Out of chemfuel":"Out of E-710";
            else if(damaged)__result="Damaged";
        }
    }

    [HarmonyPatch(typeof(CompFueledTravel),"get_Refunds")]
    static class NoFuelSalvage {
        static bool Prefix(CompFueledTravel __instance,ref IEnumerable<(ThingDef,float)> __result){
            if(__instance is not SealedTank { Chemfuel:false })return true;
            __result=Array.Empty<(ThingDef,float)>();
            return false;
        }
    }
    [HarmonyPatch]
    static class NoTankTransfer {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(CompFueledTravel),"EjectFuel");
            yield return AccessTools.PropertyGetter(typeof(CompFueledTravel),"CanEjectFuel");
        }
        static bool Prefix(CompFueledTravel __instance)=>__instance is not SealedTank { Chemfuel:false };
    }
    [HarmonyPatch(typeof(CompFueledTravel),"ConsumeFuelFromInventory")]
    static class TankTransfer {
        static bool Prefix(CompFueledTravel __instance,int __0){
            if(__instance is not SealedTank tank)return true;
            if(!tank.Chemfuel||__0<=0)return false;
            // Splitting a whole stack changes VF's live inventory enumerator.
            // Debit a snapshot first, even when the requested quantity is stale.
            var items=new List<Thing>(CompFueledTravel.AllFuelFromInventory(tank.Vehicle));
            int requested=Math.Min(__0,Mathf.CeilToInt(tank.FuelCapacity-tank.Fuel)),paid=0;
            foreach(var item in items){
                if(paid>=requested)break;
                int n=Math.Min(requested-paid,item.stackCount);
                item.SplitOff(n).Destroy();
                paid+=n;
            }
            if(paid>0)tank.Refuel(paid);
            return false;
        }
    }
    [HarmonyPatch]
    static class FuelJobs {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(WorkGiver_RefuelVehicle),"CanRefuel");
            yield return AccessTools.Method(typeof(WorkGiver_RemoveFuelFromVehicle),"CanRemoveFuel");
        }
        static bool Prefix(VehiclePawn __1)=>!SealedTank.Orbital(__1)||SealedTank.Converted(__1)&&SealedTank.Serviceable(__1);
    }
    [HarmonyPatch(typeof(WorkGiver_RepairVehicle),"CanBeWorkedOn")]
    static class RepairWork {
        static bool Prefix(VehiclePawn __0)=>!SealedTank.Orbital(__0)||SealedTank.Serviceable(__0);
    }
    // An upgrade or arming order can arrive after a worker has set out.
    // Interrupt only service work on this suit, leaving VF's upgrade job alone.
    [HarmonyPatch]
    static class StopUnsafeService {
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(JobDriver_RefuelVehicle),"MakeNewToils");
            yield return AccessTools.Method(typeof(JobDriver_RemoveFuelFromVehicle),"MakeNewToils");
            yield return AccessTools.Method(typeof(JobDriver_WorkVehicle),"MakeNewToils");
        }
        static void Prefix(JobDriver __instance){
            if(__instance is not (JobDriver_RepairVehicle or JobDriver_RefuelVehicle or JobDriver_RemoveFuelFromVehicle)||
                __instance.job.targetA.Thing is not VehiclePawn v||!SealedTank.Orbital(v))return;
            __instance.FailOn(()=>!v.Spawned||!SealedTank.Serviceable(v)||
                (__instance is JobDriver_RepairVehicle ? !SealedTank.Repairable(v) : !SealedTank.Converted(v)));
        }
    }
    // VF's turret jobs only fill cargo. Patriot crews service the arms directly.
    [HarmonyPatch(typeof(WorkGiver_RefuelVehicleTurret),"JobAvailable")]
    static class NoResupplyJobs {
        static bool Prefix(VehiclePawn __1)=>!SealedTank.Orbital(__1);
    }
    [HarmonyPatch(typeof(VehicleStatHandler),"get_NeedsRepairs")]
    static class NoRepairJobs {
        static bool Prefix(VehiclePawn ___vehicle)=>SealedTank.Repairable(___vehicle);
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
                if(!SealedTank.Repairable(v))continue;
                foreach(var c in v.statHandler.ComponentsPrioritized)if(c.HealthPercent<1)return;
            }
            SetRepairFlag(__instance,false);
        }
    }
    // VF stops after the first damaged component in the entire caravan.
    // A sealed hull at the front must not starve every vehicle behind it.
    [HarmonyPatch(typeof(VehicleCaravan),nameof(VehicleCaravan.RepairAllVehicles),new[]{typeof(int)})]
    static class CaravanRepairOrder {
        static readonly List<VehicleComponent> None=new();
        static List<VehicleComponent> EligibleParts(VehicleStatHandler stats){
            var parts=stats.ComponentsPrioritized;
            return parts.Count==0||SealedTank.Repairable(parts[0].vehicle)?parts:None;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)=>
            Transpilers.MethodReplacer(code,
                AccessTools.PropertyGetter(typeof(VehicleStatHandler),nameof(VehicleStatHandler.ComponentsPrioritized)),
                AccessTools.Method(typeof(CaravanRepairOrder),nameof(EligibleParts)));
    }
    [HarmonyPatch(typeof(VehicleComponent),"HealComponent")]
    static class NoFieldRepairs {
        static bool Prefix(VehicleComponent __instance)=>SealedTank.Repairable(__instance.vehicle);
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
