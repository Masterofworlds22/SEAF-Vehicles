using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;
using SuperDestroyer;
using Verse;

namespace Patriot {
    // Keep SD's ring, spray, lifetime, lighting and persistent ground mark.
    // Its normal Hellpod landing is above fog. Only the Patriot call site
    // needs the airborne dust behind the grounded vehicle.
    [HarmonyPatch]
    static class GroundLayers {
        [ThreadStatic] static bool drawingLanding;
        internal static float Ground=>AltitudeLayer.Pawn.AltitudeFor()-.02f;
        static float Height()=>drawingLanding?Ground:Effects.SignalDrawAltitude;

        static MethodBase TargetMethod()=>AccessTools.Method(typeof(Effects).Assembly.GetType("SuperDestroyer.EagleBlastRenderer",true),"HellpodLanding");
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var signal=AccessTools.PropertyGetter(typeof(Effects),nameof(Effects.SignalDrawAltitude));
            int n=0;
            foreach(var op in instructions){
                if(op.Calls(signal)){op.operand=AccessTools.Method(typeof(GroundLayers),nameof(Height));n++;}
                yield return op;
            }
            if(n!=1)throw new InvalidOperationException("Review changed Super Destroyer landing renderer.");
        }
        internal static void Draw(Map map,GroundImpact p){
            drawingLanding=true;
            try{SentryPresentation.DrawPersonnelLanding(map,p.cell,null,p.tick,p.id,false,1);}
            finally{drawingLanding=false;}
        }
    }
}
