using System.Collections.Generic;
using UnityEngine;
using Verse;
using Vehicles;
using Patriot.Walker;
using SuperDestroyer;

namespace Patriot {
    // These are short-lived presentation records. Loading a damaged vehicle
    // establishes its current condition without replaying the original impact.
    sealed partial class LiveDriver {
        Loss? priorFailures;
        int[] flashUntil;
        internal Loss NewFailures(){
            Loss current=Input.Failed;
            var fresh=current&~(priorFailures??current);
            priorFailures=current;
            return fresh;
        }
        internal void StartFlash(int slot,int tick){
            if(slot>=4)return;
            flashUntil??=new int[4];
            flashUntil[slot]=tick+PartBreak.FlashTicks;
        }
        internal int FlashAge(int slot,int tick)=>slot<4&&flashUntil!=null&&flashUntil[slot]>tick?
            PartBreak.FlashTicks-(flashUntil[slot]-tick):-1;
    }

    static partial class Scene {
        internal static void FinalBreaks(VehiclePawn v){
            if(v.Map!=Map||!fleet.TryGetValue(v,out var d))return;
            d.Input.ReadDamage();
            CheckBreaks(d);
        }
        static void CheckBreaks(LiveDriver d){
            var fresh=d.NewFailures();
            if(fresh==Loss.None||!AudibleMap||marker==null)return;
            var v=d.Input.Vehicle;
            if(!v.Spawned||v.Map!=Map||v.Position.Fogged(Map))return;
            // A single volley may remove several zones in one tick. Let
            // each mount throw debris but mix only one sound per suit.
            for(int i=0;i<6;i++){
                var part=(Loss)(1<<i);
                if((fresh&part)==0)continue;
                d.StartFlash(i,Now);
                marker.AddPartBreak(new PartBreak(d,part,Now));
            }
            Play("PartBreak",v.Position);
        }
    }

    readonly struct PartBreak {
        internal const int Lifetime=46,FlashTicks=11;
        internal readonly int tick,seed;
        internal readonly Loss part;
        internal readonly Vector3 point,axis;
        internal readonly float rise;
        internal PartBreak(LiveDriver d,Loss part,int now){
            this.part=part;
            tick=now;
            seed=unchecked(d.Input.Vehicle.thingIDNumber*43+now*241+(int)part*71);
            var wound=d.Pose.Wound(part);
            point=d.Project(wound).Yto0();
            rise=Mathf.Max(.15f,(wound.Z-Stride.Floor)*Stride.Rise*Stride.Unit);
            // The arm sockets rotate with the cab. Legs rotate with the pelvis.
            bool top=part is Loss.Gun or Loss.Rockets or Loss.Hull;
            float yaw=(top?d.Pose.ModelHeading:d.Pose.Hips)*Mathf.Deg2Rad;
            float side=part is Loss.Gun or Loss.RightLeg?1:-1;
            axis=part is Loss.Hips or Loss.Hull?Vector3.zero:
                side*new Vector3(Mathf.Cos(yaw),0,-Mathf.Sin(yaw)*Stride.Depth).normalized;
        }
    }

    public sealed partial class MapComponent_Patriot {
        const int BurstLimit=36;
        readonly Queue<PartBreak> partBreaks=new();
        internal void AddPartBreak(PartBreak burst){
            if(partBreaks.Count>=BurstLimit)partBreaks.Dequeue();
            partBreaks.Enqueue(burst);
        }
        void ExpirePartBreaks(){
            if(partBreaks.Count==0)return;
            int cutoff=Find.TickManager.TicksGame-PartBreak.Lifetime;
            while(partBreaks.Count>0&&partBreaks.Peek().tick<=cutoff)partBreaks.Dequeue();
        }
        void DrawPartBreaks(){
            if(partBreaks.Count==0)return;
            var view=Find.CameraDriver.CurrentViewRect.ExpandedBy(5);
            var sky=SDMapLighting.AmbientTintFor(map);
            int tick=Find.TickManager.TicksGame;
            foreach(var burst in partBreaks){
                var cell=burst.point.ToIntVec3();
                if(!view.Contains(cell)||!cell.InBounds(map)||cell.Fogged(map))continue;
                AirEffects.ShatterPart(burst,tick-burst.tick,sky);
            }
        }
    }

    static partial class AirEffects {
        // The initial contact follows the socket in the fire mask. Fragments
        // detach in world space and pass behind the cutout of a nearer limb.
        internal static void ShatterPart(PartBreak b,int age,Color sky){
            if(age<0||age>=PartBreak.Lifetime)return;
            float scale=b.part==Loss.Hull?1.23f:b.part==Loss.Hips?1.18f:1f;
            var source=b.point.WithY(GroundLayers.Ground);
            var lift=Vector3.forward;
            float t=age+.5f;
            if(age<PartBreak.FlashTicks){
                float u=t/PartBreak.FlashTicks,power=1-u*u;
                // The hull vents through the roof. A knee or hidden socket
                // must never flash through an arm in front of it.
                var center=b.part==Loss.Hull?b.point.WithY(Effects.SignalDrawAltitude):source;
                float span=scale*(.62f+1.17f*Ramp(u*2.6f));
                try{
                    Stamp(glow,center,span*1.85f,span*1.25f,0,ember,power*1.55f);
                    Stamp(glow,center,span*1.23f,span*.88f,0,gold,power*power*2.15f);
                    Stamp(glow,center,span*.72f,span*.66f,0,Color.white,power*power*2.9f);
                    if(b.part!=Loss.Hull){
                        // Let a short pulse spill past the casing. Use the
                        // lower depth plane even on the far side of the suit.
                        float edge=b.part==Loss.Hips?.88f:.54f;
                        var offset=Vector3.right*(edge*Ramp(u*4));
                        Stamp(glow,source+offset,span*1.35f,span*.73f,0,gold,power*1.24f);
                        Stamp(glow,source-offset,span*1.35f,span*.73f,0,gold,power*1.24f);
                    }
                }finally{lights.Flush();}
            }
            // The dark pressure cloud expands while live embers leave it.
            var soot=Tint(sky,new Color(.33f,.31f,.29f));
            for(int i=0;i<6;i++){
                int seed=b.seed+i*199;
                float u=t/(29+17*Flutter(seed)),r=Flutter(seed+9);
                if(u>=1)continue;
                float yaw=i*1.0472f+.52f*r;
                var ray=new Vector3(Mathf.Cos(yaw),0,.77f*Mathf.Sin(yaw))+.62f*b.axis;
                var center=source+ray*(scale*Spread(u)*(1.21f+.54f*r))+lift*(u*(.48f+r*.48f));
                float size=scale*(.38f+Spread(u)*(.72f+.56f*r));
                Stamp(i%2==0?ash:smoke,center,size,size*.94f,seed%360+u*59,soot,.85f*(1-Ramp(u)));
            }
            var steel=Tint(sky,new Color(.71f,.77f,.82f));
            for(int i=0;i<21;i++){
                bool spark=i<15;
                int seed=b.seed+i*113;
                float k=Flutter(seed+2),r=Flutter(seed+5);
                float u=t/(spark?12+11*k:23+9*k);
                if(u>=(spark?1f:1.42f))continue;
                float yaw=i*2.39996f+.7f*r;
                var ray=new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw)*Stride.Depth)+b.axis*.72f;
                ray*=scale*(.98f+1.3f*r);
                if(spark){
                    // Six lateral jets remain readable when the projected
                    // joint lies entirely behind the other leg or arm.
                    if(i<6)ray=new Vector3((i%2==0?-1:1)*(1.9f+.7f*r),0,(i/2-1)*.92f)*scale;
                    // Point each streak along its instantaneous velocity.
                    float h=i<6?.23f*k:.66f*k+.21f,fall=b.rise*.56f;
                    var point=source+ray*Spread(u)+lift*(4*u*(1-u)*h-u*u*fall);
                    var velocity=ray*(2-2*u)+lift*(4*(1-2*u)*h-2*u*fall);
                    float angle=velocity.AngleFlat(),fade=1-Ramp((u-.44f)/.56f);
                    float length=Mathf.Clamp(velocity.magnitude*.17f,.12f,.69f)*(1-.42f*u);
                    Stamp(tracer,point,.108f,length,angle,ember,fade);
                    Stamp(tracer,point,.046f,length*.81f,angle,new Color(1,.94f,.64f),fade);
                }else{
                    // One short bounce on the map plane, with a contact shadow.
                    float bounce=Mathf.Clamp01((u-1)/.31f);
                    float z=u<1?b.rise*(1-u*u)+4*u*(1-u)*(.23f+.46f*k):.57f*bounce*(1-bounce);
                    var floor=source-lift*b.rise+ray*(u<1?u*(1.23f-.23f*u):1+.14f*bounce);
                    float size=scale*(.13f+.13f*k),fade=1-Ramp((u-1)/.42f);
                    float spin=(u<1?u:1+bounce*.21f)*(i%2==0?418:-544);
                    Stamp(fleckShadow,floor,size*1.7f,size*.83f,0,Color.black,fade*.45f/(1+z));
                    Stamp(chip,floor+lift*z,size*.88f,size*1.31f,seed%360+spin,
                        i==17?Tint(sky,new Color(.96f,.69f,.11f)):steel,fade);
                }
            }
        }
    }
}
