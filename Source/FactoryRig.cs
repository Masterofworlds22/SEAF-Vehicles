using System;
using System.IO;
using System.Numerics;
using M=System.Numerics.Matrix4x4;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    // Each clock is a simulation tick. Shot, Reload, Bash and Hit are
    // one-based, with zero at rest. Index includes the current chamber
    // change. Cab age starts at zero, including the repeating idle cycle.
    internal readonly record struct FactoryFrame(int Shot=0,int Index=0,int Reload=0,
        int Bash=0,int Hit=0,CabMotion Motion=CabMotion.Stand,int Age=0,int EmptyCases=0,int Incoming=0);

    // Per-rig immutable recordings and prepared meshes. The left AC has
    // its own barrel heights. Every mesh is mirrored only at the socket.
    internal sealed partial class FactoryRig {
        static readonly string[] names={"LumbererCannon","LumbererTorch","BreakthroughFlak",
            "BreakthroughShield","EmancipatorRight","EmancipatorLeft"};
        static readonly int[] bones={21,4,22,6,11,11};
        readonly Lazy<ArmModel>[] models=new Lazy<ArmModel>[names.Length];
        internal FactoryRig(RigData rig,string path){
            for(int i=0;i<models.Length;i++){
                int index=i;
                models[i]=new Lazy<ArmModel>(()=>Load(rig,path,index));
            }
            ReadMotion(path);
        }
        static ArmModel Load(RigData rig,string path,int index){
            using var r=new BinaryReader(File.OpenRead(Path.Combine(path,names[index]+".arm")));
            if(r.BaseStream.Length>1024*1024||r.ReadInt32()!=0x31414d46||r.ReadInt32()!=index||
                r.ReadInt32()!=bones[index])throw new InvalidDataException("Invalid factory arm header.");
            var kind=index>=4?ArmWeapon.Autocannon:(ArmWeapon)((int)ArmWeapon.Lumberer+index);
            var model=new ArmModel(kind,index,bones[index],r,index>=4?rig.Weapon(kind,index-4):null);
            if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Trailing arm data.");
            return model;
        }
        internal ArmModel Weapon(ArmWeapon kind,int hand){
            var model=models[kind==ArmWeapon.Autocannon?4+hand:(int)kind-(int)ArmWeapon.Lumberer].Value;
            return hand==1?model.leftLumberer??model:model;
        }
    }

    internal sealed partial class ArmModel {
        internal ArmModel(ArmWeapon type,int index,int count,BinaryReader r,ArmModel serviced){
            factoryIndex=index;kind=type;
            V Point(){
                var v=new V(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                if(!(v.LengthSquared()<100))throw new InvalidDataException("Invalid factory arm pivot.");
                return v;
            }
            axis=Point();post=Point();upper=Point();lower=Point();
            anchors=new V[count];
            for(int i=0;i<count;i++)anchors[i]=Point();
            body=new PlateLayout(r);
            foreach(var section in body.sections)
                if(section.joint>=count)throw new InvalidDataException("Unknown factory arm joint.");
            foreach(var face in body.triangles)
                if((uint)(face.layer-160-40*(index&1))>=40)throw new InvalidDataException("Unknown factory arm material.");
            // Fixed and serviceable autocannons share the shoulder casting
            // and guards. Keep the correct handed guards on a sealed pair.
            if(serviced!=null){
                bolted=serviced.bolted;welded=serviced.welded;
                crown=new bool[body.triangles.Length];
            }
            if(index is 0 or 1){
                // The factory file supplies the inner drive, feed bones and
                // pivots. Build one replacement shell over that same rig.
                body=new PlateLayout(this,PlateKit.None);
                bolted=new PlateLayout(this,PlateKit.Bolted);
                welded=new PlateLayout(this,PlateKit.Welded);
            }
            joins=BindJoins();
            if(index is 0 or 1)leftLumberer=new ArmModel(this);
        }
    }

    internal sealed partial class ArmRig {
        internal FactoryFrame Factory;
        internal bool factoryPlated;
        // This buffer belongs to the socket. Rendering can reuse the frozen
        // pose from any viewpoint without advancing another suit's motion.
        M[] motion;
        internal void BraceForBash(int age){
            if(age<=0||model.factoryIndex<0)return;
            float w=Ramp(age,1,27)*(1-Ramp(age,100,124))*MathF.PI/180;
            pitch=-4*w;yaw=8*w;
        }
        V FactoryExit(M mount){
            int joint=model.kind switch {
                ArmWeapon.Autocannon=>3+Bore,ArmWeapon.Shield=>5,ArmWeapon.Flak=>2,_=>3
            };
            var tip=model.kind==ArmWeapon.Autocannon?model.Lip(Bore):model.upper;
            return V.Transform(tip,motion[joint]*mount);
        }
        internal void AnimateFactory(FactoryRig rig,Stride p){
            motion??=new M[LumbererLoad.Outer+2];
            factoryPlated=p.Plates!=PlateKit.None;
            int t=Factory.Shot-1;
            switch(model.kind){
                case ArmWeapon.Autocannon:
                    rig.Apply(side==0?(Bore==0?"RightUpper":"RightLower"):(Bore==0?"LeftUpper":"LeftLower"),
                        frame.Recoil,motion);
                    break;
                case ArmWeapon.Lumberer:
                    if(t>=25)rig.Apply("BreechCycle",t-25,motion);
                    else rig.Apply("CannonRecoil",t,motion);
                    LoadCannon();
                    break;
                case ArmWeapon.Torch:
                    Array.Fill(motion,M.Identity,0,model.anchors.Length);
                    LoadTorch();
                    break;
                case ArmWeapon.Flak:
                    bool feed=Factory.Reload>0;
                    rig.Apply(feed?"FlakFeed":"FlakIndex",feed?Factory.Reload-1:t,motion);
                    int previous=(Factory.Index-(feed||t>=0?1:0))%6;
                    if(previous!=0){
                        var roll=M.CreateRotationY(previous*MathF.PI/3,model.lower);
                        motion[3]=roll*motion[3];
                        for(int i=10;i<=21;i++)motion[i]=roll*motion[i];
                    }
                    break;
                case ArmWeapon.Shield:
                    Guard(rig,p);
                    break;
            }
        }
        void Guard(FactoryRig rig,Stride p){
            bool pair=p.PairedShields;
            string ready=pair?"Flank":"GuardUp";
            int age=Math.Max(0,Factory.Age);
            if(Factory.Motion!=CabMotion.Stand){
                float lift=Factory.Motion switch{
                    CabMotion.Rise=>Math.Clamp((age-8)/54f,0,1),
                    CabMotion.Lower=>Math.Clamp((46-age)/45f,0,1),
                    _=>0
                };
                rig.Blend(ready,lift*34,1,model.anchors,motion);
                if(p.Cabin.Pitch<0)rig.Blend("Fold",-p.Cabin.Pitch*100/16.2f,
                    1-Ramp(lift,0,1/2.8f),model.anchors,motion);
                return;
            }
            if(Factory.Bash>0){
                rig.Apply(pair?"WideBash":"Bash",Factory.Bash-1,motion);
                return;
            }
            if(pair){rig.Apply(ready,34,motion);return;}
            if(Factory.Hit>0){rig.Apply("ImpactA",Factory.Hit-1,motion);return;}
            rig.Apply("Breathe",age%180,motion);
            if(p.GuardWeight>0){
                float phase=(p.Phase-.25f)%1;
                if(phase<0)phase++;
                rig.Blend("Walk",phase*100,p.GuardWeight,model.anchors,motion);
            }
        }
    }
}
