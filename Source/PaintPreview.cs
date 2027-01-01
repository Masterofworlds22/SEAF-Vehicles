using System;
using Patriot.Walker;
using UnityEngine;
using Verse;

namespace Patriot {
    // Private preview scratch. Dragging a slider must not change the world,
    // invalidate the shared fleet cache or require simulation ticks.
    internal sealed class PaintPreview {
        const int Size=512;
        Raster paper;
        Stride pose;
        Texture2D image;
        WorkshopFit fit;
        int view;
        Rect crop;
        bool failed;
        internal void Release(){
            if(image!=null)UnityEngine.Object.Destroy(image);
            image=null;paper=null;pose=null;failed=false;
        }
        internal bool Draw(SealedTank suit,PaintScheme draft,int angle,Rect box){
            if(failed)return false;
            if(Event.current.type!=EventType.Repaint)return true;
            try{
                var current=WorkshopFit.Read(suit);
                if(pose==null||fit!=current||view!=angle){
                    var data=LiveDriver.Rig(Scene.Root);
                    paper??=new Raster(LiveDriver.PainterFor(data),Size);
                    pose=current.Pose(data,180+45*angle,-12);
                    fit=current;view=angle;
                    Update(draft,true);
                }else if(pose.Paint!=draft)Update(draft,false);
                float scale=Mathf.Min(box.width/crop.width,box.height/crop.height);
                float w=crop.width*scale,h=crop.height*scale;
                GUI.DrawTextureWithTexCoords(new Rect(box.center.x-w/2,box.center.y-h/2,w,h),image,crop,true);
                return true;
            }catch(Exception e){
                Release();failed=true;
                Log.WarningOnce("[SEAF Vehicles] Patriot paint preview unavailable. "+e,451402);
                return false;
            }
        }
        void Update(PaintScheme draft,bool reframe){
            pose.Paint=draft;
            paper.Draw(pose);
            if(reframe){
                int x0=Size,x1=-1,y0=Size,y1=-1;
                for(int i=0;i<paper.RGBA.Length;i++){
                    if(paper.RGBA[i]>>24==0)continue;
                    int x=i%Size,y=i/Size;
                    x0=Math.Min(x0,x);x1=Math.Max(x1,x);
                    y0=Math.Min(y0,y);y1=Math.Max(y1,y);
                }
                if(x0>=x1||y0>=y1)throw new InvalidOperationException("Empty paint preview.");
                crop=new Rect((x0-2f)/Size,(y0-2f)/Size,(x1-x0+5f)/Size,(y1-y0+5f)/Size);
            }
            if(image==null)image=new Texture2D(Size,Size,TextureFormat.RGBA32,true,false){
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
            };
            image.SetPixelData(paper.RGBA,0,0);
            image.Apply(true,false);
        }
    }
}
