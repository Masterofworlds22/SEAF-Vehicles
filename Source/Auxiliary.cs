using System;
using Patriot.Walker;
using UnityEngine;
using Verse;
using Verse.AI;
using RimWorld;
using Vehicles;

namespace Patriot {
    public sealed partial class SealedTank {
        // UnlockOnLoad replays each node. Stay safe if an external script
        // bypasses VF's mutually exclusive buttons and enables more than one.
        internal bool roofMG,roofLaser,roofFlamer,roofEnabled=true;
        internal RoofKit Station=>(roofMG,roofLaser,roofFlamer) switch{
            (true,false,false)=>RoofKit.MachineGun,(false,true,false)=>RoofKit.Laser,
            (false,false,true)=>RoofKit.Flamer,_=>RoofKit.Empty};
        internal int roofRounds=RoofDrive.Capacity,roofNext,roofBurst;
        void ExposeRoofGun(){
            ExposeHeat();
            ExposeCanister();
            Scribe_Values.Look(ref roofEnabled,"patriotRoofEnabled",true);
            Scribe_Values.Look(ref roofRounds,"patriotRoofRounds",RoofDrive.Capacity);
            Scribe_Values.Look(ref roofNext,"patriotRoofReady");
            Scribe_Values.Look(ref roofBurst,"patriotRoofBurst");
            if(Scribe.mode==LoadSaveMode.PostLoadInit){
                roofRounds=Math.Clamp(roofRounds,0,RoofDrive.Capacity);
                roofBurst=Math.Clamp(roofBurst,0,RoofDrive.Burst-1);
            }
        }
    }
    internal sealed partial class LiveDriver {
        internal readonly RoofDrive Roof=new();
    }
    // Only persistent inventory and permissions belong to the vehicle comp.
    // Reacquire after load. No shared turret locks or writes to either arm.
    internal sealed class RoofDrive {
        internal readonly LaserTrace ray=new();
        internal JetTrail jet;
        internal const int Capacity=175,Burst=5,Interval=6,Pause=30;
        internal const float Rate=5.4f,Range=28f;
        internal Pawn mark;
        internal float yaw,pitch;
        internal int scan,stable,shot=-100,skip=-1,retry;
        internal bool active;
#if SD_CE
        int observed=-1;
        Vector3 previous,velocity;
#endif
        internal void Drop(){
            mark=null;stable=0;ray.Clear();jet?.Close();
#if SD_CE
            observed=-1;velocity=Vector3.zero;
#endif
        }
        internal void Blocked(int now){
            skip=mark.thingIDNumber;retry=now+22;
            Drop();scan=now+1;
        }
        internal Vector3 Intercept(Vector3 from,float speed,int now){
            var pos=mark.DrawPos.Yto0();
#if SD_CE
            // CE tests a pawn's current DrawPos. Stay on the observed path
            // through cell changes, but never extrapolate a teleport.
            int dt=now-observed;
            if(mark.pather?.MovingNow!=true||observed<0||dt<1||dt>4)velocity=Vector3.zero;
            else{
                var step=(pos-previous)/dt;
                velocity=step.sqrMagnitude>.04f?Vector3.zero:Vector3.Lerp(velocity,step,.55f);
            }
            previous=pos;observed=now;
            float ticks=(pos-from).MagnitudeHorizontal()*60f/speed;
            return pos+Vector3.ClampMagnitude(velocity*ticks,1.35f);
#else
            return pos;
#endif
        }
    }

    static partial class Scene {
        static Command_Toggle RoofCommand(LiveDriver d){
            var t=d.Fire.orders;
            var c=new Command_Toggle{
                Order=-80.6f,groupable=false,icon=TD(t.roofFlamer?"Gun_IncendiaryLauncher":t.roofLaser?"Gun_ChargeRifle":"Gun_LMG").uiIcon,
                defaultLabel=t.roofFlamer?"Roof flamer  "+t.jetFuel:t.roofLaser?"Roof laser  "+t.HeatPercent+"%":"Roof MG  "+t.roofRounds,
                defaultDesc="Fire at the nearest visible hostile in a clear lane, even if the pilot is targeting it. The gun tracks independently of both arms.\n\n"+
                    (t.roofFlamer?"Canister  "+t.jetFuel+" / "+SealedTank.JetCapacity+". Holds fire near friendlies. Fires can spread.":t.roofLaser?(t.locked?"Cooling. Resumes at 35% heat.":"Heat "+t.HeatPercent+"%. Pauses at 90%."):"Belt  "+t.roofRounds+" / "+RoofDrive.Capacity),
                isActive=()=>t.roofEnabled,
                toggleAction=()=>{t.roofEnabled=!t.roofEnabled;d.Roof.Drop();d.Roof.scan=0;}
            };
            if(t.roofFlamer&&t.jetFuel<=0)c.Disable("Canister empty.");
            if(t.roofMG&&t.roofRounds<=0)c.Disable("Belt empty.");
            return c;
        }
        static Vector3 GunGround(LiveDriver d,System.Numerics.Vector3 p)=>
            d.Input.Center+new Vector3(p.X*Stride.Unit,0,p.Y*Stride.Unit*Stride.Depth);

        static bool RoofLane(LiveDriver d,IntVec3 from,IntVec3 to){
            var fire=d.Fire;
            // GenSight skips the endpoint cells. One cell can be the exit of
            // the barrel and the start of the flight, so check it explicitly.
            return from.InBounds(Map)&&to.InBounds(Map)&&from.CanBeSeenOverFast(Map)&&to.CanBeSeenOverFast(Map)&&
                fire.Clear(from)&&fire.Clear(to)&&
                (from==to||GenSight.LineOfSight(from,to,Map,true,fire.safeLane));
        }
        static bool RoofCandidate(LiveDriver d,Pawn p,Vector3 from){
            var v=d.Input.Vehicle;
            if(p==null||p==v||!p.Spawned||p.Map!=Map||p.Dead||p.Downed||p.IsPrisoner||
               !p.HostileTo(v)||p.Position.Fogged(Map)||((IAttackTarget)p).ThreatDisabled(v)||
               InvisibilityUtility.IsHiddenFromPlayer(p))return false;
            float dist=(p.DrawPos.Yto0()-from).sqrMagnitude;
            bool flamer=d.Fire.orders.roofFlamer;
            float cap=flamer?RoofJet.Reach:RoofDrive.Range;
            return dist>=2.75f*2.75f&&dist<=cap*cap&&!v.OccupiedRect().Contains(p.Position)
                &&RoofLane(d,from.ToIntVec3(),p.Position)&&(!flamer||JetLane(d,from,p.DrawPos));
        }
        static void ScanRoof(LiveDriver d,Vector3 pivot){
            var roof=d.Roof;float nearest=float.MaxValue;
            // Rank from the moving suit, not its offset gun. A torso turn
            // must not transfer the lock between equally close enemies.
            var center=d.Input.Center.Yto0();
            Pawn best=null;
            roof.scan=Now+12;
            foreach(var target in Map.attackTargetsCache.TargetsHostileToColony){
                if(target.Thing is not Pawn p||!p.Spawned)continue;
                if(roof.skip==p.thingIDNumber&&Now<roof.retry)continue;
                if((p.Position.ToVector3Shifted()-pivot).sqrMagnitude>30*30)continue;
                float range=(p.DrawPos.Yto0()-center).sqrMagnitude;
                if(range>nearest||range==nearest&&best!=null&&best.thingIDNumber<=p.thingIDNumber)continue;
                if(!RoofCandidate(d,p,pivot))continue;
                best=p;nearest=range;
            }
            if(best==roof.mark)return;
            roof.Drop(); // A different pawn has a different CE lead history.
            roof.mark=best;
        }
        static void RoofTick(LiveDriver d){
            var tank=d.Fire.orders;
            if(tank.heat>0)tank.CoolLaser(Now);
            UpdateStation(d);
            d.UpdateLaserSound(Now);
            d.UpdateJetSound(Now);
        }
        static void UpdateStation(LiveDriver d){
            var a=d.Input;var v=a.Vehicle;var pose=d.Pose;var b=d.Roof;var tank=d.Fire.orders;
            if(pose.SetRoof(tank.Station)){b.Drop();b.active=false;}
            bool laser=pose.Roof==RoofKit.Laser,flamer=pose.Roof==RoofKit.Flamer;
            if(!pose.RoofInstalled||!d.Cab.Online||pose.Cabin.Doors>.001f||!v.Drafted||
               !LocalHull(v)||SealedTank.Unavailable(v)||!Fit(Occupant(v))||v.GetHandler("pilot")?.RoleFulfilled!=true){
                if(b.active||b.mark!=null){b.Drop();b.active=false;b.scan=0;}
                return; // StowRoof already inherited the cab, including parked pitch.
            }
            if(!b.active){
                b.yaw=pose.ModelHeading;b.pitch=0;b.active=true;
                b.scan=Now+v.thingIDNumber%6;
            }
            var pivot=GunGround(d,pose.RoofSeat);
            bool armed=tank.roofEnabled&&(laser||(flamer?tank.jetFuel>0:tank.roofRounds>0));
            if(b.mark!=null&&(!armed||!RoofCandidate(d,b.mark,pivot))){
                b.Drop();b.scan=Now;
            }
            bool scanned=armed&&Now>=b.scan;
            if(scanned)ScanRoof(d,pivot);
            float wanted=pose.ModelHeading,tilt=0;
            Vector3 predicted=default;
            if(b.mark!=null){
                predicted=laser?b.mark.DrawPos.Yto0():b.Intercept(pivot,flamer?JetDef.projectile.speed:RoofProjectile.projectile.speed,Now);
                var diff=predicted-pivot;
                var line=Stride.Space(diff.x,diff.z);
                wanted=Mathf.Atan2(line.X,line.Y)*Mathf.Rad2Deg;
                tilt=Mathf.Max(-16f,Mathf.Atan2(Stride.PlateHeight+Stride.Floor-pose.RoofSeat.Z,line.Length())*Mathf.Rad2Deg);
            }
            b.yaw=Stride.Wrap(Mathf.MoveTowardsAngle(b.yaw,wanted,RoofDrive.Rate));
            b.pitch=Mathf.MoveTowards(b.pitch,tilt,1.65f);
            float impulse=(Now-b.shot) switch{1=>.027f,2=>.015f,3=>.006f,_=>0};
            pose.AimRoof(b.yaw,b.pitch,laser||flamer?0:impulse);
            if(b.mark==null)return;
            if(Mathf.Abs(Stride.Wrap(wanted-b.yaw))>.55f||Mathf.Abs(tilt-b.pitch)>.35f){
                b.stable=0;b.ray.Clear();b.jet?.Close();return;
            }
            var outlet=GunGround(d,pose.RoofTip);
            var start=outlet.ToIntVec3();
            if(!RoofLane(d,pivot.ToIntVec3(),start)||!RoofLane(d,start,b.mark.Position)||
               !RoofLane(d,start,predicted.ToIntVec3())||flamer&&!JetLane(d,outlet,predicted)){b.Blocked(Now);return;}
            if(++b.stable<4||(laser?tank.locked||Now<tank.laserNext:flamer?Now<tank.jetNext:Now<tank.roofNext))return;
            // Check again before committing a round in case distances
            // crossed between scans. Retargeting never resets the burst.
            if(!scanned){
                var previous=b.mark;
                ScanRoof(d,pivot);
                if(previous!=b.mark)return;
            }
            if(flamer){
                if(!LaunchJet(d,outlet,predicted,b.mark)){b.Blocked(Now);return;}
                tank.jetNext=Now+SealedTank.JetPeriod;
                tank.jetFuel--;
                return;
            }
            if(laser){
                EmitLaser(d,outlet,b.mark);
                tank.HeatLaser(Now);
                return;
            }
            if(!LaunchRoof(d,outlet,predicted,b.mark)){b.Blocked(Now);return;}
            b.shot=Now;
            tank.roofRounds--;
            // Losing a target, toggling the station or reloading cannot buy
            // an extra burst. A full quiet interval resets a partial burst.
            if(Now-tank.roofNext>=RoofDrive.Pause-RoofDrive.Interval)tank.roofBurst=0;
            tank.roofBurst=(tank.roofBurst+1)%RoofDrive.Burst;
            tank.roofNext=Now+(tank.roofBurst==0?RoofDrive.Pause:RoofDrive.Interval);
        }
    }
}
