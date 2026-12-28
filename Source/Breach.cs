using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Vehicles;

namespace Patriot {
    // Native building destruction sends large white puffs over the hull.
    // Replace just those puffs for the building physically being crushed.
    // Keep the native material sound, shake, loot, hooks and other kills.
    [HarmonyPatch(typeof(Building),"DoDestroyEffects")]
    static class BreachCloud {
        [ThreadStatic] static Building current;
        internal static void Destroy(Building b,DamageInfo? hit=null){
            var previous=current;current=b;
            try{b.Kill(hit,null);}finally{current=previous;}
        }
        static void Puff(Vector3 p,Map map,float size,Color color,Building source){
            if(source!=current)FleckMaker.ThrowDustPuffThick(p,map,size,color);
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code){
            var puff=AccessTools.Method(typeof(FleckMaker),nameof(FleckMaker.ThrowDustPuffThick));
            int count=0;
            foreach(var op in code){
                if(op.Calls(puff)){
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                    op.operand=AccessTools.Method(typeof(BreachCloud),nameof(Puff));
                    count++;
                }
                yield return op;
            }
            if(count!=1)throw new InvalidOperationException("Review the building dust effect.");
        }
    }

    enum Debris {Stone,Wood,Metal,Sand}
    readonly struct Breakage {
        internal readonly Vector3 center,heading;
        internal readonly Debris type;
        internal readonly int tick,seed;
        internal readonly float force;
        internal Breakage(Building b,Vector2 motion,int now){
            tick=now;seed=unchecked(b.thingIDNumber*631+tick*43);
            center=b.TrueCenter().Yto0();heading=new Vector3(motion.x,0,motion.y);
            var material=b.Stuff?.stuffProps?.categories;
            type=b.def==ThingDefOf.Sandbags?Debris.Sand:
                material?.Contains(StuffCategoryDefOf.Woody)==true?Debris.Wood:
                material?.Contains(StuffCategoryDefOf.Stony)==true?Debris.Stone:
                material?.Contains(StuffCategoryDefOf.Fabric)==true||material?.Contains(StuffCategoryDefOf.Leathery)==true?Debris.Sand:
                Debris.Metal;
            force=b.def.building.isFence?.70f:b.def.passability==Traversability.Impassable?1.10f:
                Mathf.Min(1f,.66f+.11f*b.def.Size.Area);
        }
    }

    static partial class Scene {
        static readonly Queue<Breakage> fragments=new(48);
        // Only the last ten ticks affect the sound gate. Retired hulls must
        // not leave a growing per-map history on long-running saves.
        static readonly string[] debrisSounds={"BreachStone","BreachWood","BreachMetal","BreachSand"};
        static void ClearBreaches(){fragments.Clear();}
        static void ExpireBreaches(){
            while(fragments.Count!=0&&Now-fragments.Peek().tick>=44)fragments.Dequeue();
        }
        internal static void Smash(Building b,Vector2 motion,VehiclePawn v){
            var mark=new Breakage(b,motion,Now);
            var cell=b.Position;
            BreachCloud.Destroy(b);
            if(b.Spawned||v.Map!=Map||cell.Fogged(Map))return;
            if(fragments.Count>=48)fragments.Dequeue();
            fragments.Enqueue(mark);
            // One extra contact per material per short burst. An entire wall
            // panel often breaks on a single tick. Audio still pans on the map.
            if(!fleet.TryGetValue(v,out var d))return;
            ref int next=ref d.crashReady[(int)mark.type];
            if(Now<next)return;
            next=Now+10;
            Play(debrisSounds[(int)mark.type],cell,Mathf.Min(1,mark.force));
        }
        static void DrawBreaches(CellRect view,Color sky){
            foreach(var b in fragments){
                var cell=b.center.ToIntVec3();
                if(!view.Contains(cell)||cell.Fogged(Map))continue;
                AirEffects.Shatter(b,Now-b.tick,sky);
            }
        }
    }

    static partial class AirEffects {
        // The sheet positions include ballistic height in camera projection.
        // All fragments are cosmetic and never enter the thing grid.
        internal static void Shatter(Breakage b,int age,Color sky){
            if(age<0||age>=44)return;
            var p=b.center.WithY(GroundLayers.Ground);
            var forward=b.heading;
            var side=new Vector3(-forward.z,0,forward.x);
            bool wood=b.type==Debris.Wood,metal=b.type==Debris.Metal,loose=b.type==Debris.Sand;
            var dust=Tint(sky,wood?new Color(.82f,.65f,.43f):metal?new Color(.62f,.65f,.69f):
                loose?new Color(.84f,.76f,.53f):new Color(.78f,.75f,.69f));
            var solid=Tint(sky,wood?new Color(.71f,.43f,.22f):metal?new Color(.76f,.83f,.91f):
                loose?new Color(.74f,.62f,.42f):new Color(.64f,.62f,.61f));
            for(int i=0;i<5;i++){
                int seed=b.seed+i*193;
                float t=(age+1)/(31f+13*Flutter(seed)),u=1-Mathf.Pow(1-Mathf.Clamp01(t),3);
                if(t>=1)continue;
                float spread=(i-2)*.54f;
                var dir=forward*(.48f+.77f*Flutter(seed+2))+side*spread;
                var at=p+dir*(.28f+u*b.force)+Vector3.forward*(.53f*t);
                float w=(.84f+1.54f*u)*(.73f+.5f*Flutter(seed+5))*b.force;
                Stamp(i%2==0?ash:smoke,at,w,w*.83f,seed%360+18*t,dust,(1-Ramp(t))*(metal?.53f:.92f));
            }
            for(int i=0;i<(loose?8:12);i++){
                int seed=b.seed+i*127;
                float k=Flutter(seed),r=Flutter(seed+7);
                float u=(age+.5f)/(17+18*r);
                if(u>=1)continue;
                float angle=(i+.22f*k)*2*Mathf.PI/12;
                var dir=side*(Mathf.Sin(angle)*1.24f)+forward*(.74f+.94f*Mathf.Cos(angle));
                var ground=p+dir*((.42f+1.27f*k)*b.force*u*(2-u));
                float rise=(.48f+1.32f*r)*4*u*(1-u)*b.force;
                float size=(.08f+.20f*Flutter(seed+16))*b.force;
                float fade=1-Ramp((u-.70f)/.30f);
                var at=ground+Vector3.forward*rise;
                float roll=seed%360+(17-32*k)*age;
                float length=wood?2.12f:metal?1.53f:1.02f;
                if(i%3==0)Stamp(smoke,ground,size*1.9f,size,roll,Color.black,.45f*fade);
                Stamp(i%4==0||loose?grit:slab,at,size*(wood?.62f:1),size*length,roll,
                    solid*(.53f+.86f*Flutter(seed+8)),fade);
            }
        }
    }
}
