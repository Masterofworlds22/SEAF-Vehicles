using System;
using static System.MathF;
using M=System.Numerics.Matrix4x4;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    // Ages are one-based. Zero is a cold gun at rest, including in the armory.
    // Capture by value so sharing a painted pose cannot share the animation clock.
    internal readonly record struct ArmFrame(int Bore,int Recoil,int Service,int Loaded,int Incoming,
        int Heat,int Opened,int Purge,int Lens,int Advance,int Period);
    internal sealed partial class Stride {
        internal readonly ArmRig[] Arms={new(0),new(1)};
        void Articulate(int side,float lag){
            var arm=Arms[side];
            var kind=Kits[side];
            if(kind>=ArmWeapon.Lumberer||kind==ArmWeapon.Autocannon&&FactoryId==49&&!Supply.installed){
                arm.model=rig.Factory.Weapon(kind,side);
                arm.AnimateFactory(rig.Factory,this);
            }else arm.model=rig.Weapon(kind,side);
            var parent=(side==0?M.Identity:Mirror)*Joints[1];
            var objective=Target-Position;
            if(Tracking)objective=SlewPoint[side]??Rot(objective,Yaw(lag));
            AimPlane[side]=objective;
            arm.Solve(parent,Tracking,objective);
            if(!Tracking&&HasShield&&kind!=ArmWeapon.Shield)arm.BraceForBash(BashAge(1-side));
            var mount=Joints[side+2]=arm.Mount(parent);
            var muzzle=Muzzles[side]=arm.Exit(mount);
            var axis=Rays[side]=Normal(V.TransformNormal(V.UnitY,mount));
            var to=Target-Position-muzzle;
            // A point-blank target can be between the shoulder and the exit.
            // Evaluate the bore line, while preserving the physical firing port.
            Miss[side]=Tracking&&kind!=ArmWeapon.Shield?Unit*(to-axis*V.Dot(axis,to)).Length():0;
            GunTurn[side]=Acos(Cosine(V.Dot(Normal(V.TransformNormal(V.UnitY,parent)),axis)))*Deg;
        }
    }

    internal sealed partial class ArmRig {
        internal readonly int side;
        internal ArmModel model;
        internal ArmFrame frame;
        internal int Bore=>frame.Bore;
        float pitch,yaw;
        internal ArmRig(int side)=>this.side=side;
        internal static float Ramp(float t,float a,float b){
            float f=Math.Clamp((t-a)/(b-a),0,1);
            return f*f*(3-2*f);
        }
        internal void Solve(M parent,bool tracking,V objective){
            pitch=yaw=0;
            if(!tracking||model.kind==ArmWeapon.Shield||!M.Invert(parent,out M inverse))return;
            // Shoulder pitch first, then yaw the entire receiver about its post.
            // During the last part of the AC recovery, converge the next barrel.
            V local=V.Transform(objective,inverse);
            var pin=model.axis;
            V lip=model.Lip(Bore);
            if(model.kind==ArmWeapon.Autocannon&&frame.Recoil!=0)
                lip=V.Lerp(lip,model.Lip(1-Bore),Ramp(frame.Recoil,17,28));
            var d=local-pin;
            float height=lip.Z-pin.Z;
            float run=Sqrt(Max(.00001f,d.Y*d.Y+d.Z*d.Z-height*height));
            pitch=Atan2(d.Z,d.Y)-Atan2(height,run);
            float x=local.X-model.post.X,y=run+pin.Y-model.post.Y;
            float offset=lip.X-model.post.X;
            yaw=Atan2(-x,y)+Asin(Math.Clamp(offset/Sqrt(Max(.00001f,x*x+y*y)),-1,1));
            int t=frame.Service;
            if(Factory.Reload>0&&model.factoryIndex is 0 or 1){
                int length=Factory.Incoming>LumbererLoad.CanUnits?LumbererLoad.DoubleTicks:LumbererLoad.SingleTicks;
                float park=Ramp(Factory.Reload,1,30)-Ramp(Factory.Reload,length-30,length);
                pitch*=1-park;yaw*=1-park;
            }
            if(t>0&&model.factoryIndex<0){
                int release=model.kind==ArmWeapon.AntiTank?612-Shorten:frame.Incoming==1?332:592;
                float park=Ramp(t,18,60)-Ramp(t,release,release+42);
                pitch*=1-park;yaw*=1-park;
            }
        }
        internal M Mount(M parent)=>M.CreateRotationZ(yaw,model.post)*M.CreateRotationX(pitch,model.axis)*parent;
        internal V Exit(M mount){
            if(model.factoryIndex>=0)return FactoryExit(mount);
            if(model.kind==ArmWeapon.Autocannon)return V.Transform(model.Lip(Bore),Recoil(Bore,0)*mount);
            if(model.kind==ArmWeapon.AntiTank)return V.Transform(model.upper-V.UnitY*Stroke(),mount);
            return V.Transform(model.upper,mount);
        }

        // The schematic and orbital renderer can transform the complete pose
        // after solving. Always inherit the current cab transform for drawing.
        internal M Part(int part,Stride pose,bool cap){
            var tilt=M.CreateRotationX(pitch,model.axis);
            if(cap){
                if(model.factoryIndex is not (0 or 1))return tilt*pose.Joints[1];
                // These guards follow the pitch housing (torch) or the
                // receiver (cannon). Their left vertices are already handed.
                var joint=Part(part,pose,false);
                return side==0?joint:Stride.Mirror*joint;
            }
            var parent=(side==0?M.Identity:Stride.Mirror)*pose.Joints[1];
            var gun=pose.Joints[2+side];
            if(model.factoryIndex>=0)return motion[part]*(part==0?parent:part==1?tilt*parent:gun);
            if(model.kind==ArmWeapon.Autocannon){
                if(part==0)return parent;
                if(part==1)return tilt*parent;
                if(part==3||part==4)return Recoil(part-3,0)*gun;
                if(part is >=5 and <=10)return Recoil((part-5)/3,(part-5)%3+1)*gun;
                if(part>=14&&part!=21)return Helix(part)*gun;
                return gun;
            }
            if(part==5)return parent;
            if(part==0)return tilt*parent;
            return model.kind==ArmWeapon.AntiTank?Drum(part)*gun:Emitter(part)*gun;
        }
        internal bool Show(int part){
            if(model.factoryIndex is 0 or 1)return new LumbererLoad(Factory).Visible(part,Factory.Shot>0);
            if(model.kind==ArmWeapon.AntiTank){
                if(part==4)return frame.Recoil is >=1 and <=6;
                if(part>=20){
                    int i=part-20;
                    return i<frame.Loaded||i<frame.Loaded+frame.Incoming&&frame.Service>=Seat(i)-32;
                }
            }
            if(model.kind==ArmWeapon.Autocannon&&part>=22){
                int row=part>=31?1:0;
                float u=Cycle(row);
                if(u>.446f&&u<.487f)return false;
                if(part is 23 or 32){
                    int count=frame.Loaded+(u>=.487f?frame.Incoming:0);
                    return count>1||count==1&&row==Bore;
                }
            }
            return true;
        }

        M Recoil(int bore,int link){
            if(bore!=Bore||frame.Recoil==0)return M.Identity;
            return model.recoil[(bore*31+Math.Min(frame.Recoil-1,30))*4+link];
        }
        float Cycle(int row){
            if(frame.Incoming==1){
                // With an odd number of rounds the firing bore already has
                // the extra cartridge. The next round belongs on the other side.
                if(row!=(Bore^(frame.Loaded&1)))return 0;
                row=1;
            }
            return Math.Clamp(((frame.Service-18)/600f-(row==1?.076f:.509f))/.415f,0,1);
        }
        M Helix(int part){
            if(frame.Service==0)return M.Identity;
            int row=part<22?part%2:part>=31?1:0;
            float t=Cycle(row);
            float outwards=.965f*(Ramp(t,0,.22f)-Ramp(t,.81f,1));
            if(part is 16 or 17)return M.CreateTranslation(0,-outwards*.5f,0);
            if(part is 14 or 15 or 18 or 19)return M.CreateTranslation(0,-outwards,0);
            float angle=1.045f*(Ramp(t,.224f,.32f)-Ramp(t,.715f,.806f));
            var axis=new V(1.39f,0,model.Lip(row).Z);
            // Lift out the old cylinder. Bring the replacement in from outside
            // the cradle before locking it and telescoping both runners home.
            float lift=part<22?0:Ramp(t,.32f,.446f)-Ramp(t,.487f,.65f);
            return M.CreateRotationY(angle,axis)*M.CreateTranslation(.66f*lift,-outwards-.19f*lift,.124f*lift);
        }

        static readonly float[] kick={.13f,.37f,.61f,.78f,.91f,.97f,1};
        static readonly float[] flare={1,.91f,.72f,.52f,.23f,.12f};
        float Stroke(){
            int t=frame.Recoil-1;
            return t<0?0:.488f*(t<kick.Length?kick[t]:1-Ramp(t,10,64));
        }
        int Shorten=>(6-frame.Incoming)*54;
        int Seat(int i)=>209+54*(i-frame.Loaded);
        M Drum(int part){
            var offset=M.CreateTranslation(.125f,0,.067f);
            int t=frame.Service;
            if(part==7)return M.CreateTranslation(0,-Stroke(),0)*offset;
            if(part==4)return M.CreateScale(flare[frame.Recoil-1])*M.CreateTranslation(model.upper-V.UnitY*Stroke());
            if(part==13)return M.CreateRotationZ(2.102f*(Ramp(t,77,119)-Ramp(t,557-Shorten,597-Shorten)),new V(2.175f,-1.635f,2.653f))*offset;
            if(part!=3&&part<20)return offset;
            float turn=frame.Loaded;
            for(int i=frame.Loaded;i<frame.Loaded+frame.Incoming;i++)
                turn+=Ramp(t-Seat(i),7,21);
            float travel=.817f*(Ramp(t,120,166)-Ramp(t,516-Shorten,555-Shorten));
            var carrier=M.CreateRotationY(turn*PI/3,new V(1.660f,0,2.653f))*M.CreateTranslation(0,-travel,0)*offset;
            if(part==3||part-20<frame.Loaded)return carrier;
            return M.CreateTranslation(0,-.96f*(1-Ramp(t-Seat(part-20),-32,0)),0)*carrier;
        }

        internal float Open(int flap){
            if(frame.Purge>0)return 1-Ramp(frame.Purge-1-36*(2-flap),133,155);
            return Ramp(frame.Opened-1-4*flap,0,16);
        }
        M Emitter(int part){
            var body=M.CreateTranslation(1.582f,0,2.643f);
            if(part==1)return body;
            if(part is 3 or 8 or 13){
                int i=part/5;
                return M.CreateRotationZ(1.17f*Open(i),new V(.372f,-.689f+.178f*i,.147f))*body;
            }
            var pack=M.CreateTranslation(0,-.4f,0)*body;
            if(part==6)return pack;
            float advance=frame.Period==0?0:Math.Clamp((frame.Advance-1)/(float)frame.Period,0,1);
            if(frame.Purge>0){
                float u=Math.Clamp((frame.Purge-1)/52f,0,1);
                advance=6*(1-Pow(1-u,2));
            }
            return M.CreateRotationY((frame.Lens+advance)*PI/3)*pack;
        }
    }
}
