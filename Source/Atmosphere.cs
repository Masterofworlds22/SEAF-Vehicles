using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using SuperDestroyer;
using UnityEngine;
using Verse;

namespace Patriot {
    static partial class Scene {
        readonly struct StepMark {
            internal readonly int tick,seed;
            internal readonly Vector3 position;
            internal readonly float angle,level,side;
            internal readonly string surface;
            internal StepMark(Vector3 p,float yaw,float side,float level,string material,int id){
                tick=Now;position=p;angle=yaw;this.side=side;this.level=level;surface=material;
                seed=unchecked(tick*167+id*3221+(side<0?17:0));
            }
        }
        readonly struct Wake {
            internal readonly int tick,seed;
            internal readonly Vector3 a,b;
            internal Wake(Vector3 from,Vector3 to,int id){a=from;b=to;tick=Now;seed=unchecked(id*719+Now*17);}
        }
        static readonly Queue<StepMark> footprints=new(24);
        static readonly Queue<Wake> trails=new(64);
        static void ResetDust(){footprints.Clear();trails.Clear();ClearBreaches();ClearContactEffects();}
        static void ExpireDust(){
            ExpireBreaches();
            ExpireContactEffects();
            while(footprints.Count>0&&Now-footprints.Peek().tick>=30)footprints.Dequeue();
            while(trails.Count>0&&Now-trails.Peek().tick>=35)trails.Dequeue();
        }
        static void RegisterStep(Vector3 p,float yaw,float side,float level,string material,int id){
            var cell=p.ToIntVec3();
            if(cell.GetTerrain(Map)==TerrainDefOf.Space||cell.Fogged(Map))return;
            if(footprints.Count>=512)footprints.Dequeue();
            footprints.Enqueue(new StepMark(p,yaw,side,level,material,id));
        }
        static void RecordWake(Shot shot){
            Vector3 a=shot.tail.Yto0(),b=shot.point.Yto0();
            if((a-b).sqrMagnitude is <.0001f or >16f||!a.InBounds(Map)||!b.InBounds(Map))return;
            if(trails.Count>=2048)trails.Dequeue();
            trails.Enqueue(new Wake(a,b,shot.actor.thingIDNumber));
        }
        static class RocketHits {
            internal static readonly Func<Map,IntVec3,int,Vector3,bool,bool> Record=
                AccessTools.Method(typeof(MapComponent_SDRocketEffects),"Impact").CreateDelegate<Func<Map,IntVec3,int,Vector3,bool,bool>>();
        }
        static void RocketContact(Shot shot,IntVec3 p){
            // SD holds only the presentation record. The native projectile
            // is solely responsible for the explosion and damage.
            RocketHits.Record(Map,p,shot.actor.thingIDNumber,(shot.dest-shot.ground).Yto0().normalized,false);
        }
        static void Wind(CellRect view,Color sky){
            DrawBreaches(view,sky);
            foreach(var p in footprints){
                var cell=p.position.ToIntVec3();
                if(!view.Contains(cell)||cell.Fogged(Map))continue;
                AirEffects.Step(p.position,p.angle,p.side,p.level,p.surface,p.seed,Now-p.tick,sky);
            }
            DrawContactEffects(view,sky);
            foreach(var f in trails){
                if(!view.Contains(f.b.ToIntVec3())||f.b.ToIntVec3().Fogged(Map)||f.a.ToIntVec3().Fogged(Map))continue;
                AirEffects.Wake(f.a,f.b,f.seed,Now-f.tick,sky);
            }
        }
    }
    static partial class AirEffects {
        // Do not consume a gameplay random number for cosmetic drift.
        static float Flutter(int seed)=>Mathf.Repeat(.5f+.5f*Mathf.Sin((seed%8179)*1.713f),1f);
        static Color Tint(Color sky,Color pigment)=>pigment*Color.Lerp(sky,Color.white,.35f);
        internal static void Step(Vector3 p,float yaw,float sign,float level,string material,int seed,int age,Color sky){
            var color=material switch{
                "Earth"=>new Color(.71f,.56f,.39f),"Sand"=>new Color(.89f,.75f,.51f),"Gravel"=>new Color(.62f,.54f,.44f),
                "Mud"=>new Color(.41f,.305f,.22f),"Water"=>new Color(.75f,.9f,1f),"Snow" or "Ice"=>new Color(.90f,.95f,1f),
                "Soft"=>new Color(.68f,.65f,.59f),_=>new Color(.665f,.643f,.60f)};
            bool wet=material is "Water" or "Mud";
            float strength=level*(material switch{"Paving" or "Ice"=>.81f,"Metal" or "Soft"=>.26f,"Sand" or "Snow"=>1.19f,_=>1});
            float t=age/30f,fade=(1-Ramp(t))*strength,expansion=1-(1-t)*(1-t)*(1-t);
            if(fade<.04f)return;
            color=Tint(sky,color);
            float a=yaw*Mathf.Deg2Rad;
            var toe=new Vector3(Mathf.Sin(a),0,.7431f*Mathf.Cos(a));
            var edge=new Vector3(Mathf.Cos(a),0,-.7431f*Mathf.Sin(a))*sign;
            var ankle=p.WithY(GroundLayers.Ground)-toe*.094f;
            // Dirt displaces from the two outside corners and the heel. A
            // pivot throws a smaller fan than a planted travelling stride.
            for(int i=0;i<3;i++){
                float k=Flutter(seed+i*11);
                var ray=i==2?-toe*.68f-edge*.42f:edge*.70f+toe*(i==0?.5f:-.56f);
                var center=ankle+ray*(.51f+expansion*(.29f+.28f*k)*level);
                center+=Vector3.forward*(wet?.29f*4*t*(1-t):t*.21f);
                float size=(.345f+.67f*expansion)*(.81f+k*.38f);
                Stamp(i==1?ash:smoke,center,size,size*.82f,yaw+113*i+17*t,color,(wet?.7f:.62f)*fade);
                if(age>=14||material is "Metal" or "Soft")continue;
                float u=(age+1f)/15;
                var bit=center+ray*(u*.34f)+Vector3.forward*(.61f*u*(1-u));
                float r=(wet?.073f:.054f)*(.72f+k*.64f);
                Stamp(grit,bit,r,r*1.22f,yaw+145*i+141*u,wet?color:color*.68f,fade*(1-u));
            }
        }
        internal static void Wake(Vector3 a,Vector3 b,int seed,int age,Color sky){
            float u=age/35f,fade=1-Ramp(u);
            var d=b-a;
            float angle=d.AngleFlat();
            var p=((a+b)*.5f).WithY(Effects.SignalDrawAltitude);
            p+=new Vector3(.27f*(Flutter(seed)-.5f),0,.16f+.29f*Flutter(seed+1))*u;
            float size=(.215f+.81f*u)*(.91f+.21f*Flutter(seed+2));
            var mist=Color.Lerp(sky,Color.white,.29f+.71f*Mathf.Exp(-age*.54f));
            float n=d.magnitude;
            Stamp(ash,p,size,1.92f*n+.43f*u,angle,mist,.77f*fade);
            Stamp(smoke,p,size*.57f,1.95f*n,angle,mist,.57f*fade*fade);
        }
        internal static void Exhaust(Vector3 p,Vector3 dir,int age,int serial){
            if(dir.sqrMagnitude<.5f)return;
            float jet=.93f+.32f*Flutter(serial*37+age),yaw=dir.AngleFlat();
            p=p.WithY(Effects.SignalDrawAltitude);
            try{
                Stamp(fire,p-dir*(jet*.45f),.267f,jet,yaw,Color.white,.98f);
                Stamp(glow,p-dir*.34f,1.1f,2.33f,yaw,ember,1.4f);
                Stamp(glow,p-dir*.302f,.31f,1.59f,yaw,gold,2.45f);
                Stamp(glow,p-dir*.19f,.156f,1.14f,yaw,Color.white,2.12f);
            }finally{lights.Flush();}
        }
        internal static void BackBlast(Vector3 p,Vector3 axis,int age,int serial,Color sky){
            p=p.WithY(Effects.SignalDrawAltitude);
            float t=age/24f,e=1-(1-t)*(1-t)*(1-t),yaw=axis.AngleFlat();
            float flash=1-Ramp(age/6f);
            var side=new Vector3(axis.z,0,-axis.x);
            var dust=Tint(sky,new Color(.76f,.73f,.69f));
            for(int i=0;i<4;i++){
                var k=Flutter(serial*63+i);
                var center=p-axis*(.13f+e*(.91f+i*.32f))+side*((k-.5f)*(.23f+e*.68f))+Vector3.forward*(.37f*t);
                float w=.36f+e*(.68f+k*.54f);
                Stamp(i<2?ash:gas,center,w,w*1.38f,yaw+i*97+t*32,dust,.58f*(1-Ramp(t)));
            }
            if(flash<.01f)return;
            try{
                Stamp(fire,p-axis*.59f,.74f,1.38f,yaw,Color.white,.94f*flash);
                Stamp(glow,p-axis*.42f,1.8f,2.78f,yaw,ember,1.26f*flash);
                Stamp(glow,p-axis*.32f,.57f,1.95f,yaw,gold,2.56f*flash);
                Stamp(glow,p-axis*.22f,.31f,1.08f,yaw,Color.white,1.74f*flash);
            }finally{lights.Flush();}
        }
    }
}
