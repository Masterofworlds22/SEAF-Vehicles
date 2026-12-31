using System.Numerics;
using System.Collections.Generic;
using System.Linq;
using System;
using static System.MathF;
namespace Patriot.Walker {
    static class ShellPaint {
        // Both the actual sprite and the inspection mesh call this function.
        // Distances use the centreline of the shell, not the legacy paint break.
        internal static int Panel(Vector3 p,int section,int joint,byte detail,byte part,uint shade,bool fitting){
            if(section!=1||joint!=1||part==28)return 0;
            float x=p.X+.035f,u=Abs(x),y=p.Y,z=p.Z;
            // DisplayMesh also carries a backing under the hatch rim and
            // the brow slot. Continue their paint without outlining a slit.
            bool backing=detail==9&&y>=-.664f&&y<=1.105f&&u<.672f&&z>3.31f;
            if(!backing&&(detail!=8||fitting))return 0;
            int side=x>0?0:1;
            float hx=u-.493f,hy=Abs(y-.01f)-.542f;
            if(z>3.86f||z<1.967f)return 0;
            if(z>3.54f&&Max(Max(hx,hy),.7071f*(hx+hy+.064f))<=0)return 0;
            // Retained service equipment, including the central lower catch.
            if(y>.799f&&u<.294f&&z>3.035f&&z<3.70f-.222f*y)return 0;
            if(y>.803f&&u>.486f&&u<.664f&&z>3.276f&&z<3.428f&&y>1.728f-1.595f*u+.012f)return 0;
            if(y>.801f&&u>.444f&&u<.571f&&z>3.247f&&z<3.407f&&u+.627f*y<1.078f)return 0;
            if(y>1.13f&&u<.245f&&z>2.4f&&z<2.92f)return 0;
            if(y<-.99f&&u<.422f&&z<=3.70f)return 0;
            if(y<-1.117f&&u>.431f&&u<.815f&&z<3.751f&&z>3.115f)return 0;
            if(u>.88f&&(y+.106f)*(y+.106f)+(z-3.272f)*(z-3.272f)<.091f)return 0;
            if(y>1.153f&&u<.221f&&z<2.414f)return 0;
            if(backing)return y<=.660f?1:2;
            // Folds of the deck and the sloped brow, including the backed slit.
            float deck=y<-.502f?3.779f-.007f*(y+.502f):3.7083f-.1398f*y;
            if(y<=.660f&&z>=deck-.005f)return 1;
            if(y>.660f&&y<=1.153f&&u<1.099f-.629f*y){
                float plane=3.987f-.562f*y;
                if(z>=Max(3.3455f,plane-.006f))return 2;
                if(u+.627f*y<1.061f&&y<1.110f&&z>3.34f)return 2;
            }
            // Floor, inner liner and underside of the fixed rear frame.
            if(z<2.68f&&y<.948f&&(z<2.023f||y<.33f||u<.435f||.858f*y+.513f*z<1.510f))return 0;
            if(z<2.746f&&y<-.505f&&u<.662f)return 0;
            if(y<=-1.008f)return 11;
            if(z<2.29f&&y>1.012f&&u<.444f)return 4;
            if(z<2.28f&&y>.944f&&u+.627f*y<1.055f)return 0;
            if(y>1.105f&&u<.372f)return 3;
            if(y>.207f){
                float ramp=y<.740f?2.968f-.0788f*(y-.207f):
                    y<.782f?2.926f-.9762f*(y-.740f):2.885f-2.4485f*(y-.782f);
                if(u+.627f*y<1.066f&&z>=ramp-.018f)return 0;
                if(z<ramp||z<2.285f)return u<.412f?0:9+side;
                return 5+side;
            }
            if(u<.655f)return 0;
            if(u<.913f)return z<3.118f?9+side:0; // inner liner behind the pivot
            float ledge=y<-.381f?3.079f:y<-.325f?3.079f-.0893f*(y+.381f):
                y<-.154f?3.074f-.5322f*(y+.325f):
                y<.013f?2.983f+.1497f*(y+.154f):3.008f-.2062f*(y-.013f);
            return z<ledge?9+side:7+side;
        }
    }
    internal sealed partial class SteelLayout {
        static HashSet<int> OuterCab(DisplayMesh shape){
            var sec=shape.Sections[1];
            var parent=new Dictionary<int,int>();
            var at=new Dictionary<(int,int,int),int>();
            int Root(int i){while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;}
            for(int j=sec.index;j<sec.end;j+=3){
                var tip=shape.Vertices[shape.Indices[j]];
                if(tip.Joint!=1||tip.Detail!=8)continue;
                parent[j]=j;
                for(int k=0;k<3;k++){
                    var p=shape.Vertices[shape.Indices[j+k]].P;
                    var key=((int)Round(p.X*10000),(int)Round(p.Y*10000),(int)Round(p.Z*10000));
                    if(at.TryGetValue(key,out int other))parent[Root(j)]=Root(other);
                    at[key]=j;
                }
            }
            var shell=parent.Keys.ToArray().GroupBy(i=>Root(i)).OrderByDescending(g=>g.Count()).First().ToHashSet();
            return shell;
        }
    }
}
