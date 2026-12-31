using System;
using static System.MathF;
using V=System.Numerics.Vector3;
namespace Patriot.Walker {
    internal sealed partial class DisplayMesh {
        sealed partial class Builder {
            static V[] Profile(V center,V across,V up,float halfW,float halfH,float bevel){
                V P(float x,float y)=>center+across*x+up*y;
                float w=halfW,h=halfH,a=w-bevel,b=h-bevel;
                return new[]{P(-a,-h),P(a,-h),P(w,-b),P(w,b),P(a,h),P(-a,h),P(-w,b),P(-w,-b)};
            }

            // The fixed saddle intersects the receiver on both sides of its
            // tangent plane. Only the cartridge box and its guide bars slide.
            internal void FeedPort(){
                const int box=Loader.Box;
                V X=V.UnitX,Y=V.UnitY,Z=V.UnitZ,at=new V(0,Loader.GunY,Loader.GunZ);
                void Cut(int bone,byte material,float a,float b,float halfY,float halfZ,float edge){
                    Plate(bone,material,(b-a)*X,Profile(at+X*a,Y,Z,halfY,halfZ,edge));
                }
                Cut(2,Loader.Receiver,1.664f,1.858f,.433f,.347f,.086f);
                Cut(2,Loader.Recessed,1.853f,1.876f,.347f,.251f,.049f);
                for(int k=-1;k<=1;k+=2){
                    V end=at+Z*(k*.139f);
                    Plate(box,Loader.Guide,.452f*X,Profile(end+1.46f*X,Y,Z,.204f,.046f,.018f));
                }
                Cut(box,Loader.Feed,1.867f,2.114f,.384f,.299f,.066f);
                Cut(box,Loader.Door,2.109f,2.162f,.303f,.203f,.048f);
                foreach(int sign in new[]{-1,1}){
                    V p=at+1.985f*X+sign*.204f*Y+.28f*Z;
                    Plate(box,Loader.Lock,.115f*Z,Profile(p,X,Y,.078f,.058f,.02f));
                }
                Plate(box,Loader.Pull,.087f*Z,Profile(at+1.985f*X+.364f*Z,X,Y,.061f,.265f,.028f));
            }

            // Keep the stock binding and weld map. Mark only the back of the
            // casing, with its fourteen recesses, to seat the new flush pack.
            internal void MarkRear(RigData data,int first){
                V c=Loader.Center(data),f=V.Normalize(data.Bind[27]);
                int n=0;
                for(int i=first;i<Vertices.Count;i++){
                    var v=Vertices[i];
                    if(V.Dot(c-v.P,f)<RocketBack-.002f)continue;
                    v.Aft=true;Vertices[i]=v;n++;
                }
                if(n!=9+14*17)throw new InvalidOperationException("Unexpected rocket breech");
            }
            // Hollow rear rim. The counter-clockwise profile is in the
            // right/up plane so the visible annular face points aft.
            void Mouth(byte mat,V[] outer,V[] inner,V depth){
                int start=Vertices.Count;
                for(int i=0;i<outer.Length;i++){
                    Point(3,outer[i],mat);Point(3,inner[i],mat);
                    Point(3,outer[i]+depth,mat);Point(3,inner[i]+depth,mat);
                    int a=start+4*i,b=start+4*((i+1)%outer.Length);
                    Triangle(a,b,b+1);Triangle(a,b+1,a+1);
                    Triangle(a,a+2,b+2);Triangle(a,b+2,b);
                    Triangle(a+1,b+1,b+3);Triangle(a+1,b+3,a+3);
                }
            }
            // Fixed 14-bore cassette. The shield opens on the outside of
            // the left weapon, taking its latch and exhaust caps with it.
            internal void MissileTray(RigData data){
                const int tray=Loader.Tray;
                V f=V.Normalize(data.Bind[27]),right=V.Normalize(V.Cross(f,V.UnitZ)),up=V.Cross(right,f);
                V c=Loader.Center(data),back=c-RocketBack*f;
                void End(int joint,byte material,float begin,float finish,float w,float h,float bevel){
                    Plate(joint,material,(finish-begin)*f,Profile(back+begin*f,right,up,w,h,bevel));
                }
                V pin=Loader.Pivot(back,right,f),rim=back+.128f*f;
                Mouth(Loader.Seat,Profile(rim,right,up,.309f,.501f,.09f),
                    Profile(rim,right,up,.242f,.417f,.059f),.091f*f);
                End(tray,Loader.Shell,.023f,.094f,.314f,.515f,.085f);
                End(tray,Loader.Bridge,.006f,.029f,.251f,.441f,.065f);
                End(tray,Loader.Inside,.089f,.102f,.246f,.425f,.061f);
                for(int i=0;i<14;i++){
                    V p=Loader.Port(data,i,c,f);
                    const int n=10;
                    var outside=new V[n];var inside=new V[n];
                    for(int k=0;k<n;k++){
                        V q=Cos(2*PI*k/n)*right+Sin(2*PI*k/n)*up;
                        outside[k]=p+.127f*f+.063f*q;inside[k]=p+.127f*f+.049f*q;
                    }
                    Mouth(Loader.Tube,outside,inside,.042f*f);
                    Disk(tray,p,-f,.054f,Loader.Cap);
                    Disk(tray,p+.104f*f,f,.051f,Loader.Seal);
                }
                // Fixed knuckles flank the central leaf. The pivot follows
                // the weapon's recoil and elevation without touching the tank.
                for(int sign=-1;sign<=1;sign+=2){
                    V at=pin+sign*.269f*up;
                    Plate(3,Loader.Hinge,.178f*up,Profile(at-.089f*up,right,f,.052f,.056f,.021f));
                    Plate(3,Loader.Hinge,.092f*right,Profile(at-.019f*right+.079f*f,f,up,.053f,.077f,.02f));
                }
                Plate(3,Loader.Pin,.757f*up,Profile(pin-.3785f*up,right,f,.031f,.031f,.014f));
                Plate(tray,Loader.Hinge,.32f*up,Profile(pin-.16f*up,right,f,.049f,.049f,.018f));
                Plate(tray,Loader.Hinge,.093f*right,Profile(pin-.057f*f,f,up,.029f,.138f,.016f));
                Plate(tray,Loader.Release,.073f*right,Profile(back+.272f*right+.054f*f,f,up,.049f,.151f,.022f));
                Plate(tray,Loader.Release,.077f*up,Profile(back+.493f*up+.053f*f,right,f,.15f,.048f,.022f));
            }
        }
    }
}
