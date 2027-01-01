using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using Vehicles;
using Verse;

namespace Patriot {
    public enum RetrofitKind { Steel, Chemfuel, Rearm, Seamless, AuxMachineGun, AuxLaser, AuxFlamer, Bolted, Welded }
    internal enum PlateKit:byte { None, Bolted, Welded }

    // Upgrade instances belong to shared defs. VF saves the node keys on the
    // vehicle and replays them after its comps and damage have been restored.
    public sealed class Retrofit:Upgrade {
        public RetrofitKind kind;
        public override bool UnlockOnLoad=>true;
        public override void Unlock(VehiclePawn vehicle,bool unlockingPostLoad)=>Apply(vehicle,true,unlockingPostLoad);
        public override void Refund(VehiclePawn vehicle)=>Apply(vehicle,false,false);
        public override void Init(UpgradeNode owner){
            base.Init(owner);
            if(kind is RetrofitKind.Seamless or RetrofitKind.AuxMachineGun or RetrofitKind.AuxLaser or RetrofitKind.AuxFlamer)return;
            // VF 1.7 draws the node description but skips UpgradeDescription.
            // Wait for the ingredient defs and translations before pricing it.
            LongEventHandler.ExecuteWhenFinished(()=>{
                string row="\n"+StatDefOf.MarketValue.LabelCap+"  "+MaterialValue(owner).ToStringMoneyOffset();
                if(!owner.description.EndsWith(row))owner.description+=row;
            });
        }
        internal static float MaterialValue(UpgradeNode node){
            if(node.ingredients==null)return 0f;
            float value=0f;
            foreach(var item in node.ingredients)value+=item.count*item.thingDef.BaseMarketValue;
            return value;
        }

        void Apply(VehiclePawn v,bool installed,bool loading){
            if(v.CompFueledTravel is not SealedTank tank)return;
            switch(kind){
                case RetrofitKind.Steel:
                    tank.steel=installed;
                    ArmorOffset(v,installed,-.2f);
                    if(v.Spawned&&!loading){
                        var list=v.Map.GetComponent<ListerVehiclesRepairable>();
                        if(installed)list.NotifyVehicleTookDamage(v);
                        else list.NotifyVehicleRepaired(v);
                    }
                    break;
                case RetrofitKind.Bolted:
                case RetrofitKind.Welded:
                    var kit=kind==RetrofitKind.Bolted?PlateKit.Bolted:PlateKit.Welded;
                    if(installed)tank.plates=kit;
                    else if(tank.plates==kit)tank.plates=PlateKit.None;
                    ArmorOffset(v,installed,kit==PlateKit.Bolted?.2f:.4f);
                    break;
                case RetrofitKind.Seamless:
                    // VF replays parent and child in either order. Resolve
                    // their effective appearance on the vehicle at draw time.
                    tank.seamless=installed;
                    return; // No market value changes to invalidate.
                case RetrofitKind.Chemfuel:
                    tank.SwitchFuel(installed,loading);
                    break;
                case RetrofitKind.AuxMachineGun:
                    tank.roofMG=installed;
                    break;
                case RetrofitKind.AuxLaser:
                    tank.roofLaser=installed;
                    break;
                case RetrofitKind.AuxFlamer:
                    tank.roofFlamer=installed;
                    break;
                case RetrofitKind.Rearm:
                    tank.rearm=installed;
                    break;
            }
            StatDefOf.MarketValue.Worker.ClearCacheForThing(v);
        }
        // VF replays upgrades in arbitrary order. Scale each offset against
        // the unmodified component (or the vehicle def for inherited stats).
        // Never scale an earlier refit, someone else's buff, or current HP.
        void ArmorOffset(VehiclePawn v,bool installed,float factor){
            foreach(var part in v.statHandler.components){
                part.AddArmorModifiers.Remove(node.key);
                if(!installed)continue;
                StatModifier Offset(DamageArmorCategoryDef category){
                    var stat=category.armorRatingStat;
                    float basis=part.props.armor?.Find(m=>m.stat==stat)?.value??v.def.GetStatValueAbstract(stat);
                    return new StatModifier{stat=stat,value=basis*factor};
                }
                part.AddArmorModifiers[node.key]=new List<StatModifier>{
                    Offset(DamageArmorCategoryDefOf.Sharp),Offset(DamageDefOf.Blunt.armorCategory)
                };
            }
            v.statHandler.MarkAllDirty();
        }
    }

    // A VehiclePawn is priced as a pawn. Add the materials after RimWorld
    // applies pawn capacities and rounds the hull price to a multiple of five.
    [HarmonyPatch]
    static class RetrofitValue {
        static float Installed(VehiclePawn v,StringBuilder details=null){
            if(!SealedTank.Orbital(v)||v.CompUpgradeTree is not { } tree)return 0f;
            float total=0f;
            foreach(var node in tree.Props.def.nodes){
                if(!tree.NodeUnlocked(node)||node.upgrades?.Exists(u=>u is Retrofit or ArmFit)!=true)continue;
                float price=Retrofit.MaterialValue(node);
                if(price<=0f)continue;
                total+=price;
                details?.AppendLine().Append(node.label).Append("  ").Append(price.ToStringMoneyOffset());
            }
            return total;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(StatWorker),nameof(StatWorker.FinalizeValue))]
        static void IncludeMaterials(StatDef ___stat,in StatRequest req,ref float val){
            if(___stat==StatDefOf.MarketValue&&req.Thing is VehiclePawn v)val+=Installed(v);
        }

        [HarmonyPostfix,HarmonyPatch(typeof(StatWorker_MarketValue),nameof(StatWorker_MarketValue.GetExplanationUnfinalized))]
        static void ExplainMaterials(StatDef ___stat,StatRequest req,ref string __result){
            if(___stat!=StatDefOf.MarketValue||req.Thing is not VehiclePawn v||!SealedTank.Orbital(v))return;
            var details=new StringBuilder();
            if(Installed(v,details)>0f)__result=__result.TrimEndNewlines()+details;
        }
    }

    // VF builds this one row from the factory def, even for individual vehicles.
    [HarmonyPatch(typeof(VehicleDef),nameof(VehicleDef.SpecialDisplayStats),new[]{typeof(VehiclePawn)})]
    static class ConvertedFuelInfo {
        static IEnumerable<VehicleStatDrawEntry> Postfix(IEnumerable<VehicleStatDrawEntry> __result,VehiclePawn __0){
            bool converted=SealedTank.Converted(__0);
            foreach(var entry in __result){
                if(converted&&entry.DisplayPriorityWithinCategory==4500&&entry.LabelCap=="VF_FuelType".Translate().CapitalizeFirst().ToString())
                    yield return new VehicleStatDrawEntry(VehicleStatCategoryDefOf.VehicleRefuelable,entry.LabelCap,ThingDefOf.Chemfuel.LabelCap,
                        "VF_FuelTypeDesc".Translate(),4500);
                else yield return entry;
            }
        }
    }
}
