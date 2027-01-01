using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SuperDestroyer;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.Sound;
#if SD_CE
using CombatExtended;
#endif

namespace Patriot {
    // RimWorld applies filters before Play(). Set the offset here so a pooled
    // source starts at the saved time and consumes its pending seek immediately.
    public sealed class HellbombSeek:SoundFilter {
        [ThreadStatic] internal static PatriotFuse starting;
        public override void SetupOn(AudioSource source){
            if(starting!=null)source.time=Math.Max(0,PatriotFuse.Duration-starting.Left)/60f;
        }
    }

    // The map owns the clock even when selection changes. The charge rides
    // on the hull until the moment it explodes. Old saves only had countdowns.
    public sealed class PatriotFuse:IExposable {
        internal const string Payload="SEAF_EXO45_Hellbomb";
        internal const int ArmWindow=1800, Duration=600, Aftermath=272;
        internal static ThingDef Bomb=>DefDatabase<ThingDef>.GetNamed(Payload);
        internal static float Radius=>Bomb.projectile.explosionRadius;
        internal int hull,deadline;
        internal IntVec3 cell;
        internal bool spent,primed;
        internal VehiclePawn carrier;
        bool resolved;
        internal bool Expired=>primed&&!spent&&SDService.Tick>=deadline;
        internal int Left=>Math.Max(0,deadline-SDService.Tick);
        internal string Label=>(primed?"ARMED  •  Safe in ":"HELLBOMB  ")+((Left+59)/60)+" s";
        internal void Follow(Map map){
            if(!resolved&&carrier==null){
                foreach(var pawn in map.mapPawns.AllPawnsSpawned)
                    if(pawn.thingIDNumber==hull&&pawn is VehiclePawn v){carrier=v;break;}
            }
            resolved=true;
            if(carrier?.Spawned!=true||carrier.Map!=map)return;
            cell=carrier.Position;
            carrier.ResetIdleTicks();
        }
        internal static readonly Color Warning=new(1f,.29f,.12f);
        public void ExposeData(){
            Scribe_Values.Look(ref hull,"hull");
            Scribe_Values.Look(ref cell,"location");
            Scribe_Values.Look(ref deadline,"detonateAt");
            Scribe_Values.Look(ref spent,"spent");
            Scribe_Values.Look(ref primed,"awaitingSecondClick");
        }
        internal const string Alarm="SEAF_Patriot_HellbombFuse";
        internal SampleOneShot voice;
        bool listening;
        internal void Listen(Map map){
            bool here=map==Find.CurrentMap;
            if(here==listening)return;
            if(!here){Silence();return;}
            listening=true;
            var previous=HellbombSeek.starting;
            HellbombSeek.starting=this;
            try{
                DefDatabase<SoundDef>.GetNamed(Alarm).PlayOneShot(
                    carrier?.Spawned==true?new TargetInfo(carrier):new TargetInfo(cell,map));
            }finally{HellbombSeek.starting=previous;}
        }
        void Silence(){
            listening=false;
            var old=voice;
            voice=null;
            // Finished and evicted samples may have handed the source to
            // another sound. Only retire our own still-registered sample.
            if(old?.source==null||Find.SoundRoot?.oneShotManager==null)return;
            foreach(var live in Find.SoundRoot.oneShotManager.PlayingOneShots){
                if(!ReferenceEquals(live,old))continue;
                if(live.source.clip?.name=="P45_HellbombFuse")live.source.Stop();
                return;
            }
        }
        internal void Detonate(Map map){
            if(spent||Expired)return;
            // Mark spent before Destroy re-enters the destruction hook.
            spent=true;
            deadline=SDService.Tick;
            Silence();
            if(carrier?.Spawned==true&&carrier.Map==map)carrier.Destroy(DestroyMode.Vanish);
            carrier=null;
            var payload=Bomb;
            var def=payload.projectile;
#if SD_CE
            var ce=(ProjectilePropertiesCE)def;
            float penetration=ce.armorPenetrationBlunt;
            GenExplosionCE.DoExplosion(
#else
            const float penetration=-1f;
            GenExplosion.DoExplosion(
#endif
                cell,map,def.explosionRadius,def.damageDef,null,
                damAmount:def.GetDamageAmount(1f,null),armorPenetration:penetration,
                explosionSound:def.soundExplode,projectile:payload,
                chanceToStartFire:def.explosionChanceToStartFire,damageFalloff:def.explosionDamageFalloff,
                doVisualEffects:false,propagationSpeed:1f,screenShakeFactor:def.screenShakeFactor);
            // A single stock flash replaces both custom layers. Calling SD here too
            // would add a second flash on 0.4.96 or a burst and crater on older builds.
            if(!HellbombEffects.Enabled){
                if(map==Find.CurrentMap&&Find.CameraDriver?.CurrentViewRect.Contains(cell)==true)
                    FleckMaker.Static(cell,map,FleckDefOf.ExplosionFlash,36f);
                return;
            }
            // SD registers the core and crater once. CCE draws the cloud from the fuse clock.
            int now=SDService.Tick;
            map.GetComponent<MapComponent_SDEagleBlast>()?.Blast(
                new CallRecord{map=map,id=hull,seed=hull,heading=Vector3.forward},
                new Eagle500State{contactTick=now,terminalTick=now,projectileId=hull,contactPosition=cell.ToVector3Shifted()});
        }
    }

#if SD_CE
    // Opt this one native payload into SD's existing duplicate-scribe fix.
    [HarmonyPatch(typeof(SDExplosionPersistence),"IsOwned")]
    static class HellbombPersistence {
        static void Postfix(ExplosionCE __0,ref bool __result){
            if(__0.projectile?.defName==PatriotFuse.Payload)__result=true;
        }
    }
#endif

    // VF's Kill and direct destruction both pass through this override.
    // Wait until the crew and wreck are on the map before applying damage.
    [HarmonyPatch(typeof(VehiclePawn),nameof(VehiclePawn.Destroy))]
    static class LostHellbomb {
        static void Prefix(VehiclePawn __instance,out Map __state){
            __state=SealedTank.Orbital(__instance)&&__instance.Spawned?__instance.Map:null;
            // VF may destroy the last vehicle in the same call as the fatal hit.
            if(__state!=null)Scene.FinalBreaks(__instance);
        }
        static void Postfix(VehiclePawn __instance,Map __state){
            if(__state==null||!__instance.Destroyed)return;
            var f=__state.GetComponent<MapComponent_Patriot>()?.ActiveFuse(__instance.thingIDNumber);
            if(f==null)return;
            if(__instance.Position.InBounds(__state))f.cell=__instance.Position;
            f.Detonate(__state);
        }
    }

    [HarmonyPatch(typeof(VehiclePawn),nameof(VehiclePawn.ExitMap))]
    static class KeepChargeOnMap {
        static bool Prefix(VehiclePawn __instance)=>!SealedTank.Orbital(__instance)||!MapComponent_Patriot.Armed(__instance);
    }

    public sealed partial class MapComponent_Patriot {
        List<PatriotFuse> fuses=new();
        internal static bool Armed(VehiclePawn v)=>v?.Spawned==true&&v.Map.GetComponent<MapComponent_Patriot>()?.ActiveFuse(v.thingIDNumber)!=null;
        internal PatriotFuse ActiveFuse(int id){
            for(int i=0;i<fuses.Count;i++)if(fuses[i].hull==id&&!fuses[i].spent&&!fuses[i].Expired)return fuses[i];
            return null;
        }
        internal void ArmOrStart(VehiclePawn suit,PatriotFuse displayed){
            if(suit.Map!=map)return;
            var fuse=ActiveFuse(suit.thingIDNumber);
            // A stale click must never commit a newly armed charge.
            if(fuse!=displayed)return;
            if(fuse==null){
                fuses.Add(new PatriotFuse{hull=suit.thingIDNumber,carrier=suit,cell=suit.Position,
                    primed=true,deadline=SDService.Tick+PatriotFuse.ArmWindow});
                return;
            }
            if(!fuse.primed)return;
            fuse.primed=false;
            fuse.deadline=SDService.Tick+PatriotFuse.Duration;
            fuse.Follow(map);
            fuse.Listen(map);
        }
        void ExposeFuses(){
            Scribe_Collections.Look(ref fuses,"patriotHellbombs",LookMode.Deep);
            fuses??=new();
        }
        void TickFuses(){
            for(int i=fuses.Count-1;i>=0;i--){
                var f=fuses[i];
                if(f.Expired){fuses.RemoveAt(i);continue;}
                if(!f.spent){
                    f.Follow(map);
                    if(f.primed)continue;
                    if(f.Left==0)f.Detonate(map);
                    else f.Listen(map);
                }
                if(f.spent&&(!HellbombEffects.Enabled||SDService.Tick-f.deadline>=PatriotFuse.Aftermath))fuses.RemoveAt(i);
            }
        }
        void DrawFuses(){
            // A spent fuse can load while paused or detonate outside MapComponentTick.
            if(fuses.Count==0||!HellbombEffects.Enabled)return;
            var view=Find.CameraDriver.CurrentViewRect.ExpandedBy(36);
            foreach(var f in fuses){
                if(!f.spent||!view.Contains(f.cell))continue;
                HellbombEffects.Draw(map,f.cell,SDService.Tick-f.deadline,f.hull,PatriotFuse.Radius);
            }
        }
        public override void MapComponentOnGUI(){
            if(map!=Find.CurrentMap||WorldRendererUtility.WorldSelected)return;
            Scene.DrawPilotAmmo();
            foreach(var f in fuses){
                if(f.spent||f.Expired)continue;
                var anchor=f.carrier?.Spawned==true?f.carrier.DrawPos:f.cell.ToVector3Shifted();
                var pos=UI.MapToUIPosition(anchor+3.5f*Vector3.forward)-Vector2.up*9f;
                GenMapUI.DrawThingLabel(pos,f.Label,f.primed?Color.yellow:PatriotFuse.Warning);
            }
        }
    }

    static partial class Scene {
        static string Interlock(VehiclePawn v){
            if(!Playing||v!=vehicle||!LocalHull(v)||Find.Selector.SingleSelectedThing!=v)return "Select one exosuit.";
            if(marker.ActiveFuse(v.thingIDNumber)?.primed==false)return "Countdown in progress.";
            return null;
        }
        static void ArmDestruct(VehiclePawn v,PatriotFuse displayed){
            var reason=Interlock(v);
            if(reason!=null){Reject(reason);return;}
            marker.ArmOrStart(v,displayed);
        }
        static Command_Action DestructCommand(VehiclePawn v){
            var fuse=marker.ActiveFuse(v.thingIDNumber);
            var cmd=new Command_Action{
                Order=90,groupable=false,
                icon=HellbombIcon.Texture,
                defaultLabel=fuse==null?"Self-destruct":fuse.primed?"Start countdown":fuse.Label,
                defaultDesc=(fuse==null?"Arm the Hellbomb for 30 seconds. Click again to start the irreversible 10-second countdown. Otherwise it disarms automatically.":
                    fuse.primed?"Start the irreversible 10-second countdown. Leave it alone to disarm automatically.":"The countdown cannot be canceled.")+
                    $"\n\nDestruction while armed detonates it immediately. The pilot stays aboard until ordered out. Blast radius is {PatriotFuse.Radius:0} cells.",
                onHover=()=>{
                    if(v.Spawned&&v.Map==Find.CurrentMap&&Find.Selector.SingleSelectedThing==v)
                        GenDraw.DrawRadiusRing(v.Position,PatriotFuse.Radius,PatriotFuse.Warning,null);
                },
                action=()=>ArmDestruct(v,fuse)
            };
            string reason=Interlock(v);
            if(reason!=null)cmd.Disable(reason);
            return cmd;
        }
    }
}
