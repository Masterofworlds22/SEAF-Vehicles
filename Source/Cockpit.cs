using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using Vehicles;
using HarmonyLib;
using Patriot.Walker;
using UnityEngine;

namespace Patriot {
    // Save the cab transition, seated operator and active foot contacts.
    // Never persist Unity objects, input state or pending mouse clicks.
    public sealed class CabState:IExposable {
        internal int id,operatorId=-1,began;
        internal float shieldFacing=-1f;
        internal CabMotion motion;
        internal bool soundPending;
        internal readonly BarrelHeat[] heat=new BarrelHeat[2];
        internal List<Pawn> underfoot=new();
        CabPose origin;
        internal bool Online=>motion==CabMotion.Stand;
        internal string Status=>motion switch{
            CabMotion.Rise=>"Starting",CabMotion.Lower=>"Lowering",CabMotion.Land=>"Settling",
            CabMotion.Park=>"Parked",_=>"Undrafted"
        };
        internal int Age=>Math.Max(0,Find.TickManager.TicksGame-began);
        internal CabPose Pose {
            get{
                var current=CabPose.At(motion,Age);
                if(Age>=12||CabPose.Duration(motion)==0)return current;
                float t=Age/12f;
                return CabPose.Mix(origin,current,t*t*(3-2*t));
            }
        }
        internal void Begin(CabMotion next,int pilot){
            origin=next==CabMotion.Land?CabPose.Dropping:Pose;
            motion=next;operatorId=pilot;began=Find.TickManager.TicksGame;
        }
        public void ExposeData(){
            Scribe_Values.Look(ref id,"hull");
            Scribe_Values.Look(ref operatorId,"pilot",-1);
            Scribe_Values.Look(ref shieldFacing,"shieldFacing",-1f);
            Scribe_Values.Look(ref motion,"motion");
            Scribe_Values.Look(ref soundPending,"startCue");
            Scribe_Values.Look(ref began,"began");
            Scribe_Values.Look(ref heat[0].last,"rotaryShotTick");
            Scribe_Values.Look(ref heat[0].energy,"rotaryHeat");
            Scribe_Values.Look(ref heat[1].last,"leftRotaryShotTick");
            Scribe_Values.Look(ref heat[1].energy,"leftRotaryHeat");
            Scribe_Collections.Look(ref underfoot,"underfoot",LookMode.Reference);
            underfoot??=new List<Pawn>();
            float h=origin.Height,y=origin.Forward,x=origin.Pitch,b=origin.Bend,d=origin.Doors;
            Scribe_Values.Look(ref h,"z");Scribe_Values.Look(ref y,"y");Scribe_Values.Look(ref x,"pitch");
            Scribe_Values.Look(ref b,"bend");Scribe_Values.Look(ref d,"hatch");
            if(Scribe.mode==LoadSaveMode.LoadingVars)origin=new CabPose(h,y,x,b,d);
        }
    }
    static partial class Scene {
        static CabState CabinFor(VehiclePawn v){
            var saved=marker.cabins.Find(c=>c.id==v.thingIDNumber);
            if(saved!=null)return saved;
            var p=Occupant(v);bool ready=Fit(p);
            var state=new CabState{id=v.thingIDNumber,operatorId=ready?p.thingIDNumber:-1,
                motion=ready?CabMotion.Stand:CabMotion.Park};
            marker.cabins.Add(state);
            return state;
        }
        static void DriveCockpit(LiveDriver d){
            var v=d.Input.Vehicle;
            var p=Occupant(v);
            var c=d.Cab;
            int op=p!=null&&p.thingIDNumber==c.operatorId&&CanOperateCab(p)?c.operatorId:Fit(p)?p.thingIDNumber:-1;
            if(c.operatorId!=op){
                c.Begin(op<0?CabMotion.Lower:CabMotion.Rise,op);
                if(v.Drafted)v.ignition.Drafted=false;
                c.soundPending=true;
            }
            // muteWhenPaused silences a one-shot without pausing its playback
            // clock. Start with the animation, even after a paused save/load.
            if(c.soundPending&&AudibleMap&&!Find.TickManager.Paused){
                c.soundPending=false;
                if(c.motion is CabMotion.Lower or CabMotion.Rise)
                    Play(c.motion==CabMotion.Lower?"Shutdown":"Startup",v.Position);
            }
            if(!c.Online&&c.motion!=CabMotion.Park&&c.Age>=CabPose.Duration(c.motion)){
                bool starting=c.motion==CabMotion.Rise;
                c.motion=starting?CabMotion.Stand:CabMotion.Park;
                if(starting&&!v.Drafted&&v.CanDraft().Accepted)v.ignition.Drafted=true;
            }
        }
        internal static bool StartLocked(VehiclePawn v)=>fleet.TryGetValue(v,out var d)&&!d.Cab.Online;
    }
    [HarmonyPatch(typeof(VehiclePawn),nameof(VehiclePawn.CanDraft))]
    static class IgnitionInterlock {
        static void Postfix(VehiclePawn __instance,ref AcceptanceReport __result){
            if(__result.Accepted&&Scene.Playing&&Scene.StartLocked(__instance))
                __result="Wait for the cockpit to finish rising.";
        }
    }
}
