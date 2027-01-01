using System;
using UnityEngine;
using Verse;
using Patriot.Walker;

namespace Patriot {
    static partial class Scene {
        static ThingDef armBeam;

        // VF still supplies the signed-off target, occupant, socket and bearing.
        // Cast the pulse immediately. A VF ammo queue would instead try to
        // chamber a physical round and impose a fixed cyclic rate.
        static bool PulseArm(LiveDriver d,int hand){
            var a=d.Input;
            var mount=a.Socket(hand);
            var fuel=d.Fire.orders;
            var state=fuel.Cannons[hand];
            var target=mount.targetInfo;
            var v=a.Vehicle;
            if(!fuel.rearm||!a.Working(hand)||!mount.IsManned||mount.ComponentDisabled||mount.TurretDisabled||
               !target.IsValid||!state.Ready(ArmWeapon.GatlingLaser,Now)||v.Map!=Map||!d.Cab.Online)return false;
            var ground=ExitFor(v,hand,a.Center);
            if(!ground.ToIntVec3().InBounds(Map))return false;
            var point=target.CenterVector3.Yto0();
#if SD_CE
            if(!target.HasThing&&BorePoint(v,hand,target,ground,out var focus))point=focus;
#endif
            if(armBeam==null){
                armBeam=TD("SEAF_EXO45_LaserShot");
                armBeam.projectile.damageDef=DefDatabase<DamageDef>.GetNamedSilentFail("SEAFHD2_EnergySharp")
                    ??armBeam.projectile.damageDef;
            }
            var ray=d.Fire.arms[hand].beam??=new LaserTrace();
            ray.Clear();ray.tick=Now;
            var pulse=(RoofLaser)GenSpawn.Spawn(armBeam,ground.ToIntVec3(),Map);
            var prior=BrokenArm.firing;
            pulse.trace=ray;
            try{
                BrokenArm.firing=mount;
                int gap=state.Pulse(Now);
                mount.shellCount=CannonState.Limit-state.Shots;
                Fired(pulse,v,hand,a.Center,ground,point,target,target);
                Play(gap>=18?"GLFireSlow":gap>=9?"GLFireMedium":"GLFireFast",v.Position);
                if(state.Drive==Now)Play("GLDrive00",v.Position);
                if(state.LockUntil>Now)Play("GLCool00",v.Position);
                pulse.FireArm(v,ground,target,Math.Max(.2f,d.Pose.Muzzles[hand].Z*Stride.Unit),point);
                ray.EndPoint(point);
            }finally{
                BrokenArm.firing=prior;
                pulse.trace=null;
                if(pulse.Spawned&&!pulse.Destroyed)pulse.Destroy(DestroyMode.Vanish);
            }
            return true;
        }
        static void CycleCannon(LiveDriver d,int hand){
            var state=d.Fire.orders.Cannons[hand];
            state.Cool(Now);
            if(d.Input.Kind(hand)!=ArmWeapon.GatlingLaser)return;
            var mount=d.Input.Socket(hand);
            mount.shellCount=CannonState.Limit-state.Shots;
            if(!d.Input.Working(hand)){state.ResetMotion();return;}
            var cell=d.Input.Vehicle.Position;
            if(state.LockUntil>Now){
                int purge=Now-state.LockUntil+CannonState.LockLength;
                if(purge>0&&purge%24==0)Play("GLCool"+(purge/24).ToString("00"),cell);
                if(purge is 155 or 191 or 227)Play("GLLatch",cell);
                return;
            }
            if(state.Drive<0)return;
            if(Now>state.laserReady||!d.Cab.Online||d==unit&&Piloting&&(!held[hand]||!LiveInput||SupportBusy)){
                Play("GLStop",cell);
                state.Drive=-1;state.Sequence=0;
                return;
            }
            int age=Now-state.Drive;
            if(age>0&&age%24==0&&age<=504)Play("GLDrive"+(age/24).ToString("00"),cell);
        }
    }
}
