using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Verse;
using RimWorld;
using Vehicles;
using SuperDestroyer;
using Patriot.Walker;

namespace Patriot {
    // The operator is inside a VF seat and is not a spawned pawn. Adapt only
    // the SD code paths for this operator. Never spoof the global Thing getters.
    static class Launcher {
        internal const StratagemKind Kind=StratagemKind.SentryGatling;
        internal static Pawn Pilot;
        static LiveDriver driver;
        internal static bool Armed;
        static int headId=-1;
        [ThreadStatic] static bool inspecting;
        static VehiclePawn Hull=>driver?.Input.Vehicle;
        static IntVec3 landing=IntVec3.Invalid;
        static int waitingSince;
        internal static bool Preparing=>Armed&&landing.IsValid;
        internal static IntVec3 LandingFor(LiveDriver suit)=>suit==driver&&Preparing?landing:IntVec3.Invalid;
        internal static bool Seated=>driver?.Cab?.Online==true&&Pilot!=null&&!Pilot.Spawned&&!Pilot.Dead&&!Pilot.Downed&&!Pilot.InMentalState&&Pilot.Faction==Faction.OfPlayer&&Hull!=null&&Hull.Spawned&&Hull.Drafted&&!SealedTank.Unavailable(Hull)&&
            Hull.AllPawnsAboard.Contains(Pilot)&&Hull.Faction==Faction.OfPlayer&&(!driver.Input.Armed||driver.Input.Lead.IsManned);
        internal static bool Mounted(Thing t)=>(Armed||inspecting)&&t==Pilot&&Seated;
        internal static void Bind(LiveDriver suit,Pawn pawn){
            driver=suit;Pilot=pawn;
            // The SD save already contains the orders, reservations and entry
            // progress. Reattach the active seat without enqueuing them again.
            Follow(Seated?SDSequencer.Inspect(Pilot):null);
        }
        static void Follow(StratagemQueueSnapshot head){
            Armed=head?.Count>0&&head.Map==Hull?.Map;
            int next=Armed?head.HeadId:-1;
            if(next!=headId){headId=next;waitingSince=-1;}
            landing=Armed&&head.Preparing&&head.Target.InBounds(head.Map)?head.Target:IntVec3.Invalid;
        }
        internal static void Cancel(string reason="Cancelled by operator."){
            if(Armed)SDSequencer.Cancel(Pilot,reason);
            Follow(null);
        }
        internal static Vector3 Ground {
            get {
                var m=driver.Pose.SignalExit;
                return driver.Input.Center+new Vector3(m.X*Stride.Unit,0,m.Y*Stride.Unit*Stride.Depth);
            }
        }
        internal static Vector3 Visual=>driver.Project(driver.Pose.SignalExit);
        // Preview and validation have to see the same launch socket as release.
        // Scope the seat substitution to SD's reads for this operator.
        internal static bool Ready(StratagemKind kind,out string reason){
            if(!Seated){reason="No seated pilot.";return false;}
            var c=SDService.Registry?.Active(Pilot);
            if(c==null){reason="No Super Destroyer on station.";return false;}
            bool prior=inspecting;inspecting=true;
            try{return SDSequencer.CanQueue(Pilot,c,kind,out reason);}
            finally{inspecting=prior;}
        }
        internal static bool Legal(StratagemKind kind,IntVec3 target,out string reason){
            if(!Ready(kind,out reason))return false;
            bool prior=inspecting;inspecting=true;
            try{return SDCommands.ValidateTarget(Pilot,kind,target,SDCommands.Heading(Pilot,target),out reason);}
            finally{inspecting=prior;}
        }
        internal static void Preview(StratagemKind kind,IntVec3 target){
            if(!Seated)return;
            bool prior=inspecting;inspecting=true;
            try{SDCommands.DrawPreview(Pilot,kind,target);}
            finally{inspecting=prior;}
        }
        internal static bool Request(IntVec3 target,out string reason)=>Request(Kind,target,out reason);
        internal static bool Request(StratagemKind kind,IntVec3 target,out string reason) {
            if(!Seated){reason="A drafted exosuit with a seated pilot is required.";return false;}
            var c=SDService.Registry?.Active(Pilot);
            if(c==null){reason="The pilot has no active Super Destroyer.";return false;}
            // The queue still performs input timing, loadout, obstruction,
            // reservation, release and cooldown checks with the actual owner.
            // SD owns the FIFO. Appending a second order must not change the
            // first order's bearing, handling timeout, or active reservation.
            Armed=true;
            try{return SDSequencer.TryEnqueue(Pilot,c,kind,target,out reason);}
            finally{Follow(SDSequencer.Inspect(Pilot));}
        }
        internal static void Poll(){
            if(!Armed)return;
            if(!Seated){Cancel("Pilot can no longer operate the launcher.");return;}
            Follow(SDSequencer.Inspect(Pilot));
        }

        internal static Pawn Operator(object queue)=>AccessTools.Field(queue.GetType(),"pawn").GetValue(queue) as Pawn;
        internal static bool WaitForTurn(object queue){
            if(!Preparing||driver.Pose.BeaconAligned||Operator(queue)!=Pilot||!Seated)return false;
            // One full stationary pivot fits in three seconds. A pilot circling
            // the target at short range must never get stuck in preparation.
            if(waitingSince<0)waitingSince=SDService.Tick;
            return SDService.Tick-waitingSince<3*60;
        }
        internal static void Face(Pawn pawn,IntVec3 cell){
            // Boarded pawns have no map rotation tracker. The articulated
            // pose turns toward the queue head independently of movement.
            if(!Mounted(pawn))pawn.rotationTracker.FaceCell(cell);
        }
        internal static bool Spawned(Thing t)=>t.Spawned||Mounted(t);
        internal static Map MapOf(Thing t)=>Mounted(t)?Hull.Map:t.Map;
        internal static IntVec3 PositionOf(Thing t)=>Mounted(t)?Ground.ToIntVec3():t.Position;
        internal static Vector3 DrawOf(Thing t)=>Mounted(t)?Ground:t.DrawPos;
    }

    // The mounted keypad does not occupy the suit's drive controls. Only the
    // operator of the active launcher gets the exception. SD still checks the
    // socket, range, obstruction and contract at release.
    [HarmonyPatch(typeof(SDSequencer),nameof(SDSequencer.CanMoveWhilePreparing))]
    static class MountedKeypad {
        static void Postfix(Pawn __0,ref bool __result){
            if(!__result&&__0!=null&&Launcher.Mounted(__0))__result=true;
        }
    }

    // Vehicle Framework keeps its boarded pilot in RimWorld's Carried job. Other active jobs are still interrupts.
    [HarmonyPatch(typeof(SDSequencer),"Passive")]
    static class PassengerWait {
        static void Postfix(Verse.AI.Job __0,ref bool __result){
            if(!__result&&__0!=null&&Launcher.Mounted(Launcher.Pilot)&&__0==Launcher.Pilot.CurJob&&
                __0.def==JobDefOf.Carried)
                __result=true;
        }
    }

    [HarmonyPatch]
    static class SeatedOperator {
        static IEnumerable<MethodBase> TargetMethods(){
            foreach(var item in new[]{
                (typeof(SDService),"Capable"),
                (typeof(SDCommands),"DrawPreview"),(typeof(SDCommands),"ValidateTarget"),(typeof(SDCommands),"Heading"),(typeof(SDCommands),"ThrowObstructionReason"),
                (typeof(GameComponent_SD),"AvailableCore"),(typeof(GameComponent_SD),"CommitRelease"),
                (typeof(SDSequencer),"TryEnqueue"),(typeof(SDSequencer),"Tick"),
                (typeof(SDSequencer),"MovedOutOfRange"),(typeof(SDSequencer),"EmitInputAudio"),
                (typeof(BeaconAudio),"Activation")})
                yield return AccessTools.Method(item.Item1,item.Item2)??throw new MissingMethodException(item.Item2);
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod){
            bool tick=__originalMethod.DeclaringType==typeof(SDSequencer)&&__originalMethod.Name=="Tick";
            int count=0,rotation=0;
            foreach(var op in instructions){
                if(tick&&op.LoadsField(AccessTools.Field(typeof(Pawn),"rotationTracker"))){
                    // Keep the actual Pawn on the stack in place of its null tracker.
                    op.opcode=OpCodes.Nop;op.operand=null;rotation++;
                }else if(tick&&op.Calls(AccessTools.Method(typeof(Pawn_RotationTracker),"FaceCell"))){
                    op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(Launcher),nameof(Launcher.Face));rotation++;
                }
                if(op.operand is MethodInfo m&&m.DeclaringType==typeof(Thing)&&
                    (op.opcode==OpCodes.Call||op.opcode==OpCodes.Callvirt)){
                    string read=m.Name switch{
                        "get_Spawned"=>nameof(Launcher.Spawned),"get_Position"=>nameof(Launcher.PositionOf),
                        "get_DrawPos"=>nameof(Launcher.DrawOf),"get_Map"=>nameof(Launcher.MapOf),_=>null};
                    if(read!=null){op.operand=AccessTools.Method(typeof(Launcher),read);op.opcode=OpCodes.Call;count++;}
                }
                yield return op;
            }
            if(count==0||tick&&rotation!=2)throw new MissingMethodException("Unrecognized SD call site "+__originalMethod);
        }
    }

    // VF already holds the operator in the vehicle. Starting a second world
    // job on a despawned passenger is invalid. All entry timing remains in SD.
    [HarmonyPatch(typeof(SDSequencer),"StartHold")]
    static class SeatedHold {
        static bool Prefix(object __0,ref bool __result){
            if(!Launcher.Armed)return true;
            var owner=Launcher.Operator(__0);
            if(!Launcher.Mounted(owner))return true;
            __result=true;return false;
        }
    }

    // SD checks range when starting the queue head and again just before
    // release. Only the latter can have a prepared, mounted landing point.
    // Keep a successful reservation in Handling while the legs finish turning.
    // A real range failure has already removed the order and takes precedence.
    [HarmonyPatch(typeof(SDSequencer),"MovedOutOfRange")]
    static class MountedRelease {
        static void Postfix(object __0,ref bool __result){
            if(!__result&&Launcher.WaitForTurn(__0))__result=true;
        }
    }

    // SD's default thrown ball starts 1.1 cells above its ground origin.
    // Blend from the elevated socket to its stock animation during flight.
    [HarmonyPatch(typeof(Thing_SDSignalBall),"get_DrawPos")]
    static class RaisedBeacon {
        // A second release can precede the first ball's landing. Each ball
        // keeps its own elevation for its lifetime, even after cancellation.
        sealed class Rise { internal float value; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Thing_SDSignalBall,Rise> offset=new();
        [HarmonyPatch(typeof(BeaconAudio),nameof(BeaconAudio.StartFlight))]
        static class Launch {
            static void Prefix(Thing_SDSignalBall __0){
                if(!Launcher.Armed||__0==null||!__0.Spawned||__0.flightStart!=SDService.Tick||
                   !Launcher.Seated||offset.TryGetValue(__0,out _))return;
                var call=SDService.Registry?.GetCall(__0.callId);
                if(call==null||call.owner!=Launcher.Pilot||call.map!=__0.Map)return;
                offset.Add(__0,new Rise{value=Launcher.Visual.z-__0.DrawPos.z});
                Scene.BeaconLaunched(call,__0);
            }
        }
        static void Postfix(Thing_SDSignalBall __instance,ref Vector3 __result){
            if(!Scene.Active||!offset.TryGetValue(__instance,out var rise))return;
            float u=Mathf.Clamp01((float)(SDService.Tick-__instance.flightStart)/Math.Max(1,__instance.flightTicks));
            __result.z+=rise.value*(1-u);
        }
    }
}
