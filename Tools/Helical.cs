#if AUTO
using System;
using static System.MathF;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
 internal sealed partial class PlateLayout {
   sealed partial class Builder {
      // Two separate cassettes. Slots and windows are painted as broad regions to
      // remain legible at the standard 280px raster. The stepped undercut clears
      // the 0.125 radius collars and the wider rear rim throughout the turn.
      void Feeds(ReferenceArm arm,int slot,Action<Part> end){
         const float cx=1.39f;
         byte group=(byte)(224+slot*12);
         for(int row=0;row<2;row++){
             float z=arm.Lip[row].Z;
             V C(float y)=>new(cx,y,z);
             V[] Loop(float y,float r)=>RoundAC(C(y),X,Z,r,16);
             V[] Box(float y)=>Edges(C(y),X,Z,.188f,.162f,.046f);
             void Block(float x,float h,float y0,float y1,float w,float r,float bevel,Enamel mat){
                 V[] Slice(float y)=>Edges(C(y)+x*X+h*Z,X,Z,w,r,bevel);
                 Casting(Slice(y0),Slice(y1),mat);
             }
             void Shell(float a,float b,float r,Enamel mat)=>Casting(Loop(a,r),Loop(b,r),mat);
             void Banding(float a,float b,float phi,float step,float inner,float outer,Enamel mat){
                 V Rad(float t)=>X*Sin(t)+Z*Cos(t);
                 V[] Cut(float y,float theta)=>new[]{C(y)+inner*Rad(theta-.19f),C(y)+outer*Rad(theta-.19f),
                    C(y)+outer*Rad(theta+.19f),C(y)+inner*Rad(theta+.19f)};
                 Casting(Cut(a,phi),Cut(b,phi+step),mat);
             }
             layer=(byte)(208+slot*8);
             var back=Box(-.658f);var front=Box(.276f);
             var socket=Edges(C(-.658f),X,Z,.158f,.144f,.068f);
             var deep=Edges(C(.246f),X,Z,.158f,.144f,.068f);
             for(int i=0;i<8;i++){
                 int j=(i+1)%8;
                 Face(i==3?ACRim:i==7?ACBase:ACCheek,back[i],back[j],front[j],front[i]);
                 Face(ACBase,back[i],socket[i],socket[j],back[j]);
                 Face(0x202227,socket[i],deep[i],deep[j],socket[j]);
             }
             Face(0x191b20,deep);
             Block(.277f,0,-.667f,-.578f,.089f,.136f,.024f,ACCollar);
             end(Part.PortSleeve);
             int id=group+row*5;
             layer=(byte)id;
             Block(0,-.13825f,-.633f,.217f,.062f,.002f,.001f,SteelBushing);
             end(Part.TopRunner+row);
             layer=(byte)(id+1);
             Block(0,-.131f,-.661f,.187f,.083f,.004f,.003f,ACCollar);
             Block(-.134f,-.021f,-.655f,.173f,.007f,.071f,.005f,ACCollar);
             Block(0,-.046f,.178f,.211f,.125f,.087f,.038f,Outer);
             end(Part.TopTray+row);
             layer=(byte)(id+2);
             // The keeper hooks under the rim, clear of the extraction path.
             Block(0,-.139f,-.667f,-.659f,.047f,.011f,.004f,ACCollar);
             Block(0,-.148f,-.786f,-.664f,.047f,.007f,.004f,Seal);
             end(Part.TopKeeper+row);
             layer=(byte)(id+3);
             Shell(-.692f,.151f,.110f,Outer);
             Shell(-.707f,-.612f,.124f,ACCollar);
             Shell(.094f,.174f,.125f,ACCollar);
             Shell(-.606f,-.569f,.113f,Seal);
             Shell(.042f,.081f,.113f,Seal);
             // Spiral ribs and a slotted brass witness strip. The marks describe
             // the contents, they do not count out all the hidden ammunition.
             for(int j=0;j<4;j++){
                 float a=j*PI/2+.56f;
                 for(int i=0;i<8;i++)Banding(-.565f+i*.075f,-.565f+(i+1)*.075f,a+i*.215f,.215f,.108f,.115f,ACCollar);
             }
             Shell(-.759f,-.670f,.139f,ACCollar);
             Shell(-.768f,-.754f,.111f,Outer);
             Shell(-.776f,-.766f,.078f,ACCollar);
             Block(0,0,-.798f,-.770f,.069f,.021f,.009f,SteelBushing);
             end(Part.TopRound+row*9);
             layer=(byte)(id+4);
             var brass=new Enamel(0xffde96,0xe5b257,0x985b22,0xd08a3a);
             for(int j=0;j<2;j++){
                 float a=.54f+j*1.02f;
                 Banding(-.534f,.012f,a,0,.106f,.119f,ACCollar);
                 for(int i=0;i<6;i++)Banding(-.518f+i*.088f,-.456f+i*.088f,a,.06f,.118f,.122f,brass);
             }
             end(Part.TopRound+row*9+1);
         }
      }
   }
 }
}
#endif
