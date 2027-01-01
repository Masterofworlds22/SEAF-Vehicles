using System;
#if SD_CE
using HarmonyLib;
using System.Collections.Generic;
using System.Reflection.Emit;
#endif
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Patriot.Walker;
#if SD_CE
using CombatExtended;
using CombatExtended.Lasers;
#endif

namespace Patriot {
    public sealed partial class SealedTank {
        // 120 integer units per percent represent 1.25% per pulse and
        // 8.5% per second exactly. Conserve the fitted sink automatically.
        internal const int LaserPeriod=6,Cold=4200,Hot=10800;
        internal int heat,laserNext,coolFrom;
        internal bool locked;
        internal int HeatPercent=>(heat+60)/120;
        void ExposeHeat(){
            Scribe_Values.Look(ref heat,"patriotLaserHeat");
            Scribe_Values.Look(ref laserNext,"patriotLaserReady");
            Scribe_Values.Look(ref coolFrom,"patriotLaserCool");
            Scribe_Values.Look(ref locked,"patriotLaserLocked");
            if(Scribe.mode==LoadSaveMode.PostLoadInit){
                heat=Math.Clamp(heat,0,12000);
                locked=heat>=Hot||locked&&heat>Cold;
            }
        }
        internal void HeatLaser(int tick){
            heat+=150;
            locked=heat>=Hot;
            laserNext=tick+LaserPeriod;
            coolFrom=tick+30;
        }
        internal void CoolLaser(int tick){
            if(tick<=coolFrom)return;
            heat=Math.Max(0,heat-Math.Min(800,tick-coolFrom)*17);
            coolFrom=tick;
            if(heat<=Cold)locked=false;
        }
    }

    // One native ray per heat event. This transient state never enters
    // saves and is invalidated as soon as the tracked pawn or lane changes.
    internal sealed class LaserTrace {
        internal int tick=-1;
        internal Vector3 contact;
        internal Thing struck;
        internal bool traced;
        internal void Clear(){tick=-1;traced=false;struck=null;contact=default;}
        internal void EndPoint(Vector3 p){
            if(traced)return;
            contact=p.Yto0();traced=true;
        }
        internal void Hit(Thing t){
            struck=t;
            if(t!=null)EndPoint(t.DrawPos);
        }
        internal bool Lit(int now)=>traced&&tick>=0&&now>=tick&&now-tick<SealedTank.LaserPeriod;
    }

#if SD_CE
    public sealed class RoofLaser:LaserBeamCE {
        internal LaserTrace trace;
        // Native collision owns the end of the ray. The walker redraws
        // the source on the moving socket until the next discharge.
        public override void SpawnBeam(Vector3 a,Vector3 b)=>trace?.EndPoint(b);
        public override void Impact(Thing hitThing,Vector3 impactPoint){
            Scene.LaserContact(this,hitThing);
            base.Impact(hitThing,impactPoint);
        }
        internal void Fire(Thing hull,Vector3 ground,Pawn target,float height){
            intendedTarget=target;canTargetSelf=false;
            var origin=ground.WithY(height);
            var line=ChoosePoint(origin,target)-origin;
            float rotation=Mathf.Atan2(-line.x,line.z)*Mathf.Rad2Deg;
            float elevation=Mathf.Atan2(line.y,line.MagnitudeHorizontal());
            RayCast(hull,reach,new Vector2(ground.x,ground.z),elevation,rotation,height);
        }
        static readonly VerbProperties reach=new(){range=RoofDrive.Range},armRange=new(){range=48};
        internal void FireArm(Thing hull,Vector3 ground,LocalTargetInfo target,float height,Vector3 point){
            intendedTarget=target;canTargetSelf=false;
            var origin=ground.WithY(height);
            if(target.Thing is Pawn pawn)point=ChoosePoint(origin,pawn,48);
            else point.y=target.HasThing?CE_Utility.GetBoundsFor(target.Thing).center.y:0;
            var line=point-origin;
            RayCast(hull,armRange,new Vector2(ground.x,ground.z),Mathf.Atan2(line.y,line.MagnitudeHorizontal()),
                Mathf.Atan2(-line.x,line.z)*Mathf.Rad2Deg,height,effectiveRange:target.HasThing?48f:Mathf.Min(48f,line.magnitude));
        }
        // CE tests the grid at whole distances along a three-dimensional
        // ray. As a pawn crosses a tile boundary, its visual center can be
        // in a different tile. Prefer a nearby point *within* the same pawn
        // that samples its occupied cell. CE still casts exactly one ray.
        internal static Vector3 ChoosePoint(Vector3 origin,Pawn pawn,float range=RoofDrive.Range){
            var bounds=CE_Utility.GetBoundsFor(pawn);
            var cell=pawn.Position;
            bool Visits(Vector3 pt){
                var delta=pt-origin;
                float length=delta.magnitude;
                var forward=delta/Mathf.Max(.01f,length);
                int mid=Mathf.RoundToInt(length);
                for(int j=Mathf.Max(1,mid-1);j<=mid+1&&j<=range;j++){
                    var p=origin+j*forward;
                    if(p.y>=0&&p.ToIntVec3()==cell)return true;
                }
                return false;
            }
            var center=bounds.center;
            if(Visits(center))return center;
            var extent=bounds.extents;
            var drift=cell.ToVector3Shifted().WithY(center.y)-center;
            var shift=Vector3.ClampMagnitude(drift,Mathf.Min(.22f,.72f*Mathf.Min(extent.x,extent.z)));
            for(int i=0;i<=2;i++){
                var pt=center+(.5f*i)*shift;
                if(i>0&&Visits(pt))return pt;
                for(int j=1;j<=3;j++){
                    var lift=(.2f*j*extent.y)*Vector3.up;
                    if(Visits(pt+lift))return pt+lift;
                    if(Visits(pt-lift))return pt-lift;
                }
            }
            return center;
        }
    }
    // The installed CE ray enumerates the whole grid, even flat ground
    // stains and motes from a prior hit. Extend only its self-skip. This
    // leaves every other weapon's ray, cover, plants and shields intact.
    [HarmonyPatch(typeof(ProjectileCE),nameof(ProjectileCE.RayCast))]
    static class SkipLaserParticles {
        static bool Skip(ProjectileCE source,Thing thing)=>
            ReferenceEquals(thing,source)||source is RoofLaser&&thing is Mote or Filth;
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var ops=new List<CodeInstruction>(instructions);
            var bounds=AccessTools.Method(typeof(CE_Utility),nameof(CE_Utility.GetBoundsFor),new[]{typeof(Thing)});
            int found=-1;
            for(int i=2;i+2<ops.Count;i++){
                if(ops[i].opcode!=OpCodes.Beq&&ops[i].opcode!=OpCodes.Beq_S)continue;
                if(!ops[i-2].IsLdarg(0)||!ops[i-1].IsLdloc()||!ops[i+1].IsLdloc()||
                    !Equals(ops[i-1].operand,ops[i+1].operand)||!ops[i+2].Calls(bounds))continue;
                if(found>=0){found=-1;break;}
                found=i;
            }
            if(found<0){
                Log.Warning("[SEAF Vehicles] Unrecognized CE laser loop. Retaining native particle contacts.");
                return ops;
            }
            var branch=ops[found];
            var call=new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SkipLaserParticles),nameof(Skip)));
            call.MoveLabelsFrom(branch);
            branch.opcode=OpCodes.Brtrue;
            ops.Insert(found,call);
            return ops;
        }
    }
#else
    public sealed class RoofLaser:Bullet {
        internal LaserTrace trace;
        internal void Fire(Thing hull,Vector3 ground,Pawn target,float height){
            FireArm(hull,ground,target,height,target.DrawPos);
        }
        internal void FireArm(Thing hull,Vector3 ground,LocalTargetInfo target,float height,Vector3 point){
            LocalTargetInfo used=target;
            ThingDef coverDef=null;
            var flags=ProjectileHitFlags.All;
            var start=ground.ToIntVec3();
            // RimWorld excludes the origin cell from cover. The rest of this
            // 3 x 3 shooter can still be returned as cover for a nearby pawn.
            var covers=CoverUtility.CalculateCoverGiverSet(target,start,Map);
            float blocked=0f;
            for(int i=0;i<covers.Count;){
                var c=covers[i];
                if(c.Thing==hull||c.Thing.Position==start){covers.RemoveAt(i);continue;}
                blocked+=(1f-blocked)*c.BlockChance;
                i++;
            }
            if(covers.Count>0&&Rand.Chance(blocked)){
                var cover=covers.RandomElementByWeight(c=>c.BlockChance).Thing;
                used=cover;coverDef=cover.def;flags=ProjectileHitFlags.NonTargetWorld;
            }
            base.Launch(hull,ground,used,target,flags,true,null,coverDef);
            // Projectile.Launch scatters its destination by up to 0.3 tiles.
            // Keep an unobstructed ground pulse on the requested point. Leave
            // the game's pawn, selected cover and interception paths intact.
            if(!used.HasThing&&coverDef==null){
                destination=point.Yto0();
                lifetime=ticksToImpact=Math.Max(1,Mathf.CeilToInt(StartingTicksToImpact));
            }
            equipmentDef=def;
            // Traverse the real flight path inside the pulse. Free intercept
            // checks, shields, armor and hit logging still belong to RimWorld.
            int steps=Math.Clamp(ticksToImpact+1,1,120);
            while(steps-->0&&Spawned&&!Destroyed)base.TickInterval(1);
            if(Spawned&&!Destroyed)Destroy(DestroyMode.Vanish);
        }
        protected override void DrawAt(Vector3 drawLoc,bool flip=false){}
        protected override void Impact(Thing hitThing,bool blockedByShield=false){
            trace?.EndPoint(hitThing?.DrawPos??ExactPosition);
            Scene.LaserContact(this,hitThing);
            base.Impact(hitThing,blockedByShield);
        }
    }
#endif
    internal sealed partial class LiveDriver {
        Sustainer laserVoice;
        bool sounding;
        int retryVoice;
        internal void StopLaser(bool release){
            End(ref laserVoice);
            if(sounding&&release&&Scene.AudibleMap&&Input.Vehicle.Spawned)
                DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_Stop_LAS_5")?.PlayOneShot(SoundInfo.InMap(Input.Vehicle));
            sounding=false;
        }
        internal void UpdateLaserSound(int tick){
            if(!Roof.ray.Lit(tick)||!Scene.AudibleMap){
                if(sounding)StopLaser(true);
                return;
            }
            var v=Input.Vehicle;
            if(!sounding){
                sounding=true;retryVoice=tick;
                (DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_Start_LAS_5")??
                    DefDatabase<SoundDef>.GetNamedSilentFail("Shot_ChargeRifle"))?.PlayOneShot(SoundInfo.InMap(v));
            }
            if((laserVoice==null||laserVoice.Ended)&&tick>=retryVoice){
                laserVoice=DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_Sustain_LAS_5")?
                    .TrySpawnSustainer(SoundInfo.InMap(v,MaintenanceType.PerTick));
                retryVoice=tick+12;
            }
            laserVoice?.Maintain();
        }
    }

    static partial class Scene {
        static ThingDef roofBeam;
        static void EmitLaser(LiveDriver d,Vector3 origin,Pawn mark){
            if(roofBeam==null){
                roofBeam=TD("SEAF_EXO45_AuxBeam");
                // Reuse Lite's energy damage when available. Only this
                // projectile's definition is ours to change.
                roofBeam.projectile.damageDef=DefDatabase<DamageDef>.GetNamedSilentFail("SEAFHD2_EnergySharp")
                    ??roofBeam.projectile.damageDef;
            }
            var ray=d.Roof.ray;
            ray.Clear();ray.tick=Now;
            var beam=(RoofLaser)GenSpawn.Spawn(roofBeam,origin.ToIntVec3(),Map);
            beam.trace=ray;
            try{
                FireLaser(d,beam,mark,origin);
            }finally{
                beam.trace=null;
                if(beam.Spawned&&!beam.Destroyed)beam.Destroy(DestroyMode.Vanish);
            }
        }
        static void FireLaser(LiveDriver d,RoofLaser beam,Pawn target,Vector3 origin){
            beam.Fire(d.Input.Vehicle,origin,target,d.Pose.RoofTip.Z*Stride.Unit);
        }
        internal static void LaserContact(RoofLaser beam,Thing hit){
            beam.trace?.Hit(hit);
            if(beam.def==armBeam)Impact(beam,hit,false);
        }

        static Material hotSpot,beamLight,beamStrip,beamCore;
        static void PrepareLaser(){
            Material Post(Texture2D texture,Color tint,int queue)=>new Material(ShaderDatabase.TransparentPostLight){
                mainTexture=texture,color=tint,renderQueue=queue};
            var tex=ContentFinder<Texture2D>.Get("Things/Projectile/SEAFHD2_LaserBeam",false);
            if(tex!=null)beamStrip=Post(tex,Color.white,3101);
            hotSpot=Post(Glow(),new Color(1,.60f,.055f,.82f),3100);
            beamLight=Post(BaseContent.WhiteTex,new Color(1,.66f,.025f,.74f),3101);
            beamCore=Post(BaseContent.WhiteTex,new Color(1,1,.79f,1),3102);
        }
        static void DrawLasers(float y,float px,CellRect view){
            foreach(var d in fleet.Values){
                var source=d.Input.Vehicle;
                for(int side=0;side<2;side++){
                    var armRay=d.Fire.arms[side].beam;
                    if(armRay!=null&&armRay.Lit(Now)&&Now-armRay.tick<3&&d.Input.Working(side)&&
                       d.Input.Kind(side)==ArmWeapon.GatlingLaser&&source.Spawned&&source.Map==Map&&!source.Position.Fogged(Map))
                        DrawRay(y,px,view,source,d.Project(d.Pose.Muzzles[side]).WithY(y),armRay);
                }
                var ray=d.Roof.ray;
                if(!ray.Lit(Now)||d.Pose.Roof!=RoofKit.Laser||!d.Fire.orders.roofEnabled||
                   !source.Spawned||source.Map!=Map||source.Position.Fogged(Map))continue;
                DrawRay(y,px,view,source,d.Project(d.Pose.RoofTip).WithY(y),ray);
            }
        }
        static void DrawRay(float y,float px,CellRect view,Vehicles.VehiclePawn source,Vector3 a,LaserTrace ray){
                // Follow only the pawn the most recent native impact hit.
                // A wall or shield hit stays at its actual point of contact.
                var hit=ray.struck;
                var b=(hit is Pawn pawn&&pawn.Spawned&&pawn.Map==Map?
                    pawn.DrawPos+Vector3.forward*Stride.PlateRise:ray.contact).WithY(y);
                var cell=b.ToIntVec3();
                if(!cell.InBounds(Map)||cell.Fogged(Map)||!VisibleMuzzle(source,a))return;
                var line=b-a;
                float length=line.magnitude;
                if(length<.05f||(!view.Contains(source.Position)&&!view.ExpandedBy(48).Contains(cell)))return;
                if(hotSpot==null)PrepareLaser();
                if(beamStrip!=null){
                    // Lite's beam texture runs horizontally in UV space.
                    var rot=Quaternion.Euler(0,-Mathf.Atan2(line.z,line.x)*Mathf.Rad2Deg,0);
                    Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS((a+b)*.5f,rot,
                        new Vector3(length,1,Mathf.Max(1.12f,26*px))),beamStrip,0);
                }else Segment(a,b,beamLight,Mathf.Max(.079f,2.4f*px));
                Segment(a,b,beamCore,Mathf.Max(.028f,1.03f*px));
                float w=.37f+.023f*Mathf.Sin((Now%60)*.94f);
                Quad(hotSpot,a,w,w);
                Quad(beamCore,a,.053f,.053f);
                int age=Now-ray.tick;
                float flash=.66f-age*.043f;
                Quad(hotSpot,b,flash,flash);
                Quad(beamCore,b,.076f,.070f);
                if(hit==null)return;
                for(int i=0;i<4;i++){
                    float phase=(age+i*2)%6;
                    float angle=i*2.40f+((Now-(int)phase)%1020)*.19f;
                    var dir=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                    var tip=b+dir*(.105f+.046f*phase);
                    Segment(tip-.097f*dir,tip,beamLight,.024f);
                    Segment(tip-.076f*dir,tip-.029f*dir,beamCore,.016f);
                }
        }
    }
}
