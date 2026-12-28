using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Patriot
{
    [HarmonyPatch]
    static class Exhaust {
        static MethodBase TargetMethod()=>AccessTools.Method(TreadEffects.Frame,"UpdateExhaust");
        [ThreadStatic] internal static bool Active;
        static void Prefix(out bool __state){
            __state=Active;
            Active=AtmosphereOwner.Mine;
        }
        static void Postfix(bool __state){Active=__state;}
        static bool ShouldDraw(bool enabled){
            return enabled&&!Active;
        }
        // In this build the first vfxOn read chooses the cooling formula.
        // The two reads after the heat writes control tailpipe smoke and the
        // heat/steam timeline. Intercept just those returned flags, leaving
        // weather, power, damage and all other instances unchanged.
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var draw=AccessTools.Method(typeof(Exhaust),nameof(ShouldDraw));
            var effects=AccessTools.Field(TreadEffects.Frame,"vfxOn");
            int heatWrites=0,reads=0,checks=0;
            foreach(var op in instructions){
                yield return op;
                if(op.opcode==OpCodes.Stfld && op.operand is FieldInfo field && field.Name=="EngineThermalHeat")heatWrites++;
                if(!op.LoadsField(effects))continue;
                reads++;
                if(heatWrites<2)continue;
                checks++;
                yield return new CodeInstruction(OpCodes.Call,draw);
            }
            if(heatWrites!=2||reads!=3||checks!=2)
                throw new InvalidOperationException("Unrecognised VP exhaust method. Review current visual branches.");
        }
    }
}
