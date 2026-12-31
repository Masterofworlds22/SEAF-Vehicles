using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using V=System.Numerics.Vector3;
using static System.MathF;

namespace Patriot.Walker {
    // All paths run on the fixed shell in its own coordinates. The two
    // short ends of the brow stop at opposite sides of the visor opening.
    static class CabWelds {
        internal readonly struct Pass {
            internal readonly int Joint,A,B,Run;
            internal readonly V Start,End,Dir;
            internal readonly float Length,Offset,Width;
            internal Pass(int joint,int a,int b,int run,V from,V to,float offset,float width){
                Joint=joint;A=a;B=b;Run=run;Start=from;End=to;Width=width+.016f;
                Length=V.Distance(from,to);Dir=(to-from)/Length;Offset=offset;
            }
        }
        static readonly (int a,int b)[] contacts={
            (0,0),(1,2),(1,5),(1,6),(1,7),(1,8),(1,11),(2,3),(2,5),(2,6),
            (3,4),(3,5),(3,6),(4,5),(4,6),(4,9),(4,10),(5,7),(5,9),(6,8),
            (6,10),(7,9),(8,10),(7,11),(8,11),(9,11),(10,11)
        };
        internal static readonly Pass[] Passes=Paths();
        static Pass[] Paths(){
            var list=new List<Pass>();
            int run=0;
            void Bead(int key,float width,params V[] path){
                var (a,b)=contacts[key];float arc=0;
                run++;
                for(int i=1;i<path.Length;i++){
                    var seg=new Pass(key,a,b,run,path[i-1],path[i],arc,width);
                    list.Add(seg);arc+=seg.Length;
                }
            }
            const float roof=.669f,corner=.370f,edge=.954f;
            // Continuous front and rear roof folds. No bead on the shallow
            // bend midway back, nor around the existing top hatch.
            Bead(1,.044f,new V(-roof,.660f,3.616f),new V(roof,.660f,3.616f));
            Bead(6,.050f,new V(-edge,-1.012f,3.783f),new V(-.87f,-1.117f,3.783f),
                new V(-.81f,-1.136f,3.783f),new V(.81f,-1.136f,3.783f),
                new V(.87f,-1.117f,3.783f),new V(edge,-1.012f,3.783f));
            Bead(10,.046f,new V(-corner,1.14f,2.286f),new V(corner,1.14f,2.286f));
            for(int i=0;i<2;i++){
                float s=i==0?1:-1;
                V P(float x,float y,float z)=>new V(x*s,y,z);
                var roofFront=P(roof,.660f,3.616f);
                var topCorner=P(edge,.207f,3.679f);
                var topRear=P(edge,-1.012f,3.783f);
                var brow=P(corner,1.141f,3.346f);
                var lip=P(corner,1.14f,2.286f);
                var chin=P(.441f,1.026f,2.290f);
                var pivot=P(edge,.207f,2.968f);
                var aft=P(edge,-1.012f,3.079f);
                Bead(2+i,.054f,topCorner,roofFront);
                Bead(4+i,.052f,topRear,P(edge,-.502f,3.779f),topCorner);
                Bead(7,.043f,P(.280f,1.141f,3.346f),brow);
                Bead(8+i,.047f,roofFront,brow);
                Bead(11+i,.049f,brow,lip);
                Bead(13+i,.045f,lip,chin);
                Bead(15+i,.045f,chin,P(.441f,1.026f,1.980f));
                Bead(17+2*i,.047f,topCorner,pivot);
                Bead(18+2*i,.044f,pivot,P(.854f,.366f,2.956f),P(.684f,.638f,2.934f),
                    P(.620f,.740f,2.926f),P(.594f,.782f,2.885f),chin);
                Bead(21+i,.046f,aft,P(edge,-.381f,3.079f),P(edge,-.325f,3.074f),
                    P(edge,-.154f,2.983f),P(edge,.013f,3.008f),pivot);
                Bead(23+i,.046f,topRear,aft);
                Bead(25+i,.046f,aft,P(.768f,-1.012f,2.809f),P(.674f,-1.012f,2.805f),
                    P(.674f,-1.012f,2.678f));
            }
            if(list.Select(x=>x.Joint).Distinct().Count()!=26 || run!=27)throw new Exception("Incomplete plate list");
            return list.ToArray();
        }
        // Resolve a short local candidate list before the rasterizer runs.
        // No edge finding, screen-space dithering or per-pixel allocations.
        const int Nx=17,Ny=20,Nz=16;
        static readonly Pass[][] lookup=Index();
        static int X(float x)=>(int)((x+1.0625f)*8);
        static int Y(float y)=>(int)((y+1.25f)*8);
        static int Z(float z)=>(int)((z-1.90f)*8);
        static Pass[][] Index(){
            var cells=new List<Pass>[Nx*Ny*Nz];
            foreach(var p in Passes){
                var lo=V.Min(p.Start,p.End)-new V(p.Width);
                var hi=V.Max(p.Start,p.End)+new V(p.Width);
                for(int z=Z(lo.Z);z<=Z(hi.Z);z++)for(int y=Y(lo.Y);y<=Y(hi.Y);y++)for(int x=X(lo.X);x<=X(hi.X);x++){
                    if((uint)x>=Nx||(uint)y>=Ny||(uint)z>=Nz)throw new Exception("Invalid cell");
                    (cells[(z*Ny+y)*Nx+x]??=new List<Pass>()).Add(p);
                }
            }
            return cells.Select(s=>s?.ToArray()).ToArray();
        }
        internal static int At(V p,int panel,out float u,out float along){
            u=1;along=0;
            if(panel==0)return 0;
            int x=X(p.X),y=Y(p.Y),z=Z(p.Z);
            if((uint)x>=Nx||(uint)y>=Ny||(uint)z>=Nz)return 0;
            var nearby=lookup[(z*Ny+y)*Nx+x];
            if(nearby==null)return 0;
            int mark=0;float ratio=1,scale=1;
            for(int i=0;i<nearby.Length;i++){
                ref readonly var e=ref nearby[i];
                if(panel!=e.A&&panel!=e.B)continue;
                var d=p-e.Start;float t=Math.Clamp(V.Dot(e.Dir,d),0,e.Length);
                float d2=(d-t*e.Dir).LengthSquared();
                float w2=e.Width*e.Width;
                if(d2<ratio*w2){
                    ratio=d2/w2;scale=e.Width/(e.Width-.016f);
                    along=e.Offset+t;
                    mark=e.Joint;
                }
            }
            if(mark!=0)u=Sqrt(ratio)*scale;
            return mark;
        }
        static uint Gray(int shade)=>0xff000000u+0x10101u*(uint)shade;
        internal static uint Replate(uint color,int id){
            if(id>0)return Gray(id switch{
                1=>105,2=>91,3=>69,4=>58,5 or 6=>78,7 or 8=>71,9 or 10=>58,11=>65,_=>75
            });
            return color switch{
                0xff807e7cu=>0xff696969,0xff696867u=>0xff555555,0xff545251u=>0xff454545,
                0xff41403eu=>0xff393939,_=>color
            };
        }
        internal static uint Shade(uint color,V p,byte panel,out int seam){
            seam=0;
            if(panel==0)return Replate(color,0);
            p.X+=.035f;
            seam=At(p,panel,out float u,out float arc);
            if(seam==0)return Replate(color,panel);
            return Bead(u,arc,seam,panel==1?8:panel==2?4:panel is 4 or 9 or 10?-6:0);
        }
        internal static uint Bead(float u,float arc,int seam,int under){
            // One narrow raised ridge with a dark, heat-stained toe.
            // The scallops advance along a run, never with camera yaw.
            float phase=arc*11.25f+.97f*u*u+seam*.31f;
            phase-=Floor(phase);
            float pass=Min(1,Abs(phase-.38f)*3.95f);
            if(u>.693f+.034f*pass)return Gray(15+under/2);
            if(u>.565f+.03f*pass)return Gray(52+under)+0x00000306u;
            int value=(u<.32f?112:90)+under+(int)(pass*54);
            return Gray(value-value%4)+0x00000205u;
        }
    }
}
