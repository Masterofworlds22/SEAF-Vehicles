using System.Numerics;
using V=System.Numerics.Vector3;
namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            // Fit the stock FrontGuard and FormedShoulder folds by their
            // supporting planes. This leaves the bolts round and the side
            // wall proud of each original casting. Units match the local rig.
            void FitPauldrons(bool cannon){
                float inside=cannon?1.068f:1.009f,crest=cannon?1.784f:1.585f;
                float back=cannon?-.698f:-.685f,front=cannon?.404f:.318f;
                float roof=cannon?3.738f:3.794f;
                float sideDepth=cannon?.315f:.552f,frontDepth=cannon?.620f:.615f;
                if(bolted)Bolted51(cannon,inside,crest,back,front,roof,sideDepth,frontDepth);
                else Welded51(cannon,inside,crest,back,front,roof,sideDepth,frontDepth);
            }
            void Support51(float x,float y1,float y2,float z){
                Slab(new Board(P(x-.211f,0,z),Y,Z,X),Shoulder(0),0x34383c,.178f,.013f,
                    (y1+.186f,-.341f),(y2-.154f,-.341f),(y2-.154f,-.089f),(y1+.186f,-.089f));
            }
            void Welded51(bool gun,float inside,float crest,float b,float f,float top,float side,float depth){
                // Match PlateShoulders.FormedShoulder. 0.074 m knee, 0.091 m
                // crown bevel, 0.330 side rake, 0.415 forward rake.
                byte part=Shoulder(0);
                float corner=crest+.074f,face=f+.070f,bend=top-.091f;
                V down=-Z*.143f,inward=-X*.066f,fold=-Y*.069f;
                V Cap(float x,float y)=>P(x,y,top);
                V start=Cap(crest,b+.109f),end=Cap(crest,f-.043f);
                V fi=Cap(inside+.121f,f),fo=Cap(crest-.067f,f);
                V rb=Cap(crest-.094f,b);
                V ia=Cap(inside,b+.152f),ib=Cap(inside+.146f,b),it=Cap(inside,f-.196f);
                Panel(part,0x747980u,down,ia,ib,rb,start,end,fo,fi,it);
                InnerRim(down,fi,it,ia,ib,rb,start);
                V Side(float d,float y)=>P(corner+d*.330f,y,bend-d);
                V Outer(float d)=>Side(d,face+d*.415f);
                V Inner(float d)=>P(inside+.030f,face+d*.415f,bend-d);
                V aft=Side(0,b+.094f),turn=Outer(0);
                Panel(part,0x919498u,-Z*.046f-X*.040f,start,aft,turn,end);
                InnerRim(down,start,aft);
                V rear=Side(side-.092f,b+.094f),baseRear=Side(side,b+.244f);
                V toe=Outer(depth-(gun?.077f:.102f));
                V baseFore=Side(depth,face+depth*.415f-.108f);
                V ledge=Side(depth,gun?.376f:.352f);
                V clear=Side(side,gun?.254f:.175f);
                // Add the sloping side return just ahead of the door. Its
                // vertices are on the same plane as the main side plate.
                Panel(part,0x565b61u,inward,turn,toe,baseFore,ledge,clear,baseRear,rear,aft);
                InnerRim(inward,baseFore,ledge,clear,baseRear,rear,aft);
                Support51(corner,b,f,top);
                V g=Inner(0),h=Inner(depth-.090f);
                V tip=Outer(depth)-X*(gun?.095f:.128f);
                V foot=Inner(depth)+X*.100f;
                Panel(part,0x888d92u,-.041f*Y-.046f*Z,fi,fo,turn,g);
                Panel(part,0x8b9095u,-.040f*(X+Y+Z),fo,end,turn);
                Panel(part,0x63696eu,fold,g,turn,toe,tip,foot,h);
                Panel(part,0x4f5459u,-.037f*(X+Y),toe,baseFore,tip);
                InnerRim(fold,fi,g,h,foot,tip,baseFore);
                V ext=.002f*(X+Y);
                float hi=gun?.141f:.163f,lo=hi+.116f;
                var stripeA=Outer(hi)+ext;var stripeB=Outer(lo)+ext;
                Face(band,Inner(hi)+ext,stripeA,stripeB,Inner(lo)+ext);
                Face(0xe1af29u,stripeA,Side(hi,f-.203f)+ext,Side(lo,f-.098f)+ext,stripeB);
            }
            void Bolted51(bool gun,float inside,float crest,float b,float f,float top,float sideDepth,float frontDepth){
                float end=frontDepth+.046f,sideEnd=sideDepth+(gun?.031f:.074f);
                var crown=Slab(new Board(P(0,0,top-.110f),X,Y,Z),Shoulder(0),0x79756d,.110f,.033f,
                    (inside,b+.113f),(inside+.099f,b),(crest-.084f,b),(crest,b+.099f),(crest,f-.043f),
                    (crest-.045f,f),(inside+.125f,f),(inside,f-.182f));
                Stencil(crown,ochre,(inside+.071f,f-.210f),(crest-.042f,f-.210f),(crest-.042f,f-.104f),(inside+.135f,f-.104f));
                Bolts(crown,.066f,(inside+.135f,b+.151f),(crest-.112f,b+.151f),(inside+.138f,f-.314f),(crest-.112f,f-.314f));
                Support51(crest+.058f,b,f,top);
                var fore=new Board(P(0,f-.003f,top-.036f),X,-Z+.413f*Y,V.Normalize(Y+.413f*Z));
                var front=Slab(fore,Shoulder(2),0x74716a,.081f,.031f,
                    (inside+.008f,.066f),(inside+.073f,-.020f),(crest-.046f,-.020f),(crest+.054f,.107f),
                    (crest+.211f,end-.119f),(crest+.103f,end),(inside+.108f,end),(inside+.008f,end-.110f));
                Bolts(front,.065f,(inside+.145f,.122f),(crest-.076f,.122f),(inside+.15f,end-.140f),(crest+.043f,end-.140f));
                Stencil(front,ochre,(inside+.038f,.253f),(crest+.076f,.253f),(crest+.108f,.361f),(inside+.038f,.361f));
                // Chamfered dark backing between the raised skirt and front.
                var corner=new Board(P(crest-.049f,0,top-.110f),Y,-Z+.375f*X,V.Normalize(X+.375f*Z));
                Slab(corner,Shoulder(1),0x585954,.085f,.022f,(f-.190f,-.046f),(f+.012f,-.046f),
                    (f+.246f,end-.117f),(f+.160f,end-.050f),(f-.026f,end-.050f),(f-.140f,sideEnd-.036f));
                // The angular housing is hidden behind individual, sloped slabs.
                // Keep the cheek one bevel above the front return. Adjacent
                // strips on the two plates no longer fight for the same plane.
                var flank=new Board(P(crest-.023f,0,top-.110f),Y,-Z+.375f*X,V.Normalize(X+.375f*Z));
                float Edge(float d)=>f-.024f+.398f*(d+.063f);
                var skirt=Slab(flank,Shoulder(1),0x615f5a,.086f,.031f,
                    (b+.055f,-.063f),(Edge(-.063f),-.063f),(Edge(sideEnd-.086f),sideEnd-.086f),
                    (Edge(sideEnd)-.106f,sideEnd),(b+.236f,sideEnd),(b+.055f,sideEnd-.126f));
                float stripeTop=-.026f,stripeFoot=sideEnd-.050f;
                Stencil(skirt,ochre,(Edge(stripeTop)-.210f,stripeTop),(Edge(stripeTop)-.101f,stripeTop),
                    (Edge(stripeFoot)-.132f,stripeFoot),(Edge(stripeFoot)-.241f,stripeFoot));
                Bolts(skirt,.062f,(b+.182f,.066f),(f-.337f,.066f),(b+.277f,sideEnd-.112f),
                    (Edge(sideEnd-.112f)-.376f,sideEnd-.112f));
            }
        }
    }
}
