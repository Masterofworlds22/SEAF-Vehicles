using System;
using HarmonyLib;
using RimWorld;
using Patriot.Walker;
using SuperDestroyer;
using UnityEngine;
using Verse;

namespace Patriot {
    // Use the pinned Super Destroyer renderer. Borrow the Hellpod
    // textures without changing the shared materials or creating a pod.
    static partial class AirEffects {
        static readonly Material wake,bow,light,ash,gas,fire,glow,grit,smoke;
        static readonly Material wash,slab,shock,coal;
        static readonly MaterialPropertyBlock properties=new();
        static readonly DrawBatch lights=new();
        // Invoke the type initializer once on the map thread at load. This
        // keeps mask creation out of the first visible flight or foot plant.
        internal static void Prepare(){}
        static AirEffects(){
            Type type=typeof(Effects).Assembly.GetType("SuperDestroyer.EagleBlastRenderer",true);
            AccessTools.Method(type,"PreparePod").CreateDelegate<Action>()();
            Material M(string field)=>(Material)AccessTools.Field(type,field).GetValue(null)??throw new MissingFieldException(field);
            wake=M("podWake");bow=M("podBow");light=M("podLight");
            ash=M("ash");gas=M("podGas");fire=M("flame");glow=M("glow");grit=M("grit");smoke=M("smoke");
            slab=M("slab");shock=M("shock");coal=M("fire");
            int hull=ShipPresentation.HullRenderQueue;
            wash=new Material(wake){renderQueue=hull-8};
        }
        static void Stamp(Material m,Vector3 p,float w,float h,float angle,Color tint,float alpha){
            if(alpha<.008f||w<=.003f||h<=.003f)return;
            var transform=Matrix4x4.TRS(p,Quaternion.AngleAxis(angle,Vector3.up),new Vector3(w,1,h));
            if(ReferenceEquals(m,glow)||ReferenceEquals(m,light)){
                lights.DrawMesh(MeshPool.plane10,transform,m,0,new Color(tint.r*alpha,tint.g*alpha,tint.b*alpha,1),true);
                return;
            }
            tint.a=Mathf.Clamp01(alpha);properties.Clear();properties.SetColor("_Color",tint);
            Graphics.DrawMesh(MeshPool.plane10,transform,m,0,null,0,properties);
        }
        static readonly Color ember=new(1,.25f,.024f),gold=new(1,.65f,.17f);
        static float Ramp(float v)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(v));
        // Match the Gatling Sentry's seven wisps and 51-tick rise. Use the
        // same smoke material on the far side of the articulated cutout.
        internal const int VentTicks=6*4+51;
        internal static void RotaryVent(Gunnery fire,int age,Thing vehicle){
            if((uint)age>=VentTicks)return;
            var cell=fire.ventOrigin.ToIntVec3();
            if(!cell.InBounds(vehicle.Map)||cell.Fogged(vehicle.Map))return;
            var anchor=fire.ventOrigin.WithY(GroundLayers.Ground);
            int seed=vehicle.thingIDNumber;
            float side=Flutter(seed+8)<.5f?-1f:1f;
            var tint=new Color(.78f,.81f,.84f)*Color.Lerp(SDMapLighting.AmbientTintFor(vehicle.Map),Color.white,.44f);
            for(int i=0;i<7;i++){
                float t=(age-i*4)/51f;
                if(t<0||t>=1)continue;
                float drift=side*(t*.32f+.095f*Mathf.Sin(t*9+i*.41f))*t;
                var p=anchor+new Vector3(drift,0,(.93f+.25f*Flutter(seed+i))*t+.025f);
                float radius=.125f+.51f*t;
                float opacity=(.24f+.32f*fire.ventHeat)*Ramp(t*7)*(1-Ramp((t-.23f)/.77f));
                Stamp(smoke,p,radius*.84f,radius*1.90f,side*18*Mathf.Cos(8*t+i*.37f),tint,opacity);
            }
        }
        // The flame starts fading halfway through the saved 144-tick arc.
        // No atmospheric sheets are submitted after tick 90.
        internal static float Reentry(Vector3 p,Vector3 forward,float age,float size,float visibility){
            float mid=PatriotCall.Descent*.5f;
            float change=Ramp((age-mid)/18);
            float intensity=visibility*Ramp(age/10f)*(1-change);
            if(intensity<.001f)return 0;
            float yaw=forward.AngleFlat();
            // Lift only the camera-facing sheets above the cutout's depth.
            var face=p+Vector3.up*.027f;
            float trail=size*(1.65f+4.7f*Ramp(age/28f))*(1-.36f*change);
            float pulse=.92f+.08f*Mathf.Sin(age*1.121f);
            try{
                Stamp(wake,p+forward*(size*.73f-trail*.44f),size*4.92f,trail,yaw,Color.white,intensity*.93f);
                Stamp(wash,face-forward*(size*.08f),size*4.14f,size*4.9f,yaw,Color.white,intensity*.68f);
                Stamp(bow,face+forward*(size*.44f),size*4.46f,size*3.76f,yaw,Color.white,intensity);
                Stamp(light,face-forward*(trail*.48f),size*4.8f,trail*1.12f,yaw,ember,.46f*intensity);
                Stamp(light,face,size*6.6f,size*6.9f,yaw,ember,.45f*intensity);
                Stamp(light,face+forward*(size*1.53f),size*3.57f,size*1.53f,yaw,gold,1.49f*intensity*pulse);
                for(int i=0;i<5;i++){
                    float u=(age*.051f+i*.2f)%1f;
                    float shift=Mathf.Sin(7*i+age*.09f);
                    var drift=new Vector3(forward.z,0,-forward.x)*(size*shift*(.5f+u));
                    Stamp(gas,p-forward*(trail*u)+drift,size*(.74f+u),size*(.91f+u),yaw+i*111,
                        new Color(.62f,.44f,.37f),.40f*(1-u)*intensity);
                }
            }finally{lights.Flush();}
            return intensity;
        }
    }
}
