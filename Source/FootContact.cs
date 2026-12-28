using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Vehicles;
using Verse;
using RimWorld;
using Patriot.Walker;

namespace Patriot {
    // VP's tank solver would push a pawn away before the shoe lands and
    // can also hit the same pawn itself. Filter its temporary candidate list
    // only for a piloted, active walker. Vehicle contacts stay in that list.
    [HarmonyPatch]
    static class WalkerPedestrians {
        static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName(
            "CH4AcKO3.VehicleTurretStabilizer.VehicleEntityCollision"),"CollectPawnsInObb");
        static void Postfix(VehiclePawn __1,List<Pawn> __6){
            if(__6.Count==0||!Scene.ResolvesFootfalls(__1))return;
            for(int i=__6.Count-1;i>=0;i--)if(__6[i] is not VehiclePawn)__6.RemoveAt(i);
        }
    }

    static partial class Scene {
        internal static bool ResolvesFootfalls(VehiclePawn v)=>Playing&&v!=null&&v.Drafted&&
            fleet.TryGetValue(v,out var d)&&d.Cab.Online&&Occupant(v)!=null;

        // One injury per crossing, including if the player saves, pivots
        // or pauses astride someone. A later crossing is a fresh contact.
        static void ClearFootContacts(LiveDriver d){
            var list=d.Cab.underfoot;
            if(list.Count==0)return;
            // Loading a save can briefly place a casualty on the rim of the
            // 3x3 hull, including a diagonal corner, before restoring the
            // original position. A circle alone cuts off those four cells.
            var perimeter=GenAdj.OccupiedRect(d.Input.Vehicle).ExpandedBy(1);
            for(int i=list.Count-1;i>=0;i--){
                var p=list[i];
                if(p!=null&&p.Spawned&&!p.Dead&&p.Map==Map){
                    if(perimeter.Contains(p.Position))continue;
                    // Foot hits use the rendered position. A cell transition
                    // by itself does not mean the body has cleared the shoe.
                    if((p.DrawPos-d.Input.Center).Yto0().sqrMagnitude<=2.65f*2.65f)continue;
                }
                list.RemoveAt(i);
            }
        }
        static readonly List<Pawn> footsteps=new();
        static void FootContact(LiveDriver d,Vector3 foot,float yaw){
            var v=d.Input.Vehicle;
            if(!ResolvesFootfalls(v))return;
            // Project the planted sole into the same space used by the
            // renderer. Only test a bounded neighborhood on touchdown.
            float sn=Mathf.Sin(yaw*Mathf.Deg2Rad),cs=Mathf.Cos(yaw*Mathf.Deg2Rad);
            footsteps.Clear();
            var center=foot.ToIntVec3();
            for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++){
                var cell=center+new IntVec3(x,0,z);
                if(!cell.InBounds(Map))continue;
                var items=cell.GetThingList(Map);
                for(int i=0;i<items.Count;i++){
                    if(items[i] is not Pawn p||p is VehiclePawn||p.Dead||!p.Spawned||d.Cab.underfoot.Contains(p))continue;
                    var delta=p.DrawPos-foot;
                    float dx=delta.x,dz=delta.z/Stride.Depth;
                    float side=Mathf.Max(0,Mathf.Abs(dx*cs-dz*sn)-.50f);
                    float along=Mathf.Max(0,Mathf.Abs(dx*sn+dz*cs)-.98f);
                    float r=Mathf.Clamp(.4f*Mathf.Sqrt(p.BodySize),.30f,.68f);
                    if(side*side+along*along<=r*r&&!footsteps.Contains(p))footsteps.Add(p);
                }
            }
            // Damage can despawn pawns and insert corpses into the thing grid.
            bool wet=false,metal=false;
            foreach(var p in footsteps){
                if(!p.Spawned||p.Dead||p.Map!=Map)continue;
                bool down=p.Downed;
                // Resolve the living pawn's pigment and position before a
                // lethal crossing replaces it with a corpse.
                var contact=PawnContact(p,d,foot,yaw,down);
                if(down)p.Kill(new DamageInfo(DamageDefOf.Crush,0,0,-1,v));
                bool hit=down?p.Dead:InjureUnderfoot(v,p);
                if(hit&&contact.HasValue){
                    var mark=contact.Value;
                    Spill(mark);
                    if(mark.kind==ContactKind.Oil)metal=true;else wet=true;
                }
                if(!p.Dead)d.Cab.underfoot.Add(p);
            }
            // Several bodies under one sole still make one impact per material.
            if(wet)Play("FleshStep",center);
            if(metal)Play("MechCrush",center);
            footsteps.Clear();
        }

        static bool InjureUnderfoot(VehiclePawn v,Pawn p){
            // A crushing load scales with anatomy. Spread it over the core
            // and load-bearing limbs without severing a part or rolling the
            // storyteller's random death-on-down for a fresh casualty.
            var h=p.health;
            bool previous=h.forceDowned,hit=false;
            int limbs=0;
            void Crush(BodyPartRecord part,float fraction){
                if(p.Dead||part==null||h.hediffSet.PartIsMissing(part))return;
                var injury=part.def.IsSolid(part,h.hediffSet.hediffs)?DamageDefOf.Crush.hediffSolid:DamageDefOf.Crush.hediff;
                float remaining=h.hediffSet.GetPartHealth(part);
                float amount=Mathf.Min(remaining-1f,part.def.GetMaxHealth(p)*fraction);
                while(amount>=.5f){
                    if(!h.WouldDieAfterAddingHediff(injury,part,amount)&&
                        (!p.kindDef.forceDeathOnDowned||!h.WouldBeDownedAfterAddingHediff(injury,part,amount))){
                        var wound=HediffMaker.MakeHediff(injury,p,part);
                        wound.Severity=amount;wound.sourceDef=v.def;
                        h.forceDowned=true;
                        h.AddHediff(wound,part,new DamageInfo(DamageDefOf.Crush,amount,0,-1,v,part));
                        hit=true;
                        return;
                    }
                    amount*=.5f;
                }
            }
            try{
                var body=p.RaceProps.body;
                Crush(body.corePart,.76f);
                foreach(var part in body.AllParts){
                    if(limbs>=6||p.Dead)break;
                    if(part==body.corePart||!part.def.tags.Contains(BodyPartTagDefOf.MovingLimbCore))continue;
                    Crush(part,.86f);limbs++;
                }
            }finally{h.forceDowned=previous;}
            return hit;
        }
    }
}
