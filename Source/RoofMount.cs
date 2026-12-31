using System;
using static System.MathF;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Patriot.Walker {
    internal enum RoofKit:byte { Empty,MachineGun,Laser,Flamer }
    // Model metres. The left rail falls towards the nose. Sink the edge
    // of the shoe into that slope, keeping the swivel level above it.
    internal static class RoofMount {
        internal const int Ring=31,Head=32;
        internal const float PivotHeight=4.110f,FootRadius=.110f,PostRadius=.070f;
        internal const float FootBottom=3.705f-PivotHeight,FootTop=3.790f-PivotHeight;
        internal static readonly V Axis=new(-.790f,-.230f,PivotHeight);
        internal static readonly V Tip=Axis+.582f*V.UnitY;
        internal const float EmitterLength=.559f,NozzleLength=.536f;
        internal static readonly V Nozzle=Axis+NozzleLength*V.UnitY;
        internal static readonly V LensCenter=Axis+EmitterLength*V.UnitY;
        internal const byte First=74,Foot=74,Race=75,Support=76,Housing=77,
            Cover=78,Box=79,Jack=80,Tube=81,Band=82,End=83,Port=84,
            Cheek=85,Pin=86,Cell=87,Cable=88,Sink=89,Optic=90,Rim=91,Lens=92,Manifold=93,Reservoir=94,Collar=95,Line=96,Shroud=97,Spout=98,Pilot=99;
        static uint RGB(uint rgb)=>0xff000000u|((rgb&255u)<<16)|(rgb&0xff00u)|(rgb>>16);
        internal static uint Paint(V p,byte detail,out byte part){
            p-=Axis;
            // Group tiny pieces on the same side of an ink boundary.
            // A full-width stroke consumes the light stripe on a small bore.
            // Ink the foot against the roof. Keep the saddle and pin in the
            // receiver silhouette so a stroke never cuts across the joint.
            part=detail<=Race?Foot:detail is >=Tube and <=Port or >=Optic?Tube:detail==Sink?Sink:Housing;
            if(detail>=Manifold)part=detail==Reservoir||detail==Collar?Reservoir:detail==Manifold?Housing:Tube;
            switch(detail){
                case Manifold:return RGB(p.Y<-.150f?0xdf4033u:p.Y<-.078f?0x42484eu:0x2b3036u);
                case Reservoir:
                    if(p.Z>.056f&&p.X<.148f)return RGB(0xff6752);
                    return RGB(p.Z<-.021f?0x89272bu:0xcf3529u);
                case Collar:return RGB(p.Z>.050f?0x696868u:0x36343au);
                case Line:return RGB(0xe45437);
                case Shroud:
                    if((Abs(p.Y-.272f)<.014f||Abs(p.Y-.329f)<.014f||Abs(p.Y-.386f)<.014f)
                        &&(p.Z>.030f&&Abs(p.X)<.055f||Abs(p.X)>.061f&&Abs(p.Z)<.028f))
                        return RGB(0x2c333au);
                    return RGB(p.Z>.044f?0xdadbd5u:p.Z>-.022f?0xaab0b0u:0x67707au);
                case Spout:return RGB(p.Z>.033f?0x555a60u:0x282c31u);
                case Pilot:return RGB(0xec9c39);
                case Cell:return RGB(p.Z>.070f?0x535a61u:0x30363du);
                case Cable:return RGB(0xf77a29);
                case Sink:
                    if(p.Z>.081f){
                        if(p.X>-.018f&&p.X<.068f&&(Abs(p.Y-.329f)<.013f||Abs(p.Y-.376f)<.013f||Abs(p.Y-.423f)<.013f))
                            return RGB(0x44312a);
                        if(p.X<-.034f&&p.X>-.071f&&p.Y>.112f&&p.Y<.407f)return RGB(0xffef94);
                        if(p.X>.012f&&p.X<.046f&&p.Y>.118f&&p.Y<.282f)return RGB(0xba720b);
                        return RGB(0xffcc32);
                    }
                    if(p.Y>.122f&&p.Y<.400f&&p.Z>-.028f&&p.Z<.004f)return RGB(0x955016);
                    return RGB(p.Z<-.061f?0xb5730au:0xeaa724u);
                case Optic:return RGB(p.Z>.037f?0x555a62u:0x2a2d33u);
                case Rim:return RGB(p.Y>.558f?0x15191eu:p.Z>.015f?0xffcd38u:0xca7907u);
                case Lens:return RGB(0xffe583);
                case Foot:return RGB(p.Z>FootTop-.003f?0x777d83u:0x353940u);
                case Race:return RGB(0x343941);
                case Support:return RGB(p.Z>-.116f?0x535a61u:0x434952u);
                case Cheek:return RGB(p.Z>-.094f?0x646c74u:0x495058u);
                case Pin:return RGB(p.X<-.108f?0xabb1b3u:0x32363bu);
                case Housing:return RGB(p.Z>.065f?0x888b8fu:0x484c52u);
                case Cover:return RGB(p.Y<-.164f?0xffc42au:p.Y<-.090f?0x85898du:0x343941u);
                case Box:
                    if(p.Z<.061f)return RGB(p.Z<-.079f?0x444941u:0x66695eu);
                    return RGB(p.Y<-.083f?0xffc62eu:0x939587u);
                case Jack:return RGB(p.Y>-.034f&&p.Y<-.009f||p.Y>.017f&&p.Y<.039f?0x493926u:0xffc44du);
                case Tube:return RGB(p.Z>-.002f?0xbabfc0u:0x737d82u);
                case Band:return RGB(p.Z>.022f?0x747d87u:0x333940u);
                case End:return RGB(0x666c72);
                case Port:return Livery.Ink;
            }
            return Livery.Ink;
        }
    }
    internal sealed partial class Stride {
        V podBack,podUp;
        internal RoofKit Roof{get;private set;}
        internal bool RoofInstalled=>Roof!=RoofKit.Empty;
        internal V RoofSeat=>V.Transform(RoofMount.Axis,Joints[1]);
        internal V RoofAxis=>V.Transform(RoofMount.Axis,Joints[RoofMount.Ring]);
        internal V RoofTip=>V.Transform(Roof==RoofKit.Laser?RoofMount.LensCenter:Roof==RoofKit.Flamer?RoofMount.Nozzle:RoofMount.Tip,Joints[RoofMount.Head]);
        internal V RoofBore=>V.TransformNormal(V.UnitY,Joints[RoofMount.Head]);
        internal bool SetRoof(RoofKit kit){
            if(kit==Roof)return false;
            Roof=kit;
            if(RoofInstalled){
                var forward=V.Normalize(rig.Bind[27]);
                podBack=Loader.Center(rig)-DisplayMesh.RocketBack*forward;
                podUp=V.Normalize(V.Cross(V.Cross(forward,V.UnitZ),forward));
            }
            StowRoof();
            return true;
        }
        internal void StowRoof(){
            Joints[RoofMount.Ring]=Joints[RoofMount.Head]=RoofInstalled?Joints[1]:M.Identity;
        }
        // Depression stops on the fixed bearing. The signal tube and fuel
        // cap are higher than the hatch. Blend the stops as the gun passes.
        float PitchStop(float relative){
            float Sector(float center,float half,float fall){
                float t=UnitInterval(1-(Abs(Wrap(relative-center))-half)/fall);
                return t*t*(3-2*t);
            }
            float low=-16f+9f*Sector(86,56,24);
            // A close aim tips the back of the missile arm up under the gun.
            // Use its actual pose and the optional cassette latch, including
            // recoil. The angular stop follows the pod, never the pedestal.
            for(int side=0;side<2;side++){
                if(Kits[side]!=ArmWeapon.Rockets||((int)Damage&(1<<side))!=0)continue;
                var top=V.Transform(podBack+podUp*(Supply.installed?.570f:.490f),Joints[2+side]);
                var edge=V.TransformNormal(top-RoofSeat,M.Transpose(Joints[1]));
                float d=Sqrt(edge.X*edge.X+edge.Y*edge.Y);
                // The optical cap and rectangular sink are wider than the
                // MG barrel. Lift them sooner over the raised missile pod.
                bool laser=Roof==RoofKit.Laser;
                bool jet=Roof==RoofKit.Flamer;
                float z=edge.Z+(jet?.128f:laser?.098f:.065f);
                float lip=Atan2(z,Max(.30f,d+(z<0?.28f:-.28f)))*Deg;
                if(lip>low){
                    float az=Atan2(edge.X,edge.Y)*Deg;
                    float half=Asin(Min(.95f,(jet?.392f:laser?.335f:.29f)/Max(.01f,d)))*Deg;
                    low+=(lip-low)*Sector(az,half,20);
                }
            }
            float launcher=4.5f+5.9f*UnitInterval(Elevation/20f);
            float stop=low+Sector(89,20,15)*(launcher-low);
            if(!Chemfuel)return stop;
            // The filler cap only occupies a small part of the tank roof.
            float tank=low+Sector(149,30,13)*(4.4f-low);
            return Max(stop,tank+Sector(147,9,9)*(7.4f-tank));
        }
        internal void AimRoof(float absolute,float tilt,float recoil){
            // Convert the desired world bore to the leaning cab's frame.
            // The shoe never leaves joint 1. Only the race turns on its
            // normal, and only the receiver can elevate or slide in recoil.
            var cab=Joints[1];
            float h=absolute*Rad,e=tilt*Rad;
            var local=V.TransformNormal(new V(Sin(h)*Cos(e),Cos(h)*Cos(e),Sin(e)),M.Transpose(cab));
            float yaw=Atan2(local.X,local.Y);
            float pitch=Max(PitchStop(yaw*Deg)*Rad,Asin(Math.Clamp(local.Z,-1f,1f)));
            var origin=M.CreateTranslation(-RoofMount.Axis);
            var swing=M.CreateRotationZ(-yaw)*cab;
            swing.Translation=RoofSeat;
            Joints[RoofMount.Ring]=origin*swing;
            Joints[RoofMount.Head]=origin*M.CreateTranslation(0,-recoil,0)*
                M.CreateRotationX(pitch)*swing;
        }
    }
    internal sealed partial class DisplayMesh {
        sealed partial class Builder {
            internal void Station(RoofKit kit){
                const int head=RoofMount.Head,baseJoint=RoofMount.Ring;
                var axis=RoofMount.Axis;
                V x=V.UnitX,y=V.UnitY,z=V.UnitZ;
                void Ring(int bone,byte finish,float low,float high,float radius){
                    var points=new V[12];
                    for(int j=0;j<points.Length;j++){
                        float a=(j+.5f)*PI/6;
                        points[j]=axis+low*z+radius*(Cos(a)*x+Sin(a)*y);
                    }
                    Plate(bone,finish,(high-low)*z,points);
                }
                void Shell(int bone,byte finish,float back,float front,float left,float right,float bottom,float top,float bevel){
                    var start=axis+x*((right+left)*.5f)+y*((back+front)*.5f)+bottom*z;
                    Plate(bone,finish,(top-bottom)*z,Profile(start,x,y,(right-left)*.5f,(front-back)*.5f,bevel));
                }
                void Bore(byte paint,float from,float to,float radius)=>Tube(head,axis+from*y,axis+to*y,radius,paint);
                if(kit==RoofKit.Flamer){
                    // Only the head moves on the pin. Mount the small bottle,
                    // line and igniter on that joint so no cable crosses it.
                    Shell(head,RoofMount.Housing,-.248f,.112f,-.085f,.085f,-.077f,.075f,.025f);
                    Shell(head,RoofMount.Manifold,-.225f,-.064f,-.078f,.077f,.064f,.095f,.014f);
                    Bore(RoofMount.Tube,.084f,.231f,.048f);
                    Bore(RoofMount.Shroud,.179f,.468f,.082f);
                    Bore(RoofMount.Spout,.447f,.507f,.086f);
                    Bore(RoofMount.Tube,.495f,RoofMount.NozzleLength,.045f);
                    Disk(head,RoofMount.Nozzle+.001f*y,y,.030f,RoofMount.Port);
                    var can=axis+.139f*x+.009f*z;
                    void TankBand(byte id,float from,float to,float r)=>Tube(head,can+from*y,can+to*y,r,id);
                    TankBand(RoofMount.Reservoir,-.224f,.073f,.075f);
                    TankBand(RoofMount.Collar,-.214f,-.181f,.079f);
                    TankBand(RoofMount.Collar,.009f,.044f,.079f);
                    TankBand(RoofMount.Collar,.069f,.108f,.047f);
                    void Hose(byte id,float radius,params V[] points){
                        for(int i=1;i<points.Length;i++){
                            var extra=V.Normalize(points[i]-points[i-1])*.004f;
                            Tube(head,axis+points[i-1]-extra,axis+points[i]+extra,radius,id);
                        }
                    }
                    Hose(RoofMount.Line,.017f,new V(.144f,.095f,.009f),new V(.137f,.240f,-.051f),
                        new V(.111f,.342f,-.049f),new V(.072f,.420f,-.019f));
                    Hose(RoofMount.Pilot,.014f,new V(.043f,.434f,-.040f),new V(.054f,.450f,-.097f),
                        new V(.054f,.552f,-.097f),new V(.054f,.563f,-.065f));
                    return;
                }
                if(kit==RoofKit.Laser){
                    // The pin crosses the silver receiver. Neither the heat
                    // sink nor the optical assembly rotates independently.
                    Shell(head,RoofMount.Housing,-.143f,.090f,-.088f,.101f,-.081f,.094f,.017f);
                    Shell(head,RoofMount.Cell,-.246f,-.109f,-.092f,.092f,-.070f,.077f,.021f);
                    Shell(head,RoofMount.Sink,.059f,.473f,-.097f,.097f,-.079f,.084f,.024f);
                    var lead=axis-.204f*y+.042f*x+.066f*z;
                    var bend=axis-.140f*y+.077f*x+.112f*z;
                    var end=axis+.016f*y+.080f*x+.109f*z;
                    Tube(head,lead,bend,.018f,RoofMount.Cable);
                    Tube(head,bend-.006f*y,end+.006f*y,.018f,RoofMount.Cable);
                    Tube(head,end,axis+.125f*y+.064f*x+.075f*z,.018f,RoofMount.Cable);
                    Bore(RoofMount.Optic,.457f,.532f,.082f);
                    Bore(RoofMount.Rim,.524f,RoofMount.EmitterLength,.077f);
                    Disk(head,RoofMount.LensCenter+.001f*y,y,.031f,RoofMount.Lens);
                    return;
                }
                if(kit==RoofKit.MachineGun){
                    Shell(head,RoofMount.Housing,-.255f,.147f,-.080f,.080f,-.073f,.069f,.024f);
                    Shell(head,RoofMount.Cover,-.218f,.071f,-.073f,.073f,.057f,.101f,.012f);
                    Shell(head,RoofMount.Box,-.135f,.077f,.054f,.213f,-.122f,.064f,.018f);
                    Shell(head,RoofMount.Jack,-.062f,.068f,-.045f,.078f,.091f,.114f,.009f);
                    Plate(head,RoofMount.Jack,new V(.064f,0,-.047f),
                        Profile(axis+.066f*x+.092f*z,y,z,.065f,.019f,.006f));
                    Bore(RoofMount.Band,.137f,.236f,.055f);
                    Bore(RoofMount.Tube,.225f,.542f,.036f);
                    Bore(RoofMount.Band,.465f,.533f,.049f);
                    Bore(RoofMount.End,.527f,.582f,.040f);
                    Disk(head,RoofMount.Tip+.001f*y,y,.022f,RoofMount.Port);
                    return;
                }
                // One physical mount shared by all three receivers. The empty
                // key builds just this section. Visibility is per vehicle.
                Ring(1,RoofMount.Foot,RoofMount.FootBottom,RoofMount.FootTop,RoofMount.FootRadius);
                Ring(1,RoofMount.Race,RoofMount.FootTop-.022f,-.158f,RoofMount.PostRadius);
                Ring(baseJoint,RoofMount.Support,-.183f,-.120f,.082f);
                Shell(baseJoint,RoofMount.Support,-.099f,.102f,-.071f,.056f,-.145f,-.026f,.015f);
                Plate(baseJoint,RoofMount.Cheek,.047f*x,
                    Profile(axis-.102f*x-.046f*z,y,z,.071f,.098f,.030f));
                Tube(baseJoint,axis-.116f*x,axis-.094f*x,.040f,RoofMount.Pin);
            }
        }
    }
}
