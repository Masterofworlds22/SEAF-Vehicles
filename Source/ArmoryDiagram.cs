using System;
using Patriot.Walker;
using UnityEngine;
using Matrix=System.Numerics.Matrix4x4;

namespace Patriot.Walker {
    internal sealed partial class Raster {
        // Only read from the private, finished schematic raster. Map workers
        // have their own scratch and never enter the inspect tab code.
        internal ExoSlot SchematicRegion(int index){
            byte id=parts[index];
            if(id==0)return ExoSlot.None;
            if(id is >=160 and <240)return id<200?ExoSlot.RightArm:ExoSlot.LeftArm;
            if(id is >=PlateLayout.First and <PlateLayout.End)return id switch{
                >=PlateLayout.LeftArm=>ExoSlot.LeftArm,
                >=PlateLayout.RightArm=>ExoSlot.RightArm,
                >=PlateLayout.LeftLeg=>ExoSlot.Legs,
                PlateLayout.Brow or PlateLayout.BrowRim or PlateLayout.Wing or PlateLayout.Rear=>ExoSlot.Roof,
                _=>ExoSlot.Core
            };
            if(id is >=5 and <=24 or >=31 and <=36)return ExoSlot.Legs;
            if(id==LeftBarrel||id is 3 or 4 or 26 or 28 or 29||id>=Loader.First&&id<RoofMount.First)
                return index%Size<Size/2?ExoSlot.RightArm:ExoSlot.LeftArm;
            if(id==27||id>=RoofMount.First||id==Access.Rim)return ExoSlot.Roof;
            return ExoSlot.Core;
        }
    }
}
namespace Patriot {
    // Both views use the same fitted equipment. Keep paint out of the
    // grayscale hit-test key so editing one color never rebuilds six layers.
    internal readonly record struct WorkshopFit(ArmWeapon right,ArmWeapon left,RoofKit roof,
        bool tank,bool service,SteelFinish finish,PlateKit plates,int factoryId) {
        internal static WorkshopFit Read(SealedTank suit)=>new(suit.Installed(0),suit.Installed(1),
            suit.Station,suit.Chemfuel,suit.rearm,Finishes.Visible(suit.steel,suit.seamless),SealedTank.Plates(suit.Vehicle),suit.factoryId);
        internal Stride Pose(RigData data,float yaw,float tilt){
            var pose=new Stride(data,0,0,yaw){Chemfuel=tank,Finish=finish,Plates=plates,FactoryId=factoryId};
            pose.Kits[0]=right;pose.Kits[1]=left;
            pose.SetSupply(service);
            pose.SetRoof(roof);
            pose.Tick(0,0,yaw,null,0,0);
            if(pose.RoofInstalled)pose.AimRoof(yaw-67,3,0);
            var pitch=Matrix.CreateRotationX(tilt*Mathf.Deg2Rad);
            for(int i=0;i<pose.Joints.Length;i++)pose.Joints[i]*=pitch;
            return pose;
        }
    }

    // A stationary engineering view. Keep its stance and zoom independent
    // of the current world pose, weapon tracking, damage effects and camera.
    internal sealed class ArmoryDiagram {
        const int Pixels=640;
        readonly Texture2D[] layers=new Texture2D[6];
        readonly Vector2[] centers=new Vector2[aims.Length];
        internal bool Ready=>hits!=null;
        ExoSlot[] hits;
        int width,height;
        WorkshopFit key;
        bool failed;
        internal void Release(){
            for(int i=1;i<layers.Length;i++){
                if(layers[i]!=null)UnityEngine.Object.Destroy(layers[i]);
                layers[i]=null;
            }
            hits=null;
            failed=false;
        }
        internal void Ensure(SealedTank tank){
            var appearance=WorkshopFit.Read(tank);
            if(failed||hits!=null&&appearance==key)return;
            Release();
            key=appearance;
            try{Bake();}
            catch(Exception e){
                Release();failed=true;
                Verse.Log.WarningOnce("[SEAF Vehicles] Using part selectors without the Patriot diagram. "+e,451401);
            }
        }
        void Bake(){
            var data=LiveDriver.Rig(Scene.Root);
            var paper=new Raster(LiveDriver.PainterFor(data),Pixels);
            paper.Draw(key.Pose(data,180,-21));
            int left=Pixels,right=-1,top=-1,bottom=Pixels;
            for(int k=0;k<paper.RGBA.Length;k++){
                if(paper.SchematicRegion(k)==ExoSlot.None)continue;
                int x=k%Pixels,y=k/Pixels;
                left=Math.Min(x,left);right=Math.Max(x,right);
                top=Math.Max(top,y);bottom=Math.Min(bottom,y);
            }
            if(right<=left||top<=bottom)throw new InvalidOperationException("Empty silhouette");
            // Symmetric framing leaves an empty socket its place in the diagram.
            int half=Math.Max(170,Math.Max(Pixels/2-left,right-Pixels/2)+4);
            width=2*half;height=top-bottom+9;left=Pixels/2-half;bottom-=4;
            if(left<0||bottom<0||left+width>Pixels||bottom+height>Pixels)
                throw new InvalidOperationException("Silhouette exceeds the diagram");
            hits=new ExoSlot[width*height];
            var totals=new int[layers.Length];
            for(int y=0;y<height;y++){
                int origin=(bottom+y)*Pixels+left;
                for(int x=0;x<width;x++){
                    var zone=paper.SchematicRegion(origin+x);
                    hits[(height-1-y)*width+x]=zone;
                    if(zone==ExoSlot.None)continue;
                    totals[(int)zone]++;
                }
            }
            LocateTips();
            uint[] surface=new uint[width*height];
            for(int group=1;group<layers.Length;group++){
                if(totals[group]==0)continue;
                Array.Clear(surface);
                for(int y=1;y<height-1;y++){
                    int origin=(bottom+y)*Pixels+left;
                    for(int x=1;x<width-1;x++){
                        int p=(height-1-y)*width+x;
                        var zone=hits[p];
                        if((int)zone!=group)continue;
                        uint color=paper.RGBA[origin+x];
                        uint light=((color&255)*2+((color>>8)&255)*3+((color>>16)&255))/6;
                        uint tone=light<19?32:92+light*3/5;
                        if(hits[p-1]!=zone||hits[p+1]!=zone||hits[p-width]!=zone||hits[p+width]!=zone)tone=255;
                        surface[y*width+x]=0xff000000u|tone*0x10101u;
                    }
                }
                var texture=layers[group]=new Texture2D(width,height,TextureFormat.RGBA32,true,false){
                    wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
                };
                texture.SetPixelData(surface,0,0);
                texture.Apply(true,true);
            }
        }
        internal Rect Fit(Rect area){
            if(hits==null)return area;
            float scale=Mathf.Min(area.width/width,area.height/height);
            return new Rect(area.center.x-width*scale*.5f,area.center.y-height*scale*.5f,width*scale,height*scale);
        }
        // Pick a real surface pixel nearest each leader tip, including the
        // mirrored weapon fits. The legs share a control but have two tips.
        static readonly Vector2[] aims={default,new(.36f,.37f),new(.89f,.29f),new(.10f,.45f),
            new(.66f,.14f),new(.26f,.84f),new(.74f,.84f)};
        internal bool OpenSocket(ExoSlot s)=>hits!=null&&
            (s==ExoSlot.LeftArm&&key.left==ArmWeapon.Empty||s==ExoSlot.RightArm&&key.right==ArmWeapon.Empty);
        void LocateTips(){
            Array.Copy(aims,centers,aims.Length);
            for(int i=1;i<centers.Length;i++){
                var part=i==6?ExoSlot.Legs:(ExoSlot)i;
                if(OpenSocket(part)){
                    centers[i]=new Vector2(i==(int)ExoSlot.LeftArm?.82f:.18f,.34f);
                    continue;
                }
                float ax=aims[i].x*width,ay=aims[i].y*height,best=float.MaxValue;
                for(int y=5;y<height-5;y++)for(int x=5;x<width-5;x++){
                    int p=y*width+x;
                    if(hits[p]!=part||hits[p-5]!=part||hits[p+5]!=part||
                       hits[p-5*width]!=part||hits[p+5*width]!=part)continue;
                    float d=(x-ax)*(x-ax)+(y-ay)*(y-ay);
                    if(d>=best)continue;
                    best=d;centers[i]=new Vector2((x+.5f)/width,(y+.5f)/height);
                }
            }
        }
        internal Vector2 Point(Rect image,ExoSlot slot,bool second=false){
            var p=centers[second?6:(int)slot];
            return new Vector2(image.x+p.x*image.width,image.y+p.y*image.height);
        }
        internal Rect Socket(Rect image,ExoSlot slot){
            var p=Point(image,slot);
            return new Rect(p.x-15,p.y-15,30,30);
        }
        internal ExoSlot Hit(Rect image,Vector2 cursor){
            if(hits==null||!image.Contains(cursor))return ExoSlot.None;
            if(OpenSocket(ExoSlot.RightArm)&&Socket(image,ExoSlot.RightArm).Contains(cursor))return ExoSlot.RightArm;
            if(OpenSocket(ExoSlot.LeftArm)&&Socket(image,ExoSlot.LeftArm).Contains(cursor))return ExoSlot.LeftArm;
            int x=Mathf.Clamp((int)((cursor.x-image.x)*width/image.width),0,width-1);
            int y=Mathf.Clamp((int)((cursor.y-image.y)*height/image.height),0,height-1);
            return hits[x+y*width];
        }
        internal void Draw(Rect image,ExoSlot active,ExoSlot hover){
            if(hits==null)return;
            var tint=GUI.color;
            for(int i=1;i<layers.Length;i++){
                if(layers[i]==null)continue;
                GUI.color=i==(int)active?new Color(1,.81f,.36f):
                    i==(int)hover?new Color(.88f,.97f,1):new Color(.54f,.72f,.83f);
                GUI.DrawTexture(image,layers[i]);
            }
            GUI.color=tint;
        }
    }
}
