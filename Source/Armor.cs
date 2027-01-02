using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Patriot.Walker;
using UnityEngine;
using Vehicles;
using Verse;

namespace Patriot {
    // VF persists health by list position. Convert before VF binds definitions,
    // turret requirements and hit cells. Six entries already use this layout.
    [HarmonyPatch(typeof(VehicleStatHandler),nameof(VehicleStatHandler.ExposeData))]
    static class ArmorUpgrade {
        static readonly AccessTools.FieldRef<VehicleComponent,float> hp=
            AccessTools.FieldRefAccess<VehicleComponent,float>("health");
        static readonly string[] keys={"Hull","Hips","ArmLeft","ArmRight","LegLeft","LegRight"};
        static readonly float[] oldMax={100,40,30,30,40,40};
        static void Postfix(VehicleStatHandler __instance,VehiclePawn ___vehicle){
            if(Scribe.mode==LoadSaveMode.LoadingVars&&SealedTank.Orbital(___vehicle))
                Expand(___vehicle,__instance.components,___vehicle.VehicleDef.components);
        }
        internal static void Expand(VehiclePawn v,List<VehicleComponent> parts,List<VehicleComponentProperties> defs){
            if(parts?.Count is not (2 or 7)||defs?.Count!=keys.Length)return;
            for(int i=0;i<keys.Length;i++)if(defs[i].key!=keys[i])return;
            bool singleShell=parts.Count==2;
            bool hadPower=parts[0].Health>0;
            parts.RemoveAt(0); // Both previous layouts saved Engine first.
            float shell=parts[0].Health/280f;
            float current=0,maximum=0;
            for(int i=0;i<defs.Count;i++){
                if(i>=parts.Count)parts.Add(new VehicleComponent(v));
                float fraction=singleShell?shell:parts[i].Health/oldMax[i];
                // SetHealth would fire events on a partly loaded pawn.
                hp(parts[i])=defs[i].health*Math.Clamp(fraction,0f,1f);
                current+=parts[i].Health;
                maximum+=defs[i].health;
            }
            // A surviving engine could be all that remained on an old save.
            // Keep the chassis at VF's 1% survival threshold in that case.
            // Never restore an arm or leg, or top up the sealed tank.
            if(hadPower&&current<maximum*.01f)hp(parts[0])+=MathF.Ceiling(maximum*.01f)-current;
        }
    }

#if SD_CE
    // CE reports stopped sharp rounds as Diminished. Their wear is the
    // incoming damage times (penetration / effective armor) squared.
    // Map 40%..100% of the plate rating to light wear..full CE damage.
    // Work on the resolved armor loss, since VP may have consumed the
    // incoming penetration already. Let CE still handle the impact and VFX.
    [HarmonyPatch]
    static class PatriotPlateWear {
        static IEnumerable<MethodBase> TargetMethods(){
            // CE normally owns this call. VP supplies the same signature
            // on installations where the native CE vehicle patch is absent.
            foreach(string name in new[]{"CombatExtended.Compatibility.VehiclesCompat.VehicleArmorPatch",
                "CH4AcKO3.VehicleTurretStabilizer.CeVehicleArmorBridge"}){
                var owner=AccessTools.TypeByName(name);
                if(owner==null)continue;
                var method=AccessTools.Method(owner,"DamageComponent",new[]{typeof(VehicleComponent),
                    typeof(float),typeof(DamageInfo),typeof(VehicleComponent.Penetration)});
                if(method!=null)yield return method;
            }
        }
        static void Prefix(VehicleComponent __0,ref float __1,DamageInfo __2,VehicleComponent.Penetration __3){
            if(__1<=0||__2.Amount<=0||__2.IgnoreArmor||!SealedTank.Orbital(__0.vehicle))return;
            if(__3==VehicleComponent.Penetration.Diminished&&__2.Def==RimWorld.DamageDefOf.Bullet){
                const float floor=.4f*.4f;
                __1=Math.Clamp((__1-__2.Amount*floor)/(1f-floor),0f,__1);
            }
            __1=Scene.Guard(__0,__2,__1);
        }
    }
#endif

    // Native health is the only persistent damage state. Capture plain bits
    // on the game thread before the raster workers see the pose.
    sealed class ArmorState {
        readonly VehicleComponent gun,rack,left,right,hull,hips;
        internal Loss Failed{get;private set;}
        internal Loss Worn{get;private set;}
        internal ArmorState(VehicleStatHandler stats){
            gun=stats.GetComponent("ArmRight");rack=stats.GetComponent("ArmLeft");
            left=stats.GetComponent("LegLeft");right=stats.GetComponent("LegRight");
            hull=stats.GetComponent("Hull");hips=stats.GetComponent("Hips");
        }
        internal Loss Read(){
            Loss flags=Loss.None;
            Worn=Loss.None;
            void Limb(VehicleComponent c,Loss part){
                float hp=c?.HealthPercent??1f;
                if(hp<=0)flags|=part;
                else if(hp<=.5f)Worn|=part;
            }
            Limb(gun,Loss.Gun);Limb(rack,Loss.Rockets);
            Limb(left,Loss.LeftLeg);Limb(right,Loss.RightLeg);
            float body=hull?.HealthPercent??1f,waist=hips?.HealthPercent??1f;
            Failed=flags;
            if(body<=0)Failed|=Loss.Hull;
            if(waist<=0)Failed|=Loss.Hips;
            if(body<=.5f)flags|=Loss.Hull;
            if(waist<=.5f)flags|=Loss.Hips;
            return flags;
        }
    }

    // Vehicle Physics also applies crew concussion directly to occupants,
    // outside VF's exposed-seat and chance-to-hit checks. Keep structural
    // damage and any damage after destruction on their original paths.
    [HarmonyPatch]
    static class SealedCockpit {
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleCollisionPhysics"),"ApplyCrewImpactShock");
        static bool Prefix(VehiclePawn __0)=>!SealedTank.Orbital(__0)||__0.Destroyed;
    }

    // The queue checks ammunition but can finish an admitted burst after
    // the weapon breaks. Stop that arm before the next shot, including on load.
    [HarmonyPatch(typeof(VehicleTurret),nameof(VehicleTurret.FireTurret))]
    static class BrokenArm {
        [System.ThreadStatic]internal static VehicleTurret firing;
        static void Finalizer(VehicleTurret __state)=>firing=__state;
        static bool Prefix(VehicleTurret __instance,out VehicleTurret __state){
            __state=firing;
            firing=null;
            var v=__instance.vehicle;
            if(!SealedTank.Orbital(v))return true;
            if(__instance.key!="rotary"&&__instance.key!="rockets")return true;
            var part=v.statHandler.GetComponent(__instance.key=="rotary"?"ArmRight":"ArmLeft");
            int side=__instance.key=="rotary"?0:1;
            var tank=(SealedTank)v.CompFueledTravel;
            var kind=tank.Installed(side);
            if(part?.HealthPercent<=0f||kind is ArmWeapon.Empty or ArmWeapon.GatlingLaser or ArmWeapon.Shield or ArmWeapon.Torch or ArmWeapon.Flak||
               !tank.Cannons[side].Ready(kind,Find.TickManager.TicksGame))return false;
            firing=__instance;
            return true;
        }
    }

    static partial class Scene {
        internal static bool ArmorHeading(VehiclePawn v,out float heading){
            if(v!=null&&fleet.TryGetValue(v,out var d)){
                heading=Mathf.Repeat(d.Pose.ModelHeading,360f);return true;
            }
            heading=0;return false;
        }
        static void DropBrokenArm(LiveDriver d,int i){
            var a=d.Input;
            var mount=i==0?a.Gun:a.Pod;
#if SD_CE
            // CE writes HP directly and raises DamageTaken. VF caches each
            // turret requirement on HealthChanged. Refresh only on a newly
            // lost arm whose mount still reports that it can fire.
            if(!mount.ComponentDisabled)
                a.Vehicle.EventRegistry[VehicleEventDefOf.HealthChanged].ExecuteEvents();
#endif
            if(d==unit){
                permits[i]=0;pending[i]=-1;
                held[i]=false;ReleaseGun(i,true);
            }
            d.armJets[i]?.Close();
            d.Fire.orders.ResetFactoryMotion(i);
            d.Fire.arms[i]=new ArmAction();
            d.Cab.heat[i]=default;
            var comp=a.Vehicle.CompVehicleTurrets;
            var queue=NativeQueue(comp);
            if(queue!=null&&queue.Count!=0)
                foreach(var entry in queue.ToArray())if(entry.turret==mount)comp.DequeueTurret(entry);
            if(mount.targetInfo.IsValid)mount.SetTarget(LocalTargetInfo.Invalid);
        }
        static void CheckArms(LiveDriver d){
            CheckBreaks(d);
            Loss broken=d.Input.Damage&~d.Pose.Damage&(Loss.Gun|Loss.Rockets);
            if(broken==Loss.None)return;
            if((broken&Loss.Gun)!=0)DropBrokenArm(d,0);
            if((broken&Loss.Rockets)!=0)DropBrokenArm(d,1);
            d.Input.ReadTarget();
        }
    }

    // VF hands vanilla damage a local grid cell, already corrected for the
    // vehicle's travel rotation. Rotate the perimeter to the articulated cab.
    static class ArmorGrid {
        static readonly IntVec2[] ring={
            new(0,1),new(1,1),new(1,0),new(1,-1),new(0,-1),new(-1,-1),new(-1,0),new(-1,1)
        };
        internal static IntVec2 Relative(IntVec2 cell,int vehicleOctant,float facing){
            int i=Array.IndexOf(ring,cell);
            return i<0?cell:ring[(i+vehicleOctant-(int)MathF.Floor(facing/45f+.5f))&7];
        }
    }
#if !SD_CE
    [HarmonyPatch(typeof(VehicleStatHandler),nameof(VehicleStatHandler.ApplyDamage))]
    static class WalkerHitCell {
        static void Prefix(VehiclePawn ___vehicle,ref IntVec2 __1){
            if(Scene.ArmorHeading(___vehicle,out float angle))
                __1=ArmorGrid.Relative(__1,2*___vehicle.Rotation.AsInt,angle);
        }
    }
#endif
    // VP traces CE projectiles in the continuous body frame. Use the exact
    // articulated facing only in armor calculations; driving and collisions
    // must continue to use the travel frame.
    [HarmonyPatch]
    static class WalkerArmorFacing {
        static IEnumerable<MethodBase> TargetMethods(){
            var type=AccessTools.TypeByName("CH4AcKO3.VehicleTurretStabilizer.VehicleArmorOrientation");
            foreach(string name in new[]{"TryTrace","ArmorForHit","Deflect","ReworkDirection"})
                yield return AccessTools.Method(type,name)??throw new MissingMethodException(type.FullName,name);
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var read=AccessTools.Method(AccessTools.TypeByName("CH4AcKO3.VehicleTurretStabilizer.VehiclePhysicsEngine"),"TryGetContinuousPose");
            foreach(var op in instructions){
                if(op.Calls(read)){
                    op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(VehicleInput),nameof(VehicleInput.ArmorPose));
                }
                yield return op;
            }
        }
    }
}
