using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Vehicles;
using Patriot.Walker;

namespace Patriot {
    // Read the same blood definition as Pawn_HealthTracker.DropBloodFilth.
    // Calling DropBloodFilth just to sample a color could leave actual fuel,
    // acid, etc. on the map. These splashes are purely visual.
    static class BloodPigment {
        delegate ThingDef Override(ThingDef fallback,Pawn pawn);
        static readonly Override gene=Bind("VEF.Genes.VanillaExpandedFramework_Pawn_HealthTracker_DropBloodFilth_Patch","TryChangeBloodFilth");
        static readonly Override smear=Bind("VEF.Genes.VanillaExpandedFramework_Pawn_HealthTracker_DropBloodSmear_Patch","TryChangeBloodSmear");
        static readonly Override monster=Bind("VEF.Monsters.VEF_Monsters_Pawn_HealthTracker_DropBloodFilth_Patch","TryChangeBloodFilth");
        static Override Bind(string name,string method){
            if(!ModsConfig.IsActive("OskarPotocki.VanillaFactionsExpanded.Core"))return null;
            try{
                var type=AccessTools.TypeByName(name);
                var m=type?.GetMethod(method,BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(ThingDef),typeof(Pawn)},null);
                return m?.ReturnType==typeof(ThingDef)?m.CreateDelegate<Override>():null;
            }catch(Exception ex){
                Log.WarningOnce("[SEAF Vehicles] Optional blood adapter unavailable. "+ex.Message,4505018);
                return null;
            }
        }
        static readonly Color oil=new(.043f,.049f,.065f);
        internal static Color? Read(Pawn p,out bool machine){
            machine=p.RaceProps.IsMechanoid||p.RaceProps.BloodDef?.defName=="Filth_MachineBits";
            if(machine)return oil;
            if(!p.health.CanBleed)return null;
            var original=(p.IsMutant?p.mutant.Def.bloodDef:null)??p.RaceProps.BloodDef;
            var blood=original;
            try{
                // VEF resolves active genes, suppressed genes and temporary
                // hediff overrides in its own per-pawn lookup.
                if(monster!=null)blood=monster(blood,p);
                if(gene!=null)blood=gene(blood,p);
                if(blood==null)return null;
                if(blood.defName=="Filth_MachineBits"){machine=true;return oil;}
                var tint=blood.graphicData?.color;
                // Some pigments are baked into the main filth texture. The
                // corresponding smear often provides the actual tint.
                if(blood!=original){
                    if(tint.HasValue&&tint.Value!=Color.white)return tint;
                    return smear?.Invoke(null,p)?.graphicData?.color??tint;
                }
                // Other gene packs may declare a per-gene color or a blood
                // ThingDef directly. Resolve on contact only, never per frame.
                if(p.genes!=null){
                    foreach(var g in p.genes.GenesListForReading){
                        if(!g.Active||g.def.modExtensions==null)continue;
                        foreach(var ext in g.def.modExtensions){
                            if(ext==null||gene!=null&&ext.GetType().FullName=="VEF.Genes.GeneExtension")continue;
                            var type=ext.GetType();
                            var color=type.GetField("bloodColor")??type.GetField("bloodColour");
                            if(color?.GetValue(ext) is Color c)return c;
                            var def=type.GetField("customBloodThingDef")??type.GetField("bloodDef");
                            if(def?.GetValue(ext) is ThingDef d&&d.graphicData!=null){
                                if(d.defName=="Filth_MachineBits"){machine=true;return oil;}
                                return d.graphicData.color;
                            }
                        }
                    }
                }
                return tint;
            }catch(Exception ex){
                Log.WarningOnce("[SEAF Vehicles] Blood override unavailable. "+ex.Message,4505017);
                return original?.graphicData?.color;
            }
        }
    }

    enum ContactKind { Grass, Bush, Tree, Blood, Oil }
    readonly struct ContactBurst {
        internal readonly ContactKind kind;
        internal readonly Vector3 point,axis;
        internal readonly Color color;
        internal readonly int tick,source,seed;
        internal readonly float size;
        internal readonly bool broken;
        internal ContactBurst(ContactKind kind,Vector3 point,Vector3 axis,Color color,int tick,int id,float size,bool broken){
            this.kind=kind;this.point=point.Yto0();this.axis=axis;this.color=color;
            this.tick=tick;source=id;seed=unchecked(id*347+tick*61);
            this.size=size;this.broken=broken;
        }
    }

    sealed partial class LiveDriver {
        // VP touches plants with the front of the chassis. A shoe can land
        // a few ticks later, after the plant has already left the map.
        internal List<ContactBurst> lowPlants;
        internal int nextBrushSound;
    }

    static partial class Scene {
        const int BrushLimit=40,SpillLimit=40;
        static readonly Queue<ContactBurst> brush=new(BrushLimit),spills=new(SpillLimit);
        static void ClearContactEffects(){brush.Clear();spills.Clear();}
        static void ExpireContactEffects(){
            while(brush.Count>0&&Now-brush.Peek().tick>=AirEffects.LeafTicks)brush.Dequeue();
            while(spills.Count>0&&Now-spills.Peek().tick>=AirEffects.SpillTicks)spills.Dequeue();
        }
        static Vector3 ContactDirection(LiveDriver driver,float yaw){
            var d=driver.Input.Delta.Yto0();
            if(d.sqrMagnitude>.000001f)return d.normalized;
            return new Vector3(Mathf.Sin(yaw*Mathf.Deg2Rad),0,Mathf.Cos(yaw*Mathf.Deg2Rad));
        }
        // BushBase and wild berries have 20% cover and a 30 path cost.
        // These smaller woody plants have crop-like movement costs.
        static bool Shrub(ThingDef def)=>def.defName is "Plant_ShrubLow" or "Plant_Brambles"
            or "Plant_Ambrosia" or "Plant_Ripthorn" ||
            (!def.plant.IsTree&&def.fillPercent>=.18f&&def.pathCost>=25);
        const int CoverMemory=30;
        static void RememberLowPlant(LiveDriver d,ContactBurst mark){
            var list=d.lowPlants??=new List<ContactBurst>(16);
            for(int i=list.Count-1;i>=0;i--){
                if(Now-list[i].tick>CoverMemory||list[i].source==mark.source)list.RemoveAt(i);
            }
            if(list.Count==24)list.RemoveAt(0);
            list.Add(mark);
        }
        static void PressLowPlants(LiveDriver d,Vector3 foot,float yaw){
            var list=d.lowPlants;
            if(list==null||list.Count==0)return;
            float radians=yaw*Mathf.Deg2Rad;
            var toe=new Vector3(Mathf.Sin(radians),0,Mathf.Cos(radians));
            float nearest=float.PositiveInfinity;
            ContactBurst best=default;
            for(int i=list.Count-1;i>=0;i--){
                var mark=list[i];
                if(Now-mark.tick>CoverMemory){list.RemoveAt(i);continue;}
                var delta=mark.point-foot;
                float x=delta.x,z=delta.z/Stride.Depth;
                // Project the planted shoe like FootContact, with a small
                // allowance for the width of a tuft. Consume the whole patch.
                if(Mathf.Abs(x*toe.z-z*toe.x)>.78f||Mathf.Abs(x*toe.x+z*toe.z)>1.15f)continue;
                list.RemoveAt(i);
                float distance=x*x+z*z;
                if(distance<nearest){nearest=distance;best=mark;}
            }
            if(float.IsPositiveInfinity(nearest))return;
            var cell=foot.ToIntVec3();
            if(cell.Fogged(Map))return;
            var stamp=new ContactBurst(ContactKind.Grass,foot,toe,best.color,Now,best.source,
                Mathf.Clamp(best.size,.68f,1),best.broken);
            RegisterBrush(stamp);
            Play("GrassPress",cell,.84f+.16f*stamp.size);
        }
        static void RegisterBrush(ContactBurst mark){
            if(brush.Count>=BrushLimit)brush.Dequeue();
            brush.Enqueue(mark);
        }
        // VP raises this event after actual damage, even on surviving trees.
        // Its declaring class is internal in 1.3.0. Bind once per mod load.
        internal static void ListenForPlantContact(){
            var type=AccessTools.TypeByName("CH4AcKO3.VehicleTurretStabilizer.VehicleEnvironmentPhysics");
            var add=type.GetEvent("OnPlantCrushed",BindingFlags.Public|BindingFlags.Static).GetAddMethod();
            add.CreateDelegate<Action<Action<VehiclePawn,Plant,float,bool>>>()(PlantContact);
        }
        static void PlantContact(VehiclePawn v,Plant p,float speed,bool broken){
            if(!Playing||p==null||v==null||v.Map!=Map||!fleet.TryGetValue(v,out var d)||!d.Cab.Online)return;
            // A felled tree can turn into a second, separately numbered
            // SmashedStump in the same cell. It has no canopy to shed.
            if(p.def.plant.isStump)return;
            var cell=p.Position;
            if(!cell.InBounds(Map)||cell.Fogged(Map))return;
            // VP can lean on a surviving trunk on several successive ticks.
            // Allow a single light rustle and a distinct final break.
            bool tree=p.def.plant.IsTree&&p.Growth>=.45f;
            var kind=tree?ContactKind.Tree:Shrub(p.def)?ContactKind.Bush:ContactKind.Grass;
            bool rustled=false;
            foreach(var prev in brush){
                if(prev.source!=p.thingIDNumber)continue;
                if(kind==ContactKind.Grass||prev.broken||!broken&&Now-prev.tick<20)return;
                rustled=true;
            }
            float power=Mathf.Clamp01(speed/4.5f);
            float size=(.55f+.45f*p.Growth)*(.84f+.23f*power)*(broken?1f:.68f);
            var color=p.def.graphicData?.color??Color.white;
            if(color==Color.white)color=tree?new Color(.46f,.65f,.21f):new Color(.62f,.74f,.28f);
            if(p.LeaflessNow){
                if(!tree)return;
                color.a=0;
            }
            var mark=new ContactBurst(kind,cell.ToVector3Shifted(),
                kind==ContactKind.Grass?Vector3.zero:ContactDirection(d,d.Input.Heading),color,Now,p.thingIDNumber,size,broken);
            if(kind==ContactKind.Grass){RememberLowPlant(d,mark);return;}
            RegisterBrush(mark);
            if(tree&&broken&&Now>=d.nextBoughSound){
                d.nextBoughSound=Now+15;
                Play("BreachWood",cell,.62f);
            }
            if(kind==ContactKind.Bush&&!rustled&&Now>=d.nextBrushSound){
                d.nextBrushSound=Now+12;
                Play("BrushRustle",cell,broken?1f:.82f);
            }
        }
        static ContactBurst? PawnContact(Pawn p,LiveDriver d,Vector3 foot,float yaw,bool down){
            if(p.Position.Fogged(Map))return null;
            var pigment=BloodPigment.Read(p,out bool machine);
            if(!pigment.HasValue||pigment.Value.a<=0)return null;
            var point=Vector3.Lerp(p.DrawPos,foot,.20f);
            float size=Mathf.Clamp(Mathf.Sqrt(p.BodySize),.72f,1.28f)*(down?1.12f:1);
            return new ContactBurst(machine?ContactKind.Oil:ContactKind.Blood,point,ContactDirection(d,yaw),
                pigment.Value,Now,p.thingIDNumber,size,down);
        }
        static void Spill(ContactBurst mark){
            if(spills.Count==SpillLimit)spills.Dequeue();
            spills.Enqueue(mark);
        }
        static void DrawContactEffects(CellRect view,Color sky){
            foreach(var b in brush){
                var cell=b.point.ToIntVec3();
                if(view.Contains(cell)&&!cell.Fogged(Map))AirEffects.Canopy(b,Now-b.tick,sky);
            }
            foreach(var b in spills){
                var cell=b.point.ToIntVec3();
                if(view.Contains(cell)&&!cell.Fogged(Map))AirEffects.Splash(b,Now-b.tick,sky);
            }
        }
    }
}
