using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using static System.MathF;
using M=System.Numerics.Matrix4x4;
using Q=System.Numerics.Quaternion;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class FactoryRig {
        readonly record struct Clip(M[] samples,int count,int joints){
            internal int At(int frame)=>Math.Clamp(frame,0,count-1)*joints;
        }
        internal readonly record struct Strike(float travel,V center,Q pelvis,Q cab,Vector4 left,Vector4 right);
        readonly Dictionary<string,Clip> tracks=new();
        readonly Strike[] strikes=new Strike[124];
        internal Strike At(int age)=>strikes[Math.Clamp(age-1,0,strikes.Length-1)];

        void ReadMotion(string path){
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"Factory.motion")))){
                if(r.BaseStream.Length>2*1024*1024||r.ReadInt32()!=0x314b4d46||r.ReadInt32()!=60||r.ReadInt32()!=20)
                    throw new InvalidDataException("Unexpected arm animation header.");
                for(int k=0;k<20;k++){
                    int index=r.ReadInt32();string name=r.ReadString();
                    int poses=r.ReadInt32(),n=r.ReadInt32();
                    int owner=name switch {
                        "CannonRecoil" or "BreechCycle"=>0,
                        "FlakIndex" or "FlakFeed"=>2,
                        "Press" or "GuardUp" or "Flank" or "Bash" or "WideBash" or "Fold" or "Breathe" or "Walk"
                            or "ImpactA" or "ImpactB" or "GlanceA" or "GlanceB"=>3,
                        "RightUpper" or "RightLower"=>4,
                        "LeftUpper" or "LeftLower"=>5,
                        _=>throw new InvalidDataException("Unknown arm animation.")
                    };
                    if(index!=owner||n!=bones[owner]||poses<2||poses>181||
                        (name=="Bash"||name=="WideBash")&&poses!=strikes.Length)
                        throw new InvalidDataException("Mismatched attachment skeleton.");
                    var frames=RigData.Read<M>(r,n*poses);
                    foreach(ref readonly var m in frames.AsSpan())
                        if(!(Abs(m.GetDeterminant()-1)<.0001f&&m.Translation.LengthSquared()<400))
                            throw new InvalidDataException("Invalid arm transform.");
                    tracks.Add(name,new Clip(frames,poses,n));
                }
                if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Trailing animation data.");
            }
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"Chassis.motion")))){
                if(r.ReadInt32()!=0x31534843||r.ReadInt32()!=60||r.ReadInt32()!=strikes.Length)
                    throw new InvalidDataException("Mismatched shield and chassis clips.");
                float F(){
                    var v=r.ReadSingle();
                    if(!(Abs(v)<10))throw new InvalidDataException("Invalid chassis position.");
                    return v;
                }
                Q Rotation(){
                    var q=new Q(F(),F(),F(),F());
                    if(!(Abs(q.LengthSquared()-1)<.001f))throw new InvalidDataException("Invalid chassis orientation.");
                    return Q.Normalize(q);
                }
                Vector4 Foot()=>new(F(),F(),F(),F());
                for(int i=0;i<strikes.Length;i++)
                    strikes[i]=new Strike(F(),new V(F(),F(),F()),Rotation(),Rotation(),Foot(),Foot());
                if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Trailing chassis animation data.");
            }
        }
        internal void Apply(string name,int at,M[] output){
            var c=tracks[name];
            Array.Copy(c.samples,c.At(at),output,0,c.joints);
        }
        // Blend in each hinge's parent frame. Blending world matrices directly
        // would shorten the shield boom when the carriage turns across the cab.
        internal void Blend(string name,float at,float weight,V[] pins,M[] output){
            if(weight<=0)return;
            var c=tracks[name];
            at=Math.Clamp(at,0,c.count-1);
            int tick=(int)at,lo=c.At(tick),hi=c.At(tick+1);
            if(at==tick&&weight>=1){Array.Copy(c.samples,lo,output,0,c.joints);return;}
            static M Local(M[] samples,int j){
                if(!M.Invert(samples[j-1],out var inverse))throw new InvalidDataException("Shield linkage.");
                return samples[j]*inverse;
            }
            static M Mix(M a,M b,V pin,float t){
                if(t<=0)return a;if(t>=1)return b;
                var rotation=Q.Slerp(Q.CreateFromRotationMatrix(a),Q.CreateFromRotationMatrix(b),t);
                var result=M.CreateFromQuaternion(Q.Normalize(rotation));
                result.Translation=V.Lerp(V.Transform(pin,a),V.Transform(pin,b),t)-V.TransformNormal(pin,result);
                return result;
            }
            Span<M> next=stackalloc M[6];
            next[0]=M.Identity;
            for(int j=1;j<6;j++){
                var local=Mix(Local(c.samples,lo+j),Local(c.samples,hi+j),pins[j],at-tick);
                if(weight<1)local=Mix(Local(output,j),local,pins[j],weight);
                next[j]=local*next[j-1];
            }
            next.CopyTo(output);
        }
    }

    internal sealed partial class Stride {
        internal int FactoryId=45;
        bool Guarding(int hand)=>Kits[hand]==ArmWeapon.Shield&&((int)Damage&(1<<hand))==0;
        bool HasShield=>Guarding(0)||Guarding(1);
        internal bool PairedShields=>Guarding(0)&&Guarding(1);
        internal float GuardWeight=>Ease(blend);
        internal float BashTravel(int age)=>age<=0?0:rig.Factory.At(age).travel;
        internal int BashAge(int hand)=>Guarding(hand)&&Arms[hand].Factory.Motion==CabMotion.Stand?
            Arms[hand].Factory.Bash:0;
        // A heavy hit loads both legs before the guard springs back. Keep
        // the cockpit lifecycle independent of this transient displacement.
        float GuardCompression(){
            if(PairedShields)return 0;
            var frame=Arms[Guarding(1)?1:0].Factory;
            if(frame.Motion!=CabMotion.Stand||frame.Bash>0||frame.Hit<=0)return 0;
            int tick=frame.Hit-1;
            return Ease(tick/5f)*(1-Ease((tick-5)/15f));
        }

        // Preserve the locomotion planner's anchors through a lunge. The
        // animated contact points remain visible to the step effects until
        // the next tick, including when the action ends early or an arm breaks.
        readonly record struct Anchor(V world,float yaw,float pitch,float lift){
            internal Anchor(Shoe f):this(f.World,f.Yaw,f.Pitch,f.Lift){}
            internal void Restore(Shoe f){f.World=world;f.Yaw=yaw;f.Pitch=pitch;f.Lift=lift;}
        }
        (Anchor left,Anchor right)? walkingFeet;
        void RestoreFeet(){
            if(walkingFeet is not {} a)return;
            a.left.Restore(Feet[0]);a.right.Restore(Feet[1]);walkingFeet=null;
        }

        // The chassis clip already subtracts root travel. Only the vehicle
        // controller displaces the body, even during the moment of impact.
        float BashPose(ref V center,ref Q yaw,ref Q pelvis,ref Q cab){
            int hand=BashAge(1)>0?1:BashAge(0)>0?0:-1;
            if(hand<0)return 0;
            var frame=Arms[hand].Factory;
            float weight=Ease((frame.Bash-1)/12f)*Ease((124-frame.Bash)/15f);
            if(weight<=0)return 0;
            var s=rig.Factory.At(frame.Bash);
            bool mirror=hand==0;
            Q Reflect(Q q)=>mirror?new Q(q.X,-q.Y,-q.Z,q.W):q;
            var heading=Yaw(ModelHeading);
            var shift=mirror?new V(-s.center.X,s.center.Y,s.center.Z):s.center;
            center=V.Lerp(center,Rot(rig.Bind[0]+shift,heading),weight);
            yaw=Q.Slerp(yaw,heading,weight);
            pelvis=Q.Slerp(pelvis,heading*Reflect(s.pelvis),weight);
            cab=Q.Slerp(cab,heading*Reflect(s.cab),weight);
            walkingFeet=(new Anchor(Feet[0]),new Anchor(Feet[1]));
            foreach(var f in Feet){
                var sample=(f.Id==0)^mirror?s.left:s.right;
                var point=new V(.866f*f.Sign+(mirror?-sample.X:sample.X),sample.Y,0);
                f.World=V.Lerp(f.World,Position+Rot(point,heading),weight);
                f.Yaw+=weight*Wrap(ModelHeading-f.Yaw);
                f.Pitch=Mix(f.Pitch,sample.W,weight);
                f.Lift=Mix(f.Lift,sample.Z,weight);
            }
            return weight;
        }
    }
}
