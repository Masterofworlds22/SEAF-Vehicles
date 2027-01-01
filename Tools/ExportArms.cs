using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using static Patriot.Walker.Design;

namespace Patriot.Walker {
 // Compiled against each offline concept, never the RimWorld assemblies. Export
 // indexed bind-space faces once, the optional caps separately and no rig globals.
 static class ArmExport {
    static void Main(string[] args)=>Study.ExportArm(args[0],args[1]);
 }
 static partial class Study {
    static void Vec(BinaryWriter w,Vector3 p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
    public static void ExportArm(string path,string folder){
       root=folder;work=Path.Combine(root,"Work");
       model=new RigData(path,false);page=new Raster(model,560);sheets[560]=page;
#if AUTO
       var src=Path.GetFullPath(Path.Combine(folder,"..","..","exosuit-reference","models","content","fac_helldivers","vehicles","combat_walker_autocannon"));
       for(int side=0;side<2;side++)Arms[side]=new ReferenceArm(src,side);
#endif
       using var w=new BinaryWriter(File.Create(Path.Combine(work,kind29+".bin")));
       w.Write(0x31524d41); // AMR1
       for(int side=0;side<2;side++){
#if AUTO
          const int type=3;
          var arm=Arms[side];
          w.Write(type);Vec(w,arm.Post);Vec(w,arm.Lip[0]);Vec(w,arm.Lip[1]);
          for(int tube=0;tube<2;tube++)for(int tick=0;tick<=30;tick++){
              arm.Sample(tick/60f,tube);
              w.Write(MemoryMarshal.AsBytes(arm.Local.AsSpan(3+tube,1)));
              w.Write(MemoryMarshal.AsBytes(arm.Local.AsSpan(5+tube*3,3)));
          }
          arm.Sample(-1,0);
          Console.WriteLine($"{side}  {arm.Post}   {arm.Lip[0]} {arm.Lip[1]}");
#elif TANK
          w.Write(4);Vec(w,YawPost);Vec(w,Bore+Offset);Vec(w,Bore+Offset);
#else
          w.Write(5);Vec(w,YawPost);Vec(w,Seat+Emitter(0)-Inset*Vector3.UnitY);Vec(w,Seat+Emitter(0)-Inset*Vector3.UnitY);
#endif
          var mesh=page.Data.Plates((PlateKit)1);
          bool Here(int j)=>j>=40&&Owner(j)==side;
          for(int stage=0;stage<3;stage++){
              if(stage==2)mesh=page.Data.Plates((PlateKit)2);
              var batches=mesh.sections.Where(q=>Here(q.joint)&&Cap29(q.joint)==(stage!=0)&&q.end>q.index)
#if AUTO
                 .Where(q=>!Effect(q.joint))
#endif
                 .ToArray();
              if(batches.Length==0)throw new InvalidDataException("No sections");
              w.Write(batches.Length);
              foreach(var q in batches){
#if AUTO
                 int id=(int)Piece(q.joint);
#else
                 int id=q.joint>=100?20+q.joint%10:q.joint-40-20*side;
#endif
                 w.Write(id);w.Write(q.until-q.first);w.Write(q.end-q.index);
                 var points=mesh.vertices.AsSpan(q.first,q.until-q.first);
#if TANK
                 if(stage!=0){
                    foreach(var p in points)Vec(w,PlateLayout.CannonGuard(p));
                 }else
#endif
                 w.Write(MemoryMarshal.AsBytes(points));
                 for(int i=q.index;i<q.end;i++){
                    var t=mesh.triangles[i];
                    w.Write(checked((ushort)(t.a-q.first)));
                    w.Write(checked((ushort)(t.b-q.first)));
                    w.Write(checked((ushort)(t.c-q.first)));
                    w.Write(t.color);w.Write(t.layer);
                 }
              }
              Console.WriteLine($"{kind29} {side} {stage} {batches.Sum(s=>s.end-s.index)} triangles sections {string.Join(",",batches.Select(s=>s.joint))}");
          }
       }
    }
 }
}
