using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Vehicles;
using Verse;

namespace Patriot {
    public enum RetrofitKind { Steel, Chemfuel, Rearm }

    // Upgrade instances belong to shared defs. VF saves the node keys on the
    // vehicle and replays them after its comps and damage have been restored.
    public sealed class Retrofit:Upgrade {
        public RetrofitKind kind;
        public override bool UnlockOnLoad=>true;
        public override void Unlock(VehiclePawn vehicle,bool unlockingPostLoad)=>Apply(vehicle,true,unlockingPostLoad);
        public override void Refund(VehiclePawn vehicle)=>Apply(vehicle,false,false);

        void Apply(VehiclePawn v,bool installed,bool loading){
            if(v.CompFueledTravel is not SealedTank tank)return;
            switch(kind){
                case RetrofitKind.Steel:
                    tank.steel=installed;
                    // A vehicle-wide armor offset would miss explicit limb
                    // ratings. Key each change by node, leaving current HP alone.
                    foreach(var part in v.statHandler.components){
                        part.AddArmorModifiers.Remove(node.key);
                        if(installed)part.AddArmorModifiers[node.key]=new List<StatModifier>{
                            Penalty(part,DamageArmorCategoryDefOf.Sharp),
                            Penalty(part,DamageDefOf.Blunt.armorCategory)
                        };
                    }
                    v.statHandler.MarkAllDirty();
                    if(v.Spawned&&!loading){
                        var list=v.Map.GetComponent<ListerVehiclesRepairable>();
                        if(installed)list.NotifyVehicleTookDamage(v);
                        else list.NotifyVehicleRepaired(v);
                    }
                    break;
                case RetrofitKind.Chemfuel:
                    tank.SwitchFuel(installed,loading);
                    break;
                case RetrofitKind.Rearm:
                    tank.rearm=installed;
                    break;
            }
        }
        static StatModifier Penalty(VehicleComponent part,DamageArmorCategoryDef category)=>
            new StatModifier{stat=category.armorRatingStat,value=-.2f*part.ArmorRating(category,out _)};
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
