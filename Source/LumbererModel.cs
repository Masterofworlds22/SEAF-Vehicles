using System;
using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class ArmModel {
        // The receiver and its motion tracks are shared. Only the guards are
        // handed. Their layer IDs are also the click targets in the armory.
        internal readonly ArmModel leftLumberer;
        ArmModel(ArmModel right){
            factoryIndex=right.factoryIndex;kind=right.kind;
            axis=right.axis;post=right.post;upper=right.upper;lower=right.lower;
            anchors=right.anchors;body=right.body;joins=right.joins;
            bolted=new PlateLayout(this,PlateKit.Bolted,true);
            welded=new PlateLayout(this,PlateKit.Welded,true);
        }
    }
    internal sealed partial class PlateLayout {
        internal PlateLayout(ArmModel src,PlateKit kit,bool left=false){
            var make=new Builder(src,kit,left);
            sections=make.sections.ToArray();triangles=make.triangles.ToArray();vertices=make.vertices.ToArray();
            if(!left)return;
            for(int i=0;i<vertices.Length;i++)vertices[i].X=-vertices[i].X;
            for(int i=0;i<triangles.Length;i++){
                var t=triangles[i];triangles[i]=new Triangle(t.a,t.c,t.b,t.color,t.layer);
            }
        }
        sealed partial class Builder {
            const uint sand=0xb7ad9e,slope=0x9b9285,sideTone=0x796f63,heel=0x504c46;
            const uint iron=0x45474b,gunmetal=0x313438,dark=0x222428,voidInk=0x15171a,steel=0x818a90,silver=0xafb7b8,trim=0xf5c631;
            readonly ArmModel donor;
            readonly int baseTag;
            internal Builder(ArmModel source,PlateKit kit,bool left){
                bolted=kit==PlateKit.Bolted;donor=source;hand=left?-1:1;
                bool heavy=source.factoryIndex==0;
                baseTag=heavy?160:200;
                if(kit==PlateKit.None){
                    if(heavy)HeavyReceiver();else TorchReceiver();
                }else{
                    FitPauldrons(heavy);
                    Finish(heavy?2:1,Loss.None);
                }
            }
            void Tag(int n)=>layer=(byte)(baseTag+n);
            void Copy(int id){
                var body=donor.body;
                foreach(var s in body.sections){
                    if(s.joint!=id)continue;
                    for(int j=s.index;j<s.end;j++){
                        var f=body.triangles[j];
                        triangles.Add(new Triangle(Corner(body.vertices[f.a]),Corner(body.vertices[f.b]),
                            Corner(body.vertices[f.c]),f.color,f.layer));
                    }
                    Finish(id,Loss.None);
                }
            }
            static V P(float x,float y,float z)=>new V(x,y,z);
            // The large shoulder casting has a single cut along each end. A planar side
            // aperture leaves the original cycling breech and feed exposed.
            void Hull51(float l,float r,float tail,float fore,float bot,float high,float rear,float nose,float heelCut,
                    bool tint=false,float[] port=null){
                uint lid=tint?sand:0x63686c,facet=tint?slope:0x51555a,side=tint?sideTone:iron,end=tint?heel:gunmetal;
                var shape=new (float,float)[]{
                    (tail,bot+heelCut),(tail+heelCut,bot),(fore-heelCut,bot),(fore,bot+heelCut),
                    (fore,high-nose),(fore-nose,high),(tail+rear,high),(tail,high-rear)};
                V Pt(float x,int i)=>P(x,shape[i%8].Item1,shape[i%8].Item2);
                V[] wall=new V[8];for(int i=0;i<8;i++)wall[i]=Pt(l,i);
                Face(end,wall);
                for(int i=0;i<8;i++){
                    Face(i==5?lid:i==4||i==6?facet:i==3||i==7?side:end,Pt(l,i),Pt(l,i+1),Pt(r,i+1),Pt(r,i));
                }
                if(port==null){
                    for(int i=0;i<8;i++)wall[i]=Pt(r,i);
                    Face(side,wall);
                }else{
                    float a=port[0],b=port[1],lo=port[2],hi=port[3],depth=port[4];
                    V p=P(r,a,lo),q=P(r,b,lo),u=P(r,b,hi),v=P(r,a,hi);
                    Face(side,Pt(r,0),Pt(r,1),p,v,Pt(r,6),Pt(r,7));
                    Face(side,Pt(r,1),Pt(r,2),q,p);
                    Face(side,Pt(r,2),Pt(r,3),Pt(r,4),Pt(r,5),u,q);
                    Face(side,Pt(r,5),Pt(r,6),v,u);
                    V d=depth*X;
                    Face(voidInk,p-d,q-d,u-d,v-d);
                    Face(dark,p,q,q-d,p-d);Face(dark,q,u,u-d,q-d);Face(voidInk,v,u,u-d,v-d);Face(dark,p,v,v-d,p-d);
                }
            }
            // Paired lighting planes keep the barrel, hose and pins visually distinct.
            void Pipe(V a,V b,float radius,uint lit,uint side,uint lower,int n=10,float taper=1){
                V d=V.Normalize(b-a),x=V.Normalize(V.Cross(d,Abs(d.Z)>.98f?X:Z)),z=V.Normalize(V.Cross(x,d));
                if(z.Z<0)z=-z;
                V[] v=new V[n],w=new V[n];
                for(int j=0;j<n;j++){
                    float t=2*PI*(j+.5f)/n;V s=(Sin(t)*x+Cos(t)*z)*(radius/Cos(PI/n));
                    v[j]=a+s;w[j]=b+s*taper;
                }
                for(int j=0;j<n;j++){
                    int k=(j+1)%n;float t=Cos((j+1)*2*PI/n);
                    Face(t>.53f?lit:t<-.48f?lower:side,v[j],v[k],w[k],w[j]);
                }
                Face(lower,v);Face(side,w);
            }
            void Rod51(V a,V b,float r,uint col,int n=10)=>Pipe(a,b,r,col,col,col,n);
            void XMark(float x,uint color,params (float y,float z)[] outline){
                V[] v=new V[outline.Length];
                for(int i=0;i<v.Length;i++)v[i]=P(x,outline[i].y,outline[i].z);
                Face(color,v);
            }

            void HeavyReceiver(){
                Copy(1); // original inner drive, attached to the pitch spindle
                Tag(0);Pipe(P(1.044f,-.100f,3.276f),P(1.210f,-.100f,3.276f),.249f,iron,gunmetal,dark,12);
                Tag(1);
                Hull51(1.139f,1.787f,-.644f,.389f,2.794f,3.590f,.099f,.155f,.064f,true,
                    new[]{-.420f,.238f,2.816f,3.226f,.283f});
                // Flat closure on the forward face of the feed box.
                Face(gunmetal,P(1.275f,.392f,2.929f),P(1.651f,.392f,2.929f),
                    P(1.651f,.392f,3.032f),P(1.616f,.392f,3.064f),
                    P(1.310f,.392f,3.064f),P(1.275f,.392f,3.032f));
                // Lower casting, exposed action. Broad, single stepped collar.
                Tag(3);
                Hull51(1.241f,1.804f,-.668f,.31f,2.178f,2.795f,.075f,.129f,.043f,false,
                    new[]{-.482f,.113f,2.330f,2.492f,.344f});
                Tag(4);
                var c=new V(1.574f,0,2.402f);
                Pipe(c+.249f*Y,c+.467f*Y,.149f,steel,iron,gunmetal);
                Pipe(c+.467f*Y,c+.524f*Y,.146f,steel,iron,dark,10,.70f);
                Finish(2,Loss.None);
                Tag(4);
                Pipe(c+.356f*Y,c+.701f*Y,.104f,silver,steel,iron,10);
                Pipe(c+.674f*Y,c+2.006f*Y,.085f,steel,0x555f66,gunmetal,10);
                Rod51(c+1.824f*Y,c+1.953f*Y,.089f,trim);
                Tag(5);
                Pipe(c+1.989f*Y,c+2.229f*Y,.116f,steel,iron,gunmetal,8);
                V end=new V(donor.upper.X,0,donor.upper.Z);
                Pipe(end+2.228f*Y,donor.upper,.116f,iron,gunmetal,dark,8,.757f);
                Rod51(donor.upper,donor.upper+.002f*Y,.062f,voidInk);
                XMark(1.692f,voidInk,(2.045f,2.358f),(2.185f,2.358f),(2.185f,2.446f),(2.045f,2.446f));
                Finish(3,Loss.None);
                Copy(4);Copy(5);
                SideHatch();
                // Preserve every round's animated bone, including the hidden return
                // through the upper box. One broad brass mark replaces thin details.
                for(int i=7;i<=20;i++){
                    var a=donor.anchors[i];
                    Tag(7);
                    if(i<9){Copy(i);continue;}
                    if(i>=11&&i<=15){
                        // The feed shares the recess ink group. A separate outline eats
                        // the entire projected round in the 560 and 280 rasters.
                        Tag(1);
                        // Five leaves travel through the window over an indexing cycle.
                        // Three are visible at rest. Stagger the depth to leave a
                        // dark interval between brass silhouettes at 48 degrees.
                        float plane=i switch {11=>1.737f,12=>1.739f,13=>1.741f,14=>1.746f,_=>1.724f};
                        float back=-.189f,neck=.064f,tip=.128f,half=.0225f,z=2.869f+.097f*(i-12)+(i==15?.051f:0);
                        if(i is >=12 and <=14){
                            var core=P(plane-.023f,0,z);
                            Pipe(core-.195f*Y,core+.060f*Y,.024f,0xfed073,0xe29d37,0x9a642c,8);
                            Pipe(core+.059f*Y,core+.128f*Y,.024f,0xffcb64,0xcd842d,0x6a4425,8,.21f);
                        }
                        else XMark(plane,0xf2ac48,(back,z-half),(neck,z-half),(tip,z-.004f),(tip,z+.004f),(neck,z+half),(back,z+half));
                        Finish(i,Loss.None);
                        continue;
                    }
                    Rod51(a-.152f*Y,a+.135f*Y,.027f,0xe9a345,8);
                    Pipe(a+.135f*Y,a+.228f*Y,.027f,0xf9c36c,0xc87b24,0x95601e,8,.38f);
                    Finish(i,Loss.None);
                }
            }
            void TorchReceiver(){
                Tag(1);
                Hull51(1.028f,1.515f,-.743f,.421f,3.042f,3.649f,.104f,.317f,.051f,true);
                Tag(2);
                Pipe(P(.973f,-.103f,3.269f),P(1.531f,-.103f,3.269f),.199f,iron,gunmetal,dark,12);
                var mid=P(1.486f,-.103f,3.269f);
                Rod51(mid,mid+.073f*X,.186f,dark,12);
                Pipe(mid+.074f*X,mid+.099f*X,.111f,silver,steel,iron,10);
                Tag(1);XMark(1.518f,dark,(.214f,3.131f),(.297f,3.131f),(.228f,3.317f),(.145f,3.317f));
                Tag(2);
                Hull51(1.095f,1.469f,-.447f,.268f,2.869f,3.133f,.037f,.08f,.055f);
                Finish(1,Loss.None);
                Tag(3);
                Hull51(1.11f,1.51f,-.46f,.531f,2.518f,2.968f,.074f,.202f,.086f);
                XMark(1.513f,gunmetal,(-.377f,2.571f),(.408f,2.571f),(.442f,2.653f),(-.417f,2.653f));
                Tag(4);
                Hull51(1.134f,1.484f,-.825f,-.386f,2.602f,2.826f,.081f,.04f,.042f);
                var a=P(1.313f,0,2.752f);
                Tag(9);
                Pipe(a+.428f*Y,a+.619f*Y,.138f,silver,steel,iron,10,.75f);
                Pipe(a+.612f*Y,a+1.041f*Y,.099f,steel,0x596166,gunmetal,10);
                Rod51(a+.801f*Y,a+.916f*Y,.104f,trim,10);
                Pipe(a+1.04f*Y,donor.upper,.115f,iron,gunmetal,dark,10,.743f);
                Rod51(donor.upper,donor.upper+.003f*Y,.057f,0xf99a21);
                Tag(5);
                XReturn();
                FuelCans();
            }
            void XReturn(){
                // The continuous runner and the pilot tip identify the flamethrower.
                V a=P(1.313f,.284f,2.532f),b=P(1.313f,1.102f,2.532f),c=P(1.313f,1.228f,2.676f);
                Pipe(a,b,.054f,0x727b7e,iron,gunmetal,8);
                Pipe(b-.014f*Y,c,.057f,iron,gunmetal,dark,8);
                Rod51(c-.042f*Z,c+.041f*Z,.057f,0xf2912c,8);
            }

            // A light housing casting plus a through opening. Both faces and
            // the reveal are real geometry, so the rounds stay visible behind it.
            void SideHatch(){
                const float x=1.829f,xi=1.795f;
                V[] Rim(float xp,float a,float b,float c,float d,float q){
                    return new[]{P(xp,a,c+q),P(xp,a+q,c),P(xp,b-q,c),P(xp,b,c+q),
                                 P(xp,b,d-q),P(xp,b-q,d),P(xp,a+q,d),P(xp,a,d-q)};
                }
                var outer=Rim(x,-.492f,.277f,2.814f,3.241f,.050f);
                var inside=Rim(xi,-.492f,.277f,2.814f,3.241f,.050f);
                var window=Rim(x,-.238f,.194f,2.855f,3.175f,.020f);
                var reveal=Rim(xi,-.238f,.194f,2.855f,3.175f,.020f);
                Tag(10);
                for(int i=0;i<8;i++){
                    int j=(i+1)%8;
                    Face(iron,inside[i],inside[j],outer[j],outer[i]);
                    Face(0x3c3e43,inside[i],inside[j],reveal[j],reveal[i]);
                    Face(0x63686a,outer[i],outer[j],window[j],window[i]);
                    Face(voidInk,reveal[i],reveal[j],window[j],window[i]);
                }
                XMark(x+.003f,gunmetal,(-.432f,2.899f),(-.291f,2.899f),(-.291f,3.174f),(-.432f,3.174f));
                XMark(x+.006f,trim,(-.402f,3.086f),(-.321f,3.086f),(-.321f,3.148f),(-.402f,3.148f));
                XMark(x+.005f,silver,(-.392f,2.946f),(-.331f,2.946f),(-.331f,3.049f),(-.392f,3.049f));
                // Reinforced inner strips double as support rails when folded down.
                foreach(var y in new[]{-.364f,.213f})
                    XMark(xi-.003f,steel,(y-.029f,2.866f),(y+.029f,2.866f),(y+.029f,3.178f),(y-.029f,3.178f));
                Finish(LumbererLoad.Door,Loss.None);
                Tag(11);
                foreach(var y in new[]{-.36f,.164f}){
                    var pin=LumbererLoad.Hinge+y*Y;
                    Pipe(pin-.083f*Y,pin+.084f*Y,.033f,steel,iron,gunmetal,8);
                }
                Finish(2,Loss.None);
                // A short rectangular cassette, with the factory's own moving
                // feed visible through the outward face of the cassette.
                Tag(1);
                Hull51(1.543f,1.704f,-.372f,.199f,2.840f,3.135f,.031f,.036f,.024f);
                XMark(1.707f,voidInk,(-.337f,2.841f),(.184f,2.841f),(.184f,3.122f),(-.337f,3.122f));
                XMark(1.711f,steel,(-.320f,2.891f),(-.255f,2.891f),(-.255f,3.074f),(-.320f,3.074f));
                Finish(LumbererLoad.Cassette,Loss.None);
            }
            void FuelCans(){
                V d=LumbererLoad.Axis;
                V radial=V.Normalize(V.Cross(d,X));
                // Fixed collar and open socket stay attached to the torch.
                for(int i=0;i<2;i++){
                    var seat=LumbererLoad.Socket(i);
                    Tag(4);
                    Pipe(seat-.105f*d,seat,.112f,iron,gunmetal,dark,12,1.046f);
                    Rod51(seat,seat+.004f*d,.085f,voidInk,12);
                    Rod51(seat+.005f*d,seat+.007f*d,.036f,0x4e5456,10);
                }
                Finish(3,Loss.None);
                for(int j=0;j<2;j++){
                    Tag(j==0?7:8);
                    var seat=LumbererLoad.Socket(j);
                    V G(float k)=>seat+d*k;
                    // Short threaded neck, ferrule, tank, and capped far end.
                    Pipe(G(-.093f),G(.012f),.062f,steel,0x636c72,iron,12);
                    for(int k=0;k<2;k++)Rod51(G(-.082f+k*.04f),G(-.064f+k*.04f),.068f,steel,12);
                    Pipe(G(.007f),G(.060f),.086f,steel,gunmetal,dark,12,1.3f);
                    Pipe(G(.058f),G(.099f),.114f,iron,gunmetal,dark,12);
                    // Broad facets and an interrupted band carry the turn while
                    // the fixed socket stays in the original orientation.
                    const int slices=12;
                    V U(int k)=>Cos(2*PI*k/slices)*radial+Sin(2*PI*k/slices)*X;
                    for(int i=0;i<slices;i++){
                        var v=U(i)*.117f;var w=U(i+1)*.117f;
                        uint red=i is 0 or 1 or 10 or 11?0xc24d38u:i is 2 or 3 or 8 or 9?0x993729u:0x6f261fu;
                        void Strip(float start,float end,uint c)=>Face(c,G(start)+v,G(start)+w,G(end)+w,G(end)+v);
                        Strip(.097f,.263f,red);
                        Strip(.263f,.338f,i is 1 or 2?0x302d29u:0xf7a324u);
                        Strip(.338f,.530f,red);
                        if(i==0||i==11)Face(0xf7ad35,G(.383f)+v*1.011f,G(.383f)+w*1.011f,
                            G(.530f)+w*1.011f,G(.530f)+v*1.011f);
                    }
                    Pipe(G(.528f),G(.604f),.112f,0x575b5f,gunmetal,dark,12,.878f);
                    Rod51(G(.604f),G(.620f),.098f,0x252a30,12);
                    // Bright index, asymmetrical across the cap, flush with the lid.
                    V Tick(float a,float r)=>G(.624f)+a*X+r*radial;
                    Face(0xffb83f,Tick(-.024f,-.058f),Tick(.024f,-.058f),Tick(.024f,.036f),Tick(-.024f,.036f));
                    Face(0xffb83f,Tick(.053f,.036f),Tick(0,.093f),Tick(-.053f,.036f));
                    Finish(LumbererLoad.Outer+j,Loss.None);
                }
            }
        }
    }
}
