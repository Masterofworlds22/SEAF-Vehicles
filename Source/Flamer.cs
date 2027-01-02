using System;
using RimWorld;
using Verse;
using Verse.Sound;
using UnityEngine;
using Vehicles;
using Patriot.Walker;
#if SD_CE
using CombatExtended;
#endif

namespace Patriot {
    public sealed partial class SealedTank {
        // Work-only prototype. The side bottle is an independent magazine.
        internal const int JetCapacity=120,JetPeriod=5;
        internal int jetFuel=JetCapacity,jetNext;
        void ExposeCanister(){
            Scribe_Values.Look(ref jetFuel,"patriotRoofCanister",JetCapacity);
            Scribe_Values.Look(ref jetNext,"patriotRoofValve");
            if(Scribe.mode==LoadSaveMode.PostLoadInit)jetFuel=Math.Clamp(jetFuel,0,JetCapacity);
        }
    }

    internal sealed partial class LiveDriver {
        internal readonly JetTrail[] armJets=new JetTrail[2];
        Sustainer jetVoice;
        bool spraying;
        int retryJet;
        internal void StopJet(bool release){
            End(ref jetVoice);
            if(spraying&&release&&Scene.AudibleMap&&Input.Vehicle.Spawned)
                DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_FlamePreview_Stop")?.PlayOneShot(SoundInfo.InMap(Input.Vehicle));
            spraying=false;
        }
        internal void UpdateJetSound(int tick){
            if(!Scene.AudibleMap||Roof.jet?.Open(tick)!=true&&armJets[0]?.Open(tick)!=true&&armJets[1]?.Open(tick)!=true){
                if(spraying)StopJet(true);
                return;
            }
            var v=Input.Vehicle;
            if(!spraying){
                spraying=true;retryJet=tick;
                (DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_FlamePreview_Start")??
                    DefDatabase<SoundDef>.GetNamedSilentFail("Shot_IncendiaryLauncher"))?.PlayOneShot(SoundInfo.InMap(v));
            }
            if((jetVoice==null||jetVoice.Ended)&&tick>=retryJet){
                jetVoice=DefDatabase<SoundDef>.GetNamedSilentFail("SEAFHD2_FlamePreview_Sustain")?
                    .TrySpawnSustainer(SoundInfo.InMap(v,MaintenanceType.PerTick));
                retryJet=tick+12;
            }
            jetVoice?.Maintain();
        }
    }

    // Use the native projectile simulation for direct hits. Only fuel that
    // has actually travelled down the clear lane can ignite the ground.
#if SD_CE
    public sealed class RoofJet:BulletCE {
        public override void DrawAt(Vector3 drawLoc,bool flip=false){}
        public override void Tick(){
            base.Tick();
            if(Spawned&&!Destroyed)Advance();
        }
        public override void Impact(Thing hitThing){
            if(Arrive(hitThing,false))base.Impact(hitThing);
        }
#else
    public sealed class RoofJet:Bullet {
        public override int UpdateRateTicks=>1;
        protected override void DrawAt(Vector3 drawLoc,bool flip=false){}
        protected override void TickInterval(int delta){
            base.TickInterval(delta);
            if(Spawned&&!Destroyed)Advance();
        }
        protected override void Impact(Thing hitThing,bool blockedByShield=false){
            if(Arrive(hitThing,blockedByShield))base.Impact(hitThing,blockedByShield);
        }
        internal void StartFlight(Thing hull,Vector3 start,Vector3 aim,LocalTargetInfo target){
            Launch(hull,start,target,target,ProjectileHitFlags.All,true);
            destination=aim.Yto0();
            ticksToImpact=Math.Max(1,Mathf.CeilToInt(StartingTicksToImpact));
            lifetime=ticksToImpact;
        }
#endif
        internal const float Reach=10f;
        Vector3 outlet;
        float distance;
        IntVec3 previous=IntVec3.Invalid;
        JetTrail.Pulse pulse;
        internal void Prime(Vector3 start,float range,JetTrail.Pulse sample){
            outlet=start.Yto0();distance=range;pulse=sample;
            equipmentDef=def;
        }
        public override void ExposeData(){
            base.ExposeData();
            Scribe_Values.Look(ref outlet,"patriotNozzle");
            Scribe_Values.Look(ref distance,"patriotStreamLength");
            Scribe_Values.Look(ref previous,"patriotStreamCell",IntVec3.Invalid);
        }
        bool Beyond(float moved)=>moved>Mathf.Min(Reach,distance)+.48f;
        void Cut(){
            pulse?.Finish(thingIDNumber,null);
            if(!Destroyed)Destroy(DestroyMode.Vanish);
        }
        void Advance(){
            var p=ExactPosition.Yto0();
            float moved=(p-outlet).magnitude;
            if(Beyond(moved)){Cut();return;}
            var c=p.ToIntVec3();
            if(!c.InBounds(Map)||!c.CanBeSeenOverFast(Map)){Cut();return;}
            pulse?.Sample(thingIDNumber,p,moved);
            if(moved>=distance-2.1f)Trail(c);
        }
        bool Arrive(Thing hit,bool shield){
            if(Destroyed||!Spawned)return false;
            Vector3 p=ExactPosition.Yto0();
            float moved=(p-outlet).magnitude;
            if(Beyond(moved)||hit==launcher||hit is Pawn pawn&&launcher!=null&&!pawn.HostileTo(launcher)){
                Cut();return false;
            }
            var cell=p.ToIntVec3();
            pulse?.Sample(thingIDNumber,p,moved);
            pulse?.Finish(thingIDNumber,hit);
            Scene.JetContact(this,hit,shield);
            if(!shield&&moved>=distance-2.1f&&cell.InBounds(Map))Trail(cell);
            return !Destroyed;
        }
        void Trail(IntVec3 cell){
            if(previous==cell)return;
            previous=cell;
            if(launcher is not VehiclePawn v||!v.Spawned||v.Map!=Map||!cell.CanBeSeenOverFast(Map))return;
            // A jet crosses less than one cell per tick. Guard the entire
            // receiver cell at its NEAREST edge, including on diagonals.
            float x=Mathf.Max(0,Mathf.Abs(cell.x+.5f-outlet.x)-.5f);
            float z=Mathf.Max(0,Mathf.Abs(cell.z+.5f-outlet.z)-.5f);
            if(x*x+z*z<4||v.OccupiedRect().ExpandedBy(1).Contains(cell)||!Scene.ClearFlameCell(v,cell))return;
#if SD_CE
            const string fuelName="FilthPrometheum";
#else
            const string fuelName="Filth_Fuel";
#endif
            var fuel=DefDatabase<ThingDef>.GetNamedSilentFail(fuelName);
            if(fuel==null)return;
            var things=Map.thingGrid.ThingsListAtFast(cell);
            for(int i=0;i<things.Count;i++)
                if(things[i] is Fire or LiquidFuel||things[i].def==fuel)return;
            if(!Map.GetComponent<JetGround>().Claim(cell,Find.TickManager.TicksGame))return;
            if(!FilthMaker.TryMakeFilth(cell,Map,fuel,1,FilthSourceFlags.None,false))return;
#if !SD_CE
            FireUtility.TryStartFireIn(cell,Map,.23f,v);
#endif
            // CE's IncendiaryFuel schedules ignition itself.
            Scene.JetDeposit(this,cell);
        }
    }
    public sealed class JetGround:MapComponent {
        // Short, bounded per-map cooldown, including when multiple suits share a lane.
        readonly System.Collections.Generic.Dictionary<IntVec3,int> claims=new();
        readonly System.Collections.Generic.List<IntVec3> stale=new();
        int sweep;
        public JetGround(Map map):base(map){}
        internal bool Claim(IntVec3 c,int tick){
            if(tick>=sweep){
                stale.Clear();
                foreach(var pair in claims)if(pair.Value<=tick)stale.Add(pair.Key);
                foreach(var p in stale)claims.Remove(p);
                sweep=tick+30;
            }
            if(claims.Count>=512||claims.TryGetValue(c,out int end)&&tick<end)return false;
            claims[c]=tick+30;return true;
        }
    }
    static partial class Scene {
        static ThingDef jetDef;
        static ThingDef JetDef=>jetDef??=TD("SEAF_EXO45_AuxFlame");
        internal static bool ClearFlameCell(VehiclePawn hull,IntVec3 cell){
            var map=hull.Map;
            for(int i=0;i<9;i++){
                var c=i==8?cell:cell+GenAdj.AdjacentCells[i];
                if(!c.InBounds(map))continue;
                var list=map.thingGrid.ThingsListAtFast(c);
                for(int j=0;j<list.Count;j++)
                    if(list[j] is Pawn p&&p!=hull&&!p.HostileTo(hull))return false;
            }
            return true;
        }
        static bool JetLane(LiveDriver driver,Vector3 from,Vector3 to){
            var hull=driver.Input.Vehicle;
            var previous=IntVec3.Invalid;
            int n=Mathf.CeilToInt((from-to).Yto0().magnitude*2.5f);
            for(int i=0;i<=n;i++){
                var cell=Vector3.Lerp(from,to,(float)i/Mathf.Max(1,n)).ToIntVec3();
                if(cell==previous)continue;
                if(!cell.InBounds(Map)||!cell.CanBeSeenOverFast(Map)||!ClearFlameCell(hull,cell))return false;
                previous=cell;
            }
            return true;
        }
        static bool LaunchJet(LiveDriver d,Vector3 ground,Vector3 target,Pawn mark)=>
            LaunchStream(d,ground,target,mark,-1);
        static bool LaunchStream(LiveDriver d,Vector3 ground,Vector3 target,LocalTargetInfo mark,int side){
            var tip=side>=0?d.Pose.Muzzles[side]:d.Pose.RoofTip;
            var hull=d.Input.Vehicle;
            var path=(target-ground).Yto0();
            float length=path.magnitude;
            if(length<.6f||length>RoofJet.Reach)return false;
            var def=JetDef;
#if SD_CE
            var prop=(ProjectilePropertiesCE)def.projectile;
            var worker=prop.TrajectoryWorker;
            var from=ground.WithY(tip.Z*Stride.Unit);
            var aim=target.WithY(mark.Thing is Pawn pawn?CE_Utility.GetBoundsFor(pawn).center.y:.35f);
            float angle=worker.ShotAngle(prop,from,aim,prop.speed);
            float rotation=worker.ShotRotation(prop,from,aim);
            if(!float.IsFinite(angle)||!float.IsFinite(rotation))return false;
#endif
            var stream=(RoofJet)GenSpawn.Spawn(def,ground.ToIntVec3(),Map);
#if SD_CE
            stream.intendedTarget=mark;stream.canTargetSelf=false;
            stream.Launch(hull,new Vector2(from.x,from.z),angle,rotation,from.y,prop.speed,null,length);
#else
            stream.StartFlight(hull,ground,target,mark);
#endif
            var trail=side>=0?(d.armJets[side]??=new JetTrail()):(d.Roof.jet??=new JetTrail());
            stream.Prime(ground,length,trail.Start(stream.thingIDNumber,d.Project(tip),ground,length,Now));
            JetLaunch(d,stream,mark.Thing as Pawn);
            return true;
        }
        // Stable, weapon-specific observation points for the isolated range.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static void JetLaunch(LiveDriver d,RoofJet jet,Pawn chosen){}
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static void JetContact(RoofJet jet,Thing hit,bool shield){}
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static void JetDeposit(RoofJet jet,IntVec3 cell){}
    }
}
