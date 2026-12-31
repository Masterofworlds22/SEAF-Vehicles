using System;
using static System.MathF;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Patriot.Walker {
    internal sealed partial class Stride {
        internal bool Chemfuel;
    }

    internal static class Access {
        internal enum Kind:byte { Shared, Doors, Tank, Supply, Auxiliary, MGHead, LaserHead, FlamerHead }
        internal const int Lid=28;
        internal const float Mid=-.034f,Angle=128f;
        // Both the mesh and the two lenses use the guard's rear plane in cab space.
        internal const float GuardY=-1.553f,GuardDepth=.385f;
        internal static V RailLamp(int side)=>new(Mid+side*.236f,GuardY-GuardDepth*.5f,2.845f);
        internal static readonly V Hinge=new(Mid,.558f,3.748f);
        // The donor's lid comprises two disconnected index runs in a single
        // welded island. Offsets in rig.bin are index offsets, not face IDs.
        internal static bool IsLid(int i)=>i is >=13311 and <=13503 or >=47802 and <=47994;
        // damage.bin has a separate distorted shell and correspondingly
        // shorter runs. Only the hull's exterior patch uses this list.
        internal static bool IsBentLid(int triangle)=>triangle is >=579 and <=614 or >=2806 and <=2841;
        internal static M Open(float phase){
            // The new rolled lip raises the panel above the old flush seat.
            return M.CreateTranslation(0,0,Lift)*
                   M.CreateRotationX(-Angle*Math.Clamp(phase,0f,1f)*(PI/180),Hinge);
        }
        internal const float Lift=.076f;

        // Accessory paint never goes through the steel plate or heat passes.
        // Detail IDs identify individual finishes. Part IDs group neighboring
        // finishes into larger forms for the stock RimWorld ink brush.
        internal const byte First=40, Rim=40,Well=41,Seat=42,Console=43,
            Bulkhead=44,Reservoir=45,Strap=46,Clasp=47,Filler=48,Guard=49,
            Pivot=50,Grip=51,Backing=52,FillerFoot=53,Screen=54,Button=55;
        static uint RGB(uint rgb)=>0xff000000u|(rgb&0xff)<<16|(rgb&0xff00)|(rgb>>16);
        internal static uint Paint(V p,byte detail,out byte part){
            part=detail;
            float x=Abs(p.X-Mid),y=p.Y,z=p.Z;
            switch(detail){
                case Reservoir:
                    // Wrap the shadow of each saddle over the outer return.
                    // A paper-thin red strip here otherwise breaks into dots
                    // when the strap and silhouette approach one another.
                    if(x>.436f&&x<.5439f){
                        part=Strap;return RGB(0x2c2d31);
                    }
                    if(y< -1.65f){
                        float v=z-3.507f;
                        if(x+Abs(v)<.259f){
                            float r=v+.045f;
                            return (v>-.05f&&v<.158f&&x<(.16f-v)*.456f)||
                                (r<.005f&&x*x+r*r<.0088f)?RGB(0x241e20):RGB(0xf7c130);
                        }
                    }
                    return z>4.074f?RGB(0xd3664d):z>3.968f?RGB(0xbb4c39):
                           z<2.962f?RGB(0x6c281e):x>.542f?RGB(0x8a3226):RGB(0xa83c2c);
                case Strap:return z>4.106f?RGB(0x57595c):z>3.99f?RGB(0x434447):RGB(0x343438);
                case Clasp:
                    part=Strap;return z>3.09f?RGB(0x999ea2):RGB(0x62666a);
                case Filler:
                    if(z>4.223f)return Abs(y+1.397f)<.035f&&x<.111f?RGB(0x47484a):RGB(0xaaaeb0);
                    return RGB(0x686a6c);
                case FillerFoot:part=Filler;return RGB(0x212225);
                case Guard:
                    if(y< -1.728f&&x<.426f)return RGB(0x161719);
                    return z>2.9f?RGB(0x4b4d51):RGB(0x343438);
                case Bulkhead:return z>3.776f?RGB(0x636669):z<2.88f?RGB(0x202124):RGB(0x363739);
                case Rim:
                    // Continuous inset return, lit on the lip and dark
                    // inside the well. No second stroke on the inside edge.
                    part=27;
                    if(x>.425f||y<-.448f||y>.504f)return Livery.Ink;
                    return z+.128f*y>3.79f?RGB(0x55575a):RGB(0x25272b);
                case Well:part=27;return RGB(0x131519);
                case Seat:
                    return z>3.677f?RGB(0x53565b):z<3.425f?RGB(0x42454a):RGB(0x30343a);
                case Console:return z>3.59f?RGB(0x3a4148):RGB(0x252931);
                case Screen:part=Console;return RGB(0x69c7cb);
                case Button:part=Console;return RGB(0xf1b83d);
                case Pivot:
                    return x<.222f?(z>3.773f?RGB(0xa3a6a9):RGB(0x75797e)):RGB(0x44474d);
                case Grip:part=Backing;return RGB(0xf5bf31);
                case Backing:
                    return x<.30f&&Abs(y+.001f)<.318f?RGB(0x212329):RGB(0x383b40);
                default:return Livery.Ink;
            }
        }
    }
}
