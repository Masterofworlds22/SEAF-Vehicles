using System.Collections.Generic;
using RimWorld;
using Vehicles;
using Verse;
using Verse.AI;

namespace Patriot {
    // Serve the magazine in place. A full CE rocket rack exceeds cargo capacity.
    // Never open VF's generic chamber exchange or credit a scheduled delivery.
    static class Rearm {
        internal static bool Parked(VehiclePawn v)=>SealedTank.Orbital(v)&&v.Spawned&&v.Faction==Faction.OfPlayer&&
            v.CompFueledTravel is SealedTank { rearm:true,autoRearm:true }&&SealedTank.Serviceable(v);
        internal static int Missing(VehicleTurret t)=>t.ComponentDisabled?0:t.def.magazineCapacity-t.shellCount;
        internal static VehicleTurret Receiver(VehiclePawn v,ThingDef def){
            foreach(var arm in v.CompVehicleTurrets.Turrets)
                if(Missing(arm)>0&&Scene.Magazine(arm)==def)return arm;
            return null;
        }
        internal static string Summary(VehiclePawn v){
            string Count(string key){
                var t=v.CompVehicleTurrets.GetTurret(key);
                return t.ComponentDisabled?"disabled":t.shellCount+" / "+t.def.magazineCapacity;
            }
            return "Minigun "+Count("rotary")+"    Rockets "+Count("rockets");
        }
        internal static Command_Toggle Command(SealedTank tank)=>new Command_Toggle{
            defaultLabel="Auto-rearm",
            defaultDesc="While the Patriot is parked and undrafted, haulers load ammunition directly into working arms. Make Patriot rotary rounds and rockets at a machining table.",
            icon=VehicleTex.ReloadIcon,
            isActive=()=>tank.autoRearm,toggleAction=()=>tank.autoRearm=!tank.autoRearm
        };
    }

    public sealed class WorkGiver_RearmPatriot:WorkGiver_Scanner {
        public override ThingRequest PotentialWorkThingRequest=>ThingRequest.ForDef(DefDatabase<VehicleDef>.GetNamed("SEAF_EXO45_Patriot"));
        public override PathEndMode PathEndMode=>PathEndMode.Touch;
        public override Job JobOnThing(Pawn pawn,Thing t,bool forced=false){
            if(t is not VehiclePawn v||!Rearm.Parked(v)||pawn.Faction!=v.Faction||v.IsForbidden(pawn)||
                !pawn.CanReserveAndReach(v,PathEndMode.Touch,pawn.NormalMaxDanger()))return null;
            foreach(var arm in v.CompVehicleTurrets.Turrets){
                int missing=Rearm.Missing(arm);
                if(missing<=0)continue;
                var ammo=Scene.Magazine(arm);
                if(pawn.Map.listerThings.ThingsOfDef(ammo).Count==0)continue;
                var item=GenClosest.ClosestThingReachable(pawn.Position,pawn.Map,ThingRequest.ForDef(ammo),
                    PathEndMode.ClosestTouch,TraverseParms.For(pawn),validator:x=>!x.IsForbidden(pawn)&&pawn.CanReserve(x));
                if(item==null)continue;
                var job=JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("SEAF_RearmPatriot"),v,item);
                job.count=System.Math.Min(missing,item.stackCount);
                return job;
            }
            return null;
        }
    }

    public sealed class JobDriver_RearmPatriot:JobDriver {
        const TargetIndex Hull=TargetIndex.A, Ammo=TargetIndex.B;
        VehiclePawn Suit=>job.GetTarget(Hull).Thing as VehiclePawn;
        public override bool TryMakePreToilReservations(bool errorOnFailed)=>
            pawn.Reserve(job.GetTarget(Hull),job,errorOnFailed:errorOnFailed)&&
            pawn.Reserve(job.GetTarget(Ammo),job,errorOnFailed:errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils(){
            this.FailOnDespawnedNullOrForbidden(Hull);
            this.FailOn(()=>!Rearm.Parked(Suit)||Suit.Faction!=pawn.Faction);
            yield return Toils_Goto.GotoThing(Ammo,PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(Ammo);
            yield return Toils_Haul.StartCarryThing(Ammo,false,false);
            yield return Toils_Goto.GotoThing(Hull,PathEndMode.Touch);
            yield return Toils_General.Wait(90,Hull).WithProgressBarToilDelay(Hull).FailOnCannotTouch(Hull,PathEndMode.Touch);
            yield return Toils_General.Do(()=>{
                var item=pawn.carryTracker.CarriedThing;
                if(item==null||item!=job.GetTarget(Ammo).Thing||!Rearm.Parked(Suit)||!pawn.CanReachImmediate(Suit,PathEndMode.Touch))return;
                var arm=Rearm.Receiver(Suit,item.def);
                if(arm==null)return;
                int count=System.Math.Min(Rearm.Missing(arm),System.Math.Min(item.stackCount,job.count));
                if(count<=0)return;
                var def=item.def;
                item.SplitOff(count).Destroy();
                arm.loadedAmmo=def;
                arm.shellCount+=count;
            });
        }
    }
}
