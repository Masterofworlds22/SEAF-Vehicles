using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Vehicles;
using CH4AcKO3.VehicleTurretStabilizer;

namespace Patriot {
    // VP's public profile, private driver and live collision step are pinned in build.py.
    // Use its ownership/teardown functions rather than running a second pather.
    internal static class WalkerPhysics {
        const string NS="CH4AcKO3.VehicleTurretStabilizer.";
        static readonly Type Driver=AccessTools.TypeByName(NS+"DirectDriving");
        static readonly Type Body=AccessTools.TypeByName(NS+"VehiclePhysicsBody");
        internal static MethodInfo DriverMethod(string name)=>AccessTools.Method(Driver,name);
        internal static readonly Func<VehiclePawn,bool,bool> Begin=DriverMethod("Begin").CreateDelegate<Func<VehiclePawn,bool,bool>>();
        internal static readonly Action Stop=DriverMethod("Stop").CreateDelegate<Action>();
        internal static readonly Action<VehiclePawn,Vector3> Follow=DriverMethod("FollowDrawPosition").CreateDelegate<Action<VehiclePawn,Vector3>>();
        internal static readonly Func<VehiclePawn,bool> Controls=DriverMethod("Controls").CreateDelegate<Func<VehiclePawn,bool>>();
        internal static readonly Func<VehiclePawn,bool> CanDrive=DriverMethod("CanDrive").CreateDelegate<Func<VehiclePawn,bool>>();
        internal static readonly Func<bool> KeysFree=DriverMethod("get_KeyboardFree").CreateDelegate<Func<bool>>();
        static FieldInfo Field(string name)=>AccessTools.Field(Body,name)??throw new MissingFieldException(Body.FullName,name);
        static readonly FieldInfo profile=Field("Profile"),position=Field("Pos"),heading=Field("HeadingDeg"),
            forward=Field("ForwardSpeed"),lateral=Field("LateralSpeed"),yaw=Field("YawRateDeg"),
            steer=Field("SteerAngleDeg"),velocity=Field("Velocity");
        static readonly FieldInfo impacts=Field("CollisionImpactCount"),breached=Field("BreachedObstacleCount"),dealt=Field("TotalDamageDealt");
        internal static Vector2 Wish;
        internal static bool Shift;
        internal static bool FullSpeed=>Shift&&Wish.sqrMagnitude>.5f&&Scene.Piloting;
        // Rotate the travel basis, never the drawn hips or arms. VP still integrates
        // acceleration, speed cap, terrain resistance, braking, impacts and position.
        internal static void Walk(object body,ref float throttle,ref float brake){
            var wish=Scene.PilotDirection();
            var vel=(Vector2)velocity.GetValue(body);
            float speed=vel.magnitude;
            var direction=speed>.03f?vel/speed:wish;
            bool drive=wish.sqrMagnitude>.5f;
            if(drive&&speed>.03f){
                float dot=Vector2.Dot(direction,wish);
                if(dot<-.01f)drive=false; // brake through zero, no reverse gear
                else if(dot<.99999f){
                    var p=(VehiclePhysicsProfile)profile.GetValue(body);
                    direction=Vector2.MoveTowards(vel,wish*speed,Mathf.Max(3,p.MaxBrakeDecel)/60f).normalized;
                }else direction=wish;
            }
            if(direction.sqrMagnitude>.5f){
                float a=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
                heading.SetValue(body,a<0?a+360:a);
            }
            forward.SetValue(body,speed>.03f?speed:0f);
            lateral.SetValue(body,0f);
            steer.SetValue(body,0f);
            yaw.SetValue(body,0f);
            throttle=drive?1:0;
            brake=drive?0:1;
        }
        delegate void Obstacles(Map map,VehiclePawn v,Vector2 center,float angle,float hw,float hl,List<Thing> hits);
        static readonly Obstacles Collect=AccessTools.Method(AccessTools.TypeByName(NS+"VehicleOBBCollision"),
            "CollectRamImpactsInObb").CreateDelegate<Obstacles>();
        static readonly List<Thing> contacts=new();
        // Low furniture (notably bedrolls) may be standable with zero cover.
        // Widen only our own live query. Never change VP pathfinding or previews.
        [ThreadStatic] internal static bool Sampling;
        internal static bool Furniture(Building b){
            var def=b?.def;
            if(def?.building==null||!def.useHitPoints||def.building.isAttachment)return false;
            // Some furniture (e.g. a chess table) is under Recreation in
            // the architect menu but still belongs to BuildingsFurniture.
            return def.designationCategory?.defName=="Furniture"||def.FirstThingCategory?.defName=="BuildingsFurniture"||
                def.building.isSittable||b is Building_Bed;
        }
        // Keep low cover, fences and furniture crushable. Closed doors,
        // walls and solid rock still go to VP's blocking contact solver.
        internal static bool Structural(Thing thing){
            if(thing is not Building b||b.def?.building==null)return false;
            var def=b.def;
            if(def.building.isFence||def==ThingDefOf.Sandbags||def==ThingDefOf.Barricade||Furniture(b))return false;
            return b is Building_Door door?!door.Open:
                def.IsWall||def.building.isNaturalRock||def.building.isResourceRock||def.Fillage==FillCategory.Full||
                def.passability==Traversability.Impassable&&def.fillPercent>=.95f;
        }
        internal static bool Limping(VehiclePawn v)=>SealedTank.Orbital(v)&&v.statHandler!=null&&
            (v.statHandler.GetComponent("LegLeft")?.HealthPercent<=0||v.statHandler.GetComponent("LegRight")?.HealthPercent<=0);
        internal static bool Breakable(Thing thing){
            if(thing is not Building b||!b.Spawned||b is Mineable||b is Frame)return false;
            var def=b.def;
            if(!def.useHitPoints||!def.destroyable||def.building==null||def.building.isNaturalRock||def.building.isResourceRock)return false;
            if(b is Building_Door door)return !door.Open;
            // Core columns are PassThroughOnly. VP already includes them in this contact query.
            return def.passability==Traversability.Impassable||def==ThingDefOf.Column||def.building.isFence||
                def==ThingDefOf.Sandbags||def==ThingDefOf.Barricade||Furniture(b);
        }
        internal static bool CanBreach(Thing thing,bool limping)=>Breakable(thing)&&(!limping||!Structural(thing));
        // Query only the live proposed hull, never path previews, selection or cursor ghosts.
        // Remove the obstacle BEFORE VP computes a rebound or self damage. Other hits still
        // pass through the normal solver. Animated feet handle pedestrian impacts.
        internal static void Breach(VehiclePawn v,object body,Vector2 next,float angle){
            var here=(Vector2)position.GetValue(body);
            if((next-here).sqrMagnitude<1e-10f)return;
            var p=(VehiclePhysicsProfile)profile.GetValue(body);
            contacts.Clear();
            Sampling=true;
            try{Collect(v.Map,v,next,angle,p.HalfWidth,p.HalfLength,contacts);}
            finally{Sampling=false;}
            bool limping=contacts.Count>0&&Limping(v);
            foreach(var b in contacts){
                if(!CanBreach(b,limping))continue;
                int hp=b.HitPoints;
                Scene.Smash((Building)b,(next-here).normalized,v);
                if(b.Spawned)continue;
                impacts.SetValue(body,(int)impacts.GetValue(body)+1);
                breached.SetValue(body,(int)breached.GetValue(body)+1);
                dealt.SetValue(body,(float)dealt.GetValue(body)+hp);
            }
            contacts.Clear();
        }
    }
    // The Patriot's 7.5 override bypasses VF's AccelerationRate stat. Scale
    // only the new profile VP returns for this suit, after damage modifiers.
    [HarmonyPatch]
    static class ChemfuelAcceleration {
        static readonly AccessTools.StructFieldRef<VehiclePhysicsProfile,float> MaxAccel=
            AccessTools.StructFieldRefAccess<VehiclePhysicsProfile,float>(nameof(VehiclePhysicsProfile.MaxAccel));
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleStatConverter"),"ComputeLiveProfile");
        static void Postfix(VehiclePawn __0,ref VehiclePhysicsProfile __result){
            if(!SealedTank.Orbital(__0)||__0.CompFueledTravel is not SealedTank tank)return;
            float plates=tank.plates switch{PlateKit.Bolted=>.95f,PlateKit.Welded=>.90f,_=>1f};
            MaxAccel(ref __result)*=plates*(tank.Chemfuel?GaitSpeed.ChemfuelPower:1f);
        }
    }
    // The same scale gates both ram damage and VP's order brake at a
    // solid building. Do not let repeated impacts chip a wall apart.
    [HarmonyPatch]
    static class LimpingCollision {
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.CollisionDamage"),"BuildingScale");
        static void Postfix(VehiclePawn __0,Thing __1,ref float __result){
            if(__result>0&&WalkerPhysics.Limping(__0)&&WalkerPhysics.Structural(__1))__result=0;
        }
    }
    // VF can also ram an edifice on its own obstacle-destruction path.
    // Keep this local to the pather. Shots, explosions and landing are separate.
    [HarmonyPatch(typeof(VehiclePathFollower),"SetupMoveIntoNextCell")]
    static class LimpingPath {
        internal static bool Blocked(Thing target,Thing instigator)=>target is Building&&
            instigator is VehiclePawn v&&WalkerPhysics.Limping(v)&&WalkerPhysics.Structural(target);
        static DamageWorker.DamageResult Contact(Thing target,DamageInfo hit)=>
            Blocked(target,hit.Instigator)?default:target.TakeDamage(hit);
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var damage=AccessTools.Method(typeof(Thing),nameof(Thing.TakeDamage),new[]{typeof(DamageInfo)});
            foreach(var op in instructions){
                if(op.Calls(damage)){
                    op.opcode=OpCodes.Call;
                    op.operand=AccessTools.Method(typeof(LimpingPath),nameof(Contact));
                }
                yield return op;
            }
        }
    }
    [HarmonyPatch]
    static class WalkerFurniture {
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleOBBCollision"),"IsPhysicalObstacle");
        static void Postfix(Building b,ref bool __result){
            if(WalkerPhysics.Sampling&&!__result&&(b?.def?.building?.isFence==true||WalkerPhysics.Furniture(b)))__result=true;
        }
    }
    [HarmonyPatch]
    static class WalkerContact {
        static MethodBase TargetMethod()=>AccessTools.Method(
            AccessTools.Inner(typeof(VehiclePhysicsEngine),"MotionStep"),"TryResolveContacts");
        static void Prefix(VehiclePawn ___vehicle,object ___body,Vector2 ___proposedPos,float ___nextHeading,bool passiveChain){
            if(!passiveChain&&Scene.Playing&&Scene.InFleet(___vehicle)&&___vehicle.Drafted)
                WalkerPhysics.Breach(___vehicle,___body,___proposedPos,___nextHeading);
        }
    }
    // Hold the current continuous position and path cursor together, ahead
    // of VP's integrating prefix and VF's cell update. Do not stop direct
    // control, clear the route, stun the pilot or alter the gun's cooldown.
    [HarmonyPatch(typeof(VehiclePathFollower),"PatherTick")]
    static class HeavyBrace {
        [HarmonyPriority(Priority.First+100)]
        static bool Prefix(VehiclePawn ___vehicle){
            if(!SealedTank.Orbital(___vehicle)||___vehicle.CompFueledTravel is not SealedTank tank)return true;
            int tick=Find.TickManager.TicksGame;
            return !tank.Cannons[0].Braced(tank.Installed(0),tick)&&!tank.Cannons[1].Braced(tank.Installed(1),tick);
        }
    }
    [HarmonyPatch]
    static class WalkAxes {
        static MethodBase TargetMethod()=>WalkerPhysics.DriverMethod("ReadControls");
        static bool Prefix(VehiclePawn vehicle,object body,ref float throttle,ref float brake,ref float steer,ref float yawRate){
            if(!Scene.Piloting||!LiveDriver.Owns(vehicle))return true;
            steer=yawRate=0;
            WalkerPhysics.Walk(body,ref throttle,ref brake);
            return false;
        }
    }
    [HarmonyPatch]
    static class WalkInput {
        static MethodBase TargetMethod()=>WalkerPhysics.DriverMethod("HasInput");
        static bool Prefix(VehiclePawn vehicle,ref bool __result){
            if(!Scene.Piloting||!LiveDriver.Owns(vehicle))return true;
            __result=Scene.PilotDirection().sqrMagnitude>.5f;return false;
        }
    }
    // Keep VP's native camera follow, replace its track keys and predictive route UI.
    [HarmonyPatch]
    static class WalkControls {
        static MethodBase TargetMethod()=>WalkerPhysics.DriverMethod("Update");
        static bool Prefix()=>!Scene.Piloting;
    }
    [HarmonyPatch(typeof(UIRoot_Play),nameof(UIRoot_Play.UIRootOnGUI))]
    static class WalkKeys {
        [HarmonyPriority(Priority.First)]
        static void Prefix(){
            if(Scene.Piloting)Scene.PilotKey(Event.current);
            else if(Scene.Playing)Scene.AimKey(Event.current);
        }
    }
}
