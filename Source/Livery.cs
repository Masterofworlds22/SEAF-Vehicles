using System;
using System.Numerics;
using static System.MathF;

namespace Patriot.Walker {
    // Flat, registered paint for the stock suit. Coordinates are metres in
    // the neutral mesh. None of the panel lines depend on camera azimuth or
    // on the triangle lighting, so articulated parts keep their markings.
    static class Livery {
        // Packed ABGR for Unity TextureFormat.RGBA32.
        internal const uint Ink=0xff0c0a09;
        internal const byte Can=15,Rack=16;
        const uint Void=0xff201e1d,Dark=0xff343232,Graphite=0xff41403e,
            Plate=0xff545251,Steel=0xff696867,Roof=0xff807e7c,Silver=0xffa39f99,
            Ivory=0xffd4e0e6,Gold=0xff31c6f5,Amber=0xff287add;
        internal static float BarrelExposure(uint color)=>color==Silver?1f:color==Plate?.39f:.46f;
        // Clipped corners make the large armor shapes readable at pawn scale.
        static float Panel(float x,float y,float hw,float hh,float bevel){
            x=Abs(x)-hw;y=Abs(y)-hh;
            return Max(Max(x,y),.7071f*(x+y+bevel));
        }
        internal static uint Paint(int joint,Vector3 p,byte detail,out byte part){
            if(detail>=RoofMount.First)return RoofMount.Paint(p,detail,out part);
            if(detail>=Loader.First)return Loader.Paint(p,detail,out part);
            if(detail>=Access.First)return Access.Paint(p,detail,out part);
            part=(byte)(joint+1);
            float x=p.X,y=p.Y,z=p.Z;
            if(detail>=10){
                if(detail==Rack)return z>3.00f?Steel:Dark;
                if(detail==Can){
                    // A muted painted tank, separate from the live hip lamps.
                    if(z>3.022f)return Graphite;
                    if(y>-1.105f)return 0xff242951;
                    // Two broad pressed ribs on the exposed panel. Soften
                    // the shallow recess before the regular coverage filter.
                    float u=Abs(Abs(x+.03735f)-.546f),v=Abs(z-2.934f);
                    float groove=Max(Abs(.74f*u-v),Max(u-.050f,v-.032f));
                    uint shade=(uint)(32*Math.Clamp((.026f-groove)*40,0,1));
                    return 0xff333d87u-shade-((shade>>2)*0x10100u);
                }
                if(detail==12)return Graphite;
                if(detail==13)return Void;
                if(detail==14)return Amber;
                if(detail==11){
                    // Exposed edges travel with the shell. Use broad dark
                    // shapes with a few hot seams rather than noisy normals.
                    float k=x*.79f+y*1.6f+z;
                    return Abs(k-Round(k))<.072f?0xff2450bc:Void;
                }
                if(joint==1){
                    uint paint=Hull(x,y,z,ref part);
                    if(paint==Gold||paint==Ivory||paint==Ink)return paint;
                    return paint==Roof?Steel:paint==Steel?Plate:paint==Plate?Graphite:Dark;
                }
                if(joint==0)return z<1.96f?Void:Graphite;
                return y>.45f&&z>1.66f?Plate:Dark;
            }
            if(joint==1||joint==26||joint==27){part=2;return Hull(x,y,z,ref part);}
            if(joint==3)return detail==0?Pod(x,y,z):detail==1?Void:detail==2?Silver:Gold;
            if(joint==25){
                part=26;
                return detail==2?Silver:detail==3?Ink:detail==4?Plate:Void;
            }
            if(joint==2)return Rotary(x,y,z,ref part);
            if(joint==24){
                if(y>.19f)return Ink;
                if(y>.09f)return Ivory;
                if(y<-.41f||Abs(y+.06f)<.034f)return Dark;
                return z>4.10f?Silver:Steel;
            }
            if(joint==0)return z<1.86f||y<-.80f?Void:Dark;
            int limb=(joint-4)%10;
            float side=Abs(x)-.866f;
            if(limb==3){
                if(detail==2)return Dark;
                if(detail==1){
                    if(y<-.445f||y>.211f)return Steel;
                    if(Abs(side)>.245f)return Dark;
                    return z>.254f?Plate:Graphite;
                }
                if(z<.046f)return Dark;
                if(Abs(y+.553f)<.027f||Abs(y-.344f)<.034f)return Dark;
                return z>.131f?Steel:Plate;
            }
            if(limb==0){
                if(detail==1)part=(byte)(joint<14?35:36);
                if(y>.5f){
                    float span=Abs(side);
                    if(z>2.05f&&y<1.04f)return Steel;
                    if(z>1.846f&&z<1.992f&&span<.179f)return Gold;
                    if(z<1.51f)return Dark;
                    if(span>.307f)return Graphite;
                    if(z<1.64f&&span<.15f)return Graphite;
                    return Plate;
                }
                if(z>2.03f||y<-.52f)return Dark;
                return side>.28f?Steel:Graphite;
            }
            if(limb==1){
                if(detail==1){
                    float r=(y-.402f)*(y-.402f)+(z-1.424f)*(z-1.424f);
                    return r<.012f?Roof:r<.024f?Void:Graphite;
                }
                return side>.23f||y>.82f?Steel:Dark;
            }
            if(limb==2){
                if(z<.37f||z>1.23f)return Dark;
                if(z<.49f)return Ink;
                if(y<-.32f)return Steel;
                return side>.14f?Steel:Plate;
            }
            // The piston needs its own weight against the dark shin.
            part=(byte)((joint<14?31:33)+(limb>=8?1:0));
            return detail==6?Silver:detail==5?Roof:Void;
        }
        // Only the cab and doors, launcher pod, thighs and shins have
        // replaceable armor. Skip damage patches, mounts and fuel hardware.
        internal static bool Armor(int joint,byte detail)=>
            detail<10&&joint is 1 or 26 or 27 or 3 or 4 or 14 or 6 or 16;
        internal static float Hatch(float x,float y)=>Panel(x+.034f,y-.01f,.493f,.542f,.064f);
        // A signed cut through the cab. The two tongues in the roof fit
        // matching notches in the end plates. The side key faces inward.
        static float Joint(float a,float y,float z){
            float seam=Max(y-.629f,-y-.786f);
            if(z>3.44f)
                return Min(seam,Max(Abs(a-.267f)-.124f,seam-(y>0?.136f:.192f)));
            return Max(seam,Min(.145f-Abs(z-3.183f),seam+.209f));
        }
        // A broad heat-darkened edge and overlapping beads stay readable
        // after minification. Only the highlight varies along each weld.
        static uint Weld(float across,float along,bool shaded=false){
            float u=across/.046f;
            if(Abs(u)>.72f)return 0xff303030;
            float pass=along*8f+.44f*u*u;
            uint bead=pass-Floor(pass)<.33f?0xff808080:u<.12f?0xffb2b2b2:0xff949494;
            return shaded?bead-0x232323u:bead;
        }
        // A few replacement heads use a larger, duller cap. All positions
        // are fixed on the metal, including the uneven spacing along the cab.
        static uint Rivet(float u,float v,bool spare=false){
            if(spare){
                float edge=Max(Abs(v),.866f*Abs(u)+.5f*Abs(v));
                return edge>.079f?0u:edge<.052f?0xff888b90:0xff262626;
            }
            float d=u*u+v*v;
            return d>.0052f?0u:d<.0018f?0xffbcbcbc:0xff282828;
        }
        // Refinish only the original armor in bind space. Flush fasteners
        // use the parent face's ink group and depth even at grazing angles.
        internal static uint Refinish(uint color,Vector3 p,byte part){
            float x=p.X,a=Abs(x+.034f),y=p.Y,z=p.Z;
            uint bolt=0;
            bool end=false;
            if(part is 27 or 2){
                // The same two cross-sections cut the deck and both sides.
                // Carry the bead around the bend, clear of the sight and doors.
                float seam=Joint(a,y,z);
                end=seam>0;
                if(Abs(seam)<.046f&&(part==27||a>.42f))
                    return Weld(seam,a+Abs(y)+3.72f-z,shaded:part==2);
                if(part==27){
                    if(Hatch(p.X,y)<0)return color; // hatch and insignia
                    float row=y>.18f?.355f:y>-.15f?.04f:y>-.48f?-.316f:-.64f;
                    bolt=Rivet(a-(row<0?.69f:.657f),y-row,Abs(row)<.1f||x>0&&row<-.5f);
                }else{
                    if(y>1.06f&&z<2.96f){
                        bolt=Rivet((a-.316f)*1.2f,z-(z>2.633f?2.785f:2.498f),x<0&&z<2.633f);
                    }else if((y>.82f&&a<.36f)||(y<-.91f&&a<.73f))return color;
                    else if(a>.43f&&y>.725f&&y<1.03f){
                        float row=z>3.22f?3.355f:z>2.93f?3.08f:2.775f;
                        bolt=Rivet(y-.815f,z-row,row>3.2f);
                    }else if(a>.67f&&y<-.8f)bolt=Rivet(y+.91f,z-(z>3.18f?3.39f:2.976f),true);
                }
            }else if(part is 4 or 28){
                if(color==Roof){
                    if(part==4){
                        float u=x+1.376f-.057f*y;
                        bolt=y>-.13f?Rivet(Abs(u)-.12f,y-.064f):Rivet(u+.028f,y+.277f,true);
                    }else{
                        float u=x-1.27f;
                        float row=y>-.19f?.003f:u>0?-.327f:-.421f;
                        bolt=Rivet(Abs(u)-.115f,y-row,u<0&&row<0);
                    }
                }else if(part==28&&x>1.48f&&z>3.38f)bolt=Rivet(Abs(y+.127f)-.282f,z-3.445f,true);
                else if(part==4&&x<-1.602f&&z>3.46f)bolt=Rivet(Abs(y+.138f)-.276f,z-3.534f);
            }else if(part is 35 or 36){
                if(y>1.0f)bolt=Rivet(Abs(Abs(x)-.866f)-.194f,(z-1.781f)*1.23f,x<-.86f);
                else if(Abs(x)>1.17f)bolt=Rivet(y-.782f,z-1.862f,true);
            }
            if(bolt!=0)return bolt;
            // The roof takes RimWorld's steel stuff color (105,105,105).
            // Slightly warmer, darker end sections distinguish the two
            // pieces of steel without giving the joint a raised outline.
            return color switch{
                Roof=>end?0xff545659:0xff696969,Steel=>end?0xff47494b:0xff555555,
                Plate=>end?0xff383b3e:0xff454545,Graphite=>0xff393939,_=>color
            };
        }
        static uint Hull(float x,float y,float z,ref byte part){
            float a=Abs(x+.034f);
            if(x>1.02f){
                part=28;
                if(x>1.51f){
                    float d=(y+.11f)*(y+.11f)+(z-3.27f)*(z-3.27f);
                    return d<.015f?Silver:d<.039f?Ink:Dark;
                }
                if(y>.31f||y<-.70f)return Dark;
                if(z>3.51f)return y>.15f?Gold:Roof;
                return y>.24f?Dark:Plate;
            }
            if(z>3.59f-.135f*Max(0,y+.22f)){
                part=27;
                float d=Hatch(x,y);
                if(d<0){
                    if(d>-.062f)return Ink;
                    if(Abs(y-.34f)<.055f&&a<.31f)return Gold;
                    if(x<-.365f||y<-.38f)return Graphite;
                    // One small white insignia on the top hatch, readable from either flank.
                    float px=x+.034f,py=y+.043f;
                    if(Abs(px)<.185f&&Abs(py)<.211f){
                        float eye=Abs(px)-.077f,eyeY=py+.005f;
                        if(eye*eye+eyeY*eyeY<.00205f||Abs(px)<.019f&&py>.054f&&py<.10f)return Steel;
                        if((px*px+(py+.04f)*(py+.04f)<.0268f&&py<.078f)||
                           (Abs(px)<.101f&&py>=.07f&&py<.158f))return Ivory;
                    }
                    return Steel;
                }
                if(y<-.90f&&a>.33f&&a<.72f)return Plate;
                if(a>.90f||y< -1.05f||y>.76f)return Steel;
                return Roof;
            }
            if(y>.82f){
                if(z>3.03f&&a<.36f){
                    if(a<.267f&&z>3.158f&&z<3.40f)return z>3.305f?Steel:Graphite;
                    return Ink;
                }
                if(z>3.02f&&z<3.21f&&a>.44f&&a<.72f)return Graphite;
                if(a<.248f&&z<2.90f){
                    if(z>2.44f&&Abs(a-.095f)<.037f)return Ink;
                    return Dark;
                }
                if(z<2.40f)return Dark;
                return Plate;
            }
            if(y<-.91f){
                if(a<.40f){
                    if(z>3.14f)return Void;
                    if(z>2.86f&&z<2.98f&&a<.23f)return Steel;
                    if(z<2.71f)return Ink;
                    return Dark;
                }
                if(z>3.02f&&a<.73f){
                    if(Abs(z-3.41f)<.033f||Abs(z-3.24f)<.034f)return Ink;
                    return Graphite;
                }
            }
            if(a>.83f&&z>2.78f){
                if(z>3.43f)return Steel;
                if(y>.57f&&z>3.02f&&z<3.10f)return Ink;
                if(y<-.64f)return Dark;
                return Plate;
            }
            return z>2.92f?Plate:z>2.57f?Graphite:Dark;
        }
        static uint Pod(float x,float y,float z){
            if(z>3.62f){
                if(y>.23f&&y<.334f)return Gold;
                if(y>-.49f&&y<-.385f)return Plate;
                if(y<-.58f||y>.42f)return Dark;
                return Roof;
            }
            if(z<3.00f||y>.36f||y<-.64f)return Dark;
            if(y>.23f&&y<.334f&&z>3.31f)return Gold;
            if(x< -1.635f&&y<.14f&&y>-.49f&&z<3.46f){
                if(Abs(y+.33f)<.034f||Abs(y+.175f)<.034f||Abs(y+.02f)<.034f)return Ink;
                return Graphite;
            }
            return Plate;
        }
        static uint Rotary(float x,float y,float z,ref byte part){
            if(z<2.48f||x>1.5f){
                part=29;
                if(Abs(y+.045f)>.30f)return Graphite;
                if(Abs(y+.045f)>.21f)return Ink;
                return z>2.58f?Roof:Steel;
            }
            if(z>2.96f)return Steel;
            return y<-.40f||y>.33f?Dark:Graphite;
        }
    }
}
