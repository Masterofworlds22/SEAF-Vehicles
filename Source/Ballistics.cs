using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Patriot.Walker;
#if SD_CE
using CombatExtended;
#endif

namespace Patriot {
    // Separate projectile classes avoid the minigun/rocket arm index, recoil,
    // shot budgets and aim correction in PatriotRound and PatriotCEBullet.
#if SD_CE
    public sealed class RoofBullet:BulletCE {
        public override void DrawAt(Vector3 drawLoc,bool flip=false){
            if(!Scene.Managed(this))base.DrawAt(drawLoc,flip);
        }
        public override void Impact(Thing hitThing){
            Scene.Impact(this,hitThing,false);
            base.Impact(hitThing);
        }
#else
    public sealed class RoofBullet:Bullet {
        protected override void DrawAt(Vector3 drawLoc,bool flip=false){
            if(!Scene.Managed(this))base.DrawAt(drawLoc,flip);
        }
        protected override void Impact(Thing hitThing,bool blockedByShield=false){
            Scene.Impact(this,hitThing,blockedByShield);
            base.Impact(hitThing,blockedByShield);
        }
        internal Vector3 Aim=>destination;
#endif
        internal void Identify(ThingDef gun){equipmentDef=gun;}
    }

    static partial class Scene {
        const int RoofShot=2;
        static ThingDef roofRound;
        static ThingDef RoofProjectile=>roofRound??=TD("SEAF_EXO45_AuxRound");
        static bool LaunchRoof(LiveDriver d,Vector3 ground,Vector3 target,Pawn mark){
            var hull=d.Input.Vehicle;
            var start=ground.ToIntVec3();
            var def=RoofProjectile;
            float distance=(target-ground).MagnitudeHorizontal();
#if SD_CE
            var prop=(ProjectilePropertiesCE)def.projectile;
            var worker=prop.TrajectoryWorker;
            var from=ground.WithY(d.Pose.RoofTip.Z*Stride.Unit);
            var bounds=CE_Utility.GetBoundsFor(mark);
            var aim=target.WithY(bounds.center.y);
            var offset=Rand.InsideUnitCircle*(.022f*distance);
            var line=(target-ground).normalized;
            aim+=new Vector3(line.z*offset.x,offset.y,-line.x*offset.x);
            if(!RoofLane(d,start,aim.ToIntVec3()))return false;
            var angle=worker.ShotAngle(prop,from,aim,prop.speed);
            var rotation=worker.ShotRotation(prop,from,aim);
            if(!float.IsFinite(angle)||!float.IsFinite(rotation))return false;
            var bullet=(RoofBullet)GenSpawn.Spawn(def,start,Map);
            bullet.intendedTarget=mark;
            bullet.Launch(hull,new Vector2(from.x,from.z),angle,rotation,from.y,prop.speed,null,distance);
#else
            var flags=ProjectileHitFlags.All;
            LocalTargetInfo used=mark;
            ThingDef coverDef=null;
            if(!Rand.Chance(Mathf.Lerp(.96f,.68f,distance/RoofDrive.Range))){
                var miss=mark.Position+GenAdj.AdjacentCells[Rand.Range(0,8)];
                if(!RoofLane(d,start,miss)||hull.OccupiedRect().Contains(miss))return false;
                used=miss;
                flags&=~ProjectileHitFlags.IntendedTarget;
            }
            else if(Rand.Chance(CoverUtility.CalculateOverallBlockChance(mark,start,Map))){
                var covers=CoverUtility.CalculateCoverGiverSet(mark,start,Map);
                if(covers.Count>0){
                    var cover=covers.RandomElementByWeight(c=>c.BlockChance).Thing;
                    if(cover!=null){
                        if(!RoofLane(d,start,cover.Position))return false;
                        used=cover;coverDef=cover.def;
                        flags=ProjectileHitFlags.NonTargetWorld;
                    }
                }
            }
            var bullet=(RoofBullet)GenSpawn.Spawn(def,start,Map);
            bullet.Launch(hull,ground,used,mark,flags,true,null,coverDef);
            var aim=bullet.Aim;
#endif
            bullet.Identify(TD("Gun_LMG"));
            RecordRoof(d,bullet,ground,aim.Yto0(),mark);
            return true;
        }
        static void RecordRoof(LiveDriver d,RoofBullet bullet,Vector3 ground,Vector3 aim,Pawn mark){
            var point=d.Project(d.Pose.RoofTip);
            flights.Add(bullet.thingIDNumber,new Shot{actor=bullet,source=d,arm=RoofShot,
                serial=bullet.thingIDNumber,ground=ground,screen=point,point=point,tail=point,dest=aim,tick=Now});
            if(!AudibleMap)return;
            var report=DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_Shot_MachineGun")??
                DefDatabase<SoundDef>.GetNamed("Shot_Minigun");
            SoundInfo info=new TargetInfo(d.Input.Vehicle.Position,Map);
            info.volumeFactor=.63f;
            report.PlayOneShot(info);
        }
    }
}
