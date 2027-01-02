using static System.MathF;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class ArmModel {
        // Resolve only the original sand and navy casting materials. The
        // shoulder and the shield share edge groups with unpainted fittings.
        internal static int FactoryTone(uint c)=>c switch {
            0xff9eadb7 or 0xff907f68=>124,
            0xff85929b or 0xff786750=>103,
            0xff636f79 or 0xff5d503d=>81,
            0xff464c50 or 0xff3e3326=>58,
            0xff73604c=>92,0xff594b3b=>71,0xff47392f=>55,0xff372e26=>45,
            _=>0
        };
    }
    internal sealed partial class ArmRig {
        static bool ShieldSkull(float x,float y){
            float u=Abs(x);
            if((u-.077f)*(u-.077f)+(y+.005f)*(y+.005f)<.00205f||u<.019f&&y>.054f&&y<.10f)return false;
            return x*x+(y+.04f)*(y+.04f)<.0268f&&y<.078f||u<.101f&&y>=.07f&&y<.158f;
        }
        uint FactoryMark(int part,int tag,V p,uint color){
            const uint band=0xff31c6f5,vent=0xff22201e;
            int id=model.factoryIndex;
            if(id is 0 or 1){
                // Keep brass, fuel and locking marks independent of trim.
                if(factoryPlated&&id==1&&part==1&&tag==1&&color==0xff282422u)return 0xff636f79u;
                if(!factoryPlated&&tag==1&&ArmModel.FactoryTone(color)!=0&&Abs(p.Y+(id==0?.438f:.433f))<.069f)return band;
                return color;
            }
            float x=p.X,y=p.Y,z=p.Z;
            if(tag==1&&part==(id%2==0?2:1)){
                float d=y-(id==2?.048f:.145f);
                if(Abs(d)<.067f&&z>3.072f)color=band;
                if(x>(id==2?1.68f:1.57f)&&z>3.162f&&z<3.363f){
                    float groove=y+.302f+.25f*(z-3.275f);
                    if(Abs(groove)<.032f||Abs(groove-.134f)<.032f)return vent;
                }
            }
            if(id==3&&part==5){
                float a=Abs(x-1.435f);
                if(tag==8&&y>1.336f){
                    if(ShieldSkull(a*.82f,(2.367f-z)*.82f))return 0xffd4e0e6;
                    return a>.272f&&a<.348f&&Abs(z-2.387f)<.173f?band:0xff393029;
                }
                if(tag==7&&y>1.146f){
                    float flank=z-2.384f-.56f*(a-.65f);
                    if(z<1.11f)return 0xff372e26;
                    if(Abs(flank)<.072f||Abs(flank+.205f)<.034f)return band;
                }
                if(tag==9){
                    if(y<1.512f)return 0xff47392f;
                    return Abs(z-2.445f)<1.207f?0xff73604cu:0xff594b3bu;
                }
                if(tag==10&&z>1.414f&&z<1.533f)return band;
            }
            // Amber is also used for live rounds, fuel bands and the pilot
            // light. Only the barrel bands and the drum ring follow the trim.
            if((id,part,tag) is (2,3,4) or (3,5,6)){
                if(color is 0xff58c3ff or 0xff319eed or 0xff1f77d0 or 0xff245399
                    or 0xff4bd6ff or 0xff2fc5fa or 0xff1eade3 or 0xff127ab1)return band;
            }
            return color;
        }
    }
}
