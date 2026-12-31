using System;
using static System.MathF;
using UV=System.Numerics.Vector2;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            // Construction happens once per mesh and finish. Store the bevels,
            // hardware and stencils as solid colors in the same triangle stream.
            static readonly V X=V.UnitX,Y=V.UnitY,Z=V.UnitZ;
            V Across=>hand*X;
            const uint recess=0x292b2e,soft=0x36383b,metal=0x62646a,ochre=0xe9ad3b,band=0xf5c531;
            readonly record struct Board(V P,V U,V W,V N) {
                public V At(float x,float y,float z=0)=>P+x*U+y*W+z*N;
                public V At((float x,float y) a)=>At(a.x,a.y);
                public Board Shift(float n)=>new(P+n*N,U,W,N);
            }
            // Planar cut steel. Return face coordinates for stencils and hardware.
            Board Slab(Board s,byte id,uint color,float rise,float bevel,params (float,float)[] profile) {
                layer=id;var back=s.Shift(-.037f);var t=s.Shift(rise);
                var axis=V.Normalize(s.U);
                var up=V.Normalize(s.W-V.Dot(s.W,axis)*axis);
                int n=profile.Length;
                var plane=new UV[n];var edge=new V[n];var rim=new V[n];var top=new V[n];
                var lip=s.Shift(rise-bevel*.73f);
                for(int j=0;j<n;j++){
                    var p=s.At(profile[j])-s.P;
                    plane[j]=new UV(V.Dot(p,axis),V.Dot(p,up));
                    edge[j]=back.At(profile[j]);rim[j]=lip.At(profile[j]);
                }
                float area=0;
                for(int j=0;j<n;j++){var a=plane[j];var b=plane[(j+1)%n];area+=a.X*b.Y-a.Y*b.X;}
                UV Inward(UV v)=>Sign(area)*UV.Normalize(new UV(-v.Y,v.X));
                for(int j=0;j<n;j++){
                   var a=plane[(j+n-1)%n];var b=plane[j];var c=plane[(j+1)%n];
                   UV one=Inward(b-a),two=Inward(c-b);
                   UV f=b+(one+two)*bevel/(1+UV.Dot(one,two));
                   top[j]=t.P+f.X*axis+f.Y*up;
                }
                Face(recess,edge);Face(color,top);
                for(int j=0;j<n;j++){
                    int k=(j+1)%n;
                    V center=(top[k]+top[j])*.5f;
                    V outward=V.Normalize((rim[j]+rim[k])*.5f-center+bevel*.73f*s.N);
                    float light=outward.Z+.24f*outward.Y-.18f*Abs(outward.X);
                    uint flank=light>.56f?metal:light>-.18f?soft:recess;
                    Face(flank,edge[j],edge[k],rim[k],rim[j]);
                    uint highlight=light>.52f?0xa8a8a5u:light>-.18f?0x818287u:light>-.62f?0x515256u:0x383a3eu;
                    Face(highlight,rim[j],rim[k],top[k],top[j]);
                }
                return t;
            }
            void Stencil(Board s,uint color,params (float,float)[] v){
                var plane=s.Shift(.002f);
                var paint=new V[v.Length];
                for(int i=0;i<v.Length;i++)paint[i]=plane.At(v[i]);
                Face(color,paint);
            }
            void Bolts(Board s,float radius,params (float,float)[] ps){
                var axis=V.Normalize(s.U);var up=V.Normalize(s.W-V.Dot(s.W,axis)*axis);
                foreach(var (x,y) in ps){
                    var point=s.At(x,y);
                    V[] Disc(int n,float r,float h,float offset){
                        var p=new V[n];
                        for(int j=0;j<n;j++){
                           float a=j*2*PI/n+offset;
                           p[j]=point+radius*r*(axis*Cos(a)+up*Sin(a))+s.N*h;
                        }
                        return p;
                    }
                    Face(0x17191b,Disc(10,1,.003f,0));
                    var root=Disc(6,.72f,.004f,.37f);var head=Disc(6,.60f,.020f,.37f);
                    for(int k=0;k<6;k++){int j=(k+1)%6;Face(k<3?0xd5d0c4u:0x535252u,root[k],root[j],head[j],head[k]);}
                    Face(0xa8a69f,head);
                }
            }
            // A folded sheet has a dark underside and only its exposed edges
            // need returns. Adjacent faces meet exactly along their shared folds.
            void Panel(byte id,uint tint,V thickness,params V[] outline){
                layer=id;
                var inner=new V[outline.Length];
                for(int i=0;i<outline.Length;i++)inner[i]=outline[i]+thickness;
                Face(0x303237u,inner);
                Face(tint,outline);
            }
            void InnerRim(V down,params V[] path){
                for(int i=1;i<path.Length;i++)Face(0x383b3fu,path[i-1],path[i],path[i]+down,path[i-1]+down);
            }
        }
    }
}
