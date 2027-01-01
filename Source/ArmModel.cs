using System;
using System.IO;
using System.Collections.Generic;
using M=System.Numerics.Matrix4x4;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    // Keep modular and factory meshes lazy. A stock Patriot needs neither.
    internal sealed partial class RigData {
        readonly Lazy<FactoryRig> factory;
        internal FactoryRig Factory=>factory.Value;
        readonly Lazy<ArmModel[]>[] weapons=new Lazy<ArmModel[]>[3];
        void IndexWeapons(string path){
            void Index(ArmWeapon kind,string file){
                weapons[(int)kind-3]=new Lazy<ArmModel[]>(()=>{
                    using var r=new BinaryReader(File.OpenRead(Path.Combine(path,file)));
                    Require(r.BaseStream.Length<8*1024*1024&&r.ReadInt32()==0x31524d41);
                    var pair=new ArmModel[2];
                    for(int i=0;i<2;i++){
                        Require(r.ReadInt32()==(int)kind);
                        var points=Read<V>(r,3);
                        var recoil=kind==ArmWeapon.Autocannon?Read<M>(r,2*31*4):null;
                        pair[i]=new ArmModel(kind,points,recoil,r);
                    }
                    Require(r.BaseStream.Position==r.BaseStream.Length);
                    return pair;
                });
            }
            Index(ArmWeapon.Autocannon,"auto.bin");
            Index(ArmWeapon.AntiTank,"tank.bin");
            Index(ArmWeapon.GatlingLaser,"laser.bin");
        }
        internal ArmModel Weapon(ArmWeapon kind,int hand)=>weapons[(int)kind-3].Value[hand];
    }

    internal sealed partial class ArmModel {
        internal readonly ArmWeapon kind;
        internal readonly int factoryIndex=-1;
        internal readonly V axis=new(1.005f,-.100f,3.276f);
        internal readonly V[] anchors;
        internal readonly V post,upper,lower;
        internal readonly M[] recoil;
        internal readonly PlateLayout body,bolted,welded;
        internal ArmModel(ArmWeapon kind,V[] points,M[] recoil,BinaryReader r){
            this.kind=kind;this.recoil=recoil;
            post=points[0];upper=points[1];lower=points[2];
            body=new PlateLayout(r);bolted=new PlateLayout(r);welded=new PlateLayout(r);
            if(kind==ArmWeapon.Autocannon)crown=new bool[body.triangles.Length];
            joins=BindJoins();
        }
        internal V Lip(int bore)=>bore==0?upper:lower;
        internal PlateLayout Cap(PlateKit kit)=>kit==PlateKit.Bolted?bolted:kit==PlateKit.Welded?welded:null;
    }

    internal sealed partial class PlateLayout {
        // Same indexed, flat-colored sections as the armor, with local moving
        // part IDs. Each submesh uses local indices and is rebased exactly once.
        internal PlateLayout(BinaryReader r){
            static int Range(int n,int min,int max)=>n>=min&&n<=max?n:throw new InvalidDataException("Invalid Patriot arm section.");
            sections=new Section[Range(r.ReadInt32(),1,128)];
            var mesh=new List<V>();
            var faces=new List<Triangle>();
            for(int i=0;i<sections.Length;i++){
                int part=Range(r.ReadInt32(),0,32);
                int count=Range(r.ReadInt32(),1,65535);
                int tris=Range(r.ReadInt32(),1,100000);
                int start=mesh.Count,first=faces.Count;
                for(int k=0;k<count;k++){
                    var p=new V(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    if(!(p.LengthSquared()<100))throw new InvalidDataException("Invalid arm point.");
                    mesh.Add(p);
                }
                for(int k=0;k<tris;k++){
                    int a=r.ReadUInt16(),b=r.ReadUInt16(),c=r.ReadUInt16();
                    if(a>=count||b>=count||c>=count)throw new InvalidDataException("Invalid arm face.");
                    faces.Add(new Triangle(start+a,start+b,start+c,r.ReadUInt32(),r.ReadByte()));
                }
                sections[i]=new Section(part,start,mesh.Count,first,faces.Count,Loss.None,-1,ArmWeapon.Empty,false);
            }
            vertices=mesh.ToArray();triangles=faces.ToArray();
        }
    }
}
