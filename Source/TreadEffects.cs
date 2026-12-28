using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Vehicles;
using Verse;

namespace Patriot
{
    // Preserve VP's left and right drivetrain readings. Only the Patriot
    // changes the inspection label. Other vehicles keep their normal heading.
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.GetInspectString))]
    static class WalkerReadout {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(Pawn __instance,ref string __result){
            if(__instance is VehiclePawn v&&Scene.InFleet(v)&&!string.IsNullOrEmpty(__result))
                __result=__result.Replace(" · "+"VehiclePhysics_Tracks".TranslateSimple()+" "," · Leg drive ");
        }
    }

    // Separate VP's tracked/wheeled contact graphics from the simulated body.
    // Scoped to our vehicle. Atmosphere, damage, collisions, shots and
    // all unrelated vehicles still use their original code.
    // VP builds its frame on the stack as a ref struct. Keep the owner at
    // the caller, where VehiclePawn is an explicit argument. Never box the frame.
    [HarmonyPatch]
    static class AtmosphereOwner {
        [ThreadStatic] internal static bool Mine;
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleVfxAndAudio"),"TickVehicleAtmosphere");
        static void Prefix(VehiclePawn __0,out bool __state){__state=Mine;Mine=Scene.InFleet(__0);}
        static void Postfix(bool __state){Mine=__state;}
    }
    [HarmonyPatch]
    static class TreadEffects {
        internal static readonly Type Frame=AccessTools.Inner(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleVfxAndAudio"),"AtmosphereFrame");
        static MethodBase TargetMethod()=>AccessTools.Method(Frame,"EmitSurfaceEffects");
        static bool Prefix()=>!AtmosphereOwner.Mine;
    }
    // VP otherwise also draws a flash and dust using the invisible tracked
    // chassis as a muzzle. The two high arm exits have their own muzzle effects.
    // Keep every impact handler. The recoil is absorbed in the two arm mounts.
    [HarmonyPatch]
    static class ArmFlash {
        internal static int replaced;
        static IEnumerable<MethodBase> TargetMethods(){
            var fx=AccessTools.TypeByName("CH4AcKO3.VehicleTurretStabilizer.VehicleVfxAndAudio");
            yield return AccessTools.Method(fx,"OnExactTurretMuzzleFlash");
            yield return AccessTools.Method(fx,"OnTurretFireFallbackFlash");
        }
        static bool Prefix(VehicleTurret __0){
            if(!Scene.InFleet(__0?.vehicle))return true;
            replaced++;return false;
        }
    }
    [HarmonyPatch]
    static class ArmRecoil {
        // VP kicks tracked suspension, velocity and yaw before emitting ground
        // dust. A planted walker instead takes this load along the firing bore.
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleVfxAndAudio"),"OnTurretFired");
        static bool Prefix(VehicleTurret __0)=>!Scene.InFleet(__0?.vehicle);
    }
}
