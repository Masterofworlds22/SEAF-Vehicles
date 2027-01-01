using System;
using System.Linq;
using Vehicles;
#if SD_CE
using UnityEngine;
using HarmonyLib;
#endif

namespace Patriot {
#if SD_CE
    [HarmonyPatch(typeof(VehicleTurret),"GenerateTurretData")]
    static class HoldRotary {
        static void Postfix(VehicleTurret __instance,CompVehicleTurrets.TurretData __result){
            // One continuous, interruptible native VF queue. The normal
            // point-and-click command retains its short eight-round burst.
            if(Scene.HeldRotary(__instance))__result.shots=__instance.shellCount;
        }
    }
#endif
    static partial class Scene {
        internal static void RememberBursts(VehiclePawn v,SealedTank tank){
            Array.Clear(tank.remainingShots);Array.Clear(tank.shotDelay);tank.orderingPilot=0;
            tank.cursorAimAtSave=v==vehicle&&Piloting;
            if(v!=vehicle||input==null||unit==null||tank.cursorAimAtSave||unit.Fire.Automatic||!v.Drafted)return;
            var pilot=Occupant(v);
            if(!Fit(pilot))return;
            foreach(var order in NativeQueue(v.CompVehicleTurrets)){
                var t=order.turret;
                int hand=t==input.Gun?0:1;
                if(t!=input.Socket(hand)||!input.Working(hand)||input.Kind(hand)!=ArmWeapon.Gun||
                   !t.queuedToFire||!t.targetInfo.IsValid||order.shots is <=0 or >8)continue;
                tank.orderingPilot=pilot.thingIDNumber;
                tank.remainingShots[hand]=order.shots;
                tank.shotDelay[hand]=order.ticksTillShot;
            }
        }
        static void ResetFiringOnLoad(VehiclePawn v){
            var comp=v.CompVehicleTurrets;
            var tank=(SealedTank)v.CompFueledTravel;
            var pilot=Occupant(v);
            bool discardCursor=tank.cursorAimAtSave;
            tank.cursorAimAtSave=false;
            bool resume=!discardCursor&&tank.orderingPilot>0&&pilot?.thingIDNumber==tank.orderingPilot&&
                Fit(pilot)&&v.Spawned&&v.Drafted&&tank.automaticOrder<0;
            tank.orderingPilot=0;
            foreach(var mount in comp.Turrets){
                // A Patriot only takes ammo through its own retrofit jobs.
                if(comp.GetQuotaLevel(mount)!=0)comp.SetQuotaLevel(mount,0);
                int i=mount.key=="rotary"?0:1;
                int n=tank.remainingShots[i],delay=tank.shotDelay[i];
                tank.remainingShots[i]=tank.shotDelay[i]=0;
                // VF also saves targetInfo. A stale mouse cell would keep the
                // seated gunner from automatically acquiring another target.
                if(discardCursor){
                    RemoveNativeGun(v,mount);
                    mount.queuedToFire=false;
                    if(mount.targetInfo.IsValid)mount.SetTarget(Verse.LocalTargetInfo.Invalid);
                    continue;
                }
                // A mouse-down has no matching release on load. Never resume
                // a held trigger or respawn a fired projectile. Re-check the
                // saved manual order before letting VF finish its own burst.
                bool gun=mount.def.defName=="SEAF_EXO45_Gun";
                bool allowed=gun&&resume&&mount.queuedToFire&&tank.Installed(i)==ArmWeapon.Gun&&
                    !mount.TurretDisabled&&mount.IsManned&&mount.HasAmmo&&n is >0 and <=8&&
                    mount.targetInfo.IsValid&&(!mount.targetInfo.HasThing||
                        mount.targetInfo.Thing.Spawned&&mount.targetInfo.Thing.Map==v.Map)&&
                    TargetingHelper.TargetMeetsRequirements(mount,mount.targetInfo,out _);
                if(gun&&!allowed)RemoveNativeGun(v,mount);
                bool present=NativeQueue(comp).Exists(x=>x.turret==mount);
                if(allowed&&!present){
                    var restored=new CompVehicleTurrets.TurretData(Math.Min(n,mount.shellCount),
                        Math.Clamp(delay,0,mount.TicksPerShot),mount);
                    comp.QueueTurret(restored);
                    present=true;
                }
                if(!present)mount.queuedToFire=false;
            }
        }
        static void RemoveNativeGun(VehiclePawn v,VehicleTurret only){
            var comp=v?.CompVehicleTurrets;
            if(comp==null)return;
            var q=NativeQueue(comp);
            if(q==null||q.Count==0)return;
            foreach(var entry in q.ToArray())
                if(entry.turret==only)comp.DequeueTurret(entry);
        }
#if SD_CE
        const string GunHelp="Hold to spin up and fire. Fire follows the barrel through turns, including across friendlies. Release to stop.";
        const int SpinTime=24;
        sealed class Winder {
            internal int wind=-1,coast=-1,primeAt=-1;
            internal float coastFrom;
            internal bool sustain,announced;
        }
        static readonly Winder[] drives={new(),new()};
        static bool Winding(int i)=>drives[i].wind>=0;
        static bool Spooling=>Winding(0)||Winding(1);
        static bool Sweeping(int i)=>drives[i].sustain&&held[i]&&Piloting&&input.Socket(i).queuedToFire;
        // A pending rocket or the brief handoff to VF must keep its aim.
        static bool SteeringDuringSpin{
            get{
                bool live=false;
                for(int i=0;i<2;i++){
                    if(Sweeping(i)||Winding(i)&&drives[i].sustain&&drives[i].primeAt<0)live=true;
                    else if(input.Socket(i).queuedToFire||Winding(i))return false;
                }
                return live;
            }
        }
        internal static bool HeldRotary(VehicleTurret turret){
            if(!Piloting||turret.vehicle!=vehicle)return false;
            int i=turret==input.Gun?0:1;
            return input.Socket(i)==turret&&held[i]&&drives[i].sustain&&input.Kind(i)==ArmWeapon.Gun;
        }
        static bool RequestSpin(int i){
            var drive=drives[i];
            drive.sustain=Piloting&&held[i];
            if(Piloting&&!drive.sustain)return true;
            drive.wind=Now;
            drive.announced=false;drive.coast=drive.primeAt=-1;
            return true;
        }
        static void ReleaseGun(int i,bool all){
            var drive=drives[i];
            if(!all)pending[i]=-1;
            if(!all&&!drive.sustain)return;
            if(drive.sustain){
                permits[i]=0;
                if(input?.Socket(i).queuedToFire==true)RemoveNativeGun(input.Vehicle,input.Socket(i));
            }
            if(Winding(i)&&drive.announced&&Playing&&Now>=drive.wind&&Now-drive.wind<SpinTime){
                drive.coastFrom=WindDegrees(Now-drive.wind);
                drive.coast=Now;
                if(Now-drive.wind>=4)Play("SpinDown",vehicle.Position,.65f);
            }
            if(all)drive.coast=-1;
            drive.wind=drive.primeAt=-1;drive.sustain=drive.announced=false;
        }
        static float WindDegrees(int ticks){
            float t=Mathf.Clamp01(ticks/(float)SpinTime);
            // A whole revolution under constant acceleration reaches the
            // native three-port cadence of 30 degrees per tick.
            return 360*t*t;
        }
        static float SpinTick(int i,float phaseAngle){
            var drive=drives[i];
            var mount=input.Socket(i);
            if(drive.sustain&&(!Piloting||!held[i]||!LiveInput)){
                ReleaseGun(i,false);return phaseAngle;
            }
            if(drive.sustain&&!Winding(i)&&!mount.queuedToFire&&permits[i]==0)drive.sustain=false;
            if(drive.coast>=0){
                float u=Mathf.Clamp01((Now-drive.coast)/7f);
                if(u>=1)drive.coast=-1;
                else return phaseAngle+Mathf.Lerp(drive.coastFrom,Mathf.Ceil(drive.coastFrom/120f)*120f,1-(1-u)*(1-u));
            }
            if(!Winding(i))return phaseAngle;
            if(!Launcher.Seated||!input.Targeted||!input.Working(i)||!mount.HasAmmo||SupportBusy||mount.TurretDisabled||
               (Now-drive.wind>SpinTime+145&&drive.primeAt<0)){
                ReleaseGun(i,true);return phaseAngle;
            }
            if(!drive.announced){Play("SpinUp",vehicle.Position);drive.announced=true;}
            int age=Now-drive.wind;
            if(drive.primeAt>=0){
                if(mount.queuedToFire||Now>drive.primeAt+6){
                    drive.wind=drive.primeAt=-1;
                    if(!mount.queuedToFire)drive.sustain=false;
                }
            }else if(age>=SpinTime-2&&Locked(unit,i)&&mount.ReadyToFire&&!mount.OnCooldown&&
                     (!drive.sustain||validCursor&&OnCursor(mount.targetInfo))){
                // VF admits on its next tick, then releases on the following one.
                Prime(i);drive.primeAt=Now;
            }
            return phaseAngle+WindDegrees(age);
        }
#else
        const string GunHelp="Press to fire a burst. Hold to repeat.";
        static bool SteeringDuringSpin=>false;
        static bool Spooling=>false;
        static bool Winding(int i)=>false;
        static bool RequestSpin(int i)=>false;
        static void ReleaseGun(int i,bool all){}
        static float SpinTick(int i,float phaseAngle)=>phaseAngle;
#endif
    }
}
