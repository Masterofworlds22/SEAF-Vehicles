using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            const float dx=-.035f;
            Board Slope()=>new(new V(dx,0,3.987f),X,Y-.562f*Z,V.Normalize(Z+.562f*Y));
            void SplitBrow(){
                var baseplate=Slope() with {U=Across};
                Slab(baseplate,BrowRim,soft,.046f,.013f,(.014f,.711f),(.720f,.711f),(.720f,.761f),(.341f,1.045f),(.014f,1.045f));
                var f=Slab(baseplate.Shift(.042f),Brow,hand>0?0x817e74u:0x73716bu,.116f,.029f,
                    (.027f,.718f),(.701f,.718f),(.701f,.763f),(.338f,1.041f),(.027f,1.041f));
                Bolts(f,.062f,(.133f,.811f),(.512f,.805f),(.309f,.946f));
                Stencil(f,ochre,(.051f,.872f),(.159f,.872f),(.213f,1.008f),(.132f,1.008f));
            }
            void Chin(){
                var face=new Board(new V(dx,1.200f,0),X,Z,Y);
                // Clip-on frame around the original two vertical air channels.
                Slab(face,Grille,0x191b1e,.032f,.015f,(-.31f,2.513f),(.31f,2.513f),(.31f,2.954f),(-.31f,2.954f));
                for(int s=-1;s<=1;s+=2){
                    var edge=face with {U=s*X};
                    Slab(edge,Grille,bolted?0x625f59u:0x4f5459u,.087f,.012f,(.259f,2.483f),(.337f,2.483f),(.337f,2.913f),(.29f,2.965f),(.259f,2.965f));
                }
                for(int n=0;n<3;n++){
                    var bar=new Board(face.P+(.060f*Y)+(2.893f-.145f*n)*Z,X,.51f*Y-.86f*Z,.86f*Y+.51f*Z);
                    if(bolted){
                        Slab(bar,Grille,0x85827au,.041f,.013f,(-.288f,-.042f),(.288f,-.042f),(.288f,.04f),(-.288f,.04f));
                    }else{
                        Slab(bar,Grille,0x7c8086u,.054f,.016f,(-.284f,-.052f),(.284f,-.052f),(.235f,.049f),(-.235f,.049f));
                    }
                }
                // Upper face stays under the grille. A separate tapered plate rides the hips.
                Slab(face,Sill,bolted?0x68655eu:0x50545au,.094f,.017f,
                        (-.330f,2.527f),(.330f,2.527f),(.252f,2.458f),(-.252f,2.458f));
            }
            void Skirt(){
                var returnPlate=new Board(new V(dx,0,1.947f),X,Y,Z);
                Slab(returnPlate,Return,0x34363a,.116f,.024f,(-.18f,.315f),(.18f,.315f),(.18f,1.248f),(-.18f,1.248f));
                // Cab artwork sits 0.035 left of the hip pivot. Match it at rest.
                var drop=new Board(dx*X+1.233f*Y+2.373f*Z,X,-Z+.032f*Y,V.Normalize(Y+.032f*Z));
                if(bolted){
                    var skirt=Slab(drop,Apron,0x706c64,.066f,.030f,(-.264f,0),(.264f,0),(.252f,.801f),(.166f,1.005f),(-.166f,1.005f),(-.252f,.801f));
                    Bolts(skirt,.062f,(-.141f,.17f),(.141f,.17f));
                    Stencil(skirt,ochre,(-.168f,.760f),(.168f,.760f),(.135f,.862f),(-.135f,.862f));
                }else{
                    var skirt=Slab(drop,Apron,0x5b6065,.074f,.045f,(-.272f,0),(.272f,0),(.203f,.902f),(.126f,1.052f),(-.126f,1.052f),(-.203f,.902f));
                    Stencil(skirt,band,(-.162f,.753f),(.162f,.753f),(.11f,.864f),(-.11f,.864f));
                }
            }
            void Cheek(){
                // One continuous face. Sweep the rear corner up past the lamp and
                // leave the light in an open notch, without a separate side strip.
                var normal=V.Normalize(Across+.627f*Y);
                var plane=new Board(dx*X+1.086f*Across,Y-.627f*Across,Z,normal);
                if(bolted){
                    var front=Slab(plane,CheekPlate,hand>0?0x66635cu:0x706d67u,.116f,.030f,
                      (.816f,2.641f),(.623f,2.826f),(.642f,3.501f),(.702f,3.501f),
                      (.756f,3.148f),(1.177f,3.148f),(1.236f,3.067f),(1.236f,2.68f),
                      (1.106f,2.557f),(1.015f,2.557f));
                    Bolts(front,.064f,(.754f,3.021f),(1.103f,3.021f),(.754f,2.861f),(1.061f,2.686f));
                }else{
                    var front=Slab(plane,CheekPlate,0x575c61,.111f,.033f,
                      (.816f,2.641f),(.623f,2.821f),(.642f,3.520f),(.703f,3.520f),
                      (.755f,3.144f),(1.155f,3.144f),(1.239f,3.054f),(1.239f,2.68f),
                      (1.118f,2.548f),(1.016f,2.548f));
                    Stencil(front,0x383c40,(.795f,3.003f),(1.123f,3.003f),(1.123f,2.913f),(.866f,2.913f));
                }
            }
            void Collar(){
                // Keep the tab on the auxiliary side only. Start the perimeter at
                // the inner corner so the face fan leaves the aperture open.
                if(!bolted){
                    if(hand<0){
                        var cap=new Board(dx*X+3.740f*Z,X,Y,Z);
                        Slab(cap,Rear,0x71757bu,.085f,.011f,
                            (-.540f,-.596f),(-.540f,-.354f),(-.615f,-.354f),
                            (-.871f,-.440f),(-.871f,-.593f),(-.500f,-.965f),
                            (.457f,-.965f),(.571f,-.804f),(.571f,-.596f));
                    }
                    return;
                }
                var back=new Board(dx*X+3.779f*Z,Across,Y,Z);
                var deck=new Board(dx*X+3.7083f*Z,Across,Y-.1398f*Z,V.Normalize(Z+.1398f*Y));
                float end=hand>0?.307f:.088f,half=hand>0?0.786f:0.739f;
                var rail=Slab(back,Rear,hand>0?0x76746eu:0x706e68u,.076f,.023f,
                    (.018f,-.962f),(.510f,-.962f),(.571f,-.816f),(.571f,-.621f),(.512f,-.570f),(.018f,-.570f));
                Bolts(rail,.063f,(.141f,-.765f),(.439f,-.765f));
                var wing=Slab(deck,Wing,hand<0?0x78776fu:0x716e67u,.082f,.026f,
                    (.532f,end),(half,end),(half,end+.022f),(0.67f,.70f),(.533f,.70f));
                Bolts(wing,.052f,(hand>0?.662f:.626f,end+.105f),(.608f,.570f));
                if(hand<0){
                    var rim=Slab(deck,Wing,0x706e68u,.039f,.014f,
                        (.54f,-.585f),(.871f,-.585f),(.871f,-.44f),(.589f,-.349f),(.54f,-.349f));
                    Bolts(rim,.054f,(.670f,-.465f));
                }
            }
            // Only the brow and its two short returns form a single cap. The
            // different lengths follow the two mount footprints on the roof.
            void FrontCap(){
                const float slot=.530f;
                V down=-.116f*Z;
                for(int sign=-1;sign<=1;sign+=2){
                    float start=sign>0?.307f:.088f;
                    var course = new (float y,float w,float height)[]{
                        (start,sign>0?.669f:.645f,3.797f-.1398f*start),
                        (start+.056f,.698f,3.789f-.1398f*start),
                        (.555f,.670f,3.723f),(.697f,.672f,3.713f),
                        (.778f,.688f,3.719f),(1.099f,.348f,3.538f)
                    };
                    for(int i=1;i<course.Length;i++){
                        var a=course[i-1];var b=course[i];
                        bool wing=i<=3,front=i==5;
                        uint color=front?0x65696du:i==4?0x888c91u:0x747980u;
                        V At((float y,float w,float height) p,float d)=>new V(dx+sign*d,p.y,p.height);
                        float w0=wing?slot:0;
                        V p0=At(a,w0),p1=At(a,a.w),q1=At(b,b.w),q0=At(b,w0);
                        Panel(Brow,color,down,p0,p1,q1,q0);
                        InnerRim(down,p1,q1);
                        if(wing)InnerRim(down,p0,q0);
                        if(i==1)InnerRim(down,p0,p1);
                        if(i==4)InnerRim(down,p0,At(a,slot));
                        if(front)InnerRim(down,q0,q1);
                        const float ed=.028f;
                        Face(front?0x75797eu:0x969a9du,p1+.001f*Z,q1+.001f*Z,At(b,b.w-ed)+.001f*Z,At(a,a.w-ed)+.001f*Z);
                        if(wing)Face(0x575b60u,p0+.001f*Z,At(a,w0+.017f)+.001f*Z,At(b,w0+.017f)+.001f*Z,q0+.001f*Z);
                        if(front){
                            V Paint(float d,float t)=>V.Lerp(At(a,d),At(b,d),t)+.003f*Z;
                            Face(band,Paint(.424f,.186f),Paint(.560f,.186f),Paint(.325f,.822f),Paint(.189f,.822f));
                        }
                    }
                }
            }
        }
    }
}
