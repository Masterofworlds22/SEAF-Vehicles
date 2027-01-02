using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using SmashTools;
using SuperDestroyer;
using Vehicles;
using Verse;
using FlagImpact = SuperDestroyer.OneTrueFlagSupport.ImpactContext;

namespace Patriot {
    static partial class Scene {
        static bool FlagAtRisk(Thing t)=>t.def.defName is OneTrueFlagSupport.ItemDefName or OneTrueFlagSupport.PlantedDefName;
        static bool OnGround(Thing t)=>t.def.category is ThingCategory.Pawn or ThingCategory.Building
            or ThingCategory.Plant or ThingCategory.Item || t is Blueprint or RimWorld.Frame or Fire;

        // VF can claim a corner even when the pawn's center is outside the
        // footprint. Use the same grid for the amber warning and the impact.
        internal static bool ImpactHazard(Map map,List<IntVec3> cells){
            var vehicles=map.GetDetachedMapComponent<VehiclePositionManager>();
            foreach(var cell in cells){
                if(cell.Roofed(map)||vehicles.ClaimedBy(cell)!=null)return true;
                foreach(var t in cell.GetThingList(map))
                    if(OnGround(t)&&(!(t is Plant plant)||plant.def.plant.IsTree||plant.sown))return true;
            }
            return false;
        }
        static VehiclePawn CrushAndLand(CallRecord call,Map map,Rot4 facing){
            var site=CellRect.CenteredOn(call.beacon,3,3);
            var vehicles=map.GetDetachedMapComponent<VehiclePositionManager>();
            var struck=new HashSet<Thing>();
            var impact=OneTrueFlagSupport.ProtectionAvailable?LandingFlags.Capture(call,map):null;
            // Snapshot all nine cells before removing anything. Destruction
            // changes the thing grid and VF can eject crew outside the site.
            foreach(var cell in site){
                if(vehicles.ClaimedBy(cell) is VehiclePawn v)struck.Add(v);
                foreach(var t in cell.GetThingList(map))if(OnGround(t))struck.Add(t);
            }
            // Containers can eject living pawns onto safe neighboring tiles.
            // Snapshot their actual occupants while seats, caskets and carriers
            // still own them. Let each container do its own cleanup first.
            var inside=new HashSet<Pawn>();
            foreach(var t in struck){
                if(t is not IThingHolder holder||FlagAtRisk(t))continue;
                foreach(var item in ThingOwnerUtility.GetAllThingsRecursively(holder,false))
                    if(item is Pawn passenger&&!passenger.Dead)inside.Add(passenger);
            }
            foreach(var cell in site)if(cell.Roofed(map))map.roofGrid.SetRoof(cell,null);
            var crush=new DamageInfo(DamageDefOf.Crush,0f,0f,-1f,call.owner);
            foreach(var t in struck.OrderBy(t=>t.thingIDNumber)){
                if(t.Destroyed||FlagAtRisk(t))continue;
                if(t is Pawn p){
                    if(!p.Dead)p.Kill(crush);
                }else if(t.def.destroyable){
                    if(t is Building building)BreachCloud.Destroy(building,crush);
                    else t.Destroy(DestroyMode.Vanish);
                }else{
                    // Restrict the native override to this one physical object.
                    bool previous=Thing.allowDestroyNonDestroyable;
                    try{Thing.allowDestroyNonDestroyable=true;t.Destroy(DestroyMode.Vanish);}
                    finally{Thing.allowDestroyNonDestroyable=previous;}
                }
            }
            foreach(var pawn in inside.OrderBy(p=>p.thingIDNumber))
                if(!pawn.Dead&&!pawn.Destroyed)pawn.Kill(crush);
            var suit=NewPatriot(call.beacon,map,facing,false);
            ((SealedTank)suit.CompFueledTravel).Deliver(VehicleStratagems.Model(call.kind));
            // Use the real incoming hull's identity. A pawn killed above may
            // also have dropped a carried Flag onto an impact cell.
            if(impact!=null)LandingFlags.Resolve(call,map,site,suit,impact);
            return suit;
        }
    }

    // Super Destroyer 0.4.90 has public wrappers for specific pod types only.
    // Bind its shared physical-impact operation with the exact pinned signature.
    // SD owns both the serialized loss record and the subsequent strike.
    static class LandingFlags {
        delegate bool StrikeFlag(Thing flag,Thing source,Map map,IntVec3 cell,FlagImpact context,ref FlagDesecrationRecord record);
        static readonly Func<CallRecord,Map,FlagImpact> capture=(Func<CallRecord,Map,FlagImpact>)
            AccessTools.Method(typeof(OneTrueFlagSupport),"CaptureImpact").CreateDelegate(typeof(Func<CallRecord,Map,FlagImpact>));
        static readonly StrikeFlag strike=(StrikeFlag)AccessTools.Method(typeof(OneTrueFlagSupport),"TryCrushTarget").CreateDelegate(typeof(StrikeFlag));

        internal static FlagImpact Capture(CallRecord call,Map map){
            // A VF passenger is unspawned. Use the occupied hull's *current*
            // cell, even if another Patriot was selected after the throw.
            if(call.owner?.ParentHolder is VehicleRoleHandler seat&&seat.ParentHolder is VehiclePawn hull&&
               hull.Spawned&&hull.Map==map&&hull.AllPawnsAboard.Contains(call.owner))
                return OneTrueFlagSupport.CapturePersonnelImpact(call.owner,map,hull.Position,call.contractId);
            return capture(call,map);
        }
        internal static void Resolve(CallRecord call,Map map,CellRect site,VehiclePawn suit,FlagImpact impact){
            foreach(var cell in site){
                var contents=cell.GetThingList(map);
                for(int i=contents.Count-1;i>=0;i--){
                    var t=contents[i];
                    if(t.def.defName!=OneTrueFlagSupport.ItemDefName&&t.def.defName!=OneTrueFlagSupport.PlantedDefName)continue;
                    if(strike(t,suit,map,cell,impact,ref call.flagDesecration)||t.Destroyed)continue;
                    // A disposable holder with no original should be cleared
                    // without counting as a loss. LITE guards any real original.
                    if(t.def.defName==OneTrueFlagSupport.PlantedDefName&&t is IThingHolder holder&&
                       holder.GetDirectlyHeldThings().Count==0)t.Destroy(DestroyMode.Vanish);
                    else Log.Warning("[SEAF Vehicles] Super Destroyer could not resolve Flag "+t.ThingID+" at "+cell);
                }
            }
        }
    }
}
