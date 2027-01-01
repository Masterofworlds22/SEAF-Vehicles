using System;
using System.Numerics;
using static System.MathF;

namespace Patriot.Walker {
    [Flags]
    internal enum LampState:byte {Off=0,Head=1,Tail=2,Brake=4}

    internal sealed partial class Stride {
        internal LampState Lamps;
        float rollingPeak;
        int brakeTicks;
        // A short drop in actual speed also covers braking in reverse.
        // Ignore tiny VP corrections, changes in yaw and map relocations.
        void UpdateBrakes(bool relocated){
            if(relocated){rollingPeak=0;brakeTicks=0;return;}
            if(brakeTicks>0)brakeTicks--;
            if(rollingPeak>.18f&&rollingPeak-Speed>.13f){
                brakeTicks=21;
                rollingPeak=Speed;
            }
            rollingPeak=Max(Speed,rollingPeak-.012f);
        }
        internal LampState LightsFor(bool powered){
            if(!powered)return LampState.Off;
            // The torn replacement meshes have no intact lamp faces. A
            // projected light there would flicker on the exposed fragments.
            var lamps=(Damage&Loss.Hull)==0?LampState.Head:LampState.Off;
            if((Damage&Loss.Hips)==0)lamps|=brakeTicks>0?LampState.Tail|LampState.Brake:LampState.Tail;
            return lamps;
        }
    }

    // Scratch owned by one raster worker. Both lenses of a pair fit on one
    // tile, even if their baseline is almost vertical on screen. A texel here
    // is one native raster pixel, including when the hull uploads a lower mip.
    internal sealed class LampPatch {
        internal readonly int side;
        internal readonly uint[] pixels;
        internal Vector2 center;
        internal float step;
        internal bool visible;
        internal LampPatch(int side){
            this.side=side;
            pixels=new uint[side*side];
        }
    }

    internal sealed partial class Raster {
        internal LampPatch Headlights,TailLights,RightSink,LeftSink;
        // Only the visible orange face behind the moving shutters stays hot.
        // The final ink and occlusion buffers already include the opposite arm,
        // cab, guards and shutters. Never draw a rectangle through those parts.
        void Sink(Stride pose,int hand,ref LampPatch patch){
            if(patch!=null)patch.visible=false;
            if(pose.Kits[hand]!=ArmWeapon.GatlingLaser)return;
            int heat=pose.Arms[hand].frame.Heat;
            if(heat<=0)return;
            patch??=new LampPatch(Size*64/560);
            var vent=Vector3.Transform(new Vector3(1.901f,-.542f,2.649f),pose.Joints[hand+2]);
            float pixel=QuadWidth/Size;
            float half=(Size-patch.side)*.5f;
            int left=(int)Round((vent.X-OffsetX)/pixel+half);
            int bottom=(int)Round((vent.Y*Stride.Depth+(vent.Z-Stride.Floor)*Stride.Rise-OffsetY)/pixel+half);
            patch.center=new Vector2(OffsetX,OffsetY)*Stride.Unit+new Vector2(left-half,bottom-half)*(pixel*Stride.Unit);
            patch.step=pixel*Stride.Unit;
            uint strength=(uint)Round(255*ArmRig.Ramp(heat,0,23));
            Array.Fill(patch.pixels,0x001a70ffu);
            for(int y=Math.Max(bottom,0);y<Math.Min(Size,bottom+patch.side);y++)
            for(int x=Math.Max(left,0);x<Math.Min(Size,left+patch.side);x++){
                int i=y*Size+x;
                if(continuous[i]!=168+40*hand||paint[i]==Livery.Ink)continue;
                patch.pixels[(y-bottom)*patch.side+x-left]=(RGBA[i]&0xffffffu)|(strength<<24);
                patch.visible=true;
            }
        }
        void PaintLamps(Stride pose,bool separate){
            var state=pose.Lamps;
            if((state&LampState.Head)!=0)Pair(pose.Joints[1],true,false,separate,ref Headlights);
            if((state&LampState.Tail)!=0)
                Pair(pose.Joints[pose.Chemfuel?1:0],false,(state&LampState.Brake)!=0,separate,ref TailLights,pose.Chemfuel);
        }
        void Pair(in Matrix4x4 bone,bool front,bool braking,bool separate,ref LampPatch patch,bool rail=false){
            float facing=Vector3.Dot(Vector3.TransformNormal(Vector3.UnitY,bone),view)*(front?1:-1);
            if(facing<=.08f)return;
            float fade=Math.Clamp((facing-.08f)/.32f,0,1);
            var a=Vector3.TransformNormal(Vector3.UnitX,bone);
            var b=Vector3.TransformNormal(Vector3.UnitZ,bone);
            float ax=a.X,ay=a.Y*Stride.Depth+a.Z*Stride.Rise;
            float bx=b.X,by=b.Y*Stride.Depth+b.Z*Stride.Rise;
            float az=Vector3.Dot(a,view),bz=Vector3.Dot(b,view);
            float pixel=QuadWidth/Size,inv=pixel/(ax*by-ay*bx);
            float aaX=Abs(inv)*Sqrt(by*by+bx*bx),aaZ=Abs(inv)*Sqrt(ay*ay+ax*ax);
            float w=front?.059f:rail?.107f:.072f,h=front?.026f:rail?.04f:.048f;
            byte surface=rail?Access.Guard:(byte)(front?2:1);
            float rx=(Abs(ax)*w+Abs(bx)*h)/pixel+2,ry=(Abs(ay)*w+Abs(by)*h)/pixel+2;
            var leftLens=front?new Vector3(-.58f-.0343f,.934f,3.3486f):rail?Access.RailLamp(-1):new Vector3(-.248f,-.944f,2.485f);
            var rightLens=front?new Vector3(.58f-.0343f,.9323f,3.3486f):rail?Access.RailLamp(1):new Vector3(.248f,-.944f,2.485f);
            int left=0,bottom=0;
            if(separate){
                // A 1.28 m pair spans at most 92 texels at 560. Reserve a
                // transparent margin on both axes for roll and filtering.
                patch??=new LampPatch((front?112:64)*Size/560);
                // Snap the crop to this pose's grid, including any reframe.
                var mid=Vector3.Transform((leftLens+rightLens)*.5f,bone);
                float half=(Size-patch.side)*.5f;
                left=(int)Round((mid.X-OffsetX)/pixel+half);
                bottom=(int)Round((mid.Y*Stride.Depth+(mid.Z-Stride.Floor)*Stride.Rise-OffsetY)/pixel+half);
                patch.step=pixel*Stride.Unit;
                patch.center=new Vector2(OffsetX,OffsetY)*Stride.Unit+new Vector2(left-half,bottom-half)*patch.step;
                // Straight alpha. Give the transparent pad the rim hue to
                // prevent a black fringe under bilinear filtering.
                Array.Fill(patch.pixels,front?0x005abaffu:braking?0x001013d8u:0x000a0e69u);
            }
            for(int side=-1;side<=1;side+=2){
                var c=Vector3.Transform(side<0?leftLens:rightLens,bone);
                float x0=(c.X-OffsetX)/pixel+(Size-1)*.5f;
                float y0=(c.Y*Stride.Depth+(c.Z-Stride.Floor)*Stride.Rise-OffsetY)/pixel+(Size-1)*.5f;
                float z0=Vector3.Dot(c,view);
                int xMin=Math.Max(0,(int)Ceiling(x0-rx)),xMax=Math.Min(Size-1,(int)Floor(x0+rx));
                int yMin=Math.Max(0,(int)Ceiling(y0-ry)),yMax=Math.Min(Size-1,(int)Floor(y0+ry));
                for(int y=yMin;y<=yMax;y++)for(int x=xMin,i=y*Size+x;x<=xMax;x++,i++){
                    // Only the source face can carry light. Reject repaired
                    // seams, exterior strokes and nearer armor.
                    if(continuous[i]!=surface||parts[i]!=continuous[i])continue;
                    float dx=x-x0,dy=y-y0;
                    float u=(by*dx-bx*dy)*inv,v=(ax*dy-ay*dx)*inv;
                    float gap=(depth[i]-z0-u*az-v*bz)*facing;
                    if(gap>.012f||gap<-.034f)continue;
                    // Distance to the projected rectangle in screen pixels.
                    // Only the rim softens. The middle stays a solid bar.
                    float edge=Max((Abs(u)-w)/aaX,(Abs(v)-h)/aaZ);
                    // At oblique angles the two-pixel inner stroke consumes
                    // the far lens. Reclaim only its depth-tested center.
                    // Never put the soft rim (or rear light) over that ink.
                    if(paint[i]==Livery.Ink&&(!front||edge>0))continue;
                    if(front&&Size==280)edge-=.20f;
                    if(edge>=1.5f)continue;
                    float core=Math.Clamp(.5f-edge,0,1);
                    float soft=Math.Clamp((1.5f-edge)*.8f,0,1);
                    uint shade;
                    if(front)shade=Tint(0xff5abaff,0xffe4feff,core);
                    else {
                        float split=Math.Clamp((Abs(v)-.0125f)/aaZ+.5f,0,1);
                        core*=.55f+.45f*split;
                        shade=braking?Tint(0xff1013d8,0xff3d55ff,core):Tint(0xff0a0e69,0xff1729af,core);
                    }
                    float opacity=fade*(.38f*soft+.62f*core);
                    if(!separate){RGBA[i]=Tint(RGBA[i],shade,opacity);continue;}
                    uint alpha=(uint)(255*opacity+.5f);
                    int px=x-left,py=y-bottom;
                    if(alpha==0||(RGBA[i]>>24)==0||(uint)px>=patch.side||(uint)py>=patch.side)continue;
                    patch.pixels[py*patch.side+px]=(shade&0xffffffu)|(alpha<<24);
                    patch.visible=true;
                }
            }
        }
        static uint Tint(uint src,uint dst,float opacity){
            int k=(int)(255*opacity+.5f);
            uint Channel(int shift)=>(uint)((((int)(src>>shift)&255)*(255-k)+((int)(dst>>shift)&255)*k+127)/255);
            return (src&0xff000000u)|Channel(0)|(Channel(8)<<8)|(Channel(16)<<16);
        }
    }
}
