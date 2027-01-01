using System;
using System.Numerics;
using static System.MathF;

namespace Patriot.Walker
{
    // Orthographic Z buffer. Worker scratch is private. The mesh is immutable.
    // The model may assume arbitrary azimuths and arm angles without an angle atlas.
    internal sealed partial class Raster
    {
        public const float Width=7.8f,Ground=2.54f;
        public readonly int Size;
        public readonly uint[] RGBA,Upload;
        uint[] reduced;
        public static int UploadSide(int size)=>size==280?140:size;
        readonly DisplayMesh rig;
        readonly SteelLayout layout;
        readonly float[] depth;
        readonly uint[] paint;
        readonly Point[] points;
        Point[] reflected;
        const byte LeftBarrel=253;
        readonly float scale;
        readonly int outline;
        readonly int[] brush;
        readonly byte[] parts,continuous;
        public int LastTriangles,BorderPixels;
        // Reverse the projection on the world quad so an unusually wide
        // pose has exactly the same size, foot positions and muzzle locations.
        public float QuadWidth,OffsetX,OffsetY;
        public int Reframes;
        const float Far=-100;
        struct Point {
            public float X,Y,D;
            public Vector3 Local;
            public int Joint;
            public byte Detail;
        }
        static readonly Vector3 view=new Vector3(0,-Stride.Rise,Stride.Depth);
        public Raster(RigData data,int size):this(new DisplayMesh(data),size){}
        public Raster(Raster other,int size):this(other.rig,size){}
        Raster(DisplayMesh mesh,int size){
            rig=mesh;layout=SteelLayout.For(mesh);Size=size;scale=size/Width;
            outline=Math.Max(2,(int)MathF.Round(size*.0078f));
            // Fill the octagon between the original axis and diagonal taps.
            // Half-widths at the two game sizes are 2,1,0 and 4,3,3,3,0.
            int k=outline,a=k*3/4;
            brush=new int[2*k+1];
            for(int y=0;y<=k;y++)
                brush[k+y]=brush[k-y]=y<=a?k-(y*(k-a)+a-1)/a:(k-y)*a/(k-a);
            RGBA=new uint[size*size];
            Upload=size==280?new uint[140*140]:RGBA;
            paint=new uint[size*size];parts=new byte[size*size];continuous=new byte[size*size];depth=new float[size*size];points=new Point[rig.Vertices.Length];
        }
        // Still images and the flight renderer consume a single flat image.
        // On the map the lenses are composited after the map lighting pass.
        public void Draw(Stride pose)=>DrawCore(pose,false);
        internal void DrawForMap(Stride pose)=>DrawCore(pose,true);
        void DrawCore(Stride pose,bool separateLamps){
            if(Headlights!=null)Headlights.visible=false;
            if(TailLights!=null)TailLights.visible=false;
            Array.Fill(depth,Far);Array.Clear(RGBA);Array.Clear(paint);Array.Clear(parts);
            int passes=pose.Kits[0]==ArmWeapon.Rockets||pose.Kits[1]==ArmWeapon.Gun?2:1;
            if(passes==2)reflected??=new Point[points.Length];
            var source=rig.Vertices;
            float xMin=Size,xMax=0,yMin=Size,yMax=0;
            for(int mirror=0;mirror<passes;mirror++)
            foreach(ref readonly var section in rig.Sections.AsSpan()){
                bool cap=section.Cap(pose,mirror);
                if(!section.Show(pose,mirror,out int side)&&!cap)continue;
                var p=mirror==0?points:reflected;
                for(int j=section.first;j<section.until;j++){
                    ref var v=ref source[j];
                    // Local paint and weld coordinates stay on the donor.
                    // Only the articulated projection is reflected.
                    int joint=v.Joint==Access.Lid&&!pose.Chemfuel?1:v.Joint;
                    var local=v.P;
                    if(mirror!=0){
                        if(joint==1)local.X=-local.X;
                        joint=joint switch{
                            2 or 3=>2+side,25=>Stride.Spindle(side),
                            Loader.Box or Loader.Tray=>Loader.Box+side,_=>joint
                        };
                    }
                    var a=Vector3.Transform(local,pose.Joints[joint]);
                    if(v.Aft&&pose.Supply.installed)a+=pose.Rays[side]*Loader.Recess;
                    ref var b=ref p[j];
                    b.X=.5f*Size+scale*a.X-.5f;
                    b.Y=(Ground+Stride.Depth*a.Y+Stride.Rise*(a.Z-Stride.Floor))*scale-.5f;
                    xMin=Min(xMin,b.X);xMax=Max(xMax,b.X);
                    yMin=Min(yMin,b.Y);yMax=Max(yMax,b.Y);
                    b.D=Vector3.Dot(a,view);
                    b.Local=v.P;b.Joint=v.Joint==Access.Lid?1:v.Joint;b.Detail=cap&&v.Detail==14?(byte)13:v.Aft&&v.Detail==3&&pose.Supply.installed?Loader.Socket:v.Detail;
                }
            }
            int surfaceCount=PrepareSurfaces(pose);
            for(int k=0;k<surfaceCount;k++)if(surfaces[k]!=null)ProjectPlates(k,pose,ref xMin,ref xMax,ref yMin,ref yMax);
            QuadWidth=Width;OffsetX=0;OffsetY=Width*.5f-Ground;
            LastTriangles=BorderPixels=0;
            int pad=2*outline+2,hiEdge=Size-1-pad;
            if(!float.IsFinite(xMin+xMax+yMin+yMax))return;
            if(xMin<pad||xMax>hiEdge||yMin<pad||yMax>hiEdge){
                float factor=Min(1f,(hiEdge-pad-1)/Max(xMax-xMin,yMax-yMin));
                if(factor<.55f)return; // Reject malformed poses, keep last valid upload.
                float translate(float a,float b)=>factor<1?
                    (.5f*(Size-1)-.5f*(a+b)*factor):
                    a<pad?Ceiling(pad-a):b>hiEdge?Floor(hiEdge-b):0;
                float dx=translate(xMin,xMax),dy=translate(yMin,yMax);
                for(int pass=0;pass<passes;pass++){
                    var p=pass==0?points:reflected;
                    for(int j=0;j<p.Length;j++){p[j].X=p[j].X*factor+dx;p[j].Y=p[j].Y*factor+dy;}
                }
                for(int k=0;k<surfaceCount;k++)if(surfaces[k]!=null)ReframePlates(k,pose,factor,dx,dy);
                QuadWidth=Width/factor;
                float mid=(Size-1)*.5f;
                OffsetX+=((mid-dx)/factor-mid)/scale;
                OffsetY+=((mid-dy)/factor-mid)/scale;
                xMin=xMin*factor+dx;xMax=xMax*factor+dx;
                yMin=yMin*factor+dy;yMax=yMax*factor+dy;
                Reframes++;
            }
            int count=0;
            var mask=new PaintMask(pose.Paint);
            var ix=rig.Indices;
            for(int mirror=0;mirror<passes;mirror++)
            foreach(ref readonly var section in rig.Sections.AsSpan()){
                bool cap=section.Cap(pose,mirror);
                if(!section.Show(pose,mirror,out int side)&&!cap)continue;
                var p=mirror==0?points:reflected;
                for(int j=section.index;j<section.end;j+=3){
                    ref var a=ref p[ix[j]];
                    ref var b=ref p[ix[j+1+mirror]];
                    ref var c=ref p[ix[j+2-mirror]];
                    float dx=b.X-a.X,dy=b.Y-a.Y,ex=c.X-a.X,ey=c.Y-a.Y;
                    float area=dx*ey-dy*ex;
                    if(area<.018f)continue;
                    int x0=Math.Max(0,(int)Ceiling(Min(a.X,Min(b.X,c.X))));
                    int x1=Math.Min(Size-1,(int)Floor(Max(a.X,Max(b.X,c.X))));
                    int y0=Math.Max(0,(int)Ceiling(Min(a.Y,Min(b.Y,c.Y))));
                    int y1=Math.Min(Size-1,(int)Floor(Max(a.Y,Max(b.Y,c.Y))));
                    if(x1<x0||y1<y0)continue;
                    count++;
                    int joint=a.Joint; // Each display triangle belongs to one bone.
                    ref readonly var surface=ref layout.Find(j);
                    bool steel=pose.Steel&&(Livery.Armor(joint,a.Detail)||surface.part!=Case.None);
                    bool fixedShell=steel&&layout.Fixed(j);
                    var du=b.Local-a.Local;var dv=c.Local-a.Local;
                    float inverse=1f/area;
                    float ux=ey*inverse,uy=-ex*inverse,vx=-dy*inverse,vy=dx*inverse;
                    for(int y=y0;y<=y1;y++){
                        float u=ux*(x0-a.X)+uy*(y-a.Y);
                        float v=vx*(x0-a.X)+vy*(y-a.Y);
                        int idx=y*Size+x0,end=y*Size+x1;
                        for(;idx<=end;idx++,u+=ux,v+=vx){
                            if(u<-.00001f||v<-.00001f||u+v>1.00001f)continue;
                            float w=1-u-v;
                            float d=w*a.D+u*b.D+v*c.D;
                            if(d<=depth[idx])continue;
                            depth[idx]=d;
                            var local=a.Local+u*du+v*dv;
                            uint color=Livery.Paint(joint,local,a.Detail,out parts[idx]);
                            if(mirror!=0&&parts[idx]==26)parts[idx]=LeftBarrel;
                            if(steel)paint[idx]=SteelLayout.Paint(surface,fixedShell,joint,a.Detail,local,parts[idx],color,pose.Finish,out RGBA[idx]);
                            else {paint[idx]=color;if(pose.Steel)RGBA[idx]=0;}
                            if(mask.active&&(!steel||(RGBA[idx]&255)==0))
                                paint[idx]=mask.Stock(side,joint,a.Detail,local,parts[idx],color,paint[idx]);
                        }
                    }
                }
            }
            for(int k=0;k<surfaceCount;k++)if(surfaces[k]!=null)count+=DrawPlates(k,pose,in mask);
            LastTriangles=count;
            Ink(Math.Max(0,(int)xMin-pad),Math.Min(Size,(int)xMax+pad+1),
                Math.Max(0,(int)yMin-pad),Math.Min(Size,(int)yMax+pad+1));
            if(pose.Lamps!=LampState.Off)PaintLamps(pose,separateLamps);
            if(separateLamps){Sink(pose,0,ref RightSink);Sink(pose,1,ref LeftSink);}
            if(Upload!=RGBA)Reduce();
        }
        // At distant zoom the displayed quad is narrower than 140 pixels.
        // Produce the same first mip here on the raster worker. Keep the
        // edge pass at 280 and all close-up drawing and uploads at 560.
        void Reduce()=>Half(RGBA,Upload,280);
        // A 560-pixel sprite can also be minified by at least one level.
        // Leave the raw image intact for closer cameras and orbital draws.
        internal uint[] FirstMip {
            get {
                if(Size==280)return Upload;
                return reduced??=new uint[280*280];
            }
        }
        internal void PrepareFirstMip(){
            if(Size==560)Half(RGBA,FirstMip,560);
        }
        // The original buffer and first reduction are already private to
        // this worker. Keep the remaining levels here for reuse as well.
        uint[][] mips;
        internal uint[][] Mips=>mips;
        internal void PrepareLevels(){
            if(mips==null){
                int count=1;
                for(int n=Size;n>1;n>>=1)count++;
                mips=new uint[count][];
                mips[0]=RGBA;
                mips[1]=FirstMip;
                for(int i=2;i<count;i++){
                    int w=Size>>i;
                    mips[i]=new uint[w*w];
                }
            }
            if(Size==560)PrepareFirstMip(); // 280 rasters have already run Reduce
            for(int i=2;i<mips.Length;i++)Half(mips[i-1],mips[i],Size>>(i-1));
        }
        static void Half(uint[] src,uint[] dst,int side){
            // SetPixelData flips rows. At odd sizes the unpaired row is
            // therefore at the start in our coordinates, the column at the end.
            for(int y=side&1,i=0;y<side-1;y+=2){
                for(int j=y*side,end=j+side-1;j<end;j+=2){
                    uint a=src[j],b=src[j+1],c=src[j+side],d=src[j+side+1];
                    dst[i++]=(a==b&&a==c&&a==d)?a:Blend(a,b,c,d);
                }
            }
        }
        static uint Blend(uint a,uint b,uint c,uint d){
            uint wa=a>>24,wb=b>>24,wc=c>>24,wd=d>>24;
            uint sum=wa+wb+wc+wd;
            // Pair nonadjacent channels to avoid cross-channel carries.
            if(sum==1020||sum==0){
                const uint mask=0x00ff00ffu,round=0x00020002u;
                uint rb=(a&mask)+(b&mask)+(c&mask)+(d&mask)+round;
                uint ga=((a>>8)&mask)+((b>>8)&mask)+((c>>8)&mask)+((d>>8)&mask)+round;
                return ((rb>>2)&mask)|(((ga>>2)&mask)<<8);
            }
            // Straight alpha. The engine rounds the weighted RGB and
            // the mean alpha independently, including the transparent rim.
            uint Channel(int shift)=>(((a>>shift)&255)*wa+((b>>shift)&255)*wb+
                ((c>>shift)&255)*wc+((d>>shift)&255)*wd+sum/2)/sum;
            return Channel(0)|(Channel(8)<<8)|(Channel(16)<<16)|(((sum+2)>>2)<<24);
        }
        void Aerial(){
            ref var a=ref points[^2];ref var b=ref points[^1];
            float dx=b.X-a.X,dy=b.Y-a.Y;
            float inv=1f/Max(.001f,dx*dx+dy*dy);
            int radius=Size==280?1:2;
            for(int y=(int)Min(a.Y,b.Y)-2;y<=(int)Max(a.Y,b.Y)+2;y++)
                for(int x=(int)Min(a.X,b.X)-2;x<=(int)Max(a.X,b.X)+2;x++){
                    float t=Math.Clamp(((x-a.X)*dx+(y-a.Y)*dy)*inv,0,1);
                    float u=x-a.X-t*dx,v=y-a.Y-t*dy;
                    int i=y*Size+x;
                    if(u*u+v*v<=radius*radius&&a.D+(b.D-a.D)*t+.008f>=depth[i])paint[i]=Livery.Ink;
                }
        }
        // Repair slits only between two samples of the same cab panel.
        // The depth guard keeps a crossing barrel or launcher in front.
        bool Bridge(int i,int step){
            int a=i-step,b=i+step;
            byte side=parts[a];
            if(side is not (2 or 27 or 28)||parts[b]!=side||continuous[a]!=side)return false;
            if(depth[i]+.10f>=Min(depth[a],depth[b]))return false;
            continuous[i]=side;
            paint[i]=paint[a];RGBA[i]=RGBA[a];
            depth[i]=(depth[a]+depth[b])*.5f;
            return true;
        }
        void Ink(int left,int right,int bottom,int top){
            var mask=parts;var dst=paint;
            int k=outline,r=k*Size;
            int border=0;
            if(left<k||bottom<k||right>Size-k||top>Size-k){
                for(int y=bottom;y<top;y++)for(int x=left,i=y*Size+left;x<right;x++,i++)
                    if(mask[i]>0&&(y<k||y>=Size-k||x<k||x>=Size-k))border++;
            }
            left=Math.Max(k,left);right=Math.Min(Size-k,right);
            bottom=Math.Max(k,bottom);top=Math.Min(Size-k,top);
            // Ignore sub-brush seams completely enclosed by a single cab
            // panel. Keep boundaries with weapons and the outer shape intact.
            int inset=Math.Max(2,k),stride=inset*Size;
            int gap=k/2,vertical=gap*Size;
            var raw=parts;mask=continuous;
            Array.Copy(raw,mask,raw.Length);
            for(int y=Math.Max(inset,bottom);y<Math.Min(top,Size-inset);y++){
                int end=y*Size+Math.Min(right,Size-inset);
                for(int i=y*Size+Math.Max(left,inset);i<end;i++){
                    byte here=raw[i];
                    if((raw[i-1]!=here&&Bridge(i,1))||(raw[i-Size]!=here&&Bridge(i,Size)))continue;
                    if(gap>1&&((raw[i-gap]!=here&&Bridge(i,gap))||(raw[i-vertical]!=here&&Bridge(i,vertical))))continue;
                    byte l=raw[i-inset];
                    if(l!=2&&l!=27&&l!=28||raw[i]==l||raw[i+inset]!=l||raw[i-stride]!=l||raw[i+stride]!=l)continue;
                    mask[i]=l;dst[i]=dst[i-inset];RGBA[i]=RGBA[i-inset];
                }
            }
            for(int y=bottom;y<top;y++)for(int x=left,i=y*Size+left;x<right;x++,i++){
                int here=mask[i];
                if(here==0)continue;
                int w=mask[i-1],e=mask[i+1],n=mask[i+Size],s=mask[i-Size];
                // Only the silhouette needs an exterior stroke. Stamping
                // spans here avoids testing the whole brush at every pixel.
                if(w==0||e==0||n==0||s==0){
                    for(int j=i-r,b=0;b<brush.Length;b++,j+=Size){
                        int half=brush[b];
                        for(int at=j-half;at<=j+half;at++)
                            if(mask[at]==0)dst[at]=Livery.Ink;
                    }
                }
                int h=here is 26 or LeftBarrel or >=RoofMount.First and <PlateLayout.First
                    or >=180 and <=189 or >=220 and <=229||Size==280?1:2,v=h*Size;
                if(w!=here||e!=here||n!=here||s!=here||
                   h>1&&(mask[i-h]!=here||mask[i+h]!=here||mask[i-v]!=here||mask[i+v]!=here))
                    Stroke(i,mask,h,v);
            }
#if STUDY
            if(Audit)InspectInk(left,right,bottom,top);
            if(internalInk)CountRestored(left,right,bottom,top);
#endif
            Aerial();
            // A narrow coverage filter softens the primary outline at maximum
            // zoom. Uniform paint stays exact. The scene generates its own mips.
            const uint pair=0x00ff00ffU;
            for(int y=bottom;y<top;y++)for(int i=y*Size+left,end=y*Size+right;i<end;i++){
                uint c=dst[i],w=dst[i-1],e=dst[i+1],n=dst[i+Size],s=dst[i-Size];
                uint nw=dst[i+Size-1],ne=dst[i+Size+1],sw=dst[i-Size-1],se=dst[i-Size+1];
                if(w==c&&e==c&&n==c&&s==c&&nw==c&&ne==c&&sw==c&&se==c){RGBA[i]=c;continue;}
                uint rb=((c&pair)<<2)+(((w&pair)+(e&pair)+(n&pair)+(s&pair))<<1)
                         +(nw&pair)+(ne&pair)+(sw&pair)+(se&pair);
                uint ga=(((c>>8)&pair)<<2)+((((w>>8)&pair)+((e>>8)&pair)+((n>>8)&pair)+((s>>8)&pair))<<1)
                         +((nw>>8)&pair)+((ne>>8)&pair)+((sw>>8)&pair)+((se>>8)&pair);
                uint color=((rb>>4)&pair)|(((ga>>4)&pair)<<8);
                RGBA[i]=color<0xff000000u?(color&0xff000000u)|(Livery.Ink&0xffffffu):color;
            }
            RestoreMask();
            BorderPixels=border;
        }
    }
}
