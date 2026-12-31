using System.Collections.Generic;
namespace Patriot.Walker {
    partial class Raster {
        // Lamp clipping reads the prefilter ink mask after the visible
        // pixels are resolved. Keep that mask identical to the factory's.
        readonly List<int> softenedCorners=new List<int>(128);
        void Stroke(int i,byte[] mask,int h,int v){
            if((RGBA[i]&65536)!=0&&InsideCladding(i,mask,h,v))softenedCorners.Add(i);
            else paint[i]=Livery.Ink;
        }
        void RestoreMask(){
            foreach(int i in softenedCorners)paint[i]=Livery.Ink;
            softenedCorners.Clear();
        }
        // The texture buffer is empty until the last ink pass. Reuse it
        // to mark visible plates during rasterization. Inside cladding,
        // Livery's paint split (2/27) does not describe a physical joint.
        // The same signed distance that shades the bead shades its toe.
        bool InsideCladding(int i,byte[] mask,int h,int v){
            if(mask[i]!=2 && mask[i]!=27)return false;
            bool SameMetal(int j)=>mask[j]==2||mask[j]==27;
            return SameMetal(i-1)&&SameMetal(i+1)&&SameMetal(i-Size)&&SameMetal(i+Size)&&
                (h==1||SameMetal(i-h)&&SameMetal(i+h)&&SameMetal(i-v)&&SameMetal(i+v));
        }
    }
}
