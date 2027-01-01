using System;
using System.Collections.Generic;
using static System.MathF;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class DisplayMesh {
        // Map, flight and schematic rasters share this mesh. Build each kit
        // once, even when the first two fitted suits enter a batch together.
        readonly object plateLock=new();
        volatile PlateLayout bolted,welded;
        internal PlateLayout Plates(PlateKit kit){
            if(kit==PlateKit.Bolted){
                if(bolted!=null)return bolted;
                lock(plateLock)return bolted??=new PlateLayout(this,true);
            }
            if(kit==PlateKit.Welded){
                if(welded!=null)return welded;
                lock(plateLock)return welded??=new PlateLayout(this,false);
            }
            return null;
        }
    }

    // All faces are authored in bind space. A single set of indices covers
    // each physical attachment, including the hidden alternatives for a swap.
    internal sealed partial class PlateLayout {
        // Distinct from the hull, hatch, loader, roof and mirrored barrel.
        // Six ink groups per leg and three per arm retain physical ownership
        // for effect masks and the armory's diagram after weapon exchanges.
        internal const byte First=128,Apron=First,Return=129,Grille=130,
            BrowRim=131,Brow=132,Sill=133,CheekPlate=134,Wing=135,Rear=136,
            LeftLeg=137,RightLeg=143,RightArm=149,LeftArm=152,End=155;

        internal readonly struct Section {
            internal readonly int joint,first,until,index,end;
            readonly Loss region;
            readonly int arm;
            readonly ArmWeapon weapon;
            readonly bool service;
            internal Section(int joint,int first,int until,int index,int end,Loss region,int arm,ArmWeapon weapon,bool service){
                this.joint=joint;this.first=first;this.until=until;this.index=index;this.end=end;
                this.region=region;this.arm=arm;this.weapon=weapon;this.service=service;
            }
            // A torn panel or a severed socket exposes the existing damaged
            // mesh. Worn but functioning limbs still carry their guards.
            internal bool Show(Stride pose)=>(pose.Damage&region)==0&&
                (arm<0||pose.Kits[arm]==weapon&&(weapon!=ArmWeapon.Rockets||pose.Supply.installed==service));
        }
        internal readonly struct Triangle {
            internal readonly int a,b,c;
            internal readonly uint color;
            internal readonly byte layer;
            internal Triangle(int a,int b,int c,uint color,byte layer){
                this.a=a;this.b=b;this.c=c;this.color=color;this.layer=layer;
            }
        }
        internal readonly Section[] sections;
        internal readonly Triangle[] triangles;
        internal readonly V[] vertices;
        internal PlateLayout(DisplayMesh rig,bool bolted){
            var shape=new Builder(rig,bolted);
            sections=shape.sections.ToArray();
            triangles=shape.triangles.ToArray();
            vertices=shape.vertices.ToArray();
        }

        sealed partial class Builder {
            internal readonly List<Section> sections=new();
            internal readonly List<Triangle> triangles=new();
            internal readonly List<V> vertices=new();
            readonly Dictionary<V,int> corners=new();
            readonly bool bolted;
            int first,index,hand;
            byte layer;
            bool service;
            internal Builder(DisplayMesh rig,bool bolted){
                this.bolted=bolted;
                if(!bolted)FrontCap();
                Chin();
                Finish(1,Loss.Hull);
                for(hand=-1;hand<=1;hand+=2){
                    if(bolted)SplitBrow();
                    Cheek();
                    Collar();
                    Finish(1,Loss.Hull);
                    var leg=hand<0?Loss.LeftLeg:Loss.RightLeg;
                    Knee();
                    Finish(hand<0?4:14,leg);
                    Shin();
                    Finish(hand<0?6:16,leg);
                }
                var saddle=PodSaddle(rig);
                for(int arm=0;arm<2;arm++){
                    hand=arm==0?1:-1;
                    var slot=arm==0?Loss.Gun:Loss.Rockets;
                    // A Gatling's upper receiver belongs to the cab. The
                    // rocket joint already reflects the donor when swapped.
                    Pauldron(new Board(1.317f*Across-.14f*Y+3.614f*Z,Across,Y,Z),.246f,.560f,true);
                    Finish(1,slot,arm,ArmWeapon.Gun);
                    for(int i=0;i<2;i++){
                        service=i!=0;
                        Pauldron(saddle,.323f,.6f,false);
                        Finish(2+arm,slot,arm,ArmWeapon.Rockets);
                    }
                }
            }
            void Finish(int joint,Loss region,int arm=-1,ArmWeapon weapon=ArmWeapon.Empty){
                sections.Add(new Section(joint,first,vertices.Count,index,triangles.Count,region,arm,weapon,service));
                first=vertices.Count;index=triangles.Count;
                corners.Clear();
            }
            int Corner(V point){
                if(corners.TryGetValue(point,out int id))return id;
                id=vertices.Count;
                vertices.Add(point);corners.Add(point,id);
                return id;
            }
            void Face(uint rgb,params V[] p){
                uint color=0xff000000u|(rgb&255)<<16|(rgb&65280)|(rgb>>16);
                int a=Corner(p[0]),b=Corner(p[1]);
                for(int k=2;k<p.Length;k++){
                    int c=Corner(p[k]);
                    triangles.Add(new Triangle(a,b,c,color,layer));b=c;
                }
            }
        }
    }

    internal sealed partial class Raster {
        // Buffer zero is the hull armor. Each arm gets its own body and guard.
        // Reuse storage within this raster, never between painter workers.
        readonly V[][] projected=new V[5][];
        readonly PlateLayout[] surfaces=new PlateLayout[5];
        int PrepareSurfaces(Stride pose){
            surfaces[0]=rig.Plates(pose.Plates);
            int end=1;
            for(int side=0;side<2;side++){
                int i=1+2*side;
                surfaces[i]=surfaces[i+1]=null;
                if(pose.Kits[side]<ArmWeapon.Autocannon||((int)pose.Damage&(1<<side))!=0)continue;
                var model=pose.Arms[side].model;
                surfaces[i]=model.body;
                surfaces[i+1]=model.Cap(pose.Plates);
                end=i+2;
            }
            return end;
        }
        ArmRig Owner(Stride pose,int slot)=>slot==0?null:pose.Arms[(slot-1)/2];
        static bool Visible(PlateLayout.Section section,Stride pose,int slot,ArmRig arm)=>
            slot==0?section.Show(pose):slot%2==0||arm.Show(section.joint);
        void ProjectPlates(int slot,Stride pose,ref float xMin,ref float xMax,ref float yMin,ref float yMax){
            var layout=surfaces[slot];
            var arm=Owner(pose,slot);
            ref var platePoints=ref projected[slot];
            if(platePoints==null||platePoints.Length<layout.vertices.Length)platePoints=new V[layout.vertices.Length];
            foreach(ref readonly var section in layout.sections.AsSpan()){
                if(!Visible(section,pose,slot,arm))continue;
                var matrix=arm==null?pose.Joints[section.joint]:arm.Part(section.joint,pose,slot%2==0);
                for(int i=section.first;i<section.until;i++){
                    var a=V.Transform(layout.vertices[i],matrix);
                    ref var p=ref platePoints[i];
                    p.X=.5f*Size+scale*a.X-.5f;
                    p.Y=(Ground+Stride.Depth*a.Y+Stride.Rise*(a.Z-Stride.Floor))*scale-.5f;
                    p.Z=V.Dot(a,view);
                    xMin=Min(xMin,p.X);xMax=Max(xMax,p.X);
                    yMin=Min(yMin,p.Y);yMax=Max(yMax,p.Y);
                }
            }
        }
        void ReframePlates(int slot,Stride pose,float factor,float dx,float dy){
            var layout=surfaces[slot];
            var arm=Owner(pose,slot);
            var platePoints=projected[slot];
            foreach(ref readonly var section in layout.sections.AsSpan()){
                if(!Visible(section,pose,slot,arm))continue;
                for(int i=section.first;i<section.until;i++){
                    ref var p=ref platePoints[i];
                    p.X=p.X*factor+dx;p.Y=p.Y*factor+dy;
                }
            }
        }
        // Draw both sides of the folded returns. Their paint is independent
        // of the substrate, so a visible face also clears the cab's weld flag.
        int DrawPlates(int slot,Stride pose,in PaintMask mask){
            var layout=surfaces[slot];
            var arm=Owner(pose,slot);
            var platePoints=projected[slot];
            int count=0;
            foreach(ref readonly var section in layout.sections.AsSpan()){
                if(!Visible(section,pose,slot,arm))continue;
                for(int t=section.index;t<section.end;t++){
                    ref readonly var tri=ref layout.triangles[t];
                    V a=platePoints[tri.a],b=platePoints[tri.b],c=platePoints[tri.c];
                    var e=b-a;var f=c-a;
                    float det=e.X*f.Y-e.Y*f.X;
                    if(Abs(det)<.00001f)continue;
                    int x0=Math.Max(0,(int)Ceiling(Min(a.X,Min(b.X,c.X))));
                    int x1=Math.Min(Size-1,(int)Floor(Max(a.X,Max(b.X,c.X))));
                    int y0=Math.Max(0,(int)Ceiling(Min(a.Y,Min(b.Y,c.Y))));
                    int y1=Math.Min(Size-1,(int)Floor(Max(a.Y,Max(b.Y,c.Y))));
                    if(x1<x0||y1<y0)continue;
                    count++;
                    float recip=1/det;
                    uint surface=mask.active&&slot%2==0?mask.Plate(slot,tri.layer,tri.color):tri.color;
                    for(int y=y0;y<=y1;y++){
                        float ey=(y-a.Y)*e.X,fy=(y-a.Y)*f.X;
                        for(int x=x0,i=y*Size+x0;x<=x1;x++,i++){
                            float u=((x-a.X)*f.Y-fy)*recip,v=(ey-(x-a.X)*e.Y)*recip;
                            if(u<-.00001f||v<-.00001f||u+v>1.00001f)continue;
                            float d=a.Z+u*e.Z+v*f.Z;
                            if(d<=depth[i])continue;
                            uint color=surface;
                            byte layer=tri.layer;
                            if(slot%2==1)arm.Shade(section.joint,t,in tri,u,v,pose.Finish,in mask,ref color,ref layer);
                            depth[i]=d;paint[i]=color;parts[i]=layer;RGBA[i]=0;
                        }
                    }
                }
            }
            return count;
        }
    }
}
