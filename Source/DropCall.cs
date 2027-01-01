using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using SuperDestroyer;
using UnityEngine;
using Verse;
using K=SuperDestroyer.StratagemKind;

namespace Patriot {
    // SD persists the numeric kind for a queued beacon, a live flight and
    // each contract's stock. Never alias a future built-in stratagem.
    [HarmonyPatch]
    static class PatriotCall {
        internal const K Kind=(K)45;
        internal static readonly K[] Family={Kind,(K)49,(K)51,(K)55};
        internal static bool Is(K k)=>(int)k is 45 or 49 or 51 or 55;
        internal static bool Label(string text){
            foreach(var k in Family)if(string.Equals(text,StratagemDef.For(k)?.label,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        internal const int Descent=144;
        static IReadOnlyList<K> extended;
        public static IReadOnlyList<K> AvailableKinds(){
            if(extended==null){
                foreach(var k in Family)
                    if(Enum.IsDefined(typeof(K),k)||SDService.SupportedKinds.Contains(k))
                        throw new InvalidOperationException($"SD slot {(int)k} already in use.");
                extended=Array.AsReadOnly(SDService.SupportedKinds.Concat(Family).ToArray());
            }
            return extended;
        }
        static IEnumerable<MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(SDService),nameof(SDService.NewPurchaseAllowed));
            yield return AccessTools.PropertyGetter(typeof(SDService),nameof(SDService.CatalogueKinds));
            yield return AccessTools.Method(typeof(GameComponent_SD),"AvailableCore");
            yield return AccessTools.Method(typeof(GameComponent_SD),nameof(GameComponent_SD.CommitRelease));
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var kinds=AccessTools.Field(typeof(SDService),nameof(SDService.SupportedKinds));
            int n=0;
            foreach(var op in instructions){
                if(op.LoadsField(kinds)){
                    op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(PatriotCall),nameof(AvailableKinds));n++;
                }
                yield return op;
            }
            if(n!=1)throw new InvalidOperationException("Unexpected SD catalogue shape.");
        }
    }
    // SD groups its picker by code, independently of the def's category.
    // A delivered vehicle belongs with support equipment. It is not an
    // EquipmentCatalogue weapon and must not consume weapon allowances.
    [HarmonyPatch(typeof(Dialog_SDContract),nameof(Dialog_SDContract.CategoryFor))]
    static class SupplyEntry {
        static void Postfix(K __0,ref SDLoadoutCategory __result){
            if(PatriotCall.Is(__0))__result=SDLoadoutCategory.Supply;
        }
    }
    [HarmonyPatch(typeof(SDCommands),nameof(SDCommands.ShortLabel))]
    static class CallSign {
        static void Postfix(K __0,ref string __result){if(PatriotCall.Is(__0))__result=Exosuits.Model((int)__0);}
    }
    [HarmonyPatch(typeof(SDCommands),nameof(SDCommands.IconFrameColor))]
    static class DropTile {
        static void Postfix(K __0,ref Color __result){if(PatriotCall.Is(__0))__result=new Color(.27f,.674f,.78f);}
    }
    [HarmonyPatch(typeof(Effects),nameof(Effects.BeaconColor))]
    static class BlueSignal {
        static void Postfix(K __0,ref Color __result){if(PatriotCall.Is(__0))__result=new Color(.12f,.55f,1f);}
    }
    [HarmonyPatch(typeof(StratagemPhases),nameof(StratagemPhases.PhaseColor))]
    static class BluePhase {
        static void Postfix(K __0,ref Color __result){if(PatriotCall.Is(__0))__result=new Color(.25f,.65f,1f);}
    }
    // A parked Patriot is much wider than a beacon. Keep the actual SD
    // status and icon, clear of the touchdown, including on a close zoom.
    [HarmonyPatch(typeof(Effects),nameof(Effects.BeaconLabelRects))]
    static class PatriotLabel {
        static void Postfix(Vector2 __0,string __1,ref SDBeaconLabelLayout __result){
            if(!Scene.Active||!PatriotCall.Label(__1)
               ||__0.x<0||__0.x>UI.screenWidth)return;
            var layout=__result;
            float gap=Mathf.Max(30f,2.65f*UI.screenHeight/(2*Math.Max(1f,Find.CameraDriver.RootSize)));
            float x=__0.x+gap;
            if(x+layout.Bounds.width>UI.screenWidth-8)x=__0.x-gap-layout.Bounds.width;
            float dx=Mathf.Clamp(x,8f,Math.Max(8f,UI.screenWidth-layout.Bounds.width-8f))-layout.Bounds.x;
            Rect Move(Rect r){r.x+=dx;return r;}
            __result=new SDBeaconLabelLayout(Move(layout.Bounds),Move(layout.IconSquare),
                Move(layout.IconArt),Move(layout.Title),Move(layout.Status));
        }
    }
    [HarmonyPatch(typeof(StratagemPhases),nameof(StratagemPhases.ForCall))]
    static class DropPhase {
        static bool Prefix(CallRecord __0,Map __1,ref SDStratagemPresentation __result){
            var c=__0;
            if(c==null||c.map!=__1||!PatriotCall.Is(c.kind)||c.phase==CallPhase.Flight||c.phase==CallPhase.Cancelled)return true;
            int arrival=c.startTick+PatriotCall.Descent,duration=Math.Max(1,arrival-c.landedTick);
            int remaining=Math.Max(0,arrival-SDService.Tick);
            var phase=remaining>0?SDStratagemPhase.Inbound:SDService.Tick<arrival+24?SDStratagemPhase.Impact:SDStratagemPhase.Unavailable;
            __result=new SDStratagemPresentation(phase,1-remaining/(float)duration,remaining,duration,c.id);
            return false;
        }
    }
    [HarmonyPatch(typeof(SDCommands),nameof(SDCommands.Footprint))]
    static class LandingArea {
        static bool Prefix(Map __0,K __1,IntVec3 __2,bool __4,ref List<IntVec3> __result){
            if(!PatriotCall.Is(__1))return true;
            var cells=CellRect.CenteredOn(__2,3,3);
            if(__4)cells.ClipInsideMap(__0);
            __result=cells.Cells.ToList();return false;
        }
    }
    [HarmonyPatch(typeof(SDCommands),nameof(SDCommands.DrawPreview))]
    static class LandingGuide {
        static bool Prefix(Pawn __0,K __1,IntVec3 __2){
            if(!PatriotCall.Is(__1))return true;
            var map=Launcher.MapOf(__0);
            if(map!=Find.CurrentMap||map==null)return false;
            GenDraw.DrawRadiusRing(Launcher.PositionOf(__0),SDCommands.ThrowRange,new Color(.3f,.8f,1));
            if(__2.InBounds(map)){
                var ok=SDCommands.ValidateTarget(__0,__1,__2,SDCommands.Heading(__0,__2),out _);
                var cells=SDCommands.Footprint(map,__1,__2,Vector3.zero);
                var color=!ok?Color.red:Scene.ImpactHazard(map,cells)?new Color(1f,.54f,.07f):Color.cyan;
                GenDraw.DrawFieldEdges(cells,color);
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(SDCommands),nameof(SDCommands.ValidateTarget))]
    static class LandingGate {
        static void Postfix(Pawn __0,K __1,IntVec3 __2,ref string __4,ref bool __result){
            if(__result&&PatriotCall.Is(__1))
                __result=Scene.ClearDrop(Launcher.MapOf(__0),__2,-1,out __4);
        }
    }
    [HarmonyPatch(typeof(Effects),nameof(Effects.TickPendingAudio))]
    static class DropPending {
        static bool Prefix(CallRecord __0){
            if(!PatriotCall.Is(__0.kind))return true;
            LiveDriver.PrepareDrop(Scene.Root);
            return false;
        }
    }
    [HarmonyPatch(typeof(Effects),nameof(Effects.OnCallStart))]
    static class DispatchDrop {
        static bool Prefix(CallRecord __0,Map __1){
            if(!PatriotCall.Is(__0.kind))return true;
            Scene.DropBegin(__0,__1);return false;
        }
    }
    [HarmonyPatch(typeof(Effects),nameof(Effects.TickCall))]
    static class FallClock {
        static bool Prefix(CallRecord __0,Map __1){
            if(!PatriotCall.Is(__0.kind))return true;
            Scene.DropTick(__0,__1);return false;
        }
    }
    [HarmonyPatch(typeof(Effects),nameof(Effects.DrawCall))]
    static class DrawDelivery {
        static void Postfix(CallRecord __0,Map __1){
            if(PatriotCall.Is(__0.kind)&&__0.phase==CallPhase.Effect&&__1==Find.CurrentMap)
                Scene.DropDraw(__0,__1);
        }
    }
}
