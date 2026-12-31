using System;
using static System.MathF;
using static Patriot.Walker.Access;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class DisplayMesh {
        sealed partial class Builder {
            // Reuse the authored exterior, its insignia and its bent damage
            // state. Both islands are disjoint from their respective roofs.
            void Lid(int i){
                var v=Vertices[i];
                if(Abs(v.P.X-Mid)>.51f||Abs(v.P.Y)>.59f||v.P.Z<3.54f||v.P.Z>3.83f)
                    throw new InvalidOperationException("Unexpected Patriot hatch topology");
                v.Joint=Access.Lid;
                Vertices[i]=v;
            }
            internal void DamagedLid(RigData.Patch patch,int start){
                for(int i=0;i<patch.indices.Length;i+=3)if(IsBentLid(i/3)){
                    Lid(start+patch.indices[i]);Lid(start+patch.indices[i+1]);Lid(start+patch.indices[i+2]);
                }
            }

            // Profiles are built once in cab space. The radiator, locator
            // lights and stratagem launcher retain their own poses and depth.
            void Box(int joint,byte finish,float x,float y,float z,float w,float d,float h,float bevel=0){
                float l=x-w*.5f,r=x+w*.5f,b=y-d*.5f,f=y+d*.5f;
                if(bevel==0)Deck(joint,Mid,z-.5f*h,h,finish,(l,b),(r,b),(r,f),(l,f));
                else Deck(joint,Mid,z-.5f*h,h,finish,(l+bevel,b),(r-bevel,b),(r,b+bevel),
                    (r,f-bevel),(r-bevel,f),(l+bevel,f),(l,f-bevel),(l,b+bevel));
            }
            void Cap(byte detail,float z,float depth,float radius){
                // Tube's cross product assumes a non-vertical axis.
                var ring=new V[12];
                for(int i=0;i<ring.Length;i++){
                    float angle=(.5f+i)*2f*PI/ring.Length;
                    ring[i]=new V(Mid+radius*Cos(angle),-1.397f+radius*Sin(angle),z);
                }
                Plate(1,detail,V.UnitZ*depth,ring);
            }
            internal void FuelPack(){
                Box(1,Bulkhead,0,-1.095f,3.117f,1.282f,.218f,1.396f,.066f);
                Side(1,Mid,1.086f,Bulkhead,(-1.588f,2.717f),(-1.244f,2.503f),
                   (-1.062f,2.503f),(-1.062f,2.857f),(-1.588f,2.857f));
                Side(1,Mid,1.088f,Reservoir,(-1.658f,2.957f),(-1.572f,2.814f),(-1.184f,2.814f),
                   (-1.126f,2.953f),(-1.126f,3.971f),(-1.212f,4.081f),(-1.565f,4.081f),(-1.658f,3.978f));
                for(int s=-1;s<=1;s+=2){
                    float x=s*.391f;
                    Side(1,Mid+x,.106f,Strap,(-1.696f,2.944f),(-1.597f,2.776f),(-1.114f,2.776f),
                       (-1.076f,2.929f),(-1.076f,3.992f),(-1.196f,4.119f),(-1.581f,4.119f),(-1.696f,3.996f));
                    Box(1,Clasp,x,-1.711f,3.053f,.155f,.091f,.208f,.021f);
                }
                Cap(FillerFoot,4.074f,.065f,.201f);
                Cap(Filler,4.134f,.093f,.168f);
                // The tank covers the hips. The powered rear pair now mounts here.
                Box(1,Guard,0,GuardY,2.838f,1.194f,GuardDepth,.192f,.084f);
            }
            internal void Cockpit(){
                // The stock roof has subpixel fastener openings and a deck
                // lining. Return both liners around the cut-out so a grazing
                // ray hits painted steel before the dark side of the shaft.
                void Lining(float width,float back,float front,float z0,float z1,float height){
                    V Edge(float x,float y)=>new(Mid+x,y,z0+(z1-z0)*(y-back)/(front-back));
                    void Strip(float x0,float x1,float y0,float y1)=>
                        Plate(1,9,V.UnitZ*height,new[]{Edge(x0,y0),Edge(x1,y0),Edge(x1,y1),Edge(x0,y1)});
                    Strip(-width,-.416f,back,front);Strip(.416f,width,back,front);
                    Strip(-.416f,.416f,back,-.438f);Strip(-.416f,.416f,.45f,front);
                }
                Lining(.668f,-.65f,.665f,3.768f,3.603f,.010f);
                Lining(.517f,-.548f,.548f,3.767f,3.627f,.050f);
                // Sloping collar around an open well. Only the outer margins
                // replace the two broad plates used by the solid stock roof.
                void Lip(int joint,byte finish,float x,float y,float w,float d,float baseZ,float h,float corner){
                    float l=x-w*.5f,r=x+w*.5f,b=y-d*.5f,f=y+d*.5f;
                    V P(float u,float v)=>new V(u+Mid,v,baseZ-.128f*v);
                    Plate(joint,finish,h*V.UnitZ,new[]{P(l+corner,b),P(r-corner,b),P(r,b+corner),P(r,f-corner),
                        P(r-corner,f),P(l+corner,f),P(l,f-corner),P(l,b+corner)});
                }
                for(int s=-1;s<=1;s+=2){
                    Lip(1,Rim,s*.444f,.018f,.132f,1.079f,3.572f,.221f,.020f);
                    Box(1,Well,s*.416f,.01f,3.494f,.081f,.951f,.484f);
                }
                Lip(1,Rim,0,-.458f,.81f,.124f,3.572f,.221f,.02f);
                Lip(1,Rim,0,.492f,.81f,.13f,3.572f,.221f,.02f);
                Box(1,Well,0,.466f,3.461f,.832f,.081f,.381f);
                Box(1,Well,0,-.444f,3.512f,.832f,.094f,.571f);
                Box(1,Well,0,0,3.309f,.85f,.92f,.066f);
                Box(1,Seat,0,-.055f,3.368f,.519f,.473f,.09f,.05f);
                Side(1,Mid,.513f,Seat,(-.36f,3.355f),(-.184f,3.355f),
                    (-.20f,3.622f),(-.244f,3.67f),(-.351f,3.67f));
                Box(1,Seat,0,-.284f,3.677f,.344f,.15f,.084f,.036f);
                Side(1,Mid,.755f,Access.Console,(.164f,3.336f),(.433f,3.336f),
                    (.433f,3.60f),(.249f,3.60f),(.164f,3.46f));
                Box(1,Screen,0,.328f,3.605f,.281f,.088f,.018f);
                for(int s=-1;s<=1;s+=2){
                    Box(1,Button,s*.24f,.328f,3.605f,.091f,.075f,.018f);
                    Box(1,Seat,s*.317f,-.033f,3.454f,.099f,.328f,.179f,.014f);
                    V axis=Hinge+s*.35f*V.UnitX;
                    Tube(1,axis-.105f*V.UnitX,axis+.105f*V.UnitX,.072f,Pivot);
                    Box(1,Pivot,s*.35f,Hinge.Y+.032f,Hinge.Z-.083f,.19f,.163f,.171f,.014f);
                }
                var pivot=Hinge-Lift*V.UnitZ;
                Tube(Access.Lid,pivot-.25f*V.UnitX,pivot+.25f*V.UnitX,.074f,Pivot);
                Lip(Access.Lid,Backing,0,.001f,.711f,.748f,3.679f,.051f,.055f);
                for(int s=-1;s<=1;s+=2)
                    Box(Access.Lid,Backing,s*.187f,-.141f,3.652f,.074f,.078f,.105f);
                Tube(Access.Lid,new V(Mid-.217f,-.141f,3.608f),new V(Mid+.217f,-.141f,3.608f),.036f,Grip);
            }
        }
    }
}
