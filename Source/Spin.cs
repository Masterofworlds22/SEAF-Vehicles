using System;
using Vehicles;
#if SD_CE
using System.Linq;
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
        static void ResetFiringOnLoad(VehiclePawn v){
            // A saved mouse hold has no matching mouse-up in the new session.
            // VF can restore queuedToFire even when <turretQueue /> was empty.
            // Resolve that orphan marker on the actual mounts in both profiles.
#if SD_CE
            RemoveNativeGun(v);
#endif
            var comp=v.CompVehicleTurrets;
            foreach(var mount in comp.Turrets){
                // The inherited VF defaults ask haulers for two spare magazines.
                // Drops carry a fixed combat load. Do not create hauling jobs for spare belts.
                if(comp.GetQuotaLevel(mount)!=0)comp.SetQuotaLevel(mount,0);
                if(!mount.queuedToFire)continue;
                bool present=false;
                foreach(var order in NativeQueue(comp))
                    if(order.turret==mount){present=true;break;}
                if(!present)mount.queuedToFire=false;
            }
        }
#if SD_CE
        const string GunHelp="Hold the right mouse button to spin up. Fire follows the barrel through turns, including across friendlies. Release to stop.";
        // Admission still requires a lock. Once admitted, VF's live queue
        // consumes the same belt while the pointer changes the mount's aim.
        // Keep pending rockets and the two-tick handoff to VF protected.
        static bool Sweeping=>sustain&&repeatRight&&Piloting&&input.Gun.queuedToFire;
        static bool SteeringDuringSpin=>sustain&&((Spooling&&primeAt<0)||Sweeping)&&!input.Pod.queuedToFire;
        const int SpinTime=24;
        static int wind=-1,coast=-1,primeAt=-1;
        static float coastFrom;
        static bool sustain,announced;
        static bool Spooling=>wind>=0;
        internal static bool HeldRotary(VehicleTurret turret)=>sustain&&input?.Gun==turret&&Piloting&&repeatRight;
        static bool RequestSpin(){
            sustain=Piloting&&repeatRight;
            // A released mouse press never survives waiting for alignment.
            if(Piloting&&!sustain)return true;
            wind=Now;
            announced=false;coast=primeAt=-1;
            return true;
        }
        static void RemoveNativeGun(VehiclePawn v){
            var comp=v?.CompVehicleTurrets;
            if(comp==null)return;
            var q=NativeQueue(comp);
            if(q==null||q.Count==0)return;
            foreach(var entry in q.ToArray())
                if(entry.turret?.key=="rotary")comp.DequeueTurret(entry);
        }
        static void ReleaseGun(bool all){
            if(!all)pending[0]=-1;
            if(!all&&!sustain)return;
            if(sustain){
                permits[0]=0;
                if(input?.Gun.queuedToFire==true)RemoveNativeGun(input.Vehicle);
            }
            if(Spooling&&announced&&Playing&&Now>=wind&&Now-wind<SpinTime){
                coastFrom=WindDegrees(Now-wind);
                coast=Now;
                if(Now-wind>=4)Play("SpinDown",vehicle.Position,.65f);
            }
            if(all)coast=-1;
            wind=primeAt=-1;sustain=announced=false;
        }
        static float WindDegrees(int ticks){
            float t=Mathf.Clamp01(ticks/(float)SpinTime);
            // A whole revolution under constant acceleration reaches the
            // native three-port cadence of 30 degrees per tick.
            return 360*t*t;
        }
        static float SpinTick(float phaseAngle){
            if(sustain&&(!Piloting||!repeatRight||!LiveInput)){
                ReleaseGun(false);return phaseAngle;
            }
            if(sustain&&!Spooling&&!input.Gun.queuedToFire&&permits[0]==0)sustain=false;
            if(coast>=0){
                float u=Mathf.Clamp01((Now-coast)/7f);
                if(u>=1)coast=-1;
                else return phaseAngle+Mathf.Lerp(coastFrom,Mathf.Ceil(coastFrom/120f)*120f,1-(1-u)*(1-u));
            }
            if(!Spooling)return phaseAngle;
            if(!Launcher.Seated||!input.Targeted||!input.GunOK||!input.Gun.HasAmmo||SupportBusy||input.Gun.TurretDisabled||
               (Now-wind>SpinTime+145&&primeAt<0)){
                ReleaseGun(true);return phaseAngle;
            }
            if(!announced){Play("SpinUp",vehicle.Position);announced=true;}
            int age=Now-wind;
            if(primeAt>=0){
                if(input.Gun.queuedToFire||Now>primeAt+6){
                    wind=primeAt=-1;
                    if(!input.Gun.queuedToFire)sustain=false;
                }
            }else if(age>=SpinTime-2&&LockForFire&&input.Gun.ReadyToFire&&!input.Gun.OnCooldown&&
                     (!sustain||validCursor&&OnCursor(input.Gun.targetInfo))){
                // VF admits on its next tick, then releases on the following one.
                Prime(0);primeAt=Now;
            }
            return phaseAngle+WindDegrees(age);
        }
#else
        const string GunHelp="Right fires a minigun burst. Hold to repeat.";
        static bool Sweeping=>false;
        static bool SteeringDuringSpin=>false;
        static bool Spooling=>false;
        static bool RequestSpin()=>false;
        static void ReleaseGun(bool all){}
        static float SpinTick(float phaseAngle)=>phaseAngle;
#endif
    }
}
