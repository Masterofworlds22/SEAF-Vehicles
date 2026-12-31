using System;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;
using Q=System.Numerics.Quaternion;

namespace Patriot.Walker {
    internal enum CabMotion { Stand, Park, Rise, Lower, Land, Drop }
    // Ground-relative mechanical offsets. A pose is solved on the same two
    // leg chains as walking. The toes never translate with the cabin.
    internal readonly struct CabPose {
        internal readonly float Height,Forward,Pitch,Bend,Doors;
        internal CabPose(float height,float forward,float pitch,float bend,float doors){
            Height=height;Forward=forward;Pitch=pitch;Bend=bend;Doors=doors;
        }
        internal static CabPose Mix(CabPose a,CabPose b,float t){
            float L(float x,float y)=>x+(y-x)*t;
            return new CabPose(L(a.Height,b.Height),L(a.Forward,b.Forward),L(a.Pitch,b.Pitch),L(a.Bend,b.Bend),L(a.Doors,b.Doors));
        }
        internal static readonly CabPose Parked=new(-.356f,.35f,-16.2f,-15f,1);
        internal static readonly CabPose Dropping=new(.072f,.16f,4f,-1.5f,0);
        // The enter recording rises for 0.8 seconds, overshoots briefly, then
        // takes a second smaller load before the hydraulics lock out.
        static readonly (int tick,CabPose pose)[] rise={
            (0,Parked),(7,new(-.324f,.35f,-15,-15,1)),(24,new(-.094f,.325f,-7,-7,1)),
            (36,new(.065f,.26f,-2.2f,-4,.86f)),(47,new(.128f,.15f,.5f,-2,.58f)),
            (58,new(-.021f,.092f,-1.3f,-2,.22f)),(66,new(-.011f,.05f,-.5f,-2,0)),
            (77,new(.058f,.023f,.7f,-1,0)),(88,new(-.006f,0,-.15f,0,0)),(119,default)};
        static readonly (int tick,CabPose pose)[] lower={
            (0,default),(11,new(.062f,.10f,.8f,-2,.05f)),(24,new(.14f,.242f,1.8f,-3,.53f)),
            (32,new(.12f,.32f,-1.7f,-5,.81f)),(42,new(-.057f,.39f,-10,-11,.96f)),
            (53,new(-.365f,.375f,-16.3f,-15,1)),(66,new(-.334f,.333f,-15.7f,-15,1)),(80,Parked)};
        static readonly (int tick,CabPose pose)[] land={
            (0,Dropping),(8,new(-.156f,.274f,.3f,-6,0)),(17,new(-.372f,.32f,-4,-15,.02f)),
            (27,new(-.182f,.325f,-6,-11,.30f)),(41,new(-.255f,.354f,-11,-14,.78f)),
            (53,new(-.357f,.352f,-16,-15,1)),(58,Parked)};
        internal static int Duration(CabMotion m)=>m==CabMotion.Rise?119:m==CabMotion.Lower?80:m==CabMotion.Land?58:0;
        internal static CabPose At(CabMotion mode,int tick){
            if(mode==CabMotion.Stand)return default;
            if(mode==CabMotion.Park)return Parked;
            if(mode==CabMotion.Drop)return Dropping;
            var keys=mode==CabMotion.Rise?rise:mode==CabMotion.Lower?lower:land;
            // Shape-preserving Hermite interpolation avoids a stop at each key.
            for(int i=1;i<keys.Length;i++){
                if(tick>keys[i].tick)continue;
                var a=keys[i-1];var b=keys[i];int dt=b.tick-a.tick;
                float u=Math.Clamp((tick-a.tick)/(float)dt,0f,1f);
                float Channel(Func<CabPose,float> get){
                    float S(int j){
                        if(j<=0||j>=keys.Length-1)return 0;
                        var l=keys[j-1];var m=keys[j];var r=keys[j+1];
                        float x=(get(m.pose)-get(l.pose))/(m.tick-l.tick);
                        float y=(get(r.pose)-get(m.pose))/(r.tick-m.tick);
                        return x*y<=0?0:2*x*y/(x+y);
                    }
                    return get(a.pose)+(get(b.pose)-get(a.pose))*u*u*(3-2*u)+dt*u*(1-u)*((1-u)*S(i-1)-u*S(i));
                }
                return new CabPose(Channel(x=>x.Height),Channel(x=>x.Forward),Channel(x=>x.Pitch),Channel(x=>x.Bend),Channel(x=>x.Doors));
            }
            return keys[^1].pose;
        }
    }
    internal sealed partial class Stride {
        public CabPose Cabin;
        void Doors(){
            float t=Cabin.Doors;
            Joints[Access.Lid]=Access.Open(t)*Joints[1];
            for(int i=0;i<2;i++){
                var axis=rig.Hinges[i];
                float angle=i==0?-113.2f:93.7f;
                Joints[26+i]=t<=0?Joints[1]:Pivoted(axis,axis,Q.CreateFromAxisAngle(V.UnitX,angle*t*Rad))*Joints[1];
            }
        }
    }
}
