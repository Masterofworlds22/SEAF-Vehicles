using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;
using SuperDestroyer;
using Verse;

namespace Patriot {
    // SD owns the imprint and its optional CCE policy. The normal
    // Hellpod landing is above fog. Only the Patriot call site
    // needs the airborne dust behind the grounded vehicle.
    [HarmonyPatch]
    static class GroundLayers {
        // SD 0.4.96 reports the dust-only or full print lifetime. Preserve
        // the original duration on older SD builds and earlier saves.
        static readonly Func<int> LandingDuration=typeof(SentryPresentation)
            .GetProperty("PersonnelLandingTicks",BindingFlags.Static|BindingFlags.Public)?.GetMethod
            ?.CreateDelegate<Func<int>>();
        internal static int LandingTicks=>LandingDuration?.Invoke()??420;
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
