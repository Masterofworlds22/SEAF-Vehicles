using SuperDestroyer;
using UnityEngine;
using Verse;

namespace Patriot {
    static partial class AirEffects {
        // Deterministic samples keep the same rolls of flame and ballistic
        // fragments across pauses, zoom changes and saves. Never consume Rand.
        static float Grain(int seed){
            uint x=unchecked((uint)seed);
            x^=x>>16;x=unchecked(x*0x7feb352du);x^=x>>15;x=unchecked(x*0x846ca68bu);x^=x>>16;
            return (x&65535)/65535f;
        }
        static Vector3 Radial(float a)=>new(Mathf.Cos(a),0,Mathf.Sin(a));
        static float Swell(float x)=>1-Mathf.Exp(-Mathf.Max(0,x));
        static readonly Color incandescence=new(1f,.87f,.60f),cinder=new(.28f,.235f,.215f);
        internal static void Hellbomb(Vector3 origin,float age,int seed,float radius){
            if(age<0||age>=PatriotFuse.Aftermath)return;
            var p=origin.WithY(Effects.SignalDrawAltitude+.002f);
            float bloom=1-Ramp(age/19f),burn=1-Ramp((age-8)/65f);
            try{
                if(age<116){
                    // The light precedes the pressure front, followed by a
                    // ragged collar of dust entrained by the ground wave.
                    float front=2.27f*radius*(.06f+.94f*Swell(age*.088f));
                    Stamp(shock,p,front,front*.96f,0,incandescence,.93f*(1-Ramp((age-14)/28f)));
                    Stamp(glow,p,6*radius,5*radius,0,incandescence,.92f*bloom);
                    Stamp(glow,p,3.9f*radius,1.3f,0,Color.white,1.5f*bloom);
                    Stamp(glow,p,2.7f*radius,2.5f*radius,0,gold,.54f*burn);
                    for(int i=0;i<48;i++){
                        int k=unchecked(seed+97*i);
                        float u=Grain(k+1),t=age-3-6*Grain(k+2);
                        if(t<0)continue;
                        float expansion=Swell(t*.058f);
                        var dir=Radial((i+.42f*Grain(k+3))*.1309f);
                        var at=p+dir*(radius*(.71f+u*.21f)*expansion);
                        float size=(2f+5*expansion+.011f*t)*(.68f+.45f*Grain(k+4));
                        float density=Ramp(t/9)*(1-Ramp((t-19)/(50+34*u)));
                        var tint=Color.Lerp(new Color(.48f,.42f,.35f),incandescence,.62f*burn);
                        Stamp(ash,at,size,size*.58f,dir.AngleFlat()+88,tint,density*.70f);
                        if(i%3==0)Stamp(ash,at-dir*2,size*.56f,size*1.38f,dir.AngleFlat(),tint*.8f,density*.48f);
                    }
                }
                // A turbulent, rising stem draws hot dust into the crown.
                float rise=Swell(age*.024f),spread=Swell(age*.048f);
                var lift=new Vector3(age*.017f,0,15f*rise+age*.023f);
                for(int i=0;i<16;i++){
                    int k=unchecked(seed+i*431);
                    float f=(i+.4f)/16,phase=Grain(k)*6.28f+age*.021f;
                    float size=(3.2f+4.7f*Grain(k+1)+f*f*3)*spread;
                    var at=p+lift*f+Radial(phase)*(1.85f*rise);
                    float opacity=1-Ramp((age-76-35*f)/139);
                    Stamp(smoke,at,size*(.85f-f*.19f),size*1.35f,phase*57,cinder,opacity*.92f);
                    Stamp(coal,at,size*.72f,size*1.1f,phase*57,incandescence,burn*.74f);
                }
                var top=p+lift;
                for(int i=0;i<34;i++){
                    int k=unchecked(seed+253*i);
                    float u=Grain(k+4),v=Grain(k+7);
                    float turn=age*.026f+u*6.28f;
                    var dir=Radial(i*2.39996f+.24f*u);
                    float belt=i<23?1f:.43f;
                    var roll=dir*(belt*(8.2f+age*.019f+Mathf.Sin(turn)*1.15f)*spread);
                    roll.z=roll.z*.45f+(i<23?0:2.95f)*rise+Mathf.Cos(turn)*1.35f;
                    var at=top+roll;
                    float size=(6+5.6f*v+age*.014f)*spread;
                    float opacity=1-Ramp((age-108-27*u)/(98+36*v));
                    var shade=Color.Lerp(cinder,new Color(.68f,.615f,.53f),Mathf.Clamp01(.31f+.033f*roll.z+.4f*u));
                    float heat=1-Ramp((age-22-29*u)/(39+42*v));
                    float spin=360*v+age*(u-.5f)*1.75f;
                    Stamp(smoke,at,size*1.27f,size,spin,shade,opacity*.89f);
                    Stamp(coal,at,size*1.13f,size*.93f,spin,Color.white,heat*.86f);
                    Stamp(fire,at-Vector3.forward*(1.6f*rise),size*.96f,size*.9f,spin+25,Color.white,heat*heat);
                }
                Stamp(glow,top,38*spread,24*spread,0,ember,burn*.71f);
                if(age>106)return;
                for(int i=0;i<38;i++){
                    int k=unchecked(seed+i*811);
                    float u=Grain(k+1),life=52+52*Grain(k+2),f=age/life;
                    if(f>1)continue;
                    var velocity=Radial(i*2.4f+Grain(k))*(5+16*u);
                    var at=p+velocity*f+Vector3.forward*((22+35*Grain(k+4))*f*(1-f));
                    float size=.14f+u*.42f;
                    Stamp(slab,at,size,size*1.34f,age*7+i,cinder,1-Ramp((f-.78f)*5));
                    Stamp(glow,at,2*size,3*size,0,gold,1.2f*(1-f));
                }
            }finally{lights.Flush();}
        }
    }
}
