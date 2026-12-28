using UnityEngine;
using Verse;

namespace Patriot {
    // A common hazard mark in both backends. CE replaces the stock warhead
    // icon with ammunition, which makes the button look like a reload order.
    [StaticConstructorOnStartup]
    static class HellbombIcon {
        internal static readonly Texture2D Texture;
        static HellbombIcon(){
            const int n=128;
            Texture=new Texture2D(n,n,TextureFormat.RGBA32,true){
                name="Patriot_Hellbomb",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear
            };
            var pixels=new Color32[n*n];
            Color32 ink=new(22,19,16,255),yellow=new(255,186,34,255);
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                float dx=x-63.5f,dy=y-63.5f,r=Mathf.Sqrt(dx*dx+dy*dy);
                if(r>54)continue;
                bool blade=r>=14&&r<40&&Mathf.Sin(3*Mathf.Atan2(dy,dx))>=0;
                pixels[x+y*n]=r>=50||r<9||blade?ink:yellow;
            }
            Texture.SetPixels32(pixels);
            Texture.Apply(true,true);
        }
    }
}
