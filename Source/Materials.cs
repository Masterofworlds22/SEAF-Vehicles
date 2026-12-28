using System;
using RimWorld;
using Verse;
using UnityEngine;

namespace Patriot {
    static partial class Scene {
        static Material cast,soft,contact;
        static Material Shade(float alpha)
        {
            var tex=new Texture2D(64,64,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
            var data=new Color[64*64];
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                float u=(x-31.5f)/31.5f,v=(y-31.5f)/31.5f;
                float z=Mathf.Clamp01(1-u*u-v*v);
                data[y*64+x]=new Color(.025f,.02f,.025f,z*z*alpha);
            }
            tex.SetPixels(data);tex.Apply(true,true);
            return new Material(ShaderDatabase.Transparent){mainTexture=tex,color=Color.white,renderQueue=2951};
        }
        static void Quad(Material mat,Vector3 p,float width,float height)
        {
            Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(p,Quaternion.identity,new Vector3(width,1,height)),mat,0);
        }
        static Material Surface(Texture2D tex,Color color,int queue)
        {
            return new Material(ShaderDatabase.Transparent){mainTexture=tex,color=color,renderQueue=queue};
        }
        static Material CastShadow()
        {
            // A ground decal avoids the native rectangular building shadow shading its own chassis.
            const int n=128;
            var t=new Texture2D(n,n,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
            var data=new Color[n*n];
            for(int j=0;j<n;j++)for(int i=0;i<n;i++){
                float u=Math.Abs((2*i+1f)/n-1f),v=(j+.5f)/n;
                float a=Mathf.Clamp01(Mathf.Min((.95f-u)*32f,Mathf.Min((.98f-v)*26f,(v-.028f)*19f)));
                a*=Mathf.Clamp01((1.01f-v-.12f*Mathf.Max(u-.58f,0))*21f);
                data[j*n+i]=new Color(.06f,.045f,.046f,a*(.27f-.19f*v));
            }
            t.SetPixels(data);t.Apply(true,true);
            return Surface(t,Color.white,2950);
        }
        static void Segment(Vector3 start,Vector3 end,Material mat,float width)
        {
            var d=end-start;
            var rot=Quaternion.Euler(0,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,0);
            Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS((start+end)*.5f,rot,new Vector3(width,1,d.magnitude)),mat,0);
        }
    }
}
