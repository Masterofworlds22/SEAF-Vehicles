using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Vehicles;
using Patriot.Walker;
#if SD_CE
using ProjectileActor=CombatExtended.ProjectileCE;
#else
using ProjectileActor=Verse.Projectile;
#endif

namespace Patriot {
    // Tracking is continuous. Authorize one native VF queue entry per pull of
    // the selected trigger. VF still owns the magazine, shot spacing and cooldown.
    [HarmonyPatch(typeof(VehicleTurret),nameof(VehicleTurret.PushTurretToQueue))]
    static class Trigger {
        // VF can tick an already aimed turret as soon as the map loads,
        // before the first frame binds this instance. Keep those triggers safe.
        static bool Prefix(VehicleTurret __instance)=>__instance.vehicle?.def?.defName!="SEAF_EXO45_Patriot"||Scene.Admit(__instance);
    }

#if !SD_CE
    // Keep physical projectile starts on the ground projection of each exit.
    // Render the barrel height separately so the ballistic path uses the right cells.
    public sealed class PatriotRound:Bullet {
        public override void Launch(Thing launcher,Vector3 origin,LocalTargetInfo usedTarget,LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags,bool preventFriendlyFire=false,Thing equipment=null,ThingDef targetCoverDef=null) {
            int arm=Scene.LaunchSide(launcher,ArmWeapon.Gun);
            var src=Scene.ExitFor(launcher,arm,origin);
            base.Launch(launcher,src,usedTarget,intendedTarget,hitFlags,preventFriendlyFire,equipment,targetCoverDef);
            Scene.Fired(this,launcher,arm,origin,src,destination,intendedTarget,usedTarget);
        }
        protected override void DrawAt(Vector3 drawLoc,bool flip=false){
            if(!Scene.Managed(this))base.DrawAt(drawLoc,flip);
        }
        protected override void Impact(Thing hitThing,bool blockedByShield=false){
            Scene.Impact(this,hitThing,blockedByShield);
            base.Impact(hitThing,blockedByShield);
        }
    }
    public sealed class PatriotRocket:Projectile_Explosive {
        public override void Launch(Thing launcher,Vector3 origin,LocalTargetInfo usedTarget,LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags,bool preventFriendlyFire=false,Thing equipment=null,ThingDef targetCoverDef=null) {
            int arm=Scene.LaunchSide(launcher,Scene.ProjectileKind(def));
            var src=Scene.ExitFor(launcher,arm,origin);
            base.Launch(launcher,src,usedTarget,intendedTarget,hitFlags,preventFriendlyFire,equipment,targetCoverDef);
            Scene.Fired(this,launcher,arm,origin,src,destination,intendedTarget,usedTarget);
        }
        protected override void DrawAt(Vector3 drawLoc,bool flip=false){
            if(!Scene.Managed(this))base.DrawAt(drawLoc,flip);
        }
        protected override void Impact(Thing hitThing,bool blockedByShield=false){
            Scene.Impact(this,hitThing,blockedByShield);
            base.Impact(hitThing,blockedByShield);
        }
    }

#endif
    static partial class Scene {
        internal static ArmWeapon ProjectileKind(ThingDef def)=>def.defName switch{
            "SEAF_EXO45_Rocket"=>ArmWeapon.Rockets,"SEAF_EXO45_ACShot"=>ArmWeapon.Autocannon,
            "SEAF_EXO45_ATShot"=>ArmWeapon.AntiTank,"SEAF_EXO45_LumbererShot"=>ArmWeapon.Lumberer,
            "SEAF_EXO45_LaserShot"=>ArmWeapon.GatlingLaser,_=>ArmWeapon.Gun
        };
        internal static ThingDef Magazine(VehicleTurret t)=>TD(t.def.defName switch{
            "SEAF_EXO45_Pod"=>"Ammo_SEAF_EXO45_HEAT","SEAF_EXO45_Autocannon" or "SEAF_EXO45_Emancipator"=>"Ammo_SEAF_EXO45_AC",
            "SEAF_EXO45_AntiTank"=>"Ammo_SEAF_EXO45_AT","SEAF_EXO45_Lumberer"=>"Ammo_SEAF_EXO45_Lumberer",
            "SEAF_EXO45_Flak"=>"Ammo_SEAF_EXO45_Flak",_=>"Ammo_SEAF_EXO45_AP"
        });
        sealed class Shot {
            internal ProjectileActor actor;
            internal int tick,arm,serial,end=-1;
            internal bool rocket,heavy;
            internal Vector3 ground,screen,dest,point,tail,rear;
            internal LiveDriver source;
        }
        static readonly Dictionary<int,Shot> flights=new();
        static readonly int[] spent=new int[2],permits=new int[2];
        static readonly int[] loaded={1000,14};
        static bool Locked(LiveDriver d,int side=-1){
            var a=d.Input;
            return a.Targeted&&a.Aligned&&d.GoalError<.06f&&
                (side==1||!a.GunOK||d.Pose.Miss[0]<.02f)&&(side==0||!a.PodOK||d.Pose.Miss[1]<.02f);
        }
        static bool LockForFire=>input!=null&&Locked(unit);
        static bool Busy=>Spooling||input.Gun.queuedToFire||input.Pod.queuedToFire;
        internal static bool Admit(VehicleTurret mount) {
            if(mount.def.defName is "SEAF_EXO45_GatlingLaser" or "SEAF_EXO45_Torch" or "SEAF_EXO45_Flak" or "SEAF_EXO45_Shield")return false;
            int hand=mount.key=="rotary"?0:1;
            if(mount.vehicle.CompFueledTravel is SealedTank tank&&!tank.Cannons[hand].Ready(tank.Installed(hand),Now,1))return false;
            if(fleet.TryGetValue(mount.vehicle,out var d)&&d.Fire.Automatic)return AdmitAuto(d,mount);
            if(input==null||mount!=input.Gun&&mount!=input.Pod)return false;
            int i=mount==input.Gun?0:1;
            if(!Playing||!Launcher.Seated||!input.Working(i)||SupportBusy||permits[i]==0||!Locked(unit,i)||!mount.HasAmmo||!mount.IsManned||mount.TurretDisabled)return false;
            if(Now>permits[i])return false;
            permits[i]=0;
            if(input.Kind(i)==ArmWeapon.Gun)unit.Fire.arms[i].firstInBurst=true;
            return true;
        }
        static bool CanPull(int arm) {
            var turret=arm==0?input.Gun:input.Pod;
            if(input.Kind(arm)==ArmWeapon.Shield)return BashReady(unit,arm);
            return unit.Fire.orders.FactoryReady(input.Kind(arm),arm,Now)&&unit.Fire.orders.Cannons[arm].Ready(input.Kind(arm),Now,2)&&!Winding(arm)&&Playing&&Launcher.Seated&&input.Working(arm)&&!turret.TurretDisabled&&!turret.queuedToFire&&permits[arm]==0&&Locked(unit,arm)&&turret.HasAmmo&&turret.IsManned&&
                turret.ReadyToFire&&!turret.OnCooldown&&!SupportBusy;
        }
        static bool Pull(int arm){
            if(!CanPull(arm))return false;
            RelinquishAuto(unit,keepAim:true);
            if(input.Kind(arm)==ArmWeapon.Shield)return BeginBash(unit,arm);
            if(input.Kind(arm) is ArmWeapon.Flak or ArmWeapon.Torch)return FireFactory(unit,arm);
            if(input.Kind(arm)==ArmWeapon.GatlingLaser)return PulseArm(unit,arm);
            if(input.Kind(arm)==ArmWeapon.Gun&&RequestSpin(arm))return true;
            return Prime(arm);
        }
        static bool Prime(int arm){
            var turret=arm==0?input.Gun:input.Pod;
            permits[arm]=Now+6;
            turret.StartTicking();
            return true;
        }
        static void WeaponTick(LiveDriver d){
            CheckArms(d);
            CycleFactory(d);
            bool active=d==unit;
            if(active)for(int i=0;i<2;i++)if(permits[i]!=0&&Now>permits[i])permits[i]=0;
            var p=d.Pose;
            for(int i=0;i<2;i++){
                var fire=d.Fire.arms[i];
                CycleCannon(d,i);
                if(fire.ventTick>=0&&Now-fire.ventTick>=AirEffects.VentTicks)fire.ventTick=-1;
                if(fire.brakeTick>=0&&Now>=fire.brakeTick&&!d.Input.Socket(i).queuedToFire){
                    fire.brakeTick=-1;
                    // Only a real burst schedules the brake. Capture the muzzle
                    // once so movement and retargeting leave the smoke behind.
                    float heat=d.Cab.heat[i].At(Now);
                    if(d.Input.Working(i)&&d.Input.Kind(i)==ArmWeapon.Gun&&heat>.12f){
                        fire.ventTick=Now;
                        fire.ventHeat=heat;
                        fire.ventOrigin=d.Project(p.BarrelTip(i)).Yto0();
                    }
                    Play("SpinDown",d.Input.Vehicle.Position);
                }
                float angle=fire.rotor.At(Now);
                p.Spin[i]=active?SpinTick(i,angle):angle;
                if(d.Input.Kind(i)==ArmWeapon.Rockets&&Now>fire.smokeUntil)
                    p.RocketPort[i]=Mathf.Clamp(d.Input.Socket(i).def.magazineCapacity-d.Input.Socket(i).shellCount,0,13);
            }
            AutoTick(d);
            bool aimingUp=active&&Launcher.Preparing;
            p.Elevation=Mathf.MoveTowards(p.Elevation,aimingUp?20f:0f,aimingUp?.62f:.72f);
        }
        internal static Vector3 ExitFor(Thing actor,int arm,Vector3 fallback){
            if(!Active||actor is not VehiclePawn v||!fleet.TryGetValue(v,out var d))return fallback;
            var point=d.Pose.Muzzles[arm];
            return d.Input.Center+new Vector3(point.X*Stride.Unit,0,point.Y*Stride.Unit*Stride.Depth);
        }
        internal static bool Managed(ProjectileActor p)=>Active&&flights.ContainsKey(p.thingIDNumber);
        internal static void Fired(ProjectileActor p,Thing launcher,int arm,Vector3 native,Vector3 ground,Vector3 dest,
            LocalTargetInfo intended,LocalTargetInfo used){
            if(!Active||launcher is not VehiclePawn v||!fleet.TryGetValue(v,out var gunner))return;
            bool active=v==vehicle;
            var weapon=gunner.Input.Kind(arm);
            if(weapon==ArmWeapon.GatlingLaser)return; // The native laser ray draws its own short trace.
            var pose=gunner.Pose;var m=gunner.Project(pose.Muzzles[arm]);
            var trail=new Shot{actor=p,source=gunner,arm=arm,heavy=weapon is ArmWeapon.AntiTank or ArmWeapon.Lumberer,rocket=weapon==ArmWeapon.Rockets,serial=active?++spent[arm]:p.thingIDNumber,ground=ground,screen=m,point=m,tail=m,dest=dest,tick=Now};
            flights.Add(p.thingIDNumber,trail);
            gunner.Kick(arm,Now);
            if(weapon is ArmWeapon.Autocannon or ArmWeapon.AntiTank or ArmWeapon.Lumberer){
                gunner.Fire.orders.Cannons[arm].Launch(weapon,Now);
                if(trail.heavy)gunner.Blast(arm,Now,m,p.thingIDNumber);
                Play(weapon==ArmWeapon.Autocannon?"ACFire":"ATFire",v.Position);
            }else if(trail.rocket){
                gunner.Fire.arms[arm].smokeUntil=Now+14;
                trail.rear=gunner.Project(pose.Vent(arm));
            }
            else{
                var fire=gunner.Fire.arms[arm];
                fire.rotor.Release(Now);
                gunner.Cab.heat[arm].Emit(Now);
                fire.brakeTick=Now+Rotor.Period;
                if(fire.firstInBurst){
                    fire.firstInBurst=false;
                    Play("Report",v.Position);
                }
            }
        }
        internal static void Impact(ProjectileActor p,Thing hit,bool shield) {
            if(!Managed(p))return;
            var shot=flights[p.thingIDNumber];
            if(shot.end>=0)return;
            shot.end=Now;shot.point=p.Position.ToVector3Shifted();
            if(shot.rocket&&!shield)RocketContact(shot,p.Position);
        }
        static readonly List<int> spentFlights=new();
        static void UpdateFlights(){
            ExpireDust();
            if(flights.Count==0)return;
            foreach(var pair in flights){
                var s=pair.Value;
                if(s.end>=0){
                    if(Now-s.end>(s.rocket?24:5))spentFlights.Add(pair.Key);
                    continue;
                }
                if(!s.actor.Spawned){spentFlights.Add(pair.Key);continue;}
                Vector3 p=s.actor.ExactPosition.Yto0();
                float den=Mathf.Max(.01f,(s.dest-s.ground).Yto0().sqrMagnitude);
                float u=Mathf.Clamp01(Vector3.Dot(p-s.ground,s.dest-s.ground)/den);
                s.tail=s.point;
                s.point=p+Vector3.forward*Mathf.Lerp(s.screen.z-s.ground.z,Stride.PlateRise,u);
                if(s.rocket)RecordWake(s);
            }
            foreach(var key in spentFlights)flights.Remove(key);
            spentFlights.Clear();
        }
    }
}
