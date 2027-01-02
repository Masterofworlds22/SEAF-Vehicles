using System;
using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;
namespace Patriot.Walker {
    // Local time is derived from the hauler's wait toil. Drawing must not
    // advance the animation, consume stock or play sound.
    internal readonly struct LumbererLoad {
        internal const int SingleTicks=360,CanInterval=300,DoubleTicks=SingleTicks+CanInterval,CanUnits=25;
        // Contacts are aligned to the recorded attack inside each short clip.
        // No queue or delayed callbacks survive an interruption or a reload.
        internal static string Cue(int elapsed,bool cannon,bool both){
            if(cannon)return elapsed switch{
                23=>"Rearm51Catch",
                69=>"Rearm51Open",
                149=>"Rearm51Tray",
                218=>"Rearm51Feed",
                281=>"Rearm51Shut",
                327=>"Rearm51Latch",
                _=>null
            };
            return elapsed switch{
                32=>"Rearm51TurnA",
                81=>"Rearm51VentA",
                201=>"Rearm51GuideA",
                264=>"Rearm51SeatA",
                315=>"Rearm51LockA",
                CanInterval+32 when both=>"Rearm51TurnB",
                CanInterval+81 when both=>"Rearm51VentB",
                CanInterval+201 when both=>"Rearm51GuideB",
                CanInterval+264 when both=>"Rearm51SeatB",
                CanInterval+315 when both=>"Rearm51LockB",
                _=>null
            };
        }
        internal const int Door=21,Cassette=22,Outer=23;
        internal static readonly V Hinge=new V(1.831f,0,2.821f);
        internal static readonly V Axis=V.Normalize(new V(0,-.510f,.424f));
        internal static V Socket(int j)=>new V(1.313f+(j==0?.131f:-.131f),-.602f,2.855f);
        readonly float time;
        readonly int incoming,loaded;
        internal LumbererLoad(FactoryFrame state){
            time=state.Reload==0?-1:(state.Reload-1)/60f;
            incoming=state.Incoming;
            loaded=3-state.EmptyCases;
        }
        internal static float Ease(float u,float a,float b){
            float s=Math.Clamp((u-a)/(b-a),0,1);
            return s*s*(3-2*s);
        }
        internal const float HatchStart=.54f,HatchEnd=1.45f,LoadStart=1.82f,LoadSeat=4.15f,CloseStart=4.49f,CloseEnd=5.54f;
        internal float DoorAngle=>(Ease(time,HatchStart,HatchEnd)-Ease(time,CloseStart,CloseEnd))*(PI*.5f);
        internal M Panel=>M.CreateRotationY(DoorAngle,Hinge);
        // The three visible links are a window on the magazine. A top-up
        // withdraws the partial cassette first. An empty feed has no links.
        bool Outgoing=>loaded>0&&time>=HatchEnd&&time<2.14f;
        float Arrival=>loaded>0?2.25f:LoadStart;
        int VisibleRounds=>time<0||time<HatchEnd||Outgoing?loaded:
            time<Arrival?0:Math.Min(3,loaded+incoming);
        internal bool Visible(int part,bool firing){
            if(part is 11 or 15)return firing;
            if(part is >=12 and <=14)return part-12<VisibleRounds;
            if(part==Cassette)return VisibleRounds>0;
            if(part==Outer||part==Outer+1)return Present(part-Outer);
            return true;
        }
        internal V AmmoSlide {
            get{
                if(time<HatchEnd||time>=LoadSeat)return V.Zero;
                float pick=Outgoing?Ease(time,1.91f,2.14f):1-Ease(time,Arrival,2.84f);
                float slide=Outgoing?Ease(time,HatchEnd,1.94f):1-Ease(time,3.21f,LoadSeat);
                // The cassette arrives from below the operator's sightline,
                // lands on the door rails, slides across them, then seats.
                float lift=.022f*Ease(slide,.025f,.216f);
                return new V(.362f*slide+.411f*pick,-.072f*pick,lift+.104f*pick);
            }
        }
        const float PitchTime=CanInterval/60f;
        internal float Local(int i)=>i==1&&incoming<=CanUnits?-1:time-.67f-i*PitchTime;
        internal float Key(int i){
            var u=Local(i);
            return Ease(u,0,.77f)-Ease(u,4.01f,4.78f);
        }
        internal float Pull(int i){
            var u=Local(i);
            float clear=Ease(u,.81f,1.58f)-Ease(u,3.20f,3.97f);
            return .071f*Key(i)+.351f*clear+.210f*Lift(i);
        }
        internal float Lift(int i){
            var u=Local(i);
            return Ease(u,1.60f,2.21f)-Ease(u,2.57f,3.18f);
        }
        internal bool Present(int i){
            var u=Local(i);
            return u<=2.21f||u>=2.57f;
        }
        internal M Can(int i,int socket){
            V pivot=Socket(i);
            // Right-hand thread as seen looking in from the cylinder cap.
            float angle=(socket==0?1:-1)*Key(i)*(.5f*PI);
            var shift=Axis*Pull(i);
            // Pull clear of the threaded fitting before lifting the can.
            shift+=new V(0,-.114f,.210f)*Lift(i);
            return M.CreateTranslation(-pivot)*M.CreateFromAxisAngle(Axis,angle)*M.CreateTranslation(pivot+shift);
        }
    }
    internal sealed partial class ArmRig {
        // Keep the original muzzle and recoil tracks. Only the receiver's
        // service parts use the new local transforms, mirrored once by Mount.
        void LoadCannon(){
            var load=new LumbererLoad(Factory);
            var slide=M.CreateTranslation(load.AmmoSlide);
            motion[LumbererLoad.Door]=load.Panel*motion[2];
            motion[LumbererLoad.Cassette]=slide*motion[2];
            if(Factory.Reload!=0)for(int i=12;i<=14;i++)motion[i]*=slide;
        }
        void LoadTorch(){
            var load=new LumbererLoad(Factory);
            for(int i=0;i<2;i++)motion[LumbererLoad.Outer+i]=
                Factory.Reload==0?motion[3]:load.Can(i,side)*motion[3];
        }
    }
}
