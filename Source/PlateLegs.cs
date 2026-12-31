using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            byte LegPart(int group)=>(byte)((hand<0?LeftLeg:RightLeg)+group);
            void Knee(){
                var point=.866f*Across;
                var front=new Board(point+.887f*Y+1.998f*Z,Across,.586f*Y-.810f*Z,.810f*Y+.586f*Z);
                var step=new Board(point+.887f*Y+1.998f*Z,Across,-.895f*Y+.446f*Z,.446f*Y+.895f*Z);
                var wing=new Board(1.183f*Across,Y,Z,Across);
                var sidewall=new Board(1.146f*Across,Y,Z,Across);
                if(bolted){
                    var thigh=Slab(sidewall,LegPart(4),0x605e59,.056f,.027f,(-.566f,2.064f),(-.474f,2.202f),(.447f,1.885f),(.447f,1.651f),(.271f,1.637f));
                    Bolts(thigh,.065f,(-.384f,2.063f),(.288f,1.789f));
                    var side=Slab(wing,LegPart(0),0x625f5b,.059f,.035f,(.533f,2.065f),(.921f,1.891f),(1.079f,1.678f),(.908f,1.407f),(.533f,1.599f));
                    Bolts(side,.070f,(.665f,1.87f),(.852f,1.616f));
                    var top=Slab(step,LegPart(1),0x79766f,.058f,.025f,(-.298f,-.063f),(.298f,-.063f),(.298f,.37f),(-.298f,.37f));
                    Bolts(top,.062f,(-.183f,.235f),(.183f,.235f));
                    var guard=Slab(front,LegPart(2),hand<0?0x696763u:0x74706bu,.112f,.029f,(-.349f,-.054f),(.349f,-.054f),(.349f,.346f),(.271f,.433f),(-.271f,.433f),(-.349f,.346f));
                    Stencil(guard,ochre,(-.122f,.064f),(.122f,.064f),(.122f,.229f),(-.122f,.229f));
                    if(hand<0){
                        Stencil(guard.Shift(.001f),0x696763,(-.011f,.160f),(.067f,.141f),(.122f,.129f),(.122f,.167f));
                        Stencil(guard.Shift(.001f),0x696763,(-.133f,.097f),(-.079f,.046f),(-.054f,.046f),(-.100f,.097f));
                    }
                    Bolts(guard,.068f,(-.241f,.057f),(.241f,.057f),(-.221f,.301f),(.221f,.301f));
                }else{
                    Slab(sidewall,LegPart(0),0x555960,.060f,.04f,(-.620f,2.052f),(-.516f,2.23f),(.418f,1.95f),(.437f,1.587f),(.218f,1.614f));
                    Slab(wing,LegPart(0),0x555960,.085f,.043f,(.239f,2.072f),(.445f,2.116f),(.918f,1.941f),(1.102f,1.669f),(.909f,1.285f),(.496f,1.492f),(.239f,1.704f));
                    Slab(step,LegPart(1),0x72767b,.060f,.031f,(-.310f,-.086f),(.310f,-.086f),(.310f,.32f),(.234f,.438f),(-.234f,.438f),(-.310f,.32f));
                    var guard=Slab(front,LegPart(1),0x5e6268,.114f,.049f,(-.349f,-.064f),(.349f,-.064f),(.349f,.292f),(.26f,.529f),(-.26f,.529f),(-.349f,.292f));
                    Stencil(guard,band,(-.28f,.042f),(.28f,.042f),(.240f,.183f),(-.235f,.183f));
                }
            }
            void Shin(){
                var calf=new Board(.866f*Across-.47f*Y,Across,Z,-Y);
                if(bolted){
                    var rear=Slab(calf,LegPart(5),0x655f59,.069f,.025f,(-.295f,1.089f),(.295f,1.089f),(.295f,1.403f),(-.295f,1.403f));
                    Bolts(rear,.067f,(-.163f,1.251f),(.163f,1.251f));
                }else{
                    Slab(calf,LegPart(5),0x55595e,.088f,.035f,(-.24f,1.065f),(.24f,1.065f),(.329f,1.174f),(.329f,1.44f),(-.329f,1.44f),(-.329f,1.174f));
                }
                var plane=new Board(.866f*Across+.364f*Y,Across,Z-.100f*Y,V.Normalize(Y+.100f*Z));
                if(bolted){
                    var f=Slab(plane,LegPart(3),0x5b5b59,.088f,.023f,(-.228f,1.027f),(.228f,1.027f),(.228f,.487f),(-.228f,.487f));
                    Bolts(f,.062f,(0,.896f),(0,.615f));
                }else{
                    Slab(plane,LegPart(3),0x575a60,.105f,.039f,(-.276f,1.084f),(.276f,1.084f),(.215f,.435f),(.144f,.368f),(-.144f,.368f),(-.215f,.435f));
                }
            }
        }
    }
}
