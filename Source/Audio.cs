using System;
using Verse;
using Verse.Sound;
using RimWorld;
using SuperDestroyer;
using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;

namespace Patriot {
    internal sealed partial class LiveDriver {
        Sustainer engine,traverse;
        float lastBody,lastWaist;
        int nextIdle,nextTurn,turnUntil;
        bool initialized;
        static void End(ref Sustainer voice){
            if(voice!=null&&!voice.Ended)voice.End();
            voice=null;
        }
        internal void SilenceMotors(){
            End(ref engine);End(ref traverse);
            initialized=false;turnUntil=0;
        }
        void Maintain(ref Sustainer voice,ref int retry,string name,int tick){
            if(voice==null||voice.Ended){
                if(tick<retry)return;
                voice=DefDatabase<SoundDef>.GetNamed(Scene.SoundPrefix+name)
                    .TrySpawnSustainer(SoundInfo.InMap(Input.Vehicle,MaintenanceType.PerTick));
                retry=tick+12;
            }
            voice?.Maintain();
        }
        internal void Motors(int tick){
            var v=Input.Vehicle;
            if(!Scene.AudibleMap||!v.Spawned||!v.Drafted||!Cab.Online||v.CompFueledTravel.EmptyTank){
                SilenceMotors();return;
            }
            Maintain(ref engine,ref nextIdle,"Idle",tick);
            // Use articulated angles. A stationary cursor can still mean the
            // waist is taking up slack after a step. Ignore sub-degree jitter.
            if(initialized&&(Mathf.Abs(Pose.Waist-lastWaist)>.18f||
               Pose.Following&&Mathf.Abs(Mathf.DeltaAngle(lastBody,Pose.Body))>.24f))turnUntil=tick+6;
            lastWaist=Pose.Waist;lastBody=Pose.Body;initialized=true;
            if(tick<turnUntil)Maintain(ref traverse,ref nextTurn,"Traverse",tick);
            else End(ref traverse);
        }
    }

    // The world source pool may reassign a finished source between manager
    // updates. An old sample left in the list would control the new sound
    // and can stop it when the per-def voice limit is reached.
    [HarmonyPatch(typeof(SampleOneShotManager),nameof(SampleOneShotManager.TryAddPlayingOneShot))]
    static class RetirePatriotSample {
        static void Prefix(SampleOneShot __0,List<SampleOneShot> ___samples){
            var fuse=HellbombSeek.starting;
            if(fuse!=null&&__0.subDef.parentDef.defName==PatriotFuse.Alarm)fuse.voice=__0;
            if(!Scene.AudibleMap||__0.source==null)return;
            for(int i=___samples.Count-1;i>=0;i--){
                var old=___samples[i];
                if(!ReferenceEquals(old.source,__0.source)||ReferenceEquals(old,__0)||
                   !old.subDef.parentDef.defName.StartsWith(Scene.SoundPrefix,StringComparison.Ordinal))continue;
                // Only the outdated Patriot record is ours. The source and
                // its clip now belong to the new sample, so never Stop it.
                old.SampleCleanup();
                ___samples.RemoveAt(i);
            }
        }
    }
    static partial class Scene {
        internal const string SoundPrefix="SEAF_Patriot_";
        // VF plays the two configured muzzle SoundDefs in PostTurretFire.
        // Other positional events are driven by their own physical triggers.
        internal static bool AudibleMap=>Active&&Map!=null&&Map==Find.CurrentMap;
        static void Play(string key,IntVec3 cell,float gain=1){
            // A delivery can arrive after the last active suit was lost.
            if(!AudibleMap||!cell.InBounds(Map))return;
            var def=DefDatabase<SoundDef>.GetNamed(SoundPrefix+key);
            SoundInfo info=new TargetInfo(cell,Map);
            info.volumeFactor=gain;
            def.PlayOneShot(info);
        }
        internal static void BeaconLaunched(CallRecord call,Thing_SDSignalBall ball){
            // Only a fresh mounted release can fire the tube. Keep the
            // Super Destroyer flight sound attached to the moving beacon.
            if(ball.flightStart!=Now)return;
            var cell=ball.origin.ToIntVec3();
            Drop=call.requested;launchTick=Now;
            Play("Launcher",cell);
        }
        static string Surface(IntVec3 c){
            var t=c.GetTerrain(Map);
            if(Map.snowGrid.GetDepth(c)>.1f)return "Snow";
            if(t.IsIce)return "Ice";
            if(t==TerrainDefOf.Mud||t==TerrainDefOf.Marsh||t==TerrainDefOf.Flesh)return "Mud";
            if(t.IsWater)return "Water";
            // Maps without Odyssey can have sandy terrain but no sand-depth grid.
            if(t==TerrainDefOf.Sand||t==TerrainDefOf.SoftSand||Map.sandGrid?.GetDepth(c)>.1f)return "Sand";
            if(t==TerrainDefOf.Gravel||t==TerrainDefOf.FungalGravel)return "Gravel";
            if(t==TerrainDefOf.MetalTile||t.defName.Contains("Metal")||t.defName.Contains("Steel"))return "Metal";
            if(t.defName.StartsWith("Carpet",StringComparison.Ordinal)||t.defName.Contains("Rubber"))return "Soft";
            if(t==TerrainDefOf.WoodPlankFloor||t==TerrainDefOf.Bridge)return "Earth";
            return t.IsFloor||t.IsRock||t==TerrainDefOf.BrokenAsphalt?"Paving":"Earth";
        }
        static void FootSounds(LiveDriver driver){
            driver.Motors(Now);
            ClearFootContacts(driver);
            foreach(var f in driver.Pose.Feet){
                if(!f.Lifted&&!f.Planted)continue;
                var foot=driver.GroundAt(f);
                var cell=foot.ToIntVec3();
                if(!cell.InBounds(Map))continue;
                float level=driver.Pose.Moving?1f:.68f;
                if(f.Lifted)Play("Lift",cell,level);
                if(f.Planted){
                    FootContact(driver,foot,f.Yaw);
                    PressLowPlants(driver,foot,f.Yaw);
                    Play("Plant",cell,level);
                    var surface=Surface(cell);
                    Play(surface,cell,level);
                    RegisterStep(foot,f.Yaw,f.Sign,level,surface,driver.Input.Vehicle.thingIDNumber);
                }
            }
        }
    }
}
