using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vehicles;
using CH4AcKO3.VehicleTurretStabilizer;

namespace Patriot {
    // The manual branch of VehicleDriver returns immediately after ReadControls.
    // Opt into the same Overdrive bit used by FullSpeedArrival on routed orders.
    // Neither a fake destination nor a persistent vehicle setting is required.
    [HarmonyPatch]
    static class FullSpeedInput {
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleDriver"),"ComputeControls");
        static void Request(ref bool overdrive,VehiclePawn v,float throttle){
            if(throttle>0&&WalkerPhysics.FullSpeed&&LiveDriver.Owns(v))overdrive=true;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source){
            var code=new List<CodeInstruction>(source);
            var read=WalkerPhysics.DriverMethod("ReadControls");
            var controls=((MethodInfo)TargetMethod()).ReturnType;
            int n=0;
            for(int i=0;i<code.Count;i++){
                yield return code[i];
                if(!code[i].Calls(read))continue;
                if(i<2||code[i-2].opcode!=OpCodes.Ldloca_S||!code[i-1].LoadsField(AccessTools.Field(controls,"YawRate"),true))
                    throw new InvalidOperationException("Review VP manual control layout");
                var slot=code[i-2].operand;
                yield return new CodeInstruction(OpCodes.Ldloca_S,slot);
                yield return new CodeInstruction(OpCodes.Ldflda,AccessTools.Field(controls,"Overdrive"));
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldloca_S,slot);
                yield return new CodeInstruction(OpCodes.Ldfld,AccessTools.Field(controls,"Throttle"));
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(FullSpeedInput),nameof(Request)));
                n++;
            }
            if(n!=1)throw new InvalidOperationException("Review VP manual branch");
        }
    }
    [HarmonyPatch]
    static class FullSpeedLimit {
        static readonly Type Step=AccessTools.Inner(typeof(VehiclePhysicsEngine),"MotionStep");
        static readonly Type Body=AccessTools.Field(Step,"body").FieldType;
        static readonly FieldInfo Legacy=Body.GetField("SpeedLimit",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
        // 1.3.3 consults the individual speed setting inside DrivingLimit.
        // Change that one input before zone caps and braking are applied.
        // 1.3.2 reads the field directly inside the motion step.
        static MethodBase TargetMethod()=>Legacy!=null?AccessTools.Method(Step,"UpdateForwardSpeed"):
            AccessTools.Method(Body.Assembly.GetType(Body.Namespace+".SpeedZones",true),"DrivingLimit");
        static float Effective(float original,VehiclePawn v)=>WalkerPhysics.FullSpeed&&LiveDriver.Owns(v)?1f:original;
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source){
            var getter=Legacy==null?AccessTools.PropertyGetter(Body,"SpeedLimit"):null;
            int n=0;
            foreach(var op in source){
                yield return op;
                if(Legacy!=null?!op.LoadsField(Legacy):!op.Calls(getter))continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                if(Legacy!=null)yield return new CodeInstruction(OpCodes.Ldfld,AccessTools.Field(Step,"vehicle"));
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(FullSpeedLimit),nameof(Effective)));
                n++;
            }
            if(n!=(Legacy==null?1:4))throw new InvalidOperationException("Review VP speed limiter");
        }
    }
}
