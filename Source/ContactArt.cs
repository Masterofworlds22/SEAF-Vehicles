using System;
using UnityEngine;
using Verse;
using Patriot.Walker;

namespace Patriot {
    static partial class AirEffects {
        internal const int LeafTicks=60,SpillTicks=480;
        // Each grayscale mask is built once, then tinted per instance with
        // the shared property block. No textures or Things per contact.
        static readonly Material leaf=Mask(64,LeafMask),bladeTip=Mask(48,BladeMask),drop=Mask(48,DropMask),
            chip=Mask(48,ChipMask),pool=Mask(128,PoolMask,2948),tracer=Mask(48,SparkMask),
            fleckShadow=Mask(32,(x,y)=>InkMask(0,Mathf.Max(0,1-x*x-y*y)),2952);
        static Material Mask(int n,Func<float,float,Color> paint,int queue=2964){
            var image=new Texture2D(n,n,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
            var data=new Color[n*n];
            for(int j=0;j<n;j++)for(int i=0;i<n;i++)
                data[i+j*n]=paint((i+.5f)*2/n-1,(j+.5f)*2/n-1);
            image.SetPixels(data);image.Apply(true,true);
            return new Material(ShaderDatabase.Transparent){mainTexture=image,color=Color.white,renderQueue=queue};
        }
        static Color InkMask(float lightness,float alpha)=>new(lightness,lightness,lightness,Mathf.Clamp01(alpha));
        static Color LeafMask(float x,float y){
            float vein=x-.19f*(1-y*y);
            float edge=.79f*(1-Mathf.Pow(Mathf.Abs(y),1.6f))-Mathf.Abs(vein);
            return InkMask(edge<.105f?.23f:Mathf.Abs(vein)<.05f?.47f:vein<0?.71f:1f,24*edge);
        }
        static Color BladeMask(float x,float y){
            float along=(y+1)*.5f;
            float u=x-.28f*Mathf.Sin(Mathf.PI*along);
            float edge=Mathf.Min(.8f*(1-along*along)-Mathf.Abs(u),1-Mathf.Abs(y));
            return InkMask((u<0?.73f:1f)*(.72f+.28f*along),19*edge);
        }
        static Color ChipMask(float x,float y){
            float edge=Mathf.Min(.89f-Mathf.Abs(x-.08f*y)-.19f*Mathf.Abs(y),.81f-Mathf.Abs(y-.15f*x));
            return InkMask(edge<.135f?.24f:y>.42f||x<-.46f?1f:x>0?.5f:.72f,21*edge);
        }
        static Color DropMask(float x,float y){
            float edge=.81f*(1+.52f*y)*(1-y*y)-x*x;
            return InkMask(edge<.21f?.54f:1,12*edge);
        }
        static Color SparkMask(float x,float y){
            float v=(y+1)*.5f;
            float edge=Mathf.Min(.82f*v-Mathf.Abs(x),.86f-x*x-y*y);
            return InkMask(1,14*edge*(.45f+.55f*v));
        }
        static Color PoolMask(float x,float y){
            float a=Mathf.Atan2(y,x);
            float radius=.39f+.096f*Mathf.Sin(3*a+.8f)+.053f*Mathf.Sin(7*a+2f)+.027f*Mathf.Sin(15*a);
            float edge=radius-Mathf.Sqrt(x*x+y*y);
            for(int i=0;i<11;i++){
                float b=i*2.4f,r=.45f+.39f*Flutter(i*17);
                float u=x-r*Mathf.Cos(b),v=y-r*Mathf.Sin(b);
                edge=Mathf.Max(edge,.027f+.064f*Flutter(i*31+2)-Mathf.Sqrt(u*u+v*v));
            }
            return InkMask(edge<.04f?.73f:1,60*edge);
        }
        static Vector3 Outward(ContactBurst b)=>new(-b.axis.z,0,b.axis.x);
        static float Spread(float u)=>u*(2-u);
        static void Flatten(ContactBurst b,int age,Color sky){
            if(age>=26)return;
            // The roots stay put. Only the tips bend out along the ground
            // from the two edges of this sole, then the pressed blades fade.
            float pressed=Spread(Mathf.Clamp01((age+.5f)/5f));
            float fade=1-Ramp((age-11f)/15f);
            var p=b.point.WithY(AltitudeLayer.MoteLow.AltitudeFor());
            var toe=b.axis;
            var across=Outward(b);
            toe.z*=Stride.Depth;
            across.z*=Stride.Depth;
            var pigment=Tint(sky,b.color);
            for(int edge=0;edge<2;edge++){
                var side=across*(edge==0?-1:1);
                int seed=unchecked(b.seed+edge*71);
                var basePoint=p+side*.34f+toe*(Flutter(seed)*.66f-.33f);
                Stamp(fleckShadow,basePoint,.42f,.68f,b.axis.AngleFlat(),Color.black,.32f*fade);
                for(int i=0;i<4;i++){
                    float k=Flutter(seed+11*i+3);
                    float along=(i-1.5f)*.14f;
                    var root=basePoint+toe*along;
                    var blade=(side*(.17f+(.26f+.075f*k)*pressed)+toe*(along*.74f+k*.09f))*b.size;
                    blade+=Vector3.forward*((1-pressed)*.25f);
                    float width=(.081f+.04f*k+.046f*pressed)*b.size;
                    Stamp(bladeTip,root+blade*.5f,width,blade.magnitude,blade.AngleFlat(),
                        pigment*(.84f+.33f*k),.92f*fade);
                }
            }
        }
        internal static void Canopy(ContactBurst b,int age,Color sky){
            if(age<0||age>=LeafTicks)return;
            if(b.kind==ContactKind.Grass){Flatten(b,age,sky);return;}
            var p=b.point.WithY(GroundLayers.Ground);
            bool tree=b.kind==ContactKind.Tree;
            var across=Outward(b);
            float strength=b.size;
            var pigment=Tint(sky,b.color);
            var bark=Tint(sky,new Color(.81f,.56f,.29f));
            if(tree&&age<28){
                float u=(age+1)/29f;
                Stamp(ash,p+b.axis*(.42f*u)+Vector3.forward*(.53f*u),1.9f*strength,1.2f*strength,b.seed%360,bark,.58f*(1-Ramp(u)));
            }
            int leaves=tree?(b.color.a==0?0:b.broken?13:6):(b.broken?6:3);
            int pieces=leaves+(tree?(b.broken?7:2):0);
            for(int i=0;i<pieces;i++){
                bool wood=i>=leaves;
                int seed=unchecked(b.seed+i*71);
                float k=Flutter(seed),j=Flutter(seed+5);
                float time=wood?17+15*j:tree?37+22*j:21+17*j;
                float t=(age+.65f)/time;
                if(t>=1)continue;
                float travel=Spread(t);
                float angle=i*2.4f+k*.8f;
                float radius=(tree?1.34f+.95f*k:.63f+.9f*k)*strength;
                var ray=b.axis*(.53f+.92f*Mathf.Cos(angle))+across*(1.12f*Mathf.Sin(angle));
                var floor=p+ray*(radius*travel);
                float lift=4*t*(1-t);
                float flutter=Mathf.Sin(t*10+angle);
                float rise=wood?.52f+.76f*j:tree?1.24f+1.22f*j:.49f+.65f*j;
                var at=floor+Vector3.forward*(rise*strength*lift+(tree&&!wood?.87f*(1-t):0));
                if(!wood)at+=across*(.24f*flutter*lift);
                float length=(wood?.51f:tree?.47f:.35f)*(.63f+.58f*Flutter(seed+61))*strength;
                float width=length*(wood?.36f:.50f+.19f*flutter);
                float roll=seed%360+(wood?490:274)*t*(k>.5f?1:-1)+flutter*21;
                var paint=wood?bark*(.74f+.57f*k):pigment*(.72f+.61f*k);
                float fade=1-Ramp((t-.69f)/.31f);
                if(tree&&i%3==0)Stamp(fleckShadow,floor,length*1.24f,length*.63f,roll,Color.black,.30f*fade);
                Stamp(wood?chip:leaf,at,width,length,roll,paint,fade);
            }
        }
        internal static void Splash(ContactBurst b,int age,Color sky){
            if(age<0||age>=SpillTicks)return;
            var p=b.point.WithY(GroundLayers.Ground);
            var side=Outward(b);
            bool oil=b.kind==ContactKind.Oil;
            var color=Tint(sky,b.color);
            float w=b.size;
            float settled=1-Ramp((age-SpillTicks+96)/96f);
            float spread=.38f+.62f*Spread(Mathf.Min(1,(age+1)/13f));
            float angle=b.axis.AngleFlat()+90;
            // Place residue just above ordinary filth, below items, corpses
            // and prone pawns. Airborne fragments pass behind the walker.
            var floor=p.WithY(AltitudeLayer.Filth.AltitudeFor()+.006f);
            float opacity=(oil?.87f:.91f*b.color.a)*settled;
            Stamp(pool,floor,2.18f*w*spread,1.48f*w*spread,b.seed%360,color,opacity);
            for(int i=0;i<2;i++){
                float k=Flutter(b.seed+187*i);
                var q=floor+side*((i==0?-1:1)*w*(.85f+.53f*k)*spread)+b.axis*(.78f*Flutter(b.seed+i*43+4)-.5f);
                Stamp(pool,q,(.74f+.62f*k)*w*spread,(.26f+.38f*k)*w*spread,angle+44*k-22,color,opacity*.92f);
            }
            if(age>36)return;
            for(int i=0;i<15;i++){
                int seed=unchecked(b.seed+i*43);
                float k=Flutter(seed),r=Flutter(seed+6);
                float u=(age+.7f)/(11f+15f*r);
                if(u>=1)continue;
                var dir=side*((i%2==0?-1:1)*(1.07f+1.28f*k))+b.axis*(2.25f*Flutter(seed+14)-1.32f);
                var pos=p+dir*(w*Spread(u))+Vector3.forward*((.42f+.99f*r)*4*u*(1-u)*w);
                float radius=w*(.08f+.112f*Flutter(seed+19));
                var tangent=dir*(2-2*u)+Vector3.forward*((.42f+.99f*r)*4*(1-2*u));
                float fade=1-Ramp((u-.64f)/.36f);
                var ink=color*(.85f+.34f*k);
                Stamp(drop,pos,radius,radius*(1.1f+1.86f*(1-u)),tangent.AngleFlat(),ink,fade);
            }
            if(oil)MetalSpray(b,p,side,age,sky);
        }
        static void MetalSpray(ContactBurst b,Vector3 p,Vector3 side,int age,Color sky){
            float w=b.size;
            var steel=Tint(sky,new Color(.84f,.90f,.96f));
            // Sparks travel along the derivative of the same arcs used by
            // the chips. They do not create fires, projectile hits or light sources.
            for(int i=0;i<16;i++){
                bool spark=i<10;
                int seed=unchecked(b.seed+i*29);
                float k=Flutter(seed+76),r=Flutter(seed+2);
                float u=(age+.8f)/(spark?10+9*k:17+18*k);
                if(u>=1)continue;
                var ray=side*((i%2==0?-1:1)*(1.20f+r*1.18f))+b.axis*(2.72f*Flutter(seed+4)-1.64f);
                float rise=.49f+1.2f*k,fade=1-Ramp((u-.56f)/.44f);
                var floor=p+ray*(w*Spread(u));
                var pos=floor+Vector3.forward*(4*u*(1-u)*w*rise);
                if(spark){
                    float yaw=(ray*(2-2*u)+Vector3.forward*(4*(1-2*u)*rise)).AngleFlat();
                    float length=(.59f+.49f*r)*w*(1-.8f*u);
                    Stamp(tracer,pos,.107f,length,yaw,new Color(1,.47f,.06f),fade);
                    Stamp(tracer,pos,.044f,length*.85f,yaw,new Color(1,.98f,.70f),fade);
                }else{
                    float size=(.17f+.11f*k)*w;
                    Stamp(fleckShadow,floor,size*1.4f,size*.72f,0,Color.black,.41f*fade);
                    Stamp(chip,pos,size*.72f,size*1.28f,seed%360+u*(r<.5f?421:-428),steel,fade);
                }
            }
        }
    }
}
