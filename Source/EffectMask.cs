using System;
using System.Numerics;
using static System.MathF;

namespace Patriot.Walker {
    // Only emitted rounds heat the rotary. SD's sentry fires 24 rounds/s.
    // At VF's four-tick cadence .055 reaches full glow in 33 rounds.
    internal struct BarrelHeat {
        internal int last;
        internal float energy;
        internal const float Visible=.09f;
        internal readonly float At(int tick){
            if(energy<=0||tick<last)return 0;
            int age=tick-last;
            float cool=Max(0,age-Rotor.Period)/720f;
            return Max(0,energy-Min(age,Rotor.Period)/158f-cool*cool);
        }
        internal void Emit(int tick){
            energy=Min(1,At(tick)+.055f);
            last=tick;
        }
    }

    // A worker or cache entry only retains values. Never retain a vehicle,
    // its upgrade tab or a mutable draft as part of the appearance key.
    internal readonly record struct PoseAppearance(Loss Damage,Loss Worn,int Heated,LampState Lamps,
        SteelFinish Finish,bool Chemfuel,bool Service,sbyte Stroke,RoofKit Roof,ArmWeapon Right,ArmWeapon Left,
        PlateKit Plates,ArmFrame RightFrame,ArmFrame LeftFrame,PaintScheme Paint,
        int FactoryId,FactoryFrame RightFactory,FactoryFrame LeftFactory,float GuardPhase,float GuardWeight);

    internal sealed partial class Stride {
        internal int Heated;
        // A functional limb at half health needs a spark cutout at its intact
        // housing. Keep that distinction out of the gait and weapon flags.
        internal Loss Worn;

        internal PlateKit Plates;
        internal PaintScheme Paint;
        internal PoseAppearance Appearance=>new(Damage,Worn,Heated,Lamps,Finish,Chemfuel,
            Supply.installed,Supply.stroke,Roof,Kits[0],Kits[1],Plates,Arms[0].frame,Arms[1].frame,Paint,
            FactoryId,Arms[0].Factory,Arms[1].Factory,HasShield&&blend>0?Phase%1:0,HasShield?blend:0);
        internal Vector3 BarrelBase(int i)=>Placed(Spindle(i),rig.Sockets[2]);
        internal Vector3 BarrelTip(int i)=>Placed(Spindle(i),rig.SpindleTip);
    }

    // Immutable for the lifetime of a published pose. Animation and heat
    // are applied later, so two suits may share a stance at different times.
    internal sealed class EffectMask {
        internal const int Width=64,Height=80,Area=Width*Height,Barrel=4;
        internal const int LeftAnkle=5,RightAnkle=6,Cabin=7,Pelvis=8,PortBarrel=9,Count=10;
        // The same damaged cockpit or hip pose can be shared by two suits.
        // Start burning only on the one that has actually lost this part.
        internal static bool Active(int slot,Loss failed)=>slot switch{
            0 or 1 or 2 or 3=>((int)failed&(1<<slot))!=0,
            Cabin=>(failed&Loss.Hull)!=0,
            Pelvis=>(failed&Loss.Hips)!=0,
            _=>true
        };
        // 96 pixels fit the entire articulated spindle at 560 px, with a
        // transparent guard on all sides. Flames use their own physical scale.
        internal const int HotSide=96;
        internal readonly byte[] coverage;
        internal EffectMask():this(false){}
        internal EffectMask(bool rotary){coverage=new byte[rotary?HotSide*HotSide:Area];}
        internal Vector2 center;
        internal float step,vent;
        internal int version;
        internal bool visible;
    }

    internal sealed partial class Raster {
        // Use the exact reframe and part buffer of the pose going to the GPU.
        // No full-screen depth copy or new pose is needed for an idle fire.
        internal void MaskEffects(Stride pose,ref EffectMask[] masks){
            int bits=(int)((pose.Damage|pose.Worn)&(Loss.Legs|Loss.Gun|Loss.Rockets));
            for(int i=0;i<2;i++){
                int hand=1<<i;
                if(pose.Kits[i]==ArmWeapon.Empty)bits&=~hand;
                if((pose.Heated&hand)!=0&&pose.Kits[i]==ArmWeapon.Gun&&((int)pose.Damage&hand)==0)
                    bits|=1<<(i==0?EffectMask.Barrel:EffectMask.PortBarrel);
            }
            if((pose.Damage&Loss.LeftLeg)!=0)bits|=1<<EffectMask.LeftAnkle;
            if((pose.Damage&Loss.RightLeg)!=0)bits|=1<<EffectMask.RightAnkle;
            if((pose.Damage&Loss.Hull)!=0)bits|=1<<EffectMask.Cabin;
            if((pose.Damage&Loss.Hips)!=0)bits|=1<<EffectMask.Pelvis;
            if(bits==0&&masks==null)return;
            masks??=new EffectMask[EffectMask.Count];
            for(int slot=0;slot<EffectMask.Count;slot++){
                if((bits&(1<<slot))==0){
                    if(masks[slot]!=null)masks[slot].visible=false;
                    continue;
                }
                bool rotary=slot is EffectMask.Barrel or EffectMask.PortBarrel;
                var mask=masks[slot]??=new EffectMask(rotary);
                mask.version++;mask.visible=false;
                if(rotary){BarrelMask(mask,pose,slot==EffectMask.Barrel?0:1);continue;}
                // Use the same leg for depth tests at knee and heel. Project
                // the forward axis of each joint, so the leaks curl away
                // from the plate in opposite directions as the foot turns.
                int owner=slot switch{EffectMask.LeftAnkle=>2,EffectMask.RightAnkle=>3,_=>slot};
                var source=pose.BurnPoint(slot);
                mask.vent=slot switch{
                    2=>10*pose.Joints[5].M21,3=>10*pose.Joints[15].M21,
                    EffectMask.LeftAnkle=>-12*pose.Joints[7].M21,
                    EffectMask.RightAnkle=>-12*pose.Joints[17].M21,
                    _=>0
                };
                float step=mask.step=slot switch{
                    0 or 1=>.026f,2 or 3=>.024f,
                    EffectMask.Cabin=>.020f,EffectMask.Pelvis=>.018f,
                    _=>.021f
                };
                mask.center=Stride.Screen(source)+new Vector2(0,step*31);
                float pixels=Size/(QuadWidth*Stride.Unit);
                float dx=step*pixels;
                float x0=(mask.center.X-OffsetX*Stride.Unit)*pixels+(Size-1)*.5f-dx*(EffectMask.Width-1)*.5f;
                float y0=(mask.center.Y-OffsetY*Stride.Unit)*pixels+(Size-1)*.5f-dx*(EffectMask.Height-1)*.5f;
                bool intact=slot<4&&((int)pose.Worn&(1<<slot))!=0;
                WoundMask(mask,owner,Vector3.Dot(source,view),x0,y0,dx,intact);
            }
        }
        // The left and right shoes include separate hydraulic and plate IDs.
        // A flame can shine on its own knee. Upper assemblies, their ink and
        // any nearer leg mask the flame, its smoke and sparks together.
        static int Leg(int part)=>part switch {
            >=5 and <=14 or 31 or 32 or 35 or >=PlateLayout.LeftLeg and <PlateLayout.RightLeg=>2,
            >=15 and <=24 or 33 or 34 or 36 or >=PlateLayout.RightLeg and <PlateLayout.RightArm=>3,
            _=>0
        };
        bool InFront(int i,int slot,float z){
            int part=continuous[i];
            if(part==0)return false;
            if(slot<2)return depth[i]>z+.12f;
            if(slot==EffectMask.Cabin)return part is not (2 or 27)&&depth[i]>z;
            if(slot==EffectMask.Pelvis)return part!=1&&depth[i]>z;
            int leg=Leg(part);
            return leg==0||leg!=slot&&depth[i]>z;
        }
        bool Blocked(int i,int slot,float z){
            if(continuous[i]!=0)return InFront(i,slot,z);
            if(paint[i]!=Livery.Ink)return false;
            // Exterior ink has no surface of its own. Trace the same brush
            // as Ink() and occlude only for a nearer contributing part.
            // The flame must be free to cross the edge of its own mount.
            int k=outline,r=k*Size;
            int x=i%Size;
            if(x<k||x>=Size-k||i<r||i>=paint.Length-r)return false;
            for(int j=i-r,b=0;b<brush.Length;b++,j+=Size){
                int half=brush[b];
                for(int at=j-half;at<=j+half;at++)
                    if(continuous[at]!=0&&InFront(at,slot,z))return true;
            }
            return false;
        }
        void WoundMask(EffectMask mask,int slot,float origin,float x0,float y0,float dx,bool sparkOnly){
            // Include bilinear neighbours so a bright texel can't leak onto
            // a barrel or an arm along a diagonal silhouette.
            int margin=(int)Ceiling(dx);
            int rows=sparkOnly?LimbEffects.SparkRows:EffectMask.Height;
            if(sparkOnly)Array.Clear(mask.coverage,rows*EffectMask.Width,(EffectMask.Height-rows)*EffectMask.Width);
            for(int y=0,k=0;y<rows;y++){
                int py=(int)Round(y0+y*dx);
                float z=origin+(y-8.5f)*mask.step*Stride.Depth/(Stride.Rise*Stride.Unit);
                for(int x=0;x<EffectMask.Width;x++,k++){
                    int px=(int)Round(x0+x*dx);
                    bool block=false;
                    for(int sy=Math.Max(0,py-margin);!block&&sy<=Math.Min(Size-1,py+margin);sy++)
                        for(int sx=Math.Max(0,px-margin),i=sy*Size+sx;sx<=Math.Min(Size-1,px+margin);sx++,i++)
                            if(Blocked(i,slot,z)){block=true;break;}
                    mask.coverage[k]=block?(byte)0:(byte)255;
                    if(!block)mask.visible=true;
                }
            }
        }
        void BarrelMask(EffectMask mask,Stride pose,int arm){
            // A texel here corresponds to exactly one painted sprite pixel.
            // Match both grids, even when the view has been shifted or resized.
            const int side=EffectMask.HotSide;
            float pixel=QuadWidth/Size;
            float pitch=mask.step=pixel*Stride.Unit;
            var start=pose.BarrelBase(arm);
            var tip=pose.BarrelTip(arm);
            var axis=(tip-start)/Vector3.DistanceSquared(tip,start);
            var origin=new Vector2(OffsetX,OffsetY)*Stride.Unit;
            var mid=(Stride.Screen((start+tip)*.5f)-origin)/pitch;
            float half=(Size-side)*.5f;
            int x0=(int)Round(half+mid.X),y0=(int)Round(half+mid.Y);
            mask.center=origin+new Vector2(x0-half,y0-half)*pitch;
            Array.Clear(mask.coverage);
            for(int py=Math.Max(0,y0);py<Math.Min(Size,y0+side);py++){
                float up=OffsetY+(py-(Size-1)*.5f)*pixel+Stride.Rise*Stride.Floor;
                for(int px=Math.Max(0,x0),i=py*Size+px;px<Math.Min(Size,x0+side);px++,i++){
                    if(continuous[i]!=(arm==0?26:LeftBarrel)||paint[i]==Livery.Ink)continue;
                    float d=depth[i];
                    var point=new Vector3(OffsetX+(px-(Size-1)*.5f)*pixel,
                        Stride.Depth*up-Stride.Rise*d,Stride.Rise*up+Stride.Depth*d);
                    float t=Math.Clamp(Vector3.Dot(point-start,axis),0,1);
                    // SD concentrates heat near the muzzle. Leave the breech
                    // and the retaining bands legible even at full temperature.
                    float metal=Livery.BarrelExposure(paint[i]);
                    float midHeat=Math.Clamp((t-.33f)/.35f,0,1);
                    float end=Math.Clamp((t-.70f)/.20f,0,1);
                    mask.coverage[(py-y0)*side+px-x0]=(byte)(255*metal*(.09f+.31f*midHeat+.60f*end));
                    mask.visible=true;
                }
            }
        }
    }
}
