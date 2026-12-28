using System;
using Patriot.Walker;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;

namespace Patriot {
    internal sealed partial class LiveDriver {
        internal readonly Gunnery Fire=new();
    }

    // VF owns both magazines, motion, cooldowns and the actual burst queue.
    // One pilot gives both arms the same target but grants fire separately.
    internal sealed class Gunnery {
        internal readonly Rotor rotor=new();
        internal int brakeTick=-1,smokeUntil=-1,nextScan;
        internal int ventTick=-1;
        internal float ventHeat;
        internal Vector3 ventOrigin;
        internal bool firstInBurst;
        internal IAttackTarget target;
        internal bool Automatic=>target!=null;
        internal SealedTank orders;
        internal VehiclePawn hull;
        internal Func<IntVec3,bool> safeLane;
        internal bool Clear(IntVec3 c){
            var things=hull.Map.thingGrid.ThingsListAtFast(c);
            for(int i=0;i<things.Count;i++)
                if(things[i] is Pawn p&&p!=hull&&!p.HostileTo(hull))return false;
            return true;
        }
#if SD_CE
        internal int winding=-1;
#endif
    }

    static partial class Scene {
        static void RestoreGunnery(LiveDriver d){
            var fire=d.Fire;
            var v=fire.hull=d.Input.Vehicle;
            fire.safeLane=fire.Clear;
            fire.orders=(SealedTank)v.CompFueledTravel;
            fire.nextScan=Now+v.thingIDNumber%18;
            // Never resume a stale AI burst before rechecking the pilot, line
            // of fire and hostility. Preserve unrelated explicit aim orders.
            int old=fire.orders.automaticOrder;
            if(old<0)return;
            CancelVolley(d);
            foreach(var mount in v.CompVehicleTurrets.Turrets)
                if(mount.targetInfo.Thing?.thingIDNumber==old)mount.SetTarget(LocalTargetInfo.Invalid);
            fire.orders.automaticOrder=-1;
            d.Input.ReadTarget();
        }
        static void CancelVolley(LiveDriver d){
            var comp=d.Input.Vehicle.CompVehicleTurrets;
            var queue=NativeQueue(comp);
            if(queue==null||queue.Count==0)return;
            foreach(var entry in queue.ToArray())
                if(entry.turret==d.Input.Gun||entry.turret==d.Input.Pod)comp.DequeueTurret(entry);
        }
        static void RelinquishAuto(LiveDriver d,bool keepAim=false){
            var f=d.Fire;
            if(!f.Automatic)return;
            var mark=f.target.Thing;
            f.target=null;f.orders.automaticOrder=-1;
            f.firstInBurst=false;f.nextScan=Now+7;
#if SD_CE
            if(f.winding>=0&&Now-f.winding>=4)Play("SpinDown",f.hull.Position,.55f);
            f.winding=-1;
#endif
            if(!f.hull.Spawned)return;
            CancelVolley(d);
            if(keepAim)return;
            foreach(var mount in f.hull.CompVehicleTurrets.Turrets)
                if(mount.targetInfo.Thing==mark)mount.SetTarget(LocalTargetInfo.Invalid);
            d.Input.ReadTarget();
        }
        static Command_Toggle AutoCommand(LiveDriver d,bool rocket){
            var options=d.Fire.orders;
            var command=new Command_Toggle{
                Order=rocket?-80.5f:-80.75f,groupable=false,
                defaultLabel=rocket?"Auto rockets":"Auto minigun",
                icon=TD(rocket?"SEAF_EXO45_Rocket":"Gun_Minigun").uiIcon,
                defaultDesc=(rocket?"Allow the pilot to spend rockets on hostiles. Holds fire near friendlies. Explosive rounds can still miss.":
                    "Allow the pilot to fire minigun bursts at visible hostiles.")+
                    "\n\nRequires a drafted suit. Pilot mode and manual aim take priority. Cancel aim to resume automatic fire.",
                isActive=()=>rocket?options.automaticRockets:options.automaticGun,
                toggleAction=()=>{
                    if(rocket)options.automaticRockets=!options.automaticRockets;
                    else options.automaticGun=!options.automaticGun;
                    RelinquishAuto(d);
                    d.Fire.nextScan=Now+1;
                }
            };
            if(!d.Input.Working(rocket?1:0))command.Disable("Weapon arm destroyed.");
            return command;
        }
        static bool CanEngage(LiveDriver d){
            var a=d.Input;var v=a.Vehicle;var orders=d.Fire.orders;
            if(Map!=Find.CurrentMap||!LocalHull(v)||!v.Drafted||!d.Cab.Online||orders.EmptyTank||
                !(orders.automaticGun&&a.GunOK&&a.Gun.HasAmmo||orders.automaticRockets&&a.PodOK&&a.Pod.HasAmmo))return false;
            if(d==unit&&(Piloting||SupportBusy||aimPicking||Spooling||permits[0]>0||permits[1]>0))return false;
            return Fit(Occupant(v))&&a.Lead.IsManned;
        }
        static bool Eligible(LiveDriver d,IAttackTarget candidate){
            var t=candidate?.Thing;
            var v=d.Input.Vehicle;
            if(t==null||!t.Spawned||t.Map!=Map||t==v||t is Pawn p&&(p.Dead||p.Downed||p.IsPrisoner)||
               !t.HostileTo(v)||t.Position.Fogged(Map)||candidate.ThreatDisabled(v))return false;
            var delta=(t.TrueCenter()-d.Input.Center).Yto0();
            if(delta.sqrMagnitude<3.3f*3.3f||delta.sqrMagnitude>48*48)return false;
            // VF already repeats both target requirements while tracking.
            if(!d.Fire.Automatic&&!d.Input.Accepts(t))return false;
            return GenSight.LineOfSight(v.Position,t.Position,Map,true,d.Fire.safeLane);
        }
        static bool ClearShot(LiveDriver d,bool rocket){
            var f=d.Fire;
            var to=f.target.Thing.Position;
            var muzzle=ExitFor(f.hull,rocket?1:0,f.hull.DrawPos).ToIntVec3();
            if(!muzzle.InBounds(Map)||!f.Clear(muzzle)||!f.Clear(to)||
                !GenSight.LineOfSight(muzzle,to,Map,false,f.safeLane))return false;
            if(!rocket)return true;
            // Give friendly pawns a buffer around both profiles' impact area.
            int n=GenRadial.NumCellsInRadius(2.6f);
            for(int i=0;i<n;i++){
                var c=to+GenRadial.RadialPattern[i];
                if(c.InBounds(Map)&&!f.Clear(c))return false;
            }
            return true;
        }
        static void Acquire(LiveDriver d){
            var a=d.Input;var f=d.Fire;
            f.nextScan=Now+18;
            int nearest=int.MaxValue;
            IAttackTarget chosen=null;
            foreach(var candidate in Map.attackTargetsCache.TargetsHostileToColony){
                var t=candidate.Thing;
                int dist=t.Position.DistanceToSquared(f.hull.Position);
                if(dist>=nearest||dist>49*49||!Eligible(d,candidate))continue;
                nearest=dist;
                chosen=candidate;
            }
            f.target=chosen;
            if(!f.Automatic)return;
            var mark=f.target.Thing;
            f.orders.automaticOrder=mark.thingIDNumber;
            var old=a.Center+Quaternion.Euler(0,a.Lead.TurretRotation,0)*Vector3.forward*12;
            a.Assign(mark);d.Retarget(old);
        }
        static void AutoTick(LiveDriver d){
            var f=d.Fire;var a=d.Input;
            if(!f.Automatic){
                if(Now<f.nextScan||a.Gun.targetInfo.IsValid||a.Pod.targetInfo.IsValid||a.Gun.queuedToFire||a.Pod.queuedToFire)return;
                if(!CanEngage(d)){f.nextScan=Now+18;return;}
                Acquire(d);
                return;
            }
            if(!CanEngage(d)||!Eligible(d,f.target)||!a.Targeted||a.Lead.targetInfo.Thing!=f.target.Thing||
               a.Gun.queuedToFire&&!ClearShot(d,false)||
               a.Pod.queuedToFire&&!ClearShot(d,true)){
                RelinquishAuto(d);return;
            }
            if(!Locked(d))return;
            if(f.orders.automaticRockets&&a.PodOK&&a.Pod.HasAmmo&&!a.Pod.queuedToFire&&a.Pod.ReadyToFire&&!a.Pod.OnCooldown)
                a.Pod.StartTicking();
            if(!f.orders.automaticGun||!a.GunOK||!a.Gun.HasAmmo||a.Gun.queuedToFire||!a.Gun.ReadyToFire||a.Gun.OnCooldown)return;
#if SD_CE
            if(f.winding<0){
                f.winding=Now;
                Play("SpinUp",f.hull.Position);
            }
            d.Pose.Spin+=WindDegrees(Now-f.winding);
            if(Now-f.winding<SpinTime-2)return;
#endif
            a.Gun.StartTicking();
        }
        static bool AdmitAuto(LiveDriver d,VehicleTurret mount){
            var f=d.Fire;bool rocket=mount==d.Input.Pod;
            if(!d.Input.Working(rocket?1:0)||!(rocket?f.orders.automaticRockets:f.orders.automaticGun)||!CanEngage(d)||!Locked(d)||
               !mount.IsManned||mount.TurretDisabled||!mount.HasAmmo||mount.queuedToFire||
               mount.targetInfo.Thing!=f.target.Thing||!Eligible(d,f.target)||!ClearShot(d,rocket))return false;
            if(rocket)return true;
#if SD_CE
            if(f.winding<0||Now-f.winding<SpinTime-1)return false;
            f.winding=-1;
#endif
            f.firstInBurst=true;
            return true;
        }
    }
}
