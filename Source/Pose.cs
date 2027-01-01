using System;
using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector3;
using Q=System.Numerics.Quaternion;
using M=System.Numerics.Matrix4x4;

namespace Patriot.Walker
{
    internal sealed partial class Stride
    {
        public float ReachMargin,MaxArmError,BodyBob;
        public V WaistPoint{get;private set;}
        public float ModelHeading{get;private set;}
        public readonly V?[] SlewPoint=new V?[2];
        public readonly V[] AimPlane=new V[2];
        float spring,filtered;
        internal readonly ArmWeapon[] Kits={ArmWeapon.Gun,ArmWeapon.Rockets};
        internal readonly int[] RocketPort=new int[2];
        internal readonly float[] Spin=new float[2],Setback=new float[2];
        internal const int LeftSpindle=RoofMount.Head+1;
        internal static int Spindle(int side)=>side==0?25:LeftSpindle;
        internal static readonly M Mirror=M.CreateScale(-1,1,1);
        public float Elevation{get;set;}
        internal V Vent(int arm){
            V f=Normal(rig.Bind[27]);
            return V.Transform(Loader.Port(rig,RocketPort[arm],Loader.Center(rig),f),Joints[2+arm]);
        }
        internal float Runout(int arm)=>V.Distance(V.Transform(rig.SpindleTip,Joints[Spindle(arm)]),V.Transform(rig.SpindleTip,Joints[2+arm]));
        public V SignalExit=>V.Transform(rig.Sockets[1],Joints[24]);
        static V Normal(V v)=>V.Normalize(v);
        static V Rot(V v,Q r)=>V.Transform(v,r);
        static Q Yaw(float degrees)=>Q.CreateFromAxisAngle(Z,-degrees*Rad);
        static float Cosine(float x)=>Math.Clamp(x,-1,1);
        static Q FromTo(V u,V v){
            float dot=Cosine(V.Dot(u,v));
            if(dot<-.99999f)return Q.CreateFromAxisAngle(Normal(V.Cross(u,Abs(u.Z)<.9f?Z:V.UnitX)),PI);
            return Q.Normalize(new Q(V.Cross(u,v),1+dot));
        }
        static M Pivoted(V original,V target,Q r){
            var matrix=M.CreateFromQuaternion(r);
            matrix.Translation=target-V.TransformNormal(original,matrix);
            return matrix;
        }
        V Placed(int label,int bone)=>V.Transform(rig.Bind[label],Joints[bone]);
        void Pose(float rightLag,float leftLag){
            var bind=rig.Bind;
            V mid=(Feet[0].World+Feet[1].World)*.5f-Position;
            V desired=new V(channels[0],channels[1],channels[2]);
            var yaw=Yaw(Hips);
            V center=Rot(V.Lerp(bind[0],desired,blend),yaw);
            float injury=Max(limpLeft,limpRight)*blend;
            center+=Mix(.29f,.13f,injury)*blend*(mid-Forward(Hips)*Dimension(Bias,Direction));
            // At high cadence use the active clip's lower stance as the preload.
            // Retain the original timing of the compression without letting a
            // lagging spring pull a planted leg straight at full extension.
            float side=Max(0,1-Abs(Abs(Direction)-2));
            float rest=Mix(bind[0].Z,Mix(1.86f,2.02f,Ease(side)),blend);
            float targetHeight=Mix(rest,center.Z,Mix(.52f,1,injury));
            spring+=.54f*((targetHeight-bind[0].Z)-spring);
            filtered+=.54f*(spring-filtered);
            center.Z=Mix(targetHeight,bind[0].Z+filtered,.55f);
            // The firing arm sends the chassis backward over the planted
            // shoes. Feed the lean into the existing joint and reach solver.
            int right=Kits[0] switch{
                ArmWeapon.AntiTank=>Arms[0].frame.Recoil,
                ArmWeapon.Lumberer when Arms[0].Factory.Shot<=64=>Arms[0].Factory.Shot,
                _=>0
            };
            int left=Kits[1]==ArmWeapon.AntiTank?Arms[1].frame.Recoil:0;
            rig.Brace(right,left,out var setback,out var shock);
            center+=Rot(setback,Yaw(Body));
            float block=HasShield?GuardCompression():0;
            var pitch=Q.CreateFromAxisAngle(V.UnitX,(Cabin.Pitch+1.17f*block)*Rad);
            center+=Z*(Cabin.Height-.044f*block)+Forward(Hips)*(Cabin.Forward-.068f*block);
            // The reference animates the pelvis as well as the cockpit.
            // Keep its full weight transfer while aiming. The arm solver
            // stabilizes the bores. Only the fixed beacon mount needs the
            // waist to counter-rotate against the incoming pelvis twist.
            var tilt=limpTilt*blend+shock;
            float twist=-tilt.Z*Deg;
            var lean=Q.CreateFromAxisAngle(V.UnitX,tilt.X)*Q.CreateFromAxisAngle(V.UnitY,tilt.Y);
            yaw=Yaw(Hips+twist);
            var pelvis=yaw*lean*pitch;
            ModelHeading=Hips+twist+(Following&&!Tracking?Limit(Waist-twist,Stop):Waist);
            var body=Yaw(ModelHeading)*lean*pitch*Q.CreateFromAxisAngle(V.UnitX,channels[3]*blend)*Q.CreateFromAxisAngle(V.UnitY,channels[4]*blend);
            float strike=HasShield?BashPose(ref center,ref yaw,ref pelvis,ref body):0;
            injury*=1-strike;
            float MaxSpan(int i)=>V.Distance(bind[i],bind[i+1])+V.Distance(bind[i+1],bind[i+2])+V.Distance(bind[i+2],bind[i+3])-.016f;
            // On a sharp change of course, a late pickup can momentarily
            // leave an injured leg too far behind. Shift weight toward the
            // supporting shoe before lowering the whole chassis for reach.
            if(injury>0){
                foreach(var f in Feet){
                    int i=4+10*f.Id;
                    V d=center+Rot(bind[i]-bind[0],pelvis)-(f.World-Position);
                    float z=d.Z-f.RestZ-f.Lift;
                    d.Z=0;
                    float span=d.Length(),length=MaxSpan(i);
                    float room=Sqrt(Max(.01f,length*length-z*z));
                    float shift=Math.Clamp(span-room+.08f,0,.27f)*injury;
                    if(shift>0)center-=d*(shift/Max(.01f,span));
                }
            }
            // Both leg chains have a hard geometric reach. Compress the suspension
            // only when the current foot anchors would otherwise force stretching.
            foreach(var f in Feet){
                int i=4+10*f.Id;
                V top=center+Rot(bind[i]-bind[0],pelvis);
                V delta=top-(f.World-Position);
                float limit=MaxSpan(i);
                float maxZ=Sqrt(Max(.01f,limit*limit-delta.X*delta.X-delta.Y*delta.Y))+f.RestZ+f.Lift;
                if(top.Z>maxZ)center.Z-=top.Z-maxZ;
            }
            BodyBob=center.Z-bind[0].Z;
            Joints[0]=Pivoted(bind[0],center,pelvis);
            V waist=WaistPoint=Placed(1,0);
            Joints[1]=Pivoted(bind[1],waist,body);
            Doors();
            ReachMargin=10;
            foreach(var f in Feet)Leg(f,yaw,strike,Cabin.Bend-1.5f*block);
            lastBody=body;lastRight=rightLag;lastLeft=leftLag;
            // Bind-space offsets rotate first, then inherit the live body and weapon poses.
            var socket=rig.Sockets;
            Joints[24]=Pivoted(socket[0],socket[0],Q.CreateFromAxisAngle(V.UnitX,Elevation*Rad))*Joints[1];
            PositionArms();
        }
        Q lastBody=Q.Identity;
        float lastRight,lastLeft;
        internal void PositionArms(){
            Arm(0,lastBody,lastRight);
            Arm(1,lastBody,lastLeft);
            var pin=rig.Sockets[2];
            for(int i=0;i<2;i++)Joints[Spindle(i)]=Kits[i]==ArmWeapon.Gun?
                Pivoted(pin,pin,Q.CreateFromAxisAngle(rig.SpinAxis,Spin[i]*Rad))*Joints[i+2]:M.Identity;
            PositionLoaders();
            StowRoof();
            MaxArmError=Max(Miss[0],Miss[1]);
        }
        void Leg(Shoe f,Q yaw,float strike,float cabBend){
            int i=4+10*f.Id;
            var b=rig.Bind;
            V hip=Placed(i,0);
            V ankle=f.World-Position+Z*(f.RestZ+f.Lift);
            V d=ankle-hip;
            float l0=(b[i+1]-b[i]).Length(),l1=(b[i+2]-b[i+1]).Length(),l2=(b[i+3]-b[i+2]).Length();
            float span=d.Length();
            f.Reach=l0+l1+l2-span;ReachMargin=Min(ReachMargin,f.Reach);
            V axis=Normal(d);
            V face=strike>0?Rot(V.UnitY,yaw):Forward(Hips-limpTilt.Z*blend*Deg);
            V pole=Normal(face-axis*V.Dot(face,axis));
            // Recover the three rigid lengths. The signed angle between the long
            // links is the remaining degree of freedom, sampled from the walk.
            V upper0=Normal(b[i+1]-b[i]),lower0=Normal(b[i+3]-b[i+2]);
            float neutral=Atan2(upper0.Y,-upper0.Z)-Atan2(lower0.Y,-lower0.Z);
            float allowed=Acos(Cosine(((span-l1)*(span-l1)-l0*l0-l2*l2)/(2*l0*l2)));
            float bend=Limit(Mix(neutral,channels[5+f.Id*2],blend*(1-strike))+cabBend*Rad,.98f*allowed);
            // The triangle also has a lower bend bound. When a fast pivot
            // compresses the other leg, a nearly straight pair can be longer
            // than the combined ankle span and middle segment.
            float minimum=Acos(Cosine(((span+l1)*(span+l1)-l0*l0-l2*l2)/(2*l0*l2)));
            if(Abs(bend)<minimum)bend=CopySign(minimum,bend);
            float pair2=l0*l0+l2*l2+2*l0*l2*Cos(bend);
            float c=Cosine((span*span+l1*l1-pair2)/(2*span*l1));
            V middle=l1*(axis*c-pole*Sqrt(Max(0,1-c*c)));
            V pair=d-middle;
            V along=Normal(pair);
            V tangent=Normal(pole-along*V.Dot(pole,along));
            V upper=l0*((l0+l2*Cos(bend))*along+l2*Sin(bend)*tangent)/Sqrt(pair2);
            V knee=hip+upper,heel=knee+middle;
            Chain(i,hip,knee,yaw);Chain(i+1,knee,heel,yaw);Chain(i+2,heel,ankle,yaw);
            var foot=Yaw(f.Yaw)*Q.CreateFromAxisAngle(V.UnitX,f.Pitch);
            Joints[i+3]=Pivoted(b[i+3],ankle,foot);
            f.Error=V.Distance(Placed(i+3,i+2),ankle);
            f.MinClearance=f.Lift-Abs(Sin(f.Pitch))*.8f;
            Rod(i+4,i,i+2,yaw);Rod(i+6,i+2,i+3,yaw);Rod(i+8,i+2,i+3,yaw);
        }
        void Chain(int index,V top,V end,Q yaw){
            var b=rig.Bind;
            V a=Normal(Rot(b[index+1]-b[index],yaw));
            var r=FromTo(a,Normal(end-top))*yaw;
            Joints[index]=Pivoted(b[index],top,Q.Normalize(r));
        }
        void Rod(int i,int from,int to,Q yaw){
            var b=rig.Bind;
            V a=Placed(i,from),c=Placed(i+1,to);
            var r=FromTo(Normal(Rot(b[i+1]-b[i],yaw)),Normal(c-a))*yaw;
            Joints[i]=Pivoted(b[i],a,r);Joints[i+1]=Pivoted(b[i+1],c,r);
        }
        void Arm(int arm,Q body,float lag){
            if(Kits[arm]>=ArmWeapon.Autocannon){
                Articulate(arm,lag);
                return;
            }
            var b=rig.Bind;
            // Mirror the donor's attachment, not the opposite arm's pivot.
            int donor=Kits[arm]==ArmWeapon.Empty?arm:(int)Kits[arm];
            bool mirror=donor!=arm;
            var sign=mirror?new V(-1,1,1):V.One;
            var pin=b[2+donor]*sign;
            V pivot=Placed(1,pin),ray=b[26+donor]*sign;
            V offset=(donor==0?rig.GunExit:rig.Sockets[3+RocketPort[arm]])*sign-pin;
            Q q=body;
            V objective=Target-Position;
            if(Tracking){
                // The two VF turrets have the same fire-control origin. Retain
                // their slew error, then converge from the true, separated exits.
                objective=SlewPoint[arm]??Rot(objective,Yaw(lag));
                // A point anywhere along the bore defines the same ray. Use
                // its perpendicular offset from the pivot to keep convergence
                // independent of barrel length on close crossings.
                var across=offset-ray*(V.Dot(ray,offset)/V.Dot(ray,ray));
                for(int j=0;j<9;j++){
                    V forward=Normal(Rot(ray,q));
                    V toward=Normal(objective-pivot-Rot(across,q));
                    q=Q.Normalize(FromTo(forward,toward)*q);
                }
            }
            AimPlane[arm]=objective;
            var axis=Rays[arm]=Normal(Rot(ray,q));
            // Moving along the live bore leaves convergence unchanged.
            pivot-=axis*Setback[arm];
            var joint=Pivoted(pin,pivot,q);
            Joints[arm+2]=mirror?Mirror*joint:joint;
            var muzzle=Muzzles[arm]=pivot+Rot(offset,q);
            var to=Target-Position-muzzle;
            Miss[arm]=Tracking?Unit*(to-axis*Max(0,V.Dot(axis,to))).Length():0;
            GunTurn[arm]=Acos(Cosine(V.Dot(Normal(Rot(ray,body)),axis)))*Deg;
        }
    }
}
