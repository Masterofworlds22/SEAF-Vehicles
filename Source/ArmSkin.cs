using System;
using System.Collections.Generic;
using static System.MathF;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class ArmModel {
        internal static bool Skin(uint c)=>c is 0xff3d3937 or 0xff2b2826 or 0xff595450 or 0xff6f6b68 or 0xff807e7c or 0xff4c4a47;
        internal static bool Casting(uint c)=>c is 0xff373330 or 0xff2b2927 or 0xff484541 or 0xff5b5856 or 0xff6d6b67 or 0xff3c3a37;
        internal readonly SteelLayout.Line[][] joins;
        internal readonly bool[] crown;
        // The Emancipator's pressed cap blends into its sides in the
        // factory casting. Use the whole top paint facet as a separate
        // plate in the steel kit, including the two rounded end returns.
        bool Crown(V a,V b,V c,V normal,uint color)=>
            color==0xff807e7c&&Abs(normal.Y)<.025f&&
            Min(a.Z,Min(b.Z,c.Z))>upper.Z+.935f&&Min(a.Y,Min(b.Y,c.Y))>-.58f;
        // Build in the part's own coordinate system once, when the mesh
        // is read. Only a real edge between two faces can receive a bead.
        // Group the bevel with its side plate and reject triangulation,
        // small fittings, curved skins, painted stripes and rotating parts.
        SteelLayout.Line[][] BindJoins(){
            var result=new SteelLayout.Line[body.triangles.Length][];
            var local=new List<SteelLayout.Line>();
            bool ac=kind==ArmWeapon.Autocannon;
            bool otherFactory=factoryIndex>=0&&!ac;
            foreach(var section in body.sections){
                int piece=section.joint;
                bool shoulder=piece==(otherFactory?2-(factoryIndex&1):ac?1:0);
                if(!shoulder&&(otherFactory||piece!=(ac?2:1)))continue;
                var faces=new Dictionary<(V,V),(V normal,bool lid)>();
                var lines=new List<SteelLayout.Line>();
                for(int k=section.index;k<section.end;k++){
                    ref readonly var tri=ref body.triangles[k];
                    if(otherFactory){
                        if(FactoryTone(tri.color)==0)continue;
                    }else if(ac){
                        if(!shoulder&&tri.color is not (0xff433f3c or 0xff5a5653 or 0xff716e6b))continue;
                    }else if(!Skin(tri.color)&&(shoulder||!Casting(tri.color)))continue;
                    var a=body.vertices[tri.a];var b=body.vertices[tri.b];var c=body.vertices[tri.c];
                    V n=V.Cross(b-a,c-a);
                    if(n.LengthSquared()<1e-10f)continue;
                    n=V.Normalize(n);
                    bool lid=ac&&shoulder&&Crown(a,b,c,n,tri.color);
                    if(lid)crown[k]=true;
                    Edge(a,b,n,lid);Edge(b,c,n,lid);Edge(c,a,n,lid);
                }
                // Confine the bead to the planes that meet at the edge. A
                // nearby parallel plate can otherwise pick up a stray strip.
                // Cache the short per-face list outside the pixel loop.
                for(int k=section.index;k<section.end;k++){
                    ref readonly var tri=ref body.triangles[k];
                    V a=body.vertices[tri.a],b=body.vertices[tri.b],c=body.vertices[tri.c];
                    V n=V.Cross(b-a,c-a);
                    if(n.LengthSquared()<1e-10f)continue;
                    n=V.Normalize(n);
                    V lo=V.Min(a,V.Min(b,c)),hi=V.Max(a,V.Max(b,c));
                    local.Clear();
                    foreach(var line in lines){
                        if(Abs(V.Dot(n,line.a-a))>.002f||Abs(V.Dot(n,line.b-a))>.002f)continue;
                        float pad=line.radius+.0001f;
                        V gap=V.Max(V.Min(line.a,line.b)-hi,lo-V.Max(line.a,line.b));
                        if(gap.X>pad||gap.Y>pad||gap.Z>pad)continue;
                        local.Add(line);
                    }
                    if(local.Count!=0)result[k]=local.ToArray();
                }
                void Edge(V a,V b,V n,bool lid){
                    float length2=V.DistanceSquared(a,b);
                    if(length2<(ac&&shoulder?.0001f:.0049f))return;
                    if(a.X>b.X||a.X==b.X&&(a.Y>b.Y||a.Y==b.Y&&a.Z>b.Z))(a,b)=(b,a);
                    if(!faces.TryGetValue((a,b),out var other)){faces[(a,b)]=(n,lid);return;}
                    V m=other.normal;
                    if(ac&&shoulder){
                        if(lid!=other.lid){
                            lines.Add(new SteelLayout.Line(a,b,.030f,0));return;
                        }
                        if(length2<.0049f||Max(a.Z,b.Z)>upper.Z+.897f)return;
                    }
                    // The two narrow return ribs along the AC slide are rails.
                    if(ac&&!shoulder&&Min(a.Y,b.Y)<.06f)return;
                    if(Abs(V.Dot(n,m))>.88f)return;
                    if(shoulder&&Max(a.Z,b.Z)<3.21f)return;
                    if(shoulder&&ac&&Min(a.Y,b.Y)>-.45f&&Max(a.Y,b.Y)<.13f)return;
                    var N=V.Abs(n);var M=V.Abs(m);
                    bool cap=N.Z>.985f||M.Z>.985f;
                    bool end=N.Y>.65f&&M.X>.65f||M.Y>.65f&&N.X>.65f;
                    if(!cap&&!end)return;
                    if(shoulder&&cap&&Max(a.Z,b.Z)<3.50f)return;
                    lines.Add(new SteelLayout.Line(a,b,shoulder?.034f:.026f,0));
                }
            }
            return result;
        }
    }
    internal sealed partial class ArmRig {
        // ABGR, like the cab. Group IDs 160..199 and 200..239 identify the
        // physical socket even when two weapons overlap in the schematic.
        internal void Shade(int part,int face,in PlateLayout.Triangle tri,float u,float v,SteelFinish finish,in PaintMask mask,ref uint color,ref byte layer){
            int start=160+40*side;
            int tag=layer-164-side*12;
            var points=model.body.vertices;
            var p=model.factoryIndex>=0||finish!=SteelFinish.Factory||model.kind==ArmWeapon.Autocannon&&layer<208?
                points[tri.a]*(1-u-v)+points[tri.b]*u+points[tri.c]*v:default;
            if(model.factoryIndex>=0){
                tag=layer-160-40*(model.factoryIndex&1);
                if(model.kind==ArmWeapon.Autocannon)AutocannonPaint(part,p,ref color,ref tag);
                else color=FactoryMark(part,tag,p,color);
            }else if(model.kind==ArmWeapon.Autocannon){
                if(layer>=224){
                    // Each brass window sits flush in its cylinder. Separate fill,
                    // shared contour, with the sliding cradle still outlined.
                    tag=layer-224-side*12+20;
                    if(part is 23 or 32)tag--;
                    if(part is 16 or 17 or 18 or 19)tag=21+(part&1)*5;
                }
                else if(layer>=208)tag=layer-208-side*8+16;
                else{
                    tag=layer-160-side*16;
                    AutocannonPaint(part,p,ref color,ref tag);
                }
            }else if(model.kind==ArmWeapon.GatlingLaser){
                int edge=tag==10||tag==9&&color==0xff96edffu?6:tag==9?8:tag;
                float heat=frame.Heat/75f;
                if(part>=20&&tag is 9 or 10){
                    bool inset=tag==9;
                    float flash=part-20==(6-frame.Lens)%6&&frame.Advance>0?1-Ramp(frame.Advance,1,5):0;
                    uint glow=Blend(inset?0xff47b8f6u:0xff1865b5u,inset?0xff79daffu:0xff1888e9u,heat);
                    color=Blend(glow,inset?0xfffaffffu:0xffb1f8ffu,flash);
                }else if(heat>0&&tag is 8 or 9)color=Blend(color,tag==8?0xff1a70ffu:0xff8ceaffu,heat);
                tag=edge;
            }
            if(model.factoryIndex>=0||finish!=SteelFinish.Factory||mask.active)
                color=Refinish(part,face,tag,p,color,finish,in mask);
            layer=(byte)(start+tag);
        }
        // Only the external housing, shoulder and fixed drum shell are
        // armor. Paint bands, vents, bearings, optics and rounds stay intact.
        uint Refinish(int part,int face,int tag,V p,uint color,SteelFinish finish,in PaintMask mask){
            int tone;
            if(model.kind==ArmWeapon.Autocannon){
                if(part==1&&tag!=9&&color is 0xff373534 or 0xff545251 or 0xff6b6967 or 0xff807e7c or 0xff515051){
                    tone=model.crown[face]?108:p.Z<3.13f?54:color==0xff807e7c?88:74;
                }else if(part is 2 or 21&&tag==16&&color is 0xff433f3c or 0xff5a5653 or 0xff716e6b)
                    tone=color==0xff716e6b?91:color==0xff5a5653?71:55;
                else return mask.active?mask.ArmBand(side,model.kind,part,tag,color):color;
            }else if(model.factoryIndex>=0){
                if(color==0xff31c6f5)return mask.FactoryBand(side,color);
                tone=ArmModel.FactoryTone(color);
                if(tone==0)return color;
                color=tone switch{124=>0xff807e7cu,103=>0xff696867u,81=>0xff545251u,
                    _=>0xff000000u+0x10101u*(uint)tone};
                tone=(int)(tone*.81f);
            }else{
                bool skin=ArmModel.Skin(color),casting=ArmModel.Casting(color);
                bool armor=part==0&&tag==0&&skin||part==1&&tag==2&&(casting||skin);
                if(model.kind==ArmWeapon.AntiTank)
                    armor|=part==16&&tag==9&&(skin||casting)||part==13&&tag==10&&(casting||color==0xff6f6b68);
                else armor|=part is 3 or 8 or 13&&skin;
                if(!armor)return mask.active?mask.ArmBand(side,model.kind,part,tag,color):color;
                tone=(int)((color&255)*.81f);
            }
            if(finish==SteelFinish.Welded&&model.joins[face] is {} lines){
                float best=1,arc=0;
                foreach(ref readonly var line in lines.AsSpan()){
                    if(Abs(p.X-line.midX)>line.spanX||Abs(p.Y-line.midY)>line.spanY)continue;
                    var delta=p-line.a;
                    float along=Math.Clamp(V.Dot(delta,line.axis),0,line.length);
                    float d=(delta-along*line.axis).LengthSquared()/(line.radius*line.radius);
                    if(d>=best)continue;
                    best=d;arc=line.phase+along;
                }
                if(best<1)return CabWelds.Bead(Sqrt(best),arc,part+23,1);
            }
            if(finish!=SteelFinish.Factory)color=0xff000000u+0x10101u*(uint)tone;
            return mask.active?mask.Housing(side,color):color;
        }
        static uint Blend(uint a,uint b,float t){
            uint Channel(int h)=>(uint)Round(((a>>h)&255)*(1-t)+((b>>h)&255)*t)<<h;
            return 0xff000000u|Channel(16)|Channel(8)|Channel(0);
        }
        void AutocannonPaint(int part,V p,ref uint color,ref int tag){
            const uint ink=0xff161411,dark=0xff2e2c29,carbon=0xff3d3b37,steel=0xff6d6b68,
                steel2=0xff515051,light=0xffa6a4a0,metal=0xff807e7c,gold=0xff31c6f5;
            float x=p.X,y=p.Y,z=p.Z;
            if(part==1){
                float cy=y+.10f,cz=z-3.276f;
                float radius=cy*cy+cz*cz;
                if(x>1.562f&&radius<.0484f){
                    tag=9;
                    color=radius<.0098f?light:radius<.0144f?ink:radius<.029f?carbon:dark;
                }else if(z<3.12f)color=dark;
                else if(y>.221f&&y<.311f&&z>3.268f)color=gold;
                else if(y<-.612f&&x<1.48f)color=z>3.34f&&z<3.45f?steel2:carbon;
                else if(y<-.388f&&y>-.48f&&z>3.577f)color=steel2;
                else if(y>.396f&&z<3.30f)color=carbon;
            }else if(part is 3 or 4){
                var tube=model.Lip(part-3);
                float rad=(p.X-tube.X)*(p.X-tube.X)+(p.Z-tube.Z)*(p.Z-tube.Z);
                if(y>1.643f)color=rad<.0011f?ink:y>1.851f?metal:carbon;
                else if(y>1.585f)color=dark;
                else if(y<1.024f)color=steel;
            }
        }
    }
}
