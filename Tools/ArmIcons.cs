using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Numerics;

namespace Patriot.Walker {
    internal sealed partial class Raster {
        // Render the same triangles, outlines and materials as the live arm.
        // Suppress the chassis at source so the icon is a complete silhouette.
        internal void EquipmentIcon(Stride pose,string path,int side=0){
            int slot=1+side*2;
            Array.Fill(depth,Far);
            Array.Clear(RGBA);Array.Clear(paint);Array.Clear(parts);
            float xmin=Size,xmax=0,ymin=Size,ymax=0;
            PrepareSurfaces(pose);
            ProjectPlates(slot,pose,ref xmin,ref xmax,ref ymin,ref ymax);
            int margin=2*outline+3;
            if(xmin<margin||ymin<margin||xmax>=Size-margin||ymax>=Size-margin||DrawPlates(slot,pose,default)==0)
                throw new InvalidDataException("Weapon exceeds the icon canvas.");
            // The map pass draws an antenna using the last two projected
            // vertices. An isolated mount has none. Bury it behind the buffer.
            points[^1]=points[^2]=new Point{X=4,Y=4,D=Far-1};
            Ink((int)xmin-margin,(int)xmax+margin,(int)ymin-margin,(int)ymax+margin);
            SaveIcon(path,xmin,xmax,ymin,ymax);
        }
        internal void HullIcon(Stride pose,string path){
            Draw(pose);
            int xmin=Size,xmax=-1,ymin=Size,ymax=-1;
            for(int i=0;i<RGBA.Length;i++)if(RGBA[i]>>24!=0){
                int x=i%Size,y=i/Size;
                xmin=Math.Min(xmin,x);xmax=Math.Max(xmax,x);
                ymin=Math.Min(ymin,y);ymax=Math.Max(ymax,y);
            }
            if(xmax<=xmin||ymax<=ymin||BorderPixels>0)throw new InvalidDataException("Clipped factory icon.");
            SaveIcon(path,xmin,xmax,ymin,ymax);
        }
        void SaveIcon(string path,float xmin,float xmax,float ymin,float ymax){
            // Square texels, transparent background and a fixed 4x4 sample grid.
            const int size=160;
            using var image=new Bitmap(size,size,PixelFormat.Format32bppArgb);
            float unit=(MathF.Max(xmax-xmin,ymax-ymin)+2*outline+3)/(size-4);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                int n=0,r=0,g=0,b=0;
                for(int sy=0;sy<4;sy++)for(int sx=0;sx<4;sx++){
                    int u=(int)MathF.Round((xmin+xmax)*.5f+(x-size/2+(sx+.5f)/4)*unit);
                    int v=(int)MathF.Round((ymin+ymax)*.5f-(y-size/2+(sy+.5f)/4)*unit);
                    if(u<0||v<0||u>=Size||v>=Size)continue;
                    uint pixel=RGBA[v*Size+u];
                    if(pixel>>24==0)continue;
                    n++;r+=(int)(pixel&255);g+=(int)((pixel>>8)&255);b+=(int)((pixel>>16)&255);
                }
                if(n>0)image.SetPixel(x,y,Color.FromArgb((n*255+8)/16,r/n,g/n,b/n));
            }
            image.Save(path,ImageFormat.Png);
        }
    }

    static class ArmIcons {
        static void Main(string[] args){
            var rig=new RigData(args[0],false);
            var raster=new Raster(rig,1120);
            foreach(var kind in new[]{ArmWeapon.Autocannon,ArmWeapon.AntiTank,ArmWeapon.GatlingLaser}){
                const float yaw=102;
                var pose=new Stride(rig,0,0,yaw);
                pose.Kits[0]=kind;pose.Kits[1]=ArmWeapon.Empty;
                pose.SetSupply(true,0);
                pose.Arms[0].frame=new ArmFrame(0,0,0,6,0,0,0,0,0,0,0);
                pose.Tick(0,0,yaw,null,0,0);
                var tilt=Matrix4x4.CreateRotationX(-28*MathF.PI/180);
                for(int i=0;i<pose.Joints.Length;i++)pose.Joints[i]*=tilt;
                raster.EquipmentIcon(pose,Path.Combine(args[1],kind+".png"));
            }
            foreach(int id in new[]{49,51,55}){
                var pose=new Stride(rig,0,0,180){FactoryId=id,Paint=Exosuits.Finish(id)};
                for(int i=0;i<2;i++)pose.Kits[i]=Exosuits.Arm(id,i);
                pose.Tick(0,0,180,null,0,0);
                raster.HullIcon(pose,Path.Combine(args[1],"EXO"+id+".png"));
                if(id==49)continue;
                for(int side=0;side<2;side++){
                    var kind=Exosuits.Arm(id,side);
                    float yaw=kind==ArmWeapon.Shield?180:side==1?258:102;
                    pose=new Stride(rig,0,0,yaw){FactoryId=id,Paint=Exosuits.Finish(id)};
                    pose.Kits[side]=kind;pose.Kits[1-side]=ArmWeapon.Empty;
                    pose.Tick(0,0,yaw,null,0,0);
                    var tilt=Matrix4x4.CreateRotationX(-22*MathF.PI/180);
                    for(int i=0;i<pose.Joints.Length;i++)pose.Joints[i]*=tilt;
                    raster.EquipmentIcon(pose,Path.Combine(args[1],kind+".png"),side);
                }
            }
        }
    }
}
