#if SD_CE
using System;
using System.Linq;
using Vehicles;
using Verse;
using RimWorld;
using UnityEngine;
using CombatExtended;
using Patriot.Walker;

namespace Patriot {
    // The CE lerped worker advances to the first whole tick beyond the
    // ground. A fast shell can move several cells in that last tick. Keep
    // the same native cache and collision pass, ending that segment on soil.
    public sealed class CannonPath:LerpedTrajectoryWorker {
        public override Vector3 MoveForward(ProjectileCE projectile){
            var next=base.MoveForward(projectile);
            if(projectile.startingTicksToImpact<=0||projectile.FlightTicks<projectile.startingTicksToImpact)
                return next;
            var destination=projectile.Destination;
            return new Vector3(destination.x,0,destination.y);
        }
    }

    // CE's powered worker estimates the launch angle with GravityPerWidth,
    // then advances with GravityPerHeight. At 48 cells this rocket fell
    // more than half a cell short vertically. Sample the same flight worker
    // before firing. The probe is never spawned, launched or added to a map.
    static class RocketAim {
        [ThreadStatic] static BulletCE probe;
        internal static float Correct(ThingDef def,BaseTrajectoryWorker worker,Vector3 from,Vector3 to,float speed,float angle){
            if(worker.GetType()!=typeof(BallisticsTrajectoryWorker)||!float.IsFinite(angle))return angle;
            var props=(ProjectilePropertiesCE)def.projectile;
            if(props.fuelTicks<=0||props.mass.min<=0||props.ballisticCoefficient.min<=0||
               props.mass.min!=props.mass.max||props.diameter.min!=props.diameter.max||
               props.ballisticCoefficient.min!=props.ballisticCoefficient.max)return angle;
            float range=(to-from).MagnitudeHorizontal(),height=to.y-from.y;
            if(range<.01f)return angle;
            var test=probe??=new BulletCE();
            test.def=def;test.mass=props.mass.min;test.radius=props.diameter.min/2000f;
            test.ballisticCoefficient=props.ballisticCoefficient.min;
            test.GravityPerHeight=props.GravityPerHeight;test.GravityPerWidth=props.GravityPerWidth;
            float candidate=angle;
            for(int pass=0;pass<2;pass++){
                test.velocity=worker.GetInitialVelocity(speed,0,candidate);
                test.fuelTicks=props.fuelTicks;
                float z=0,y=0;
                // At 80 cells/s even a full-range shot crosses within 40 ticks.
                for(int tick=0;tick<60;tick++){
                    worker.MoveForward(test);
                    var step=test.velocity;
                    if(!(step.z>0)||!float.IsFinite(step.y))return angle;
                    if(z+step.z>=range){
                        y+=step.y*((range-z)/step.z);
                        if(Mathf.Abs(y-height)<.001f)return candidate;
                        candidate+=Mathf.Atan2(height,range)-Mathf.Atan2(y,range);
                        break;
                    }
                    if(tick==59)return angle;
                    z+=step.z;y+=step.y;
                }
            }
            return candidate;
        }
    }

    // VF owns the magazine and native CE bridge. Rebase the CE ballistic
    // solution onto the visible arm before the projectile starts ticking.
    // The profile requests zero mechanical spread from VF for both mounts.
    public sealed class PatriotCEBullet:BulletCE {
        public override void Launch(Thing launcher,Vector2 origin,float shotAngle,float shotRotation,float shotHeight=0,
                float shotSpeed=-1,Thing equipment=null,float distance=-1){
            if(launcher is not VehiclePawn v||!Scene.InFleet(v)||!intendedTarget.IsValid){
                base.Launch(launcher,origin,shotAngle,shotRotation,shotHeight,shotSpeed,equipment,distance);return;
            }
            bool rocket=def.defName=="SEAF_EXO45_Rocket";
            int arm=Scene.LaunchSide(launcher,Scene.ProjectileKind(def));
            Vector3 native=new(origin.x,0,origin.y);
            var muzzle=Scene.ExitFor(launcher,arm,native);
            var requested=intendedTarget;
            var target=requested.CenterVector3.Yto0();
            if(Scene.BorePoint(v,arm,requested,muzzle,out var focus)){
                // Keep the sub-cell point. Snapping to the cell center would
                // steer the projectile several degrees off the visible bore.
                // A moving pawn's CE collision box follows DrawPos across cell
                // boundaries. Keep the intended pawn (and its height) while
                // the bore actually intersects it, including during a sweep.
                bool onPawn=false;
                if(requested.Thing is Pawn pawn){
                    var bounds=CE_Utility.GetBoundsFor(pawn);
                    onPawn=bounds.Contains(focus.WithY(bounds.center.y))||
                        !rocket&&Scene.AtIntercept(v,pawn,focus);
                }
                if(!onPawn&&focus.ToIntVec3()!=requested.Cell&&!(requested.Thing is Building building&&GenAdj.OccupiedRect(building).Contains(focus.ToIntVec3())))
                    intendedTarget=new LocalTargetInfo(focus.ToIntVec3());
                target=focus;
            }
            float height=intendedTarget.HasThing?CE_Utility.GetBoundsFor(intendedTarget.Thing).center.y:0;
            var ballistics=(ProjectilePropertiesCE)def.projectile;
            var worker=ballistics.TrajectoryWorker;
            var from=muzzle.WithY(shotHeight);
            var to=target.WithY(height);
            shotSpeed=Math.Max(shotSpeed,ballistics.speed);
            if((target-muzzle).sqrMagnitude>.0001f){
                shotRotation=worker.ShotRotation(ballistics,from,to);
                shotAngle=worker.ShotAngle(ballistics,from,to,shotSpeed);
                if(rocket)shotAngle=RocketAim.Correct(def,worker,from,to,shotSpeed,shotAngle);
            }
            base.Launch(launcher,new Vector2(muzzle.x,muzzle.z),shotAngle,shotRotation,shotHeight,shotSpeed,equipment,distance);
            Scene.Fired(this,launcher,arm,native,muzzle,target,requested,intendedTarget);
        }
        public override void DrawAt(Vector3 drawLoc,bool flip=false){
            if(!Scene.Managed(this))base.DrawAt(drawLoc,flip);
        }
        public override void Impact(Thing hitThing){
            if(Scene.Managed(this)){
                Scene.Impact(this,hitThing,false);
            }
            base.Impact(hitThing);
        }
    }
    static partial class Scene {
        internal static bool BorePoint(VehiclePawn v,int arm,LocalTargetInfo order,Vector3 muzzle,out Vector3 focus){
            focus=default;
            if(v!=vehicle||!unit.Pose.Tracking)return false;
            if(!Sweeping(arm))return ManualPoint(arm==0?input.Gun:input.Pod,order,out focus);
            // Read the exact pose that supplied ExitFor. VF can have a new
            // target for a tick before its turret begins crossing. Resolve
            // against the arm's current focal plane, never the future lock.
            var pose=unit.Pose;
            var bore=pose.Rays[arm];
            var length=System.Numerics.Vector3.Dot(pose.AimPlane[arm]-pose.Muzzles[arm],bore);
            var axis=new Vector3(bore.X,0,bore.Y*Stride.Depth)*Stride.Unit;
            focus=muzzle+axis*Math.Max(.01f,length);
            return true;
        }
    }
}
#endif
