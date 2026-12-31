using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using V=System.Numerics.Vector3;
using static System.MathF;
namespace Patriot.Walker {
    internal enum SteelFinish:byte {Factory,Welded,Seamless
#if STUDY
        ,CabOnly
#endif
    }
    internal static class Finishes {
        internal static SteelFinish Visible(bool steel,bool seamless)=>
            !steel?SteelFinish.Factory:seamless?SteelFinish.Seamless:SteelFinish.Welded;
    }
    internal sealed partial class Stride {
        internal SteelFinish Finish;
        internal bool Steel {
            get=>Finish!=SteelFinish.Factory;
#if STUDY
            set=>Finish=value?SteelFinish.Welded:SteelFinish.Factory;
#endif
        }
    }

    // Slots belong to a mesh section and a local shell, not to a weapon
    // hand. A replacement casing can register a separate set of runs.
    internal enum Case:byte {None,Cab,Hip,Launcher,Shoulder,Cradle,Thigh,Guard,Shin,Boot}
    internal sealed partial class SteelLayout {
        static readonly ConditionalWeakTable<DisplayMesh,SteelLayout> cache=new();
        internal static SteelLayout For(DisplayMesh mesh)=>cache.GetValue(mesh,m=>new SteelLayout(m));
        internal readonly struct Line {
            internal readonly V a,b,axis;
            internal readonly float length,radius,phase,range2,midX,midY,spanX,spanY;
            internal Line(V start,V end,float width,float arc){
                a=start;b=end;length=V.Distance(start,end);
                if(length<.008f)throw new InvalidOperationException("Short armor edge");
                axis=(end-start)/length;radius=width;phase=arc;
                // Reject samples outside a run's footprint before projecting.
                float q=width+.014f;range2=q*q;
                midX=(start.X+end.X)*.5f;midY=(start.Y+end.Y)*.5f;
                spanX=Abs(start.X-end.X)*.5f+q+.0001f;
                spanY=Abs(start.Y-end.Y)*.5f+q+.0001f;
            }
        }
        sealed class Profile {
            internal readonly Case part;
            internal readonly List<Line> lines=new();
            internal Profile(Case piece){part=piece;}
            internal void Run(float width,params V[] points){
                float arc=0;
                for(int i=1;i<points.Length;i++){
                    var line=new Line(points[i-1],points[i],width,arc);
                    lines.Add(line);arc+=line.length;
                }
            }
        }
        internal readonly struct Patch {
            internal readonly Case part;
            readonly Line[] paths;
            readonly int shade;
            internal Patch(Case type,int tone,Line[] lines){part=type;shade=tone;paths=lines;}
            internal uint Metal(uint stock,V p,byte layer,SteelFinish finish,out int welded){
                welded=0;
                // Leave hazard markings, port faces, pivot caps and vent ink
                // intact. The boot's moving piston socket is a separate part.
                if(stock is 0xff31c6f5u or 0xffd4e0e6u or 0xff0c0a09u or 0xffa39f99u or 0xff287addu)
                    return stock;
                if(part==Case.Shoulder && p.X>1.51f && (p.Y+.11f)*(p.Y+.11f)+(p.Z-3.27f)*(p.Z-3.27f)<.044f)
                    return stock;
                if(part==Case.Launcher&&p.X< -1.635f&&p.Y<.14f&&p.Y>-.49f&&p.Z<3.46f)
                    return stock;
                if(part==Case.Cradle&&layer==29)return stock;
                // Broad faces of a cast cover contain many uneven triangles.
                // Set the fold per sample so no diagonal follows a triangle.
                int level=shade;
                if(part==Case.Shoulder){
                    float across=Abs(p.X-1.2958f);
                    float cap=3.649f-Max(0,across-.15f)*.74f;
                    float nose=.083f+Max(0,across-.15f)*.70f;
                    level=p.Z>cap-.008f&&p.Y>=-.545f&&p.Y<=nose?104:
                        p.Y>.15f&&p.Z>3.726f-.992f*p.Y?88:
                        p.Z>3.575f?92:p.Z<3.10f?54:74;
                }else if(part==Case.Cradle)level=p.Z>2.92f?72:55;
                else if(part==Case.Hip)level=p.Z>2.42f?54:p.Z<1.868f?35:45;
                uint plain=0xff000000u+0x10101u*(uint)level;
                if(finish==SteelFinish.Seamless||paths==null)return plain;
                float best=1,u=0,arc=0;
                foreach(ref readonly var link in paths.AsSpan()){
                    if(Abs(p.X-link.midX)>link.spanX||Abs(p.Y-link.midY)>link.spanY)continue;
                    V delta=p-link.a;
                    float pr=Math.Clamp(V.Dot(delta,link.axis),0,link.length);
                    float distance=(delta-pr*link.axis).LengthSquared();
                    if(distance>=link.range2*best)continue;
                    best=distance/link.range2;u=Sqrt(distance)/link.radius;
                    arc=link.phase+pr;welded=(int)part;
                }
                if(welded==0)return plain;
                int relief=part is Case.Hip or Case.Boot or Case.Shin?-10:part is Case.Guard or Case.Thigh?-4:1;
                return CabWelds.Bead(u,arc,8+(int)part,relief);
            }
        }
        readonly bool[] body;
        readonly Patch[] coating;
        internal ref readonly Patch Find(int tri)=>ref coating[tri/3];
        internal bool Fixed(int tri)=>body[tri/3];
        #if STUDY
        internal uint Paint(int tri,int joint,byte detail,V p,byte part,uint stock,SteelFinish finish,out uint flags){
            flags=0;
            if(!Livery.Armor(joint,detail)&&Find(tri).part==Case.None)return stock;
            return Paint(Find(tri),Fixed(tri),joint,detail,p,part,stock,finish,out flags);
        }
        #endif
        internal static uint Paint(in Patch surface,bool fixedShell,int joint,byte detail,V p,byte part,uint stock,SteelFinish finish,out uint flags){
            flags=0;
            if(surface.part!=Case.None){
#if STUDY
                if(finish==SteelFinish.CabOnly)return Livery.Armor(joint,detail)?CabWelds.Replate(stock,0):stock;
#endif
                uint result=surface.Metal(stock,p,part,finish,out int tag);
                flags=(uint)tag;return result;
            }
            if(joint!=1)return CabWelds.Replate(stock,0);
            int panel=ShellPaint.Panel(p,1,joint,detail,part,stock,!fixedShell);
            int mark=0;
            uint paint=finish==SteelFinish.Seamless?CabWelds.Replate(stock,panel):CabWelds.Shade(stock,p,(byte)panel,out mark);
            flags=(uint)(panel<<8|mark);
            bool visor=p.Y>.93f&&Abs(p.X+.035f)<.293f&&p.Z>3.03f;
            if(finish!=SteelFinish.Seamless&&joint==1&&part is 2 or 27&&!visor)flags|=65536;
            return paint;
        }
        internal readonly Dictionary<Case,int> lengths=new();
        static bool Near(V a,V b,V c,in Line ln){
            var low=V.Min(V.Min(a,b),c);var high=V.Max(V.Max(a,b),c);
            var margin=new V(ln.radius+.0141f);
            var min=V.Min(ln.a,ln.b)-margin;var max=V.Max(ln.a,ln.b)+margin;
            return min.X<=high.X&&min.Y<=high.Y&&min.Z<=high.Z&&max.X>=low.X&&max.Y>=low.Y&&max.Z>=low.Z;
        }
        SteelLayout(DisplayMesh m){
            int triangles=m.Indices.Length/3;
            body=new bool[triangles];coating=new Patch[triangles];
            foreach(int j in OuterCab(m))body[j/3]=true;
            var profiles=new Dictionary<(int region,int joint,int detail),Profile>();
            var map=m.Indices;var points=m.Vertices;
            V P(int v)=>points[map[v]].P;
            void Fit(int section,int joint,int detail,Profile profile){
                if(profile==null)return;
                profiles.Add((section,joint,detail),profile);
                lengths.TryGetValue(profile.part,out int n);
                lengths[profile.part]=n+profile.lines.Count;
            }
            Fit(0,0,0,Pelvis());
            Fit(3,3,0,RocketCasing(m,3));
            Fit(4,1,8,RotaryCasing(m,4));
            Fit(4,2,0,RotaryCradle(m,4));
            foreach(var (section,joint) in new[]{(5,4),(8,14)}){
                var start=m.Sections[section].first;
                var x=(points[start].P.X+points[start+1].P.X)/2;
                Fit(section,joint,0,ThighPlate(x));
                Fit(section,joint,1,GuardPlate(x));
                Fit(section+1,joint+2,0,ShinPlate(x));
                Fit(section+1,joint+3,1,BootPlate(x));
            }
            for(int section=0;section<m.Sections.Length;section++){
                var span=m.Sections[section];
                for(int j=span.index;j<span.end;j+=3){
                    var vertex=points[map[j]];
                    if(!profiles.TryGetValue((section,vertex.Joint,vertex.Detail),out var f))continue;
                    var a=P(j);var b=P(j+1);var c=P(j+2);
                    if(f.part==Case.Cradle&&(MathF.Max(a.Z,MathF.Max(b.Z,c.Z))<2.49f||MathF.Min(a.X,MathF.Min(b.X,c.X))>1.5f))continue;
                    var raw=V.Cross(b-a,c-a);
                    if(raw.LengthSquared()<=1e-12f)continue;
                    var links=f.lines.Where(e=>Near(a,b,c,e)).ToArray();
                    int tone=Tone(f.part,V.Normalize(raw));
                    coating[j/3]=new Patch(f.part,tone,links.Length>0?links:null);
                }
            }
        }
        static int Tone(Case piece,V n){
            int vertical=piece switch{
                Case.Hip=>45,Case.Shoulder=>77,Case.Launcher=>76,Case.Cradle=>57,
                Case.Thigh=>60,Case.Guard=>73,Case.Shin=>61,Case.Boot=>58,_=>68
            };
            if(n.Z>.85f)return Math.Min(vertical+28,105);
            if(n.Z>.37f)return vertical+15;
            if(n.Z<-.25f)return Math.Max(34,vertical-18);
            if(Abs(n.X)>.93f)return vertical-6;
            return vertical;
        }
    }
}
