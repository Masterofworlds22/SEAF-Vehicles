using System;
using static System.MathF;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;
namespace Patriot.Walker {
    internal sealed partial class Stride {
        internal (bool installed,sbyte stroke) Supply {get;private set;}
        internal bool SetSupply(bool installed,sbyte stroke=0){
            if(!installed||stroke<0&&(Damage&Loss.Rockets)!=0||stroke>0&&(Damage&Loss.Gun)!=0)stroke=0;
            if(Supply==(installed,stroke))return false;
            Supply=(installed,stroke);
            PositionLoaders();return true;
        }
        void PositionLoaders(){
            int x=Supply.stroke;
            for(int i=0;i<2;i++){
                int open=i==0?x:-x;
                var socket=Joints[i+2];
                // The mirrored weapon transform already reverses its door.
                Joints[Loader.Box+i]=open<=0?socket:Kits[i] switch{
                    ArmWeapon.Gun=>M.CreateTranslation(Loader.GunTravel*Loader.Slide(open),0,0)*socket,
                    ArmWeapon.Rockets=>Loader.Swing(rig,open)*socket,
                    _=>socket
                };
            }
        }
    }

    internal static class Loader {
        // The door pair and articulated roof occupy 26, 27 and 28.
        internal const int Box=29,Tray=30;
        internal const float GunTravel=.395f,Recess=.166f;
        internal const float HingeR=-.366f,HingeF=.095f,Degrees=130f;
        internal const int Duration=90,Travel=20;
        // One hauler reserves the hull. Positive is right, negative left.
        internal static sbyte Stroke(int remaining,bool left){
            int n=Math.Clamp(Math.Min(remaining,Duration-remaining),0,Travel);
            return (sbyte)(left?-n:n);
        }
        internal static float Slide(int age){
            float x=age/(float)Travel;
            return x*x*(3f-2f*x);
        }
        internal static V Center(RigData data){
            if(data.Sockets.Length!=17)throw new InvalidOperationException("Patriot rack requires fourteen ports");
            V at=V.Zero;
            for(int i=3;i<data.Sockets.Length;i++)at+=data.Sockets[i];
            return at/14f;
        }
        internal static V Pivot(V back,V right,V forward)=>back+HingeR*right+HingeF*forward;
        internal static M Swing(RigData data,int age){
            V f=V.Normalize(data.Bind[27]),r=V.Normalize(V.Cross(f,V.UnitZ));
            V pin=Pivot(Center(data)-DisplayMesh.RocketBack*f,r,f);
            return M.CreateTranslation(-pin)*M.CreateFromAxisAngle(V.Cross(r,f),-Degrees*(PI/180f)*Slide(age))*M.CreateTranslation(pin);
        }
        internal static V Port(RigData data,int i,V center,V forward){
            V p=data.Sockets[i+3];
            return p+(V.Dot(center-p,forward)-DisplayMesh.RocketBack)*forward;
        }

        internal const byte First=56,Socket=56,Receiver=57,Feed=58,Recessed=59,Guide=60,
            Pull=61,Door=62,Seat=63,Shell=64,Tube=65,Cap=66,Release=67,Bridge=68,Lock=69,
            Hinge=70,Pin=71,Inside=72,Seal=73;
        internal const float GunY=-.053f,GunZ=2.505f;
        static uint RGB(uint rgb)=>0xff000000u|(rgb&255)<<16|(rgb&0xff00)|(rgb>>16);
        internal static uint Paint(V p,byte detail,out byte part){
            part=detail;
            float y=Abs(p.Y-GunY),z=p.Z-GunZ;
            switch(detail){
                case Socket:part=4;return RGB(0x111315);
                case Receiver:return z>.30f?RGB(0x67686a):p.X>1.852f?RGB(0x303236):RGB(0x434447);
                case Recessed:part=Receiver;return RGB(0x141619);
                case Guide:return z>.11f?RGB(0x898b8c):RGB(0x5a5c60);
                case Feed:return z>.252f?RGB(0x85878a):z<-.19f?RGB(0x37393e):RGB(0x525458);
                case Door:
                    part=Feed;
                    if(p.X>2.152f&&y<.234f&&Abs(z)<.135f){
                        // Three linked cartridge marks on the dark receiver mouth.
                        float v=Abs(y-Round(y/.136f)*.136f);
                        if(z>-.081f&&z<.083f&&v<.041f-Max(0,z-.044f)*.68f)return RGB(0xffc428);
                        return RGB(0x16191b);
                    }
                    return p.X>2.152f?RGB(0x8e9193):RGB(0x393a3d);
                case Pull:return z>.383f?RGB(0xffcf3a):RGB(0xdc9615);
                case Lock:part=Feed;return RGB(0x212327);
                case Seat:return p.Z>3.722f?RGB(0x797b7f):RGB(0x3b3d42);
                case Shell:return p.Z>3.681f?RGB(0x87898c):p.Z<2.89f?RGB(0x36393d):RGB(0x5c5f63);
                case Bridge:part=Shell;return RGB(0x17191d);
                case Tube:part=4;return RGB(0x94969a);
                case Hinge:return RGB(0x414448);
                case Pin:part=Hinge;return RGB(0x818589);
                case Inside:part=Shell;return RGB(0x585b5f);
                case Seal:part=Shell;return RGB(0x27292d);
                case Cap:part=Shell;return RGB(0xffbc20);
                case Release:return p.Z>3.795f?RGB(0xffcd31):RGB(0xf0aa15);
                default:return Livery.Ink;
            }
        }
    }
}
