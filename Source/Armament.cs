using System;
using System.Linq;
using Vehicles;
using Verse;
using Patriot.Walker;

namespace Patriot {
    // Physical slots never change. Index 0 is the right hand (RMB, ArmRight,
    // legacy key rotary), index 1 the left hand (LMB, ArmLeft, key rockets).
    // These two values also address the donor mesh, pivot, ray and muzzle.
    public enum ArmWeapon:byte { Gun, Rockets, Empty, Autocannon, AntiTank, GatlingLaser }

    public sealed class ArmFit:Upgrade {
        public int side;
        public ArmWeapon weapon;
        public override bool UnlockOnLoad=>true;
        public override void Unlock(VehiclePawn v,bool unlockingPostLoad)=>
            ((SealedTank)v.CompFueledTravel).FitWeapon(side,weapon,unlockingPostLoad);
        public override void Refund(VehiclePawn v){
            var tank=(SealedTank)v.CompFueledTravel;
            if(tank.Installed(side)==weapon)tank.FitWeapon(side,(ArmWeapon)side,false);
        }
    }

    public sealed partial class SealedTank {
        ArmWeapon right=ArmWeapon.Gun,left=ArmWeapon.Rockets;
        // VF owns the installed magazine. A detached magazine belongs to one
        // weapon on one socket. Never copy it into a second active weapon.
        int rightGun,rightPod,leftGun,leftPod;
        internal readonly CannonState[] Cannons={new(),new()};
        internal ArmWeapon Installed(int side)=>side==0?right:left;
        ref int Stowed(int side,ArmWeapon weapon){
            if(weapon==ArmWeapon.Autocannon)return ref Cannons[side].Autocannon;
            if(weapon==ArmWeapon.AntiTank)return ref Cannons[side].AntiTank;
            if(side==0)return ref (weapon==ArmWeapon.Gun?ref rightGun:ref rightPod);
            return ref (weapon==ArmWeapon.Gun?ref leftGun:ref leftPod);
        }
        // On VF 1.7 turretQueue can serialize as an empty list even when
        // queuedToFire survives. Only keep an explicitly ordered burst.
        internal readonly int[] remainingShots=new int[2],shotDelay=new int[2];
        internal int orderingPilot;
        internal bool cursorAimAtSave;
        void ExposeArms(){
            if(Scribe.mode==LoadSaveMode.Saving)Scene.RememberBursts(Vehicle,this);
            Scribe_Values.Look(ref cursorAimAtSave,"seafPilotCursor");
            Scribe_Values.Look(ref orderingPilot,"seafBurstPilot");
            Scribe_Values.Look(ref remainingShots[0],"seafRightBurst");
            Scribe_Values.Look(ref remainingShots[1],"seafLeftBurst");
            Scribe_Values.Look(ref shotDelay[0],"seafRightDelay");
            Scribe_Values.Look(ref shotDelay[1],"seafLeftDelay");
            if(Scribe.mode==LoadSaveMode.Saving){
                // The queue snapshot belongs to the save only. A map switch
                // in this session must never replay a burst from a prior save.
                orderingPilot=0;cursorAimAtSave=false;
                Array.Clear(remainingShots);Array.Clear(shotDelay);
            }
            Scribe_Values.Look(ref right,"seafRightArm",ArmWeapon.Gun);
            Scribe_Values.Look(ref left,"seafLeftArm",ArmWeapon.Rockets);
            Cannons[0].Expose("seafRight");
            Cannons[1].Expose("seafLeft");
            Scribe_Values.Look(ref rightGun,"seafParkedRightGun");
            Scribe_Values.Look(ref leftGun,"seafParkedLeftGun");
            Scribe_Values.Look(ref rightPod,"seafParkedRightPod");
            Scribe_Values.Look(ref leftPod,"seafParkedLeftPod");
        }
        internal void FitWeapon(int side,ArmWeapon next,bool loading){
            if((uint)side>1||next>ArmWeapon.GatlingLaser)throw new ArgumentOutOfRangeException();
            // On load VF replays prerequisites and children in arbitrary order.
            if(!loading&&next!=(ArmWeapon)side&&!rearm)return;
            var current=Installed(side);
            var mount=Vehicle.CompVehicleTurrets.GetTurret(side==0?"rotary":"rockets");
            // VF restores its own turret definition and ammunition before
            // UnlockOnLoad. Replaying an upgrade must never reload the weapon.
            bool change=current!=next;
            if(change){
                if(!loading)Scene.DisarmSocket(Vehicle,mount,side);
                if(current is not (ArmWeapon.Empty or ArmWeapon.GatlingLaser))Stowed(side,current)=mount.shellCount;
                Cannons[side].ResetMotion();
                if(side==0)right=next;else left=next;
            }
            // Keep a valid inert VF entry for a blank. Losing the key would
            // also lose its component binding and break pre-retrofit saves.
            var profile=next==ArmWeapon.Empty?(ArmWeapon)side:next;
            mount.def=DefDatabase<VehicleTurretDef>.GetNamed("SEAF_EXO45_"+(profile==ArmWeapon.Rockets?"Pod":profile.ToString()));
            mount.gizmoLabel=(side==0?"Right ":"Left ")+Scene.WeaponName(next);
            mount.loadedAmmo=mount.savedAmmoType=next==ArmWeapon.Empty?null:Scene.Magazine(mount);
            if(next==ArmWeapon.Empty)mount.shellCount=0;
            else if(next==ArmWeapon.GatlingLaser)mount.shellCount=CannonState.Limit-Cannons[side].Shots;
            else if(change){
                ref int reserve=ref Stowed(side,next);
                mount.shellCount=Math.Clamp(reserve,0,mount.def.magazineCapacity);
                reserve=0;
            }
            if(change){
                mount.currentHeatRate=0;
                RimWorld.StatDefOf.MarketValue.Worker.ClearCacheForThing(Vehicle);
            }
            if(!loading&&change)Scene.FittedSocket(Vehicle,side);
        }
    }

    static partial class Scene {
        internal static string WeaponName(ArmWeapon kind)=>kind switch{
            ArmWeapon.Gun=>"Gatling",ArmWeapon.Rockets=>"missile pod",ArmWeapon.Autocannon=>"twin autocannon",
            ArmWeapon.AntiTank=>"anti-tank cannon",ArmWeapon.GatlingLaser=>"Gatling laser",_=>"socket empty"
        };
        internal static void DisarmSocket(VehiclePawn v,VehicleTurret mount,int side){
            if(fleet.TryGetValue(v,out var d)){
                RelinquishAuto(d);
                if(d==unit)CancelPulls();
                d.Fire.arms[side]=new ArmAction();
                d.Cab.heat[side]=default;
                d.ClearKick(side);
            }
            var comp=v.CompVehicleTurrets;
            var queue=NativeQueue(comp);
            if(queue!=null)foreach(var entry in queue.ToArray())if(entry.turret==mount)comp.DequeueTurret(entry);
            mount.queuedToFire=false;
            if(mount.targetInfo.IsValid)mount.SetTarget(LocalTargetInfo.Invalid);
        }
        internal static void FittedSocket(VehiclePawn v,int side){
            if(!fleet.TryGetValue(v,out var d))return;
            var input=d.Input;
            var other=input.Socket(1-side);
            if(other.targetInfo.IsValid)other.SetTarget(LocalTargetInfo.Invalid);
            input.ReadTarget();
            if(d==unit)spent[side]=Math.Max(0,input.Socket(side).def.magazineCapacity-input.Socket(side).shellCount);
            d.RefreshArms();
        }

        internal static int LaunchSide(Thing launcher,ArmWeapon weapon){
            // Both CE and vanilla launch synchronously inside FireTurret.
            var t=BrokenArm.firing;
            if(t!=null&&t.vehicle==launcher)return t.key=="rotary"?0:1;
            if(launcher is VehiclePawn v&&v.CompFueledTravel is SealedTank tank&&tank.Installed(0)!=tank.Installed(1))
                return tank.Installed(0)==weapon?0:1;
            return weapon==ArmWeapon.Rockets?1:0;
        }
    }
}
