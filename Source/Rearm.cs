using System;
using System.Collections.Generic;
using RimWorld;
using Vehicles;
using Verse;
using Verse.AI;
using Patriot.Walker;

namespace Patriot {
    // A job is for one socket. Ammo alone cannot identify it when the roof
    // and an arm (or two arms) feed from the same stockpile.
    static class Rearm {
        internal const string Right="SEAF.Patriot.Right", Left="SEAF.Patriot.Left",
            Belt="SEAF.Patriot.Belt", Bottle="SEAF.Patriot.Bottle";
        internal const int Charges=10;
        internal static bool Parked(VehiclePawn v)=>v!=null&&SealedTank.Orbital(v)&&v.Spawned&&v.Faction==Faction.OfPlayer&&
            v.CompFueledTravel is SealedTank { rearm:true,autoRearm:true }&&SealedTank.Serviceable(v);
        internal static int Missing(VehicleTurret t){
            if(t==null||t.ComponentDisabled)return 0;
            var tank=(SealedTank)t.vehicle.CompFueledTravel;
            int shortfall=Math.Max(0,t.def.magazineCapacity-t.shellCount);
            return tank.Installed(t.key=="rotary"?0:1) switch{
                ArmWeapon.Empty or ArmWeapon.Shield or ArmWeapon.GatlingLaser=>0,
                ArmWeapon.Flak=>Math.Max(0,SealedTank.FlakReserve-tank.FlakSpare(t.key=="rotary"?0:1)),
                ArmWeapon.Torch=>shortfall/Charges,_=>shortfall
            };
        }

        internal readonly struct Port {
            internal readonly string tag;
            internal readonly VehicleTurret arm;
            internal readonly ThingDef item;
            internal readonly int need;
            readonly SealedTank tank;
            internal Port(string tag,VehicleTurret arm){
                this.tag=tag;this.arm=arm;tank=arm?.vehicle.CompFueledTravel as SealedTank;
                item=arm==null?null:tank.Installed(tag==Right?0:1)==ArmWeapon.Torch?ThingDefOf.Chemfuel:Scene.Magazine(arm);
                need=Missing(arm);
            }
            internal Port(SealedTank tank){
                this.tank=tank;arm=null;tag=null;item=null;need=0;
                if(tank.Station==RoofKit.MachineGun){
                    tag=Belt;item=DefDatabase<ThingDef>.GetNamed("Ammo_SEAF_EXO45_AP");
                    need=Math.Max(0,RoofDrive.Capacity-tank.roofRounds);
                }else if(tank.Station==RoofKit.Flamer){
                    tag=Bottle;item=ThingDefOf.Chemfuel;
                    // Only load whole units. A partial top-up never wastes a shot.
                    need=Math.Max(0,SealedTank.JetCapacity-tank.jetFuel)/Charges;
                }
            }
            // Only a pre-split job already working at this exact socket may
            // finish with the shared shell it had in hand. New offers and
            // unstarted hauling jobs always require the new ammunition.
            internal bool Accepts(ThingDef supplied,bool legacyWait)=>
                item==supplied||legacyWait&&item?.defName=="Ammo_SEAF_EXO45_Lumberer"&&supplied?.defName=="Ammo_SEAF_EXO45_AT";
            internal void Load(Thing carried,int requested,bool legacyWait){
                int n=Math.Min(need,Math.Min(carried.stackCount,requested));
                if(n<=0||!Accepts(carried.def,legacyWait)||tag==null)return;
                carried.SplitOff(n).Destroy();
                if(arm!=null){
                    var kind=tank.Installed(tag==Right?0:1);
                    if(kind==ArmWeapon.Flak)tank.FlakSpare(tag==Right?0:1)+=n;
                    else{arm.loadedAmmo=Scene.Magazine(arm);arm.shellCount+=kind==ArmWeapon.Torch?n*Charges:n;}
                }
                else if(tag==Belt)tank.roofRounds+=n;
                else if(tag==Bottle)tank.jetFuel+=n*Charges;
            }
        }
        internal static Port Socket(VehiclePawn v,string tag){
            if(tag==Right)return new Port(tag,v.CompVehicleTurrets.GetTurret("rotary"));
            if(tag==Left)return new Port(tag,v.CompVehicleTurrets.GetTurret("rockets"));
            if(tag is Belt or Bottle){
                var roof=new Port((SealedTank)v.CompFueledTravel);
                if(roof.tag==tag)return roof;
            }
            return default;
        }
        internal static IEnumerable<Port> Ports(VehiclePawn v){
            yield return Socket(v,Right);
            yield return Socket(v,Left);
            yield return new Port((SealedTank)v.CompFueledTravel);
        }
        internal static string Summary(VehiclePawn v){
            string Count(string tag){
                var t=Socket(v,tag).arm;
                var weapon=((SealedTank)v.CompFueledTravel).Installed(tag==Right?0:1);
                if(t==null||weapon==ArmWeapon.Empty)return "empty";
                if(weapon==ArmWeapon.Shield&&!t.ComponentDisabled)return "ballistic shield  guarding front when piloted";
                if(weapon==ArmWeapon.Flak&&!t.ComponentDisabled)return "flak cannon  "+t.shellCount+" / 6  + "+((SealedTank)v.CompFueledTravel).FlakSpare(tag==Right?0:1)+" reserve";
                if(weapon==ArmWeapon.GatlingLaser&&!t.ComponentDisabled)
                    return Scene.WeaponName(weapon)+"  "+(t.shellCount==0?"cooling":t.shellCount+" pulses available");
                return Scene.WeaponName(weapon)+"  "+(t.ComponentDisabled?"disabled":t.shellCount+" / "+t.def.magazineCapacity);
            }
            var tank=(SealedTank)v.CompFueledTravel;
            string roof=tank.Station switch {
                RoofKit.Flamer=>"\nRoof flamer  "+tank.jetFuel+" / "+SealedTank.JetCapacity+"   (10 per chemfuel)",
                RoofKit.MachineGun=>"\nRoof MG  "+tank.roofRounds+" / "+RoofDrive.Capacity,
                _=>""
            };
            return "Left  "+Count(Left)+"    Right  "+Count(Right)+roof;
        }
        internal static Command_Toggle Command(SealedTank tank)=>new Command_Toggle{
            defaultLabel="Auto-rearm",
            defaultDesc="While parked and undrafted, haulers replenish working arms and the roof weapon. Make rotary rounds, rockets and cannon shells at a machining table. The Gatling laser cools automatically. The roof MG uses one rotary round per shot. Each unit of chemfuel adds ten shots to the flamethrower when there is room. Engine fuel stays separate.",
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
            foreach(var port in Rearm.Ports(v)){
                if(port.need<=0||port.item==null||pawn.Map.listerThings.ThingsOfDef(port.item).Count==0)continue;
                var item=GenClosest.ClosestThingReachable(pawn.Position,pawn.Map,ThingRequest.ForDef(port.item),
                    PathEndMode.ClosestTouch,TraverseParms.For(pawn),validator:x=>!x.IsForbidden(pawn)&&pawn.CanReserve(x));
                if(item==null)continue;
                var job=JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("SEAF_RearmPatriot"),v,item);
                job.count=Math.Min(port.need,item.stackCount);
                job.dutyTag=port.tag;
                return job;
            }
            return null;
        }
    }

    public sealed partial class JobDriver_RearmPatriot:JobDriver {
        const TargetIndex Hull=TargetIndex.A, Ammo=TargetIndex.B;
        VehiclePawn Suit=>job.GetTarget(Hull).Thing as VehiclePawn;
        bool PortFor(Thing stack,out Rearm.Port slot){
            slot=default;
            if(stack==null||stack.Destroyed||!Rearm.Parked(Suit)||Suit.Faction!=pawn.Faction)return false;
            slot=Rearm.Socket(Suit,job.dutyTag);
            return slot.need>0&&slot.Accepts(stack.def,sequence==Sequence.Legacy);
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)=>
            PortFor(job.GetTarget(Ammo).Thing,out _)&&
            pawn.Reserve(job.GetTarget(Hull),job,errorOnFailed:errorOnFailed)&&
            pawn.Reserve(job.GetTarget(Ammo),job,errorOnFailed:errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils(){
            this.FailOnDespawnedNullOrForbidden(Hull);
            this.FailOn(()=>!PortFor(job.GetTarget(Ammo).Thing,out _));
            yield return Toils_Goto.GotoThing(Ammo,PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(Ammo);
            yield return Toils_Haul.StartCarryThing(Ammo,false,false);
            yield return Toils_Goto.GotoThing(Hull,PathEndMode.Touch);
            work=Toils_General.Wait(ServiceLength,Hull).WithProgressBarToilDelay(Hull).FailOnCannotTouch(Hull,PathEndMode.Touch);
            work.AddPreInitAction(BeginService);
            work.AddPreTickAction(ServiceTick);
            work.AddFinishAction(EndService);
            yield return work;
            yield return Toils_General.Do(()=>{
                var item=pawn.carryTracker.CarriedThing;
                if(item!=job.GetTarget(Ammo).Thing||!PortFor(item,out var slot)||!pawn.CanReachImmediate(Suit,PathEndMode.Touch))return;
                slot.Load(item,job.count,sequence==Sequence.Legacy);
            });
        }
    }
}
