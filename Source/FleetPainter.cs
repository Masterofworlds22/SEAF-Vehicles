using System;
using System.Threading.Tasks;
using Patriot.Walker;
using UnityEngine;

namespace Patriot {
    internal sealed partial class LiveDriver {
        // Keep the original 560 image at regular and closer zoom levels. At
        // wide views paint at two or more samples per pixel, then upload the first mip.
        // Separate thresholds stop camera jitter from replacing all the textures.
        static Raster small;
        static bool distantView,mediumView;
        static int SpritePixels=>distantView?140:mediumView?280:560;
        internal static void SetZoom(float radius,int count){
            float pixels=Screen.height*Raster.Width*Stride.Unit/(2f*Math.Max(.01f,radius));
            distantView=pixels<(distantView?138f:116f);
            // Keep the same 560 raster and exact engine mip pixels. On
            // zoom-in switch back before the quad can exceed 280 pixels.
            mediumView=pixels<(mediumView?274f:246f);
            if(distantView)small??=new Raster(scratch,280);
            PaintedPose.Limit(distantView,count);
        }

        // At most four CPU-only rasters at once, including the calling thread.
        // No Unity, VF, map or graphics operations happen on a background thread.
        static readonly int capacity=Math.Clamp(Environment.ProcessorCount/2,1,4);
        static readonly ParallelOptions options=new(){MaxDegreeOfParallelism=capacity};
        static readonly Raster[] near=new Raster[capacity],far=new Raster[capacity];
        static readonly LiveDriver[] requested=new LiveDriver[capacity];
        // SD's flight pass and the parked pass run sequentially on the game
        // thread. Both can use the same bounded set of private CPU buffers.
        internal static ParallelOptions PaintPolicy=>options;
        internal static Raster AirCanvas(RigData data,int slot,int size){
            var first=PainterFor(data);
            if(size==280)first=small??=new Raster(first,280);
            var slots=size==280?far:near;
            return slots[slot]??=(slot==0?first:new Raster(first,size));
        }
        static readonly Action<int> paint=PaintWorker;
        static int queued;
        static Raster[] Workers=>distantView?far:near;
        static void PaintSprite(Raster canvas,Stride pose){
            canvas.DrawForMap(pose);
            canvas.PrepareLevels();
        }
        static void PaintWorker(int index){
            PaintSprite(Workers[index],requested[index].Pose);
        }
        internal void QueuePaint(){
            if(!NeedsPaint())return;
            // The first driver commits the image and the rest acquire it
            // when the quads are submitted, after Flush.
            for(int i=0;i<queued;i++)
                if(Pose.Appearance==requested[i].Pose.Appearance&&Pose.Joints.AsSpan().SequenceEqual(requested[i].Pose.Joints))return;
            requested[queued++]=this;
            if(queued==capacity)Flush();
        }
        internal static void Flush(){
            if(queued==0)return;
            try{
                var buffers=Workers;
                var first=requested[0].Painter;
                buffers[0]=first;
                for(int i=1;i<queued;i++)buffers[i]??=new Raster(first,first.Size);
                if(queued==1)PaintWorker(0);else Parallel.For(0,queued,options,paint);
                for(int i=0;i<queued;i++)requested[i].Commit(buffers[i]);
            }finally{CancelBatch();}
        }
        internal static void CancelBatch(){
            Array.Clear(requested,0,queued);queued=0;
        }
    }
}
