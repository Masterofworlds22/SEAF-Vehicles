using System;
using System.Numerics;
using static System.MathF;

namespace Patriot.Walker {
    // The ship socket and beacon are map projections. Ground travel is linear,
    // altitude is quadratic. The pose can be reconstructed at any simulation
    // tick from the saved endpoints alone, including on the first frame after load.
    internal readonly struct Approach {
        internal readonly float StartHeight,Curve,X,North;
        internal readonly int Facing;
        readonly float heading,run;
        internal Approach(float east,float north){
            X=east;
            StartHeight=Math.Clamp(24f+.60f*Sqrt(east*east+north*north),38f,80f);
            Curve=StartHeight*1.4f+Max(0,north);
            North=north+StartHeight;
            float y=North/Stride.Depth;
            run=Sqrt(X*X+y*y);
            heading=run<.0001f?0:Atan2(X,y);
            Facing=(int)Round(heading*(2/PI))&3;
        }
        internal float Height(float t)=>(1f-t)*(StartHeight+Curve*t);
        internal float Vertical(float t)=>Curve*(1f-2f*t)-StartHeight;
        internal Vector2 Tangent(float t)=>new(X,North+Vertical(t));
        internal Vector3 Velocity(float t)=>new(X,North/Stride.Depth,Vertical(t)/Stride.Rise);
        internal const float PivotHeight=2.17f;
        internal static readonly Vector3 Pivot=new(0,0,Stride.Floor+PivotHeight);
        internal const int BraceTicks=15;
        static readonly Vector3 Eye=new(0,-Stride.Rise,Stride.Depth);
        internal Matrix4x4 Attitude(float t,float left){
            // Roll the entire solved rig in the vertical plane of flight. A
            // camera-space flip at the apparent apex would hide the depth turn.
            float up=Vertical(t)/Stride.Rise;
            float angle=Atan2(run,-up);
            // A straight-up launch has no tangent at its physical apex.
            // Carry the rotation continuously through that neighborhood.
            float band=.17f*Curve/Stride.Rise;
            if(run<band&&Abs(up)<band){
                float u=up/band,spare=1f-run/band;
                angle=Atan2(run+.45f*band*spare*(1-u*u)*(1-u*u),-up);
            }
            float k=Math.Clamp(left/BraceTicks,0,1);
            float tilt=k*k*(3-2*k);
            var m=Matrix4x4.CreateRotationX(angle)*Matrix4x4.CreateRotationZ(-heading);
            // Near the line of sight, the cab would hide both feet for most
            // of the pass. Limit foreshortening by turning the rig toward
            // the image plane, keeping its projected axis on the tangent.
            // Fade the correction on dead-vertical passes through the camera.
            Vector3 soles=Vector3.TransformNormal(-Vector3.UnitZ,m);
            float depth=Vector3.Dot(soles,Eye);
            float legibility=Math.Clamp(Abs(X)*8/Curve,0,1);
            var normal=Vector3.Cross(soles,Eye);
            if(Abs(depth)>.50f&&normal.LengthSquared()>1e-9f){
                float correction=Asin(CopySign(.50f,depth))-Asin(Math.Clamp(depth,-1f,1f));
                m*=Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(normal),correction*legibility*legibility*(3-2*legibility));
            }
            if(tilt<1){
                var q=Quaternion.CreateFromRotationMatrix(m);
                var ground=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,-Facing*PI/2);
                m=Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(ground,q,tilt));
            }
            m.Translation=Pivot-Vector3.TransformNormal(Pivot,m);
            return m;
        }
    }

    internal sealed class FlightRig {
        internal readonly Stride Pose;
        readonly Matrix4x4[] rest;
        internal FlightRig(RigData rig,int factoryId=45){
            Pose=new Stride(rig,0,0,0){Cabin=CabPose.Dropping,FactoryId=factoryId,Paint=Exosuits.Finish(factoryId)};
            for(int i=0;i<2;i++){
                Pose.Kits[i]=Exosuits.Arm(factoryId,i);
                if(Pose.Kits[i]==ArmWeapon.Shield)Pose.Arms[i].Factory=new FactoryFrame(Motion:CabMotion.Drop);
            }
            Pose.Tick(0,0,0,null,0,0);
            rest=(Matrix4x4[])Pose.Joints.Clone();
        }
        internal void Apply(Matrix4x4 attitude){
            for(int i=0;i<rest.Length;i++)Pose.Joints[i]=rest[i]*attitude;
        }
    }
}
