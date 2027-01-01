using System;
using HarmonyLib;
using Patriot.Walker;
using SuperDestroyer;
using UnityEngine;
using Verse;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    // Only geometry is shared by suits using the same painted pose. Compact
    // depths include the exterior stroke. A large value is nearer the camera.
    internal sealed class VaporDepth {
        internal const int Side=140;
        internal readonly short[] samples=new short[Side*Side];
        internal int version;
        internal float At(float x,float y){
            int i=(int)MathF.Floor(x),j=(int)MathF.Floor(y);
            if((uint)i>=Side||(uint)j>=Side)return -100;
            return samples[j*Side+i]/1024f;
        }
    }
    internal sealed partial class Raster {
        internal void CaptureVapor(Stride pose,ref VaporDepth map){
            if(pose.Kits[0]!=ArmWeapon.GatlingLaser&&pose.Kits[1]!=ArmWeapon.GatlingLaser){
                map=null;return;
            }
            map??=new VaporDepth();
            map.version++;
            const int n=VaporDepth.Side;
            int stride=Size/n;
            for(int row=0,k=0;row<n;row++)
            for(int col=0;col<n;col++){
                int at=(row*Size+col)*stride+stride/2*(Size+1);
                float front=depth[at];
                if(continuous[at]==0&&paint[at]==Livery.Ink&&
                    col>0&&row>0&&col<n-1&&row<n-1){
                    for(int j=at-outline*Size,b=0;b<brush.Length;b++,j+=Size){
                        int h=brush[b];
                        for(int i=j-h;i<=j+h;i++)front=MathF.Max(front,depth[i]);
                    }
                }
                map.samples[k++]=(short)MathF.Max(-32000,front*1024);
            }
        }
    }
}
namespace Patriot {
    // Release at the articulated vent. Preserve height and world position
    // independently so turning or walking cannot tow an existing cloud.
    internal sealed class VentCloud {
        internal struct Puff {
            internal Vector3 origin,velocity;
            internal int birth;
            internal float size,alpha,tilt,height,rise;
            internal bool far;
        }
        internal readonly Puff[] puffs=new Puff[24];
        internal int next,end;
        internal void Release(Vector3 position,float height,V outward,int tick,int seed,float flow,bool purge,bool far){
            ref var puff=ref puffs[next];
            next=(next+1)%puffs.Length;
            float noise=Mathf.Sin((seed%311)*.783f);
            var jet=new Vector3(outward.X,0,Stride.Depth*outward.Y+Stride.Rise*outward.Z);
            float speed=((purge?1.45f:.86f)+.13f*noise)/Mathf.Max(.25f,jet.magnitude);
            puff.birth=tick;
            puff.far=far;
            puff.origin=position;
            puff.height=height;
            puff.rise=outward.Z*speed/Stride.Unit;
            puff.velocity=jet*speed+new Vector3(.14f*noise,0,.09f*noise);
            puff.size=(purge?.85f:.52f)+.08f*noise;
            puff.alpha=flow*(purge?.80f:.46f);
            puff.tilt=Mathf.Atan2(jet.x,jet.z)+noise*.506f;
            end=tick+38;
        }
    }
    internal sealed partial class LiveDriver {
        SteamLayer[] steamLayers;
        void Steam(int hand,int tick){
            if(Input.Kind(hand)!=ArmWeapon.GatlingLaser||!Input.Working(hand))return;
            var arm=Pose.Arms[hand];
            var state=Fire.orders.Cannons[hand];
            bool purge=arm.frame.Purge>0;
            if(!purge&&(state.Drive<0||state.Sequence<17))return;
            int stride=purge?2:5;
            int phase=tick+Input.Vehicle.thingIDNumber+hand*5;
            if(phase%stride!=0)return;
            int flap=(phase/stride)%3;
            float flow=arm.Open(flap);
            if(flow<=.02f)return;
            var mount=Pose.Joints[hand+2];
            var mouth=V.Transform(new V(1.98f,-.689f+.178f*flap,2.86f),mount);
            var outward=V.TransformNormal(V.UnitX-(.58f+.17f*flap)*V.UnitY,mount);
            var cloud=Fire.arms[hand].steam??=new VentCloud();
            // Use the shoulder's side at release. Independent gun yaw or a
            // subsequent turn must not move a puff across the hull.
            var shoulder=V.TransformNormal(hand==0?V.UnitX:-V.UnitX,Pose.Joints[1]);
            bool far=Stride.Depth*shoulder.Z-Stride.Rise*shoulder.Y<-.12f;
            cloud.Release(Project(mouth),mouth.Z,outward,tick,phase,flow,purge,far);
        }
    }

    // One small transparent tile per active vent. The shared scratch buffers
    // are used only on the map thread. No GPU readback, per-particle textures
    // or map lights. The hull remains in the normal lit cutout pass.
    internal sealed class SteamLayer {
        const int N=128,Mask=72;
        static readonly Color32[] brush=Brush();
        static readonly uint[] pixels=new uint[N*N];
        readonly PostLightTile tile=new(N,N);
        VaporDepth prior;
        int last=-1,revision;
        Vector3 location;
        float step;
        internal int front,hidden,outside;
        internal void Dispose()=>tile.Dispose();
        static Color32[] Brush(){
            var type=typeof(Effects).Assembly.GetType("SuperDestroyer.EagleBlastRenderer");
            var method=type==null?null:AccessTools.Method(type,"Billow");
            var stamp=method?.CreateDelegate<Func<float,float,int,Color>>();
            var result=new Color32[Mask*Mask];
            for(int j=0;j<Mask;j++)
            for(int i=0;i<Mask;i++){
                float x=i*2f/(Mask-1)-1,y=j*2f/(Mask-1)-1;
                result[j*Mask+i]=stamp!=null?stamp(x,y,1):new Color(.72f,.72f,.72f,Mathf.Clamp01(1-x*x-y*y));
            }
            return result;
        }
        internal void Draw(VentCloud cloud,int tick,Thing hull,Vector3 center,PaintedPose frame){
            var map=frame.vapor;
            if(map==null)return;
            if(last!=tick||map!=prior||revision!=map.version){
                prior=map;revision=map.version;last=tick;
                var tint=Color.Lerp(SDMapLighting.AmbientTintFor(hull.Map),Color.white,.68f);
                Paint(cloud,tick,center,frame,tint);
            }
            if(step>0)tile.Draw(location.WithY(center.y),default,step);
        }
        void Paint(VentCloud cloud,int tick,Vector3 center,PaintedPose frame,Color tint){
            float x0=float.MaxValue,z0=float.MaxValue,x1=float.MinValue,z1=float.MinValue;
            front=hidden=outside=0;step=0;
            // Derive the tile extent from the emitted puffs in world space.
            Span<(Vector3 p,float height,float t,float size,int index)> active=stackalloc (Vector3,float,float,float,int)[24];
            int count=0;
            for(int k=0;k<cloud.puffs.Length;k++){
                int i=(cloud.next+k)%cloud.puffs.Length;
                ref readonly var puff=ref cloud.puffs[i];
                float t=(tick-puff.birth)/38f;
                if(t<0||t>=1||puff.alpha==0)continue;
                float a=t*(1.8f-.8f*t),lift=.41f*a+.65f*t*t;
                var p=puff.origin+puff.velocity*a+Vector3.forward*lift;
                float height=puff.height+puff.rise*a+lift/(Stride.Unit*Stride.Rise);
                float s=.108f+puff.size*t;
                active[count++]=(p,height,t,s,i);
                x0=Mathf.Min(x0,p.x-s);x1=Mathf.Max(x1,p.x+s);
                z0=Mathf.Min(z0,p.z-s);z1=Mathf.Max(z1,p.z+s);
            }
            if(count==0)return;
            step=Mathf.Max(.017f,Mathf.Max(x1-x0,z1-z0)/(N-4));
            location=new Vector3(Mathf.Round((x0+x1)*.5f/step)*step,0,Mathf.Round((z0+z1)*.5f/step)*step);
            var basePos=location-new Vector3(1,0,1)*((N-1)*.5f*step);
            float grid=VaporDepth.Side/frame.width;
            float left=(basePos.x-center.x-frame.offset.x)*grid+VaporDepth.Side*.5f;
            float bottom=(basePos.z-center.z-frame.offset.z)*grid+VaporDepth.Side*.5f;
            Array.Fill(pixels,0x00aaa9a9u);
            for(int k=0;k<count;k++){
                var (p,height,t,size,index)=active[k];
                ref readonly var puff=ref cloud.puffs[index];
                float angle=puff.tilt*(1-t),c=Mathf.Cos(angle),s=Mathf.Sin(angle);
                float alpha=puff.alpha*ArmRig.Ramp(t,-.02f,.123f)*(1-ArmRig.Ramp(t,.18f,1));
                if(alpha<.008f)continue;
                // Invert Stride.Screen relative to the CURRENT suit. This also
                // works on the far shoulder and when a walker crosses old steam.
                float localY=((p.z-center.z)/Stride.Unit-Stride.Rise*(height-Stride.Floor))/Stride.Depth;
                float depth=Stride.Depth*height-Stride.Rise*localY;
                float u=(p.x-basePos.x)/step,v=(p.z-basePos.z)/step;
                float span=size/step;
                int l=Mathf.Max(0,Mathf.FloorToInt(u-span)),r=Mathf.Min(N-1,Mathf.CeilToInt(u+span));
                int b=Mathf.Max(0,Mathf.FloorToInt(v-span)),h=Mathf.Min(N-1,Mathf.CeilToInt(v+span));
                float mx=Mask/(span*.92f),my=Mask/(span*1.62f);
                for(int y=b;y<=h;y++)for(int x=l;x<=r;x++){
                    int tx=(int)((c*(x-u)-s*(y-v))*mx+Mask*.5f);
                    int ty=(int)((s*(x-u)+c*(y-v))*my+Mask*.5f);
                    if((uint)tx>=Mask||(uint)ty>=Mask)continue;
                    var sample=brush[ty*Mask+tx];
                    float a=sample.a*(alpha/255f);
                    if(a<.005f)continue;
                    float px=left+x*step*grid,py=bottom+y*step*grid;
                    float surface=frame.vapor.At(px,py);
                    // Far steam can rise above the hull in depth space before
                    // clearing its painted silhouette. Cover the sample edges
                    // too, since the transparent tile is bilinearly filtered.
                    if(surface>depth+.012f||puff.far&&(surface>-20||
                        frame.vapor.At(px-.5f,py)>-20||frame.vapor.At(px+.5f,py)>-20||
                        frame.vapor.At(px,py-.5f)>-20||frame.vapor.At(px,py+.5f)>-20)){
                        hidden++;continue;
                    }
                    if(surface>-20)front++;else outside++;
                    ref uint old=ref pixels[y*N+x];
                    float opacity=a+(old>>24)*((1-a)/255f);
                    float amount=a/opacity;
                    float gray=sample.r*amount;
                    old=((uint)(opacity*255+.5f)<<24)|
                        ((uint)(gray*tint.b+((old>>16)&255)*(1-amount)+.5f)<<16)|
                        ((uint)(gray*tint.g+((old>>8)&255)*(1-amount)+.5f)<<8)|
                        (uint)(gray*tint.r+(old&255)*(1-amount)+.5f);
                }
            }
            tile.Upload(pixels);
        }
    }
}
