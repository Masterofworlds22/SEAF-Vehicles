using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using SuperDestroyer;
using Vehicles;
using Verse;
using UnityEngine;
using Patriot.Walker;

namespace Patriot {
    static partial class Scene {
        internal static bool ClearDrop(Map map,IntVec3 anchor,int callId,out string reason){
            reason=null;
            if(map==null||!anchor.IsValid||!anchor.InBounds(map)){reason="Choose a point on this map.";return false;}
            if(!PatriotSlots.Available(map,callId,out reason))return false;
            // A valid site needs ground, not empty space. Check the entire
            // footprint before touching any roof, occupant or Flag.
            foreach(var p in CellRect.CenteredOn(anchor,3,3)){
                if(!p.InBounds(map)||p.Fogged(map)){reason="Choose nine visible cells inside the map.";return false;}
                if(p.GetRoof(map)?.isThickRoof==true){reason="An exosuit cannot penetrate an overhead mountain.";return false;}
                var terrain=p.GetTerrain(map);
                if(terrain==TerrainDefOf.Space||terrain.IsWater||terrain.passability==Traversability.Impassable){
                    reason="An exosuit needs a 3 × 3 patch of solid ground.";return false;
                }
            }
            var calls=SDService.Registry?.calls;
            if(calls!=null)foreach(var c in calls){
                if(!PatriotCall.Is(c.kind)||c.map!=map||c.id==callId||c.phase==CallPhase.Complete||c.phase==CallPhase.Cancelled)continue;
                var other=c.phase==CallPhase.Flight?c.requested:c.beacon;
                if(Math.Abs(anchor.x-other.x)<3&&Math.Abs(anchor.z-other.z)<3){
                    reason="Another exosuit is inbound here.";return false;
                }
            }
            return true;
        }
        static void DeclineDelivery(CallRecord c,string reason){
            c.phase=CallPhase.Cancelled;c.result=Exosuits.Name(VehicleStratagems.Model(c.kind))+" landing blocked. "+reason;
            // This is a post-release failure. The ship has already committed its suit.
            c.result+=" The delivery charge was spent.";
            if(c.map==Find.CurrentMap)Messages.Message(c.result,MessageTypeDefOf.RejectInput,false);
        }
        // First-use compilation dominates a cold landing. Only prepare the
        // construction and first-draw paths. Never execute them on the worker:
        // vehicle IDs, RNG, spawning and impact damage all belong to DropTick.
        internal static void PrepareLandingCode(){
            if(!RuntimeFeature.IsDynamicCodeSupported)return;
            static void Prepare(Type type,params string[] names){
                const BindingFlags flags=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|
                    BindingFlags.Public|BindingFlags.NonPublic;
                foreach(var ctor in type.GetConstructors(flags & ~BindingFlags.Static))
                    RuntimeHelpers.PrepareMethod(ctor.MethodHandle);
                foreach(var m in type.GetMethods(flags)){
                    if(m.IsAbstract||m.ContainsGenericParameters)continue;
                    if(Array.IndexOf(names,m.Name)>=0||m.Name.StartsWith("Initialize",StringComparison.Ordinal)||
                        m.Name.StartsWith("Recache",StringComparison.Ordinal))
                        RuntimeHelpers.PrepareMethod(m.MethodHandle);
                }
            }
            try{
                Prepare(typeof(Scene),nameof(CrushAndLand),nameof(NewPatriot),nameof(RegisterParked),nameof(RecoverHull),
                    nameof(RestoreGunnery),nameof(UpdateFlights),nameof(WeaponTick),nameof(Draw),nameof(DrawParked),
                    nameof(FireView),nameof(LoadFireView),nameof(Shadows),nameof(Wind),nameof(Step),nameof(FootSounds));
                Prepare(typeof(LiveDriver),nameof(LiveDriver.Advance),nameof(LiveDriver.Draw),"DrawEffects");
                Prepare(typeof(PaintedPose),nameof(PaintedPose.Publish));
                Prepare(typeof(VehicleInput));
                Prepare(typeof(VehicleSpawner),nameof(VehicleSpawner.SpawnVehicleRandomized),nameof(VehicleSpawner.GenerateVehicle));
                Prepare(typeof(VehicleGenerationRequest));
                Prepare(typeof(VehiclePawn),"RegisterEvents","SetRotationInt","GenerateGraphic");
                Prepare(typeof(CompVehicleTurrets),"EventRegistration","CreateTurretInstances","AddTurret","ResolveTurretQueue",
                    "PostGeneration","PostSpawnSetup","ResolveTurretChildren","CheckDuplicateKeys");
                Prepare(typeof(VehicleStatHandler));
                Prepare(typeof(VehicleComponent));
                Prepare(typeof(VehiclePathFollower),"RegisterEvents");
                Prepare(typeof(VehicleRoleHandler));
                Prepare(typeof(VehicleIgnitionController));
                Prepare(typeof(VehicleTurret),"Init","InitRecoilTrackers","RegisterEvents");
                Prepare(typeof(CompFueledTravel),"EventRegistration","PostSpawnSetup");
            }catch(NotSupportedException){} // Fall back to normal first-use compilation.
            catch(ArgumentException){}
        }
        internal static void DropBegin(CallRecord c,Map map){
            if(c.emissionCursor!=0)return;
            if(!ClearDrop(map,c.beacon,c.id,out var why)){DeclineDelivery(c,why);return;}
            // SD already serializes these vectors. For this call they are the
            // launch and impact coordinates, both sampled exactly once.
            c.lastPosition=Effects.CallSkySource(c,map).Yto0();
            c.position=c.beacon.ToVector3Shifted().Yto0();
            c.endTick=c.startTick+PatriotCall.Descent;
            c.emissionCursor=1;
            SentrySupport.Cue("SD_SentryPodLaunch",map,c.lastPosition);
        }
        static Approach PathFor(CallRecord c)=>new(c.position.x-c.lastPosition.x,c.position.z-c.lastPosition.z);
        internal static Vector3 FlightAt(CallRecord c,float age,out Vector3 ground,out float height){
            float t=Mathf.Clamp01(age/PatriotCall.Descent);
            var arc=PathFor(c);
            ground=Vector3.Lerp(c.lastPosition-Vector3.forward*arc.StartHeight,c.position,t);
            height=arc.Height(t);
            return ground+Vector3.forward*height;
        }
        internal static void DropTick(CallRecord c,Map map){
            if(c.emissionCursor!=1||c.phase!=CallPhase.Effect)return;
            int age=SDService.Tick-c.startTick;
            if(age>=PatriotCall.Descent-45&&!c.incomingAnnounced){
                c.incomingAnnounced=true;
                if(map==Find.CurrentMap)Play("Fall",c.beacon);
            }
            if(age<PatriotCall.Descent)return;
            c.emissionCursor=2;
            ArrivalWarmup.ReportFailure();
            int airborneFrame=RetireFlight(c);
            if(!ClearDrop(map,c.beacon,c.id,out var why)){DeclineDelivery(c,why);return;}
            var hull=CrushAndLand(c,map,new Rot4(PathFor(c).Facing));
            if(hull==null||!hull.Spawned)throw new InvalidOperationException("Patriot creation failed.");
            c.target=hull;c.phase=CallPhase.Complete;c.result="patriot_delivered";
            c.presentationFirstContactTick=c.presentationLastContactTick=SDService.Tick;
            var m=map.GetComponent<MapComponent_Patriot>();
            m.impacts.Add(new GroundImpact{cell=c.beacon,id=c.id,tick=SDService.Tick});
            if(map==Map){
                var d=RegisterParked(hull);
                d.AirborneFrame=airborneFrame;
                d.Cab.Begin(CabMotion.Land,-1);d.Advance();
                if(!Playing)RecoverHull();
                Play("Impact",c.beacon);
            }
            SentrySupport.Cue("SD_SentryDropImpact",map,c.position);
            if(map==Find.CurrentMap)Messages.Message(Exosuits.Name(VehicleStratagems.Model(c.kind))+" landed. Select a pilot to board.",hull,MessageTypeDefOf.PositiveEvent,false);
        }
        static VehiclePawn NewPatriot(IntVec3 where,Map map,Rot4 rotation,bool pilot){
            var def=DefDatabase<VehicleDef>.GetNamed("SEAF_EXO45_Patriot");
            var suit=VehicleSpawner.SpawnVehicleRandomized(def,where,map,Faction.OfPlayer,rotation,pilot);
            if(suit==null||suit.Position!=where||!suit.Spawned||suit.AllPawnsAboard.Count!=(pilot?1:0))
                throw new InvalidOperationException($"VF spawn at {where} returned {suit?.Position}, spawned={suit?.Spawned}, crew={suit?.AllPawnsAboard.Count}.");
            foreach(var t in suit.CompVehicleTurrets.Turrets){
                t.AutoTarget=false;t.targetPersists=true;t.loadedAmmo=Magazine(t);
                t.shellCount=loaded[t.key=="rotary"?0:1];
            }
            if(suit.Drafted!=pilot)suit.ignition.Drafted=pilot;
            return suit;
        }
        // Map drawing queues the last airborne mesh before the landing tick.
        // Waylith can begin another update while the previous render is still
        // recording commands. Keep the pair through two intervening updates.
        // Use frame time here even when several simulation ticks run together.
        static readonly Queue<(int frame,Material sprite,Texture2D texture)> retiredFlights=new();
        internal static void ReleaseRetiredFlights(){
            while(retiredFlights.TryPeek(out var pair)&&unchecked((uint)(Time.frameCount-pair.frame))>=3u){
                retiredFlights.Dequeue();
                if(pair.sprite!=null)UnityEngine.Object.Destroy(pair.sprite);
                if(pair.texture!=null)UnityEngine.Object.Destroy(pair.texture);
            }
        }
        // Each visible flight owns one pair, independent of the grounded chassis.
        sealed class Airframe {
            internal int age=-1,side,lastDraw=-1;
            internal System.Numerics.Vector3 soles;
            internal float heat;
            internal Material sprite;
            internal Texture2D texture;
            internal float width;
            internal Vector3 offset;
            internal void Release(){
                if(sprite!=null||texture!=null)retiredFlights.Enqueue((Time.frameCount,sprite,texture));
                sprite=null;texture=null;age=-1;
            }
            internal void Draw(Raster r,int tick){
                if(r.BorderPixels!=0||r.LastTriangles==0)throw new InvalidOperationException("Invalid Patriot descent pose");
                if(sprite==null||side!=r.Size){
                    Release();
                    side=r.Size;
                    int pixels=Raster.UploadSide(side);
                    texture=new Texture2D(pixels,pixels,TextureFormat.RGBA32,true,false){
                        name="EXO-45 | free fall",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                    sprite=new Material(ShaderDatabase.Cutout){mainTexture=texture,color=Color.white,renderQueue=ShipPresentation.HullRenderQueue-10};
                }
                texture.SetPixelData(r.Upload,0,0);texture.Apply(true,false);
                width=r.QuadWidth*Stride.Unit;
                offset=new Vector3(r.OffsetX,0,r.OffsetY)*Stride.Unit;
                age=tick;
            }
        }
        static readonly Dictionary<CallRecord,Airframe> airborne=new();
        static float FlightScale(float h)=>1f-.18f*Mathf.Clamp01(h/58f);
        static int FlightSize(Airframe body,float scale){
            float projected=Screen.height*Raster.Width*Stride.Unit*scale/(2*Math.Max(.01f,zoom));
            return projected<(body.side==280?140f:128f)?280:560;
        }
        static Airframe HullFor(CallRecord c){
            if(!airborne.TryGetValue(c,out var body))airborne[c]=body=new Airframe();
            return body;
        }
        // At most four independent poses at a time. Stage everything that
        // accesses map or graphics state before the CPU workers start.
        sealed class FlightSlot {
            internal FlightRig rig;
            internal Raster canvas;
            internal Airframe body;
            internal int age;
        }
        static readonly FlightSlot[] slots=new FlightSlot[LiveDriver.PaintPolicy.MaxDegreeOfParallelism];
        static readonly Action<int> paintAir=i=>slots[i].canvas.Draw(slots[i].rig.Pose);
        static void PaintFlights(int n){
            if(n==1)paintAir(0);
            else System.Threading.Tasks.Parallel.For(0,n,LiveDriver.PaintPolicy,paintAir);
            for(int i=0;i<n;i++){
                var work=slots[i];
                work.body.Draw(work.canvas,work.age);
                work.body=null;
            }
        }
        static void PrepareFlights(CallRecord first,Map map,int age,Airframe body,int edge){
            var data=LiveDriver.Rig(Root);
            int n=0;
            void Queue(CallRecord call,int tick,Airframe frame,int side){
                var work=slots[n]??=new FlightSlot();
                work.canvas=LiveDriver.AirCanvas(data,n,side);
                int model=VehicleStratagems.Model(call.kind);
                if(work.rig?.Pose.FactoryId!=model)work.rig=new FlightRig(data,model);
                work.age=tick;work.body=frame;
                var pose=PathFor(call).Attitude(Mathf.Clamp01(tick/(float)PatriotCall.Descent),PatriotCall.Descent-tick);
                work.rig.Apply(pose);
                frame.soles=System.Numerics.Vector3.TransformNormal(-System.Numerics.Vector3.UnitZ,pose);
                if(++n==slots.Length){PaintFlights(n);n=0;}
            }
            try{
                Queue(first,age,body,edge);
                var calls=SDService.Registry.calls;
                if(calls.Count>1){
                    var view=Find.CameraDriver.CurrentViewRect.ExpandedBy(8);
                    foreach(var c in calls){
                        if(c==first||!PatriotCall.Is(c.kind)||c.map!=map||c.phase!=CallPhase.Effect||c.emissionCursor!=1)continue;
                        int tick=SDService.Tick-c.startTick;
                        if(!view.Contains(FlightAt(c,tick,out _,out float h).ToIntVec3()))continue;
                        var next=HullFor(c);
                        int side=FlightSize(next,FlightScale(h));
                        if(next.age!=tick||next.side!=side)Queue(c,tick,next,side);
                    }
                }
                if(n>0)PaintFlights(n);
            }finally{
                for(int i=0;i<n;i++)slots[i].body=null;
            }
        }
        static int RetireFlight(CallRecord c){
            if(!airborne.Remove(c,out var frame))return -1;
            frame.Release();
            return frame.lastDraw;
        }
        static void ClearAirframes(){
            foreach(var f in airborne.Values)f.Release();
            airborne.Clear();
        }
        internal static void DropDraw(CallRecord c,Map map){
            if(c.emissionCursor!=1||map!=Find.CurrentMap||Root==null)return;
            int age=SDService.Tick-c.startTick;
            Vector3 pos=FlightAt(c,age,out var floor,out var h);
            if(soft!=null&&h<16&&Find.CameraDriver.CurrentViewRect.ExpandedBy(5).Contains(floor.ToIntVec3()))
                Quad(soft,floor.WithY(AltitudeLayer.Shadows.AltitudeFor()),2.8f+h*.06f,1.8f);
            if(!Find.CameraDriver.CurrentViewRect.ExpandedBy(8).Contains(pos.ToIntVec3()))return;
            var arc=PathFor(c);
            float t=Mathf.Clamp01(age/(float)PatriotCall.Descent);
            var body=HullFor(c);
            float scale=FlightScale(h);
            int edge=FlightSize(body,scale);
            if(body.age!=age||body.side!=edge)PrepareFlights(c,map,age,body,edge);
            float size=body.width*scale;
            var loc=(pos+body.offset*scale).WithY(Effects.SignalDrawAltitude);
            Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(loc,Quaternion.identity,new Vector3(size,1,size)),body.sprite,0);
            body.lastDraw=Time.frameCount;
            var tangent=arc.Tangent(t);
            var vel=new Vector3(tangent.X,0,tangent.Y);
            float unprojected=arc.Velocity(t).Length();
            float fade=Mathf.SmoothStep(0,1,Mathf.Clamp01(vel.magnitude/Math.Max(1f,.105f*unprojected)));
            var pivot=pos.WithY(loc.y)+Vector3.forward*(Approach.PivotHeight*Stride.Unit*Stride.Rise*scale);
            body.heat=fade>0?AirEffects.Reentry(pivot,vel.normalized,age,scale,fade):0;
        }
    }
    public sealed class GroundImpact:IExposable {
        internal IntVec3 cell;
        internal int id,tick;
        public void ExposeData(){
            Scribe_Values.Look(ref cell,"where");Scribe_Values.Look(ref id,"call");Scribe_Values.Look(ref tick,"when");
        }
    }
}
