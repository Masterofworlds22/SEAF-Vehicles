using System;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            byte Shoulder(int group)=>(byte)((hand>0?RightArm:LeftArm)+group);
            static Board PodSaddle(DisplayMesh rig){
                // First and last ribs of the chamfered casing built by DisplayMesh.Pod.
                foreach(var section in rig.Sections){
                    if(section.Donor!=1||section.equipment!=Access.Kind.Shared||section.until-section.first<18)continue;
                    int i=section.first+2;
                    var a=rig.Vertices[i].P;var b=rig.Vertices[i+1].P;
                    var c=rig.Vertices[i+14].P;var d=rig.Vertices[i+15].P;
                    var forward=V.Normalize(a-b);
                    var outboard=V.Normalize(c-a);
                    var up=V.Normalize(V.Cross(forward,outboard));
                    if(up.Z<.90f||outboard.X>-.90f)break;
                    return new Board((a+b+c+d)/4+.074f*forward+.074f*outboard-.027f*up,outboard,forward,up);
                }
                throw new InvalidOperationException("Unexpected Patriot rocket casing");
            }
            // The Gatling receiver is shorter than the rocket pod. Its fixed shoulders
            // have room for a folded plate above the moving barrel cluster.
            void FrontGuard(Board seat,float w,float f){
                var fore=new Board(seat.P+(f-.003f)*Y+.074f*Z,seat.U,-Z+.413f*Y,V.Normalize(Y+.413f*Z));
                var corner=new Board(seat.P+(w-.049f)*seat.U, Y, Z-.375f*seat.U, V.Normalize(seat.U+.375f*Z));
                // Folded side return, then the trapezoid over the gun saddle.
                Slab(corner,Shoulder(1),0x595854,.085f,.022f,
                    (f-.20f,.048f),(f+.019f,.048f),(f+.246f,-.49f),(f+.159f,-.541f),(f-.17f,-.36f));
                var front=Slab(fore,Shoulder(2),0x74716au,.081f,.031f,
                    (-.251f,.066f),(-.183f,-.02f),(w-.056f,-.02f),(w+.063f,.107f),
                    (w+.156f,.480f),(w+.069f,.624f),(-.14f,.624f),(-.251f,.504f));
                Bolts(front,.065f,(-.129f,.121f),(w-.076f,.121f),(-.1f,.483f),(w+.002f,.483f));
                Stencil(front,ochre,(-.207f,.253f),(w+.056f,.253f),(w+.085f,.361f),(-.207f,.361f));
            }
            void Pauldron(Board seat,float inside,float f,bool gun){
                // Shorten the inner rear corner when a cassette is fitted.
                float b=gun?-.505f:service?-.469f:-.73f;
                if(!bolted){FormedShoulder(seat,inside,b,f,gun);return;}
                const float w=.384f;
                if(gun)FrontGuard(seat,w,f);
                float sink=gun?0f:0.051f;
                V outwards=seat.U, up=seat.N;
                var flank=new Board(seat.P+outwards*(w-.052f),seat.W,up-.375f*outwards,V.Normalize(outwards+.375f*up));
                var brace=new Board(seat.P+.212f*outwards,seat.W,up,outwards);
                Slab(brace,Shoulder(0),0x343536,.143f,.018f,(b+.125f,-.27f),(f-.126f,-.27f),(f-.126f,.029f),(b+.125f,.029f));
                var crown=Slab(seat.Shift(sink),Shoulder(0),0x79756d,(gun?.110f:0.085f)-sink,gun?.033f:.016f,
                    (-inside,b+(gun?.113f:service?.18f:0.302f)),(-inside+(gun?.099f:service?.038f:0.26f),b),(w-.084f,b),(w,b+.099f),(w,f-.043f),
                    (w-.045f,f),(-inside+(gun?.125f:0.038f),f),(-inside,f-(gun?.182f:0.151f)));
                Stencil(crown,ochre,(-inside+.071f,f-.210f),(w-.042f,f-.210f),(w-.042f,f-.104f),(-inside+(gun?.135f:.075f),f-.104f));
                Bolts(crown,.067f,(-inside+(gun||service?.118f:.212f),b+.157f),(w-.115f,b+.157f),(-inside+.118f,f-.321f),(w-.115f,f-.321f));
                var skirt=Slab(flank,Shoulder(1),0x615f5a,.086f,.031f,
                    (b+.055f,.063f),(f-.024f,.063f),(f-.024f,-.285f),(f-.221f,gun?-.454f:-.582f),
                    (b+.236f,gun?-.454f:-.582f),(b+.055f,gun?-.336f:-.452f));
                Stencil(skirt,ochre,(f-.212f,.022f),(f-.106f,.022f),(f-.106f,-.216f),(f-.212f,-.306f));
                Bolts(skirt,.063f,(b+.181f,-.069f),(f-.326f,-.069f),(b+.277f,gun?-.345f:-.456f),(f-.301f,gun?-.345f:-.456f));
            }
            void FormedShoulder(Board s,float inside,float b,float f,bool gun){
                // One folded shell per weapon. Pairs along every change of plane are
                // shared, so no plate edges meet end-to-end across a visible surface.
                byte part=Shoulder(0);
                const float w=.382f,corner=.456f,z1=.029f;
                float z=gun?.120f:.091f;
                V down=-s.N*(gun?.143f:.076f), inward=-s.U*.066f;
                V Xyz(float x,float y,float h)=>s.At(x,y,h);
                V crownEnd=Xyz(w,f-(gun?.043f:.062f),z);
                V crownStart=Xyz(w,b+.109f,z);
                V fore=Xyz(-inside+(gun?.121f:.038f),f,z);
                V outFore=Xyz(.315f,f,z);
                V rear=Xyz(.288f,b,z);
                V innerA=Xyz(-inside,b+(gun?.152f:service?.18f:.302f),z);
                V innerB=Xyz(-inside+(gun?.146f:service?.038f:.26f),b,z);
                V innerF=Xyz(-inside,f-(gun?.196f:.151f),z);
                Panel(part,0x747980u,down,innerA,innerB,rear,crownStart,crownEnd,outFore,fore,innerF);
                InnerRim(down,fore,innerF,innerA,innerB,rear,crownStart);
                V Bend(float y)=>Xyz(corner,y,z1);
                V backFold=Bend(b+.094f),frontFold=Bend(gun?f+.070f:f-.041f);
                Panel(part,0x919498u,-s.N*.046f-s.U*.040f,crownStart,backFold,frontFold,crownEnd);
                InnerRim(down,crownStart,backFold);
                V Side(float d,float y)=>Xyz(corner+d*.330f,y,z1-d);
                V lowTail=Side(gun?.378f:.476f,b+.094f);
                V lowBack=Side(gun?.474f:.611f,b+.248f);
                V lowFront=Side(gun?.474f:.611f,gun?f+.192f:f-.237f);
                V outer=gun?Side(.386f,f+.070f+.386f*.415f):Side(.285f,f-.041f);
                Panel(part,0x565b61u,inward,backFold,frontFold,outer,lowFront,lowBack,lowTail);
                InnerRim(inward,lowFront,lowBack,lowTail,backFold);
                // A recessed rib attaches the flared edge to the original casing.
                Slab(new Board(s.P+.213f*s.U,s.W,s.N,s.U),part,0x34383c,.178f,.013f,
                     (b+.191f,-.250f),(f-.154f,-.250f),(f-.154f,.036f),(b+.191f,.036f));
                if(gun){
                    V Inner(float d)=>Side(d,0)-s.U*(corner+d*.330f+.216f)+s.W*(f+.070f+d*.415f);
                    V g=Inner(0),h=Inner(.386f);
                    V lowOuter=Xyz(.463f,f+.070f+.474f*.415f,z1-.474f);
                    V lowInner=Xyz(-.113f,f+.070f+.474f*.415f,z1-.474f);
                    V returnDir=-.069f*s.W;
                    Panel(part,0x888d92u,-.041f*s.W-.046f*s.N,fore,outFore,frontFold,g);
                    Panel(part,0x8b9095u,-.04f*(s.W+s.N+s.U),outFore,crownEnd,frontFold);
                    Panel(part,0x63696eu,returnDir,g,frontFold,outer,lowOuter,lowInner,h);
                    Panel(part,0x4f5459u,-.037f*(s.W+s.U),outer,lowFront,lowOuter);
                    InnerRim(returnDir,fore,g,h,lowInner,lowOuter,lowFront);
                    // Wrap the paint over the outer corner, no cosmetic seam.
                    V Stripe(float d)=>Side(d,f+.070f+d*.415f);
                    V ext=.002f*(s.W+s.U);
                    V e0=Stripe(.141f)+ext,e1=Stripe(.257f)+ext;
                    Face(band,Inner(.141f)+ext,e0,e1,Inner(.257f)+ext);
                    Face(0xe1af29u,e0,Side(.141f,f-.205f)+ext,Side(.257f,f-.100f)+ext,e1);
                }else{
                    InnerRim(down,crownEnd,outFore,fore);
                    InnerRim(inward,crownEnd,frontFold,outer,lowFront);
                    V end=s.U*.0018f+s.N*.002f;
                    V At(float y)=>Xyz(w,y,z)+end;
                    const float a=.259f,c=.140f;
                    Face(band,Xyz(-inside+.065f,f-a,z)+end,At(f-a),At(f-c),Xyz(-inside+.065f,f-c,z)+end);
                    Face(0xffd759u,At(f-a),Bend(f-a)+end,Bend(f-c)+end,At(f-c));
                    Face(0xeab72bu,Bend(f-a)+end,Side(.371f,f-a)+end,Side(.235f,f-c)+end,Bend(f-c)+end);
                }
            }
        }
    }
}
