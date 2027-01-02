using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Verse;
using Vehicles;
using UnityEngine;
using Patriot.Walker;
using V=System.Numerics.Vector3;
using P=System.Numerics.Vector2;

namespace Patriot
{
    // Only a registered Patriot exchanges its normal hull graphic for
    // the articulated one. Leave the VF pather, turret ticks and VP body intact.
    [HarmonyPatch(typeof(VehiclePawn),nameof(VehiclePawn.DynamicDrawPhaseAt))]
    static class ArticulatedBody {
        // Suppress the fallback hull before VP can recenter on its interpolated position.
        [HarmonyBefore("CH4AcKO3.ModpackCompat.VehicleTurretStabilizer")]
        static bool Prefix(VehiclePawn __instance)=>!Scene.Playing||!Scene.Drawn(__instance);
    }
    [HarmonyPatch]
    static class SkipTreadPrints {
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleTrackMarkRenderer"),"TryEmitVehicleMarks");
        static bool Prefix(VehiclePawn vehicle)=>!Scene.InFleet(vehicle);
    }
    // Keep VP's orientation data. Its optional contour pass reads back the
    // fallback VF graphic, which the articulated renderer replaces.
    [HarmonyPatch]
    static class SkipFallbackContour {
        static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods(){
            var type=typeof(CH4AcKO3.VehicleTurretStabilizer.VehiclePhysicsProfile).Assembly
                .GetType("CH4AcKO3.VehicleTurretStabilizer.SmoothHullRenderer");
            var build=type?.GetMethod("EnsureRealtimeAffineGeometryMainThread",
                BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(VehiclePawn),typeof(bool)},null);
            if(build?.GetParameters()[1].Name=="buildContours")yield return build;
        }
        static void Prefix(VehiclePawn __0,ref bool __1){
            if(__1&&Scene.InFleet(__0))__1=false;
        }
    }
    internal sealed partial class LiveDriver
    {
        static VehiclePawn current;
        internal readonly int[] crashReady=new int[4];
        internal int nextBoughSound;
        public static bool Owns(VehiclePawn v)=>v!=null&&ReferenceEquals(v,current);
        static RigData sharedRig;
        static Raster scratch;
        // Schedule once for an equipped hire or an inbound suit. The worker owns
        // these CPU buffers until Rig publishes them on the game thread. No
        // Unity objects, simulation state, pawn IDs or random numbers here.
        static Task<(RigData,Raster)> preparing;
        internal static void PrepareDrop(string files){
            if(sharedRig!=null||preparing!=null||files==null)return;
            preparing=Task.Run(()=>{
                var data=new RigData(Path.Combine(files,"Model"),false);
                var canvas=new Raster(data,560);
                var pose=new FlightRig(data).Pose;
                PaintSprite(canvas,pose);
                return (data,canvas);
            });
            // This optimization never blocks model publication or landing.
            ArrivalWarmup.AfterModel(preparing);
        }
        internal static RigData Rig(string files){
            if(sharedRig!=null)return sharedRig;
            if(preparing!=null){
                var task=preparing;preparing=null;
                try{(sharedRig,scratch)=task.GetAwaiter().GetResult();}
                catch(Exception e){
                    Log.WarningOnce("[SEAF Vehicles] Retrying model load on the game thread. "+e,4505081);
                }
            }
            return sharedRig??=new RigData(Path.Combine(files,"Model"),false);
        }
        // Unity textures and materials are always created on the game thread.
        internal static Raster PainterFor(RigData data)=>scratch??=new Raster(data,560);
        internal CabState Cab;
        public readonly VehicleInput Input;
        PaintedPose frame;
        internal PaintedPose Frame=>frame;
        // VF draws newly spawned pawns later in the same frame as the map pass.
        // Only suppress its fallback if the incoming suit actually drew this frame.
        internal int AirborneFrame=-1;
        bool groundDrawn;
        internal bool Visible=>groundDrawn||AirborneFrame==Time.frameCount;
        internal void TakeControl(){current=Input.Vehicle;}
        internal void Dispose(){
            SilenceMotors();
            StopLaser(false);
            StopJet(false);
            if(layers!=null)foreach(var layer in layers)layer?.Dispose();
            if(steamLayers!=null)foreach(var layer in steamLayers)layer?.Dispose();
            groundDrawn=false;
            if(Owns(Input.Vehicle))current=null;
            PaintedPose.Release(ref frame);
        }
        public readonly Stride Pose;
        public Raster Painter=>distantView?small:scratch;
        readonly Vector3 origin;
        readonly int[] lastKick={-100,-100};
        internal void Kick(int arm,int tick)=>lastKick[arm]=tick;
        internal void ClearKick(int arm)=>lastKick[arm]=-100;
        internal void RefreshArms(){
            var fuel=(SealedTank)Input.Vehicle.CompFueledTravel;
            int id=fuel.factoryId;
            bool changed=Pose.FactoryId!=id;
            Pose.FactoryId=id;
            for(int i=0;i<2;i++){
                var weapon=Input.Kind(i);
                if(Pose.Kits[i]==weapon){
                    // A job can start or be cancelled between ticks, including
                    // while paused. Sample in the main thread before caching.
                    if(weapon is ArmWeapon.Lumberer or ArmWeapon.Torch){
                        var arm=Pose.Arms[i];
                        changed|=arm.factoryPlated!=(Pose.Plates!=PlateKit.None);
                        if(fuel.Service!=null||arm.Factory.Reload>0)
                            changed|=arm.Factory!=fuel.FactoryAt(weapon,i,Find.TickManager.TicksGame,Cab,Input.Socket(i));
                    }
                    continue;
                }
                Pose.Kits[i]=weapon;
                Pose.Spin[i]=Pose.Setback[i]=0;
                Pose.Heated&=~(1<<i);
                var t=Input.Socket(i);
                Pose.RocketPort[i]=weapon==ArmWeapon.Rockets?Mathf.Clamp(t.def.magazineCapacity-t.shellCount,0,13):0;
                changed=true;
            }
            if(changed){SampleArms(Find.TickManager.TicksGame);Pose.PositionArms();revision++;}
        }
        int revision,painted=-1;
        int warnings;
        int Rejected;
        internal void DrawError(Exception e){
            groundDrawn=false;
            if(warnings++==0)Log.Warning("[SEAF Vehicles] Showing the VF hull while retrying the articulated draw. "+e);
        }
        public float GoalError;
        public LiveDriver(string files,VehicleInput input) {
            Input=input;
            // Work in a local frame to keep sub-cell motion precise on large maps.
            origin=input.Center;
            var rig=Rig(files);
            Pose=new Stride(rig,0,0,input.Heading);
            RefreshArms();
            PainterFor(rig);
        }
        Vector3 previousTarget;
        bool transfer;
        float previousYaw,swept;
        internal void Retarget(Vector3 oldPoint){
            // Fast cursor motion can retarget a transfer in progress. Use
            // the current convergence distance, not the last requested one.
            var plane=Pose.AimPlane[Input.GunOK?0:1];
            previousTarget=transfer&&Pose.Tracking
                ?Input.Center+new Vector3(plane.X*Stride.Unit,0,plane.Y*Stride.Unit*Stride.Depth)
                :oldPoint;
            previousYaw=Input.Lead.TurretRotation;
            swept=0;transfer=true;
        }
        // VF knows the current absolute azimuth. The targeted rotation may still
        // be the previous request on the tick SetTarget is issued. Use the
        // actual angular error, and interpolate range as the native guns slew.
        V AimDuringTransfer(VehicleTurret mount){
            var d=Input.Point-mount.TurretLocation;
            float error=Stride.Wrap(mount.TurretRotation-Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
            float yaw=(Input.Angle+error)*Mathf.Deg2Rad;
            // Change focal distance smoothly as native yaw advances. This
            // affects convergence, never the native angle or target order.
            float left=Mathf.Abs(error);
            float t=left/Math.Max(.001f,swept+left);
            float range=Mathf.Lerp((Input.Point-Input.Center).magnitude,
                (previousTarget-Input.Center).magnitude,t*t*(3-2*t));
            return Stride.Space(Mathf.Sin(yaw)*range,Mathf.Cos(yaw)*range)+V.UnitZ*(Stride.PlateHeight+Stride.Floor);
        }
        public void Advance(){
            var p=Input.Center-origin;
            var t=Input.Point-origin;
            Pose.Damage=Input.Damage;
            Pose.Worn=Input.Worn;
            var g=Input.Lead;var r=Input.PodOK?Input.Pod:g;
            bool free=Owns(Input.Vehicle)&&Scene.Piloting&&!Input.Targeted;
            if(!Input.Targeted)transfer=false;
            if(free){
                float a=g.TurretRotation*Mathf.Deg2Rad;
                t=p+new Vector3(Mathf.Sin(a)*12,0,Mathf.Cos(a)*12);
            }
            if(transfer){
                swept+=Math.Abs(Stride.Wrap(g.TurretRotation-previousYaw));
                previousYaw=g.TurretRotation;
            }
            Pose.SlewPoint[0]=transfer?AimDuringTransfer(g):null;
            Pose.SlewPoint[1]=transfer?AimDuringTransfer(r):null;
            int tick=Find.TickManager.TicksGame;
            SampleArms(tick);
            Pose.Heated=0;
            for(int i=0;i<2;i++){
                bool gun=Input.Kind(i)==ArmWeapon.Gun;
                if(gun&&Input.Working(i)&&Cab.heat[i].At(tick)>BarrelHeat.Visible)Pose.Heated|=1<<i;
                int since=tick-lastKick[i];
                Pose.Setback[i]=gun?since switch{0=>.018f,1=>.034f,2=>.014f,_=>0f}:since switch{
                    0=>.018f,1=>.045f,2=>.062f,3=>.055f,4=>.039f,5=>.023f,6=>.012f,7=>.005f,_=>0f};
            }
            Pose.Cabin=Cab.Pose;
            var cell=Launcher.LandingFor(this);
            P? beacon=cell.IsValid?new P(cell.x+.5f-origin.x,cell.z+.5f-origin.z):null;
            Pose.Tick(p.x,p.z,Input.Heading,(Input.Targeted||free)?new P(t.x,t.z):null,
                Stride.Wrap(g.TurretRotation-g.TurretRotationTargeted),Stride.Wrap(r.TurretRotation-r.TurretRotationTargeted),
                Input.Targeted?Stride.PlateHeight:Stride.Height,Input.Moving,beacon);
            if(Input.Has(ArmWeapon.Shield))Cab.shieldFacing=Mathf.Repeat(Pose.ModelHeading,360);
            GaitSpeed.Update(Input.Vehicle,Pose);
            Steam(0,tick);Steam(1,tick);
            // Cross-check the actual ordered point against VF's current rotation
            // about its native draw origin, separately from the rendered arm axes.
            GoalError=0;
            if(Input.Targeted)foreach(var arm in Input.Vehicle.CompVehicleTurrets.Turrets){
                if(arm==Input.Gun?!Input.GunOK:!Input.PodOK)continue;
                var d=Input.Point-arm.TurretLocation;
                GoalError=Math.Max(GoalError,Math.Abs(Stride.Wrap(arm.TurretRotation-Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg)));
            }
            revision++;
            if(transfer&&GoalError<.005f&&Input.Aligned)transfer=false;
        }
        public Vector3 Project(V local){
            var projected=Stride.Screen(local);
            return Input.Center+new Vector3(projected.X,0,projected.Y);
        }
        public Vector3 AimHit(int i){
            var pos=Pose.Muzzles[i];var ray=Pose.Rays[i];
            return Project(pos+ray*V.Dot(Pose.AimPlane[i]-pos,ray));
        }
        public Vector3 GroundAt(Stride.Shoe foot){
            var d=foot.World-Pose.Position;
            return Input.Center+new Vector3(d.X*Stride.Unit,0,d.Y*Stride.Unit*Stride.Depth);
        }
        internal void RefreshVisualState(){
            // Seats and upgrades can change while paused. Sample the vehicle
            // here before the revision shortcut, away from the raster workers.
            var tank=Input.Vehicle.CompFueledTravel as SealedTank;
            var finish=Finishes.Visible(tank?.steel==true,tank?.seamless==true);
            var plates=SealedTank.Plates(Input.Vehicle);
            bool chemfuel=tank?.Chemfuel==true;
            var paint=tank?.Paint??default;
            if(paint!=Pose.Paint){Pose.Paint=paint;revision++;}
            if(finish!=Pose.Finish||chemfuel!=Pose.Chemfuel||plates!=Pose.Plates){
                Pose.Finish=finish;Pose.Chemfuel=chemfuel;Pose.Plates=plates;revision++;
            }
            RefreshArms();
            bool oldFit=Pose.Supply.installed;
            if(Pose.SetSupply(tank?.rearm==true,tank?.Service?.Extension??0)){
                if(Pose.FactoryId==49&&oldFit!=Pose.Supply.installed)Pose.PositionArms();
                revision++;
            }
            if(Pose.SetRoof(tank?.Station??RoofKit.Empty))revision++;
            var lamps=Pose.LightsFor(Scene.LampsPowered(Input.Vehicle));
            if(lamps!=Pose.Lamps){Pose.Lamps=lamps;revision++;}
        }
        // Publish before submitting the quad. The matrix key intentionally
        // excludes world position so a group can reuse one articulated pose.
        bool NeedsPaint(){
            RefreshVisualState();
            int pixels=SpritePixels;
            if(frame?.pixels==pixels){
                if(painted==revision)return false;
                if(frame.Same(Pose)){painted=revision;return false;}
            }
            if(!PaintedPose.Share(ref frame,Pose,pixels))return true;
            painted=revision;return false;
        }
        void Commit(Raster canvas){
            if(canvas.BorderPixels!=0||canvas.LastTriangles==0){
                if(++Rejected==1)Log.Warning("[SEAF Vehicles] Invalid pose. Keeping the last good frame and retrying on the next tick.");
                painted=revision;return;
            }
            PaintedPose.Publish(ref frame,Pose,canvas,SpritePixels);
            painted=revision;
        }
        public void Draw(float y){
            if(NeedsPaint()){
                PaintSprite(Painter,Pose);
                Commit(Painter);
            }
            if(frame==null)return;
            var pos=(Input.Center+frame.offset).WithY(y);
            Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(pos,Quaternion.identity,new Vector3(frame.width,1,frame.width)),frame.sprite,0);
            DrawEffects(y);
            DrawBlasts(y+.016f);
            groundDrawn=true;
        }
    }
}
