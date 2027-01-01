using System;
using System.Numerics;
using static System.MathF;

namespace Patriot.Walker
{
    // X east, Y north, Z up. The game map is square. The 48 degree orthographic
    // model camera foreshortens its north axis, so undo that before foot planting.
    internal sealed partial class Stride
    {
        // Visual metres in map cells. All gait distances and VP orders remain in cells.
        public const float Original=.625f,DefaultScale=.84f;
        public static float Unit{get;private set;}=DefaultScale;
        public static void UsePreviousSizeForComparison(){Unit=Original;}
        public static float Scale=>Unit/Original;
        // Keep the bullseye at the same world elevation for every actor size.
        public static float PlateHeight=>.36f*Original/Unit;
        public const float PlateRise=.36f*Original*Rise;
        public const float Depth=.743144825f,Rise=.669130606f,Floor=-.046f,Height=1.52f;
        public const float Rate=60f,Trigger=20f,Stop=22f;
        const float Rad=PI/180,Deg=180/PI;
        static readonly float[] Length={2.89f,2.31f,1.73f,2.31f,2.89f,2.31f,1.73f,2.31f};
        static readonly float[] HalfWidth={.9f,1.11f,1.207f,1.11f,.906f,1.11f,1.207f,1.11f};
        static readonly float[] Bias={-.04f,-.112f,-.016f,-.12f,-.096f,-.12f,-.016f,-.112f};
        static readonly Vector3 Z=Vector3.UnitZ;
        readonly RigData rig;
        readonly float[] channels=new float[9];
        internal Loss Damage;
        float limpLeft,limpRight,outgoing;
        int switchTicks;
        Vector3 limpTilt;
        internal Vector3 Wound(Loss part)=>part switch{
            Loss.Gun=>Placed(1,new Vector3(1.15f,-.10f,3.29f)),
            Loss.Rockets=>Placed(1,new Vector3(-1.15f,-.10f,3.29f)),
            Loss.LeftLeg=>Placed(5,new Vector3(-1.08f,.86f,1.56f)),
            Loss.RightLeg=>Placed(15,new Vector3(1.08f,.86f,1.56f)),
            Loss.Hull=>Placed(1,new Vector3(0,.12f,3.76f)),
            Loss.Hips=>Placed(0,new Vector3(0,-.28f,2.05f)),
            _=>throw new ArgumentOutOfRangeException(nameof(part))
        };
        // Keep the two leaks apart in profile. The front of the torn knee
        // and the back of the heel plate move independently during a limp.
        internal Vector3 BurnPoint(int slot)=>slot switch{
            0 or 1 when Kits[slot]>=ArmWeapon.Autocannon&&((int)Worn&(1<<slot))!=0=>Placed(2+slot,Arms[slot].model.post),
            0 or 1 when ((int)Worn&(1<<slot))!=0=>Placed(2+slot,Kits[slot]==ArmWeapon.Gun?
                new Vector3(1.56f,-.02f,2.91f):new Vector3(-1.56f,-.14f,3.64f)),
            EffectMask.LeftAnkle=>Placed(7,new Vector3(-.87f,-.64f,.19f)),
            EffectMask.RightAnkle=>Placed(17,new Vector3(.87f,-.64f,.19f)),
            EffectMask.Cabin=>Placed(1,new Vector3(.61f,-.43f,3.70f)),
            EffectMask.Pelvis=>Placed(0,new Vector3(0,-.92f,1.97f)),
            _=>Wound((Loss)(1<<slot))
        };
        Vector3 Placed(int bone,Vector3 local)=>Vector3.Transform(local,Joints[bone]);
        public readonly Matrix4x4[] Joints=new Matrix4x4[LeftSpindle+1];
        public readonly Vector3[] Muzzles=new Vector3[2],Rays=new Vector3[2];
        public readonly float[] Miss=new float[2],GunTurn=new float[2];
        public Vector3 Position,Target;
        public float Hips,Waist,Course,Phase=.25f,Speed,Direction,StrideLength,Distance,AngularSpeed;
        public float Body=>Hips+Waist;
        public int Index=>Moving?((int)FloorF(Direction+.5f)&7):-1;
        public bool Moving,Tracking;
        // A beacon borrows the waist and footwork without creating a gun lock.
        public bool Following{get;private set;}
        public bool BeaconAligned{get;private set;}
        public int Contacts;
        int trackingFrames,stopping,firstFoot;
        float previousSpeed,blend,yawSpeed;
        Vector2 mapPosition;
        Vector3 travelPerCell;
        float stepTravel;
        bool catching;
        // Stationary turns have their own alternating cadence. A 59 tick
        // cycle leaves two or three ticks of double support between swings.
        const float StandingRate=62f;
        const int SwingTicks=27;
        int pivotFoot=-1,lastPivot=-1,pivotAge,pivotPause;
        float remainingYaw;
        static float FloorF(float a)=>MathF.Floor(a);
        public static float Wrap(float a)=>a-360*FloorF((a+180)/360);
        static float UnitInterval(float v)=>Math.Clamp(v,0,1);
        static float Ease(float v){v=UnitInterval(v);return v*v*(3-2*v);}
        static float Mix(float a,float b,float t)=>a+(b-a)*t;
        static float Limit(float v,float bound)=>Math.Clamp(v,-bound,bound);
        static Vector3 Right(float a)=>new Vector3(Cos(a*Rad),-Sin(a*Rad),0);
        static Vector3 Forward(float a)=>new Vector3(Sin(a*Rad),Cos(a*Rad),0);
        public static Vector3 Space(float x,float z)=>new Vector3(x/Unit,z/(Depth*Unit),0);
        public static Vector2 Screen(Vector3 v)=>new Vector2(v.X*Unit,(Depth*v.Y+Rise*(v.Z-Floor))*Unit);
        float Dimension(float[] source,float g){
            int i=(int)FloorF(g);
            return Mix(source[i&7],source[(i+1)&7],Ease(g-i));
        }
        public sealed class Shoe {
            public Vector3 World,From,Next;
            public float Yaw,FromYaw,NextYaw,Lift,Pitch,Slip,FirstSwing,StartLift,StartPitch;
            public bool Air,Locked,Lifted,Planted;
            internal bool clearedGround,swingCue,landed;
            internal float swing,start,end=1,injury,clipDirection;
            public int Id;
            public float Sign=>Id==0?-1:1;
            public float RestZ,Reach,Error,MinClearance;
            public Vector3 LastContact;
        }
        public readonly Shoe[] Feet={new Shoe{Id=0},new Shoe{Id=1}};
        public Stride(RigData data,float x,float z,float yaw){
            rig=data;
            Hips=Course=yaw;Position=Space(x,z);
            foreach(var f in Feet){
                f.RestZ=data.Bind[7+f.Id*10].Z;
                f.Yaw=yaw;
                f.World=Position+f.Sign*.866f*Right(yaw);
            }
            mapPosition=new Vector2(x,z);
            Tick(x,z,yaw,null,0,0);
        }
        void Turn(float wanted,float heading){
            float delta=Wrap(wanted-Hips);
            if(Following) {
                // The standing allowance includes the boundary. Keep walking anticipation intact.
                if(Moving ? Abs(delta)>=Trigger-.0001f : Abs(delta)>Trigger+.001f)catching=true;
                // Follow a sustained sweep while walking. At rest make a
                // corrective step and leave a little angle in the waist.
                if(catching&&Moving)trackingFrames=19;
                if(!Moving&&trackingFrames>0)trackingFrames--;
                if(catching&&Abs(delta)<=(Moving?.24f:6.1f)&&trackingFrames==0)catching=false;
            }else{catching=false;trackingFrames=0;}
            float command=0f;
            if(Following&&catching){
                float retained=Moving||trackingFrames>0?0:6f;
                command=CopySign(Max(0,Abs(delta)-retained),delta);
            }else if(!Following)command=Wrap(heading-Hips);
            float max=Moving?Min(86f,42+38*Abs(Wrap(wanted-Body))):StandingRate;
            // Ease into the correction. Leave enough yaw rate to catch up on the close pass.
            float desired=Limit(command*(Moving?12f:6.4f),max);
            yawSpeed+=Limit(desired-yawSpeed,(Moving?640:160)/Rate);
            float yaw=yawSpeed/Rate;
            if(yaw*command<=0)yaw=0;
            if(Abs(yaw)>Abs(command))yaw=command;
            Hips+=yaw;
            if(yaw==0)yawSpeed=0;
            AngularSpeed=yaw*Rate;
            remainingYaw=command-yaw;
            float rel=Following?Wrap(wanted-Hips):0;
            Waist=Limit(Waist+Limit(Limit(rel,Stop)-Waist,130/Rate),Stop);
        }
        // Delta, target and heading come only from the running game. No time or path keys.
        public void Tick(float x,float z,float heading,Vector2? point,float rightLag,float leftLag,float aimHeight=Height,bool locomotion=true,Vector2? beacon=null){
            RestoreFeet();
            Vector3 prev=Position;
            Position=Space(x,z);
            Vector3 delta=Position-prev;
            // The animation clock runs in square map cells. Space() stretches
            // the camera's depth axis solely for the rig and foot anchors.
            var mapNow=new Vector2(x,z);
            var movement=mapNow-mapPosition;
            mapPosition=mapNow;
            float distance=movement.Length();
            bool relocated=distance>.45f;
            // A discontinuous relocation (e.g. a VF recovery) is not a footstep.
            if(relocated){
                foreach(var f in Feet){f.World+=delta;f.From+=delta;f.Next+=delta;f.LastContact+=delta;}
                distance=0;
            }
            // A shot can push a stationary VP body a fraction of a cell.
            // Let the suspension follow it, keeping both feet in world space.
            // Never classify that small, non-driving impulse as a new stride.
            if(!locomotion&&!Moving&&distance<.03f)distance=0;
            previousSpeed=Speed;Speed=distance*Rate;Distance+=distance;
            UpdateBrakes(relocated);
            Tracking=point.HasValue&&!beacon.HasValue;
            Following=Tracking||beacon.HasValue;
            var mark=point.GetValueOrDefault();
            if(Tracking)Target=Space(mark.X,mark.Y)+(aimHeight+Floor)*Z;
            bool before=Moving;
            float previousDirection=Direction;
            Moving=distance>.000001f;
            if(Moving){
                travelPerCell=Space(movement.X/distance,movement.Y/distance);
                Course=Atan2(movement.X,movement.Y)*Deg;
            }
            float wanted=Tracking?Atan2(mark.X-x,mark.Y-z)*Deg:heading;
            // During a large transfer, follow the heading actually traversed
            // by the VF mounts. The target can cross the +/-180 seam mid-turn.
            if(Tracking&&SlewPoint[0] is Vector3 bearing)
                wanted=Atan2(bearing.X,bearing.Y*Depth)*Deg;
            if(beacon is Vector2 landing){
                var to=landing-mapNow;
                // There is no meaningful bearing directly under the pilot.
                wanted=to.LengthSquared()>.035f?Atan2(to.X,to.Y)*Deg:Body;
            }
            Turn(wanted,heading);
            if(Moving){
                if(!before){
                    // A disconnected tick can interrupt either a pivot or a plant.
                    // Restart from the actual shoe, never a stale landing plan.
                    int opening=Feet[1].Air?1:0;
                    Phase=opening==1?.925f:.425f;
                    foreach(var f in Feet){f.FirstSwing=0;f.Air=f.landed=false;f.end=1;}
                    Feet[opening].FirstSwing=.35f;
                    stopping=0;pivotFoot=lastPivot=-1;pivotPause=0;
                }
                Direction=Wrap(Course-Hips)/45;
                StrideLength=Dimension(Length,Direction);
                // Advance the cadence during very slow turning and when a
                // reversal would keep the trailing shoe planted too long.
                float advance=Max(distance/StrideLength,Abs(AngularSpeed)/(Rate*54));
                foreach(var foot in Feet){
                    var rest=Position+.866f*foot.Sign*Right(Hips);
                    var gap=foot.World-rest;
                    float trail=new Vector2(gap.X,gap.Y*Depth).Length();
                    // A delayed pickup is intentional. Allow its measured
                    // lag before treating the planted foot as a reversal.
                    float limit=.95f;
                    if(limpLeft+limpRight>0)limit+=.5f*StrideLength*foot.start;
                    if(trail>limit&&!foot.Air&&foot.FirstSwing==0)
                        advance=Max(advance,Min(.0625f,.17f*(trail-limit)));
                }
                // A turning or recovery step may finish earlier than its normal
                // travel distance. Predict its midpoint using the actual clock.
                stepTravel=distance/advance;
                Phase+=advance;
                blend=Min(1,blend+1/15f);
            }else{
                if(before){
                    stopping=1;firstFoot=Feet[0].Air?0:Feet[1].Air?1:Feet[0].Sign*Wrap(Course-Hips)>0?0:1;
                    foreach(var f in Feet){f.From=f.World;f.FromYaw=f.Yaw;}
                }
                blend=Max(0,blend-1/22f);
            }
            if(!Moving&&stopping==0)PlanPivot();
            limpLeft=UnitInterval(limpLeft+((Damage&Loss.LeftLeg)!=0?.1f:-.1f));
            limpRight=UnitInterval(limpRight+((Damage&Loss.RightLeg)!=0?.1f:-.1f));
            limpTilt=rig.Sample(Direction,Phase,channels,limpLeft,limpRight);
            if(Moving&&before&&(limpLeft>0||limpRight>0)){
                // At zero velocity the next travel vector can reverse in one
                // tick. Crossfade the two actual clips at the current phase,
                // without playing the intervening sideways directions.
                if(Abs(Wrap((previousDirection-Direction)*45))>45){
                    outgoing=previousDirection;
                    switchTicks=5;
                }
                if(switchTicks>0){
                    Span<float> old=stackalloc float[9];
                    var oldTilt=rig.Sample(outgoing,Phase,old,limpLeft,limpRight);
                    float w=switchTicks/6f;
                    limpTilt=Vector3.Lerp(limpTilt,oldTilt,w);
                    for(int j=0;j<9;j++)channels[j]=Mix(channels[j],old[j],w);
                    switchTicks--;
                }
            }else switchTicks=0;
            foreach(var f in Feet){
                bool hadContact=f.Locked;
                if(Moving)Step(f);
                else if(stopping>0)Plant(f);
                else Pivot(f);
                f.Locked=!f.Air;
                // A pivot or settling step is audible only if the sole
                // genuinely cleared the ground. Never fire on the initial bind.
                if(f.Air&&f.Lift>=.055f)f.clearedGround=true;
                // The latch precedes contact by about 0.17 s in the walking
                // recording. Keep it tied to swing progress as speed changes.
                f.Lifted=f.Air&&f.clearedGround&&!f.swingCue&&(Moving?f.swing>=.54f:stopping>0||pivotAge>=16);
                if(f.Lifted)f.swingCue=true;
                f.Planted=!hadContact&&f.Locked&&f.clearedGround;
                if(f.Locked)f.clearedGround=f.swingCue=false;
                f.Slip=hadContact&&f.Locked?Vector3.Distance(f.World,f.LastContact)*Unit:0;
                if(f.Locked)f.LastContact=f.World;
            }
            if(stopping>0&&++stopping>34){stopping=0;Phase=.25f;}
            Pose(rightLag,leftLag);
            BeaconAligned=beacon.HasValue&&Abs(Wrap(wanted-ModelHeading))<=5f;
        }
        Vector3 ClearOtherShoe(Shoe f,Vector3 proposed,float yaw){
            // Swept sole envelopes in metres, including the long heel behind
            // the ankle. Move only the landing plan, never the planted foot.
            var support=Feet[1-f.Id];
            float mid=support.Yaw+.5f*Wrap(yaw-support.Yaw);
            var lateral=f.Sign*Right(mid);
            var d=(proposed-support.World)-.17f*(Forward(yaw)-Forward(support.Yaw));
            float half=.5f*Wrap(yaw-support.Yaw)*Rad;
            float envelope=.88f*Abs(Cos(half))+1.68f*Abs(Sin(half))+.038f;
            float needed=envelope-Vector3.Dot(lateral,d);
            return needed>0&&Abs(Vector3.Dot(Forward(mid),d))<1.85f?proposed+lateral*needed:proposed;
        }
        void Step(Shoe f){
            float p=Phase-(f.Id==0?0:.5f);
            float progress=(p-FloorF(p)-.25f)*2;
            if(progress<0)f.landed=false;
            if(f.landed)return; // Changing heading cannot reopen an early touchdown.
            if(!f.Air){
                // Select the swing at pickup. A turn or a second injury may
                // change the landing point, never the clock of an airborne foot.
                f.injury=f.Id==0?limpLeft:limpRight;
                f.clipDirection=Direction;
                var window=f.injury>0?rig.Window(f.Id,Direction):new Vector2(0,1);
                f.start=Max(f.FirstSwing,Max(Feet[1-f.Id].end-1,f.injury*window.X));
                f.end=Mix(1,window.Y,f.injury);
            }
            if(progress<f.start||progress>=f.end){
                if(f.Air){
                    f.World=f.Next;f.Yaw=f.NextYaw;f.FirstSwing=0;
                    f.landed=true;Contacts++;
                }
                f.Air=false;f.Pitch=f.Lift=0;return;
            }
            float u=UnitInterval((progress-f.start)/(f.end-f.start));
            f.swing=u;
            bool takeoff=!f.Air;
            if(takeoff){f.From=f.World;f.FromYaw=f.Yaw;f.StartLift=f.Lift;f.StartPitch=f.Pitch;f.Air=true;}
            if(takeoff||u<.86f){
                // Predict the next mid-support from the measured velocity and turn rate.
                // Stop replanning before touchdown. Never move the supporting shoe.
                float remaining=.75f-.5f*progress;
                float lead=stepTravel*remaining;
                if(previousSpeed>Speed+.008f){
                    float decel=Math.Clamp((previousSpeed-Speed)*Rate,1.5f,14);
                    lead=Min(lead,.5f*Speed*Speed/decel);
                }
                float yaw=Hips+Limit(AngularSpeed*remaining*stepTravel/Max(1.6f,Speed),21f);
                float g=Wrap(Course-yaw)/45;
                Vector3 predicted=Position+lead*travelPerCell
                    +Right(yaw)*(f.Sign*Dimension(HalfWidth,g))+Forward(yaw)*Dimension(Bias,g);
                float factor=takeoff?1:.37f-.058f*switchTicks;
                f.Next=Vector3.Lerp(f.Next,predicted,factor);
                f.NextYaw=takeoff?yaw:f.NextYaw+factor*Wrap(yaw-f.NextYaw);
                f.Next=ClearOtherShoe(f,f.Next,f.NextYaw);
            }
            const float k=.216f;
            float slide=(u<k?u*u/(2*k):u<1-k?u-.5f*k:1-k-(1-u)*(1-u)/(2*k))/(1-k);
            float arch=Pow(Max(0,Sin(PI*u)),1.60f);
            float authored=channels[6+2*f.Id];
            float height=arch*(.116f+.59f*Min(.37f,authored));
            float pitch=-.092f*Sin(2*PI*u)*arch*Cos(Direction*PI/4);
            if(f.injury>0){
                var sample=rig.Swing(f.Id,f.clipDirection,u);
                slide=Mix(slide,sample.X,f.injury);
                height=Mix(height,sample.Y,f.injury);
                pitch=Mix(pitch,sample.Z,f.injury);
            }
            f.Yaw=f.FromYaw+slide*Wrap(f.NextYaw-f.FromYaw);
            f.World=Vector3.Lerp(f.From,f.Next,slide)+f.Sign*Right(f.Yaw)*(.052f*arch);
            f.Lift=f.StartLift*Max(0,1-u*2)+height;
            f.Pitch=f.StartPitch*Max(0,1-u*2)+pitch;
            if(f.injury>0)f.Pitch=Limit(f.Pitch,Asin(Min(1,f.Lift/.81f)));
        }
        void Plant(Shoe f){
            int n=stopping-(f.Id==firstFoot?0:16);
            if(n<=0||n>16){f.Air=false;f.Lift=f.Pitch=0;return;}
            if(n==1){f.From=f.World;f.FromYaw=f.Yaw;f.StartLift=f.Lift;f.StartPitch=f.Pitch;}
            float u=UnitInterval(n/16f),a=Ease(u);
            var rest=Position+.866f*f.Sign*Right(Hips);
            bool need=(rest-f.From).Length()>.05f||f.StartLift>0||Abs(Wrap(Hips-f.FromYaw))>1;
            if(!need){f.Air=false;f.Lift=f.Pitch=0;return;}
            f.World=Vector3.Lerp(f.From,rest,a);f.Yaw=f.FromYaw+a*Wrap(Hips-f.FromYaw);
            f.Lift=(1-a)*f.StartLift+Sin(PI*u)*.13f*(1-Min(1,f.StartLift/.24f));
            f.Pitch=f.StartPitch*(1-a);
            f.Air=u<1;
        }
        void PlanPivot(){
            if(pivotFoot>=0)return;
            if(pivotPause>0){pivotPause--;return;}
            var left=Wrap(Hips-Feet[0].Yaw);
            var right=Wrap(Hips-Feet[1].Yaw);
            // Let the inside foot lead from rest. Then recover the shoe with
            // the larger twist. A gentle correction should finish in one pair.
            float limit=Abs(AngularSpeed)>1f?10f:7f;
            if(Max(Abs(left),Abs(right))<limit){lastPivot=-1;return;}
            // On reversal, load the foot already facing the new direction.
            // Measuring twist only against today's hips could lift it twice.
            float ahead=Limit(remainingYaw,StandingRate*.25f);
            left+=ahead;right+=ahead;
            if(lastPivot>=0&&Abs(Abs(left)-Abs(right))<10f&&Min(Abs(left),Abs(right))>7f)
                pivotFoot=1-lastPivot;
            else pivotFoot=Abs(left-right)<.01f?(left>0?1:0):Abs(left)>Abs(right)?0:1;
            var f=Feet[pivotFoot];
            f.From=f.World;f.FromYaw=f.Yaw;pivotAge=0;
        }
        void Pivot(Shoe f){
            if(f.Id!=pivotFoot)return;
            // Aim for mid-support, so the next foot can pass the planted one.
            // Cap anticipation at the actual requested rotation. Freeze the
            // plan just before touchdown to avoid sliding during a reversal.
            float u=++pivotAge/(float)SwingTicks;
            if(u<.82f){
                float plan=Hips+Limit(remainingYaw,StandingRate*(SwingTicks-pivotAge+14)/Rate);
                plan=f.FromYaw+Limit(Wrap(plan-f.FromYaw),78f);
                f.NextYaw=pivotAge==1?plan:f.NextYaw+.22f*Wrap(plan-f.NextYaw);
            }
            float arc=Wrap(f.NextYaw-f.FromYaw);
            float a=Ease(u),arch=Max(0,Sin(PI*u));
            float size=UnitInterval(Abs(arc)/44f);
            f.Yaw=f.FromYaw+a*arc;
            // Keep the swing on a circular path around the waist instead of
            // cutting across the support foot on a wide turn.
            var offset=f.From-(Position+.866f*f.Sign*Right(f.FromYaw));
            f.World=Position+(.866f+.045f*arch)*f.Sign*Right(f.Yaw)+(1-a)*offset;
            f.Lift=(.115f+.10f*size)*arch*arch;
            f.Pitch=-.055f*Sin(2*PI*u)*arch*MathF.Sign(arc)*f.Sign*size;
            f.Air=pivotAge<SwingTicks;
            if(!f.Air){
                f.Pitch=f.Lift=0;
                lastPivot=f.Id;pivotFoot=-1;pivotPause=f.Id==0?2:3;
            }
        }
    }
}
