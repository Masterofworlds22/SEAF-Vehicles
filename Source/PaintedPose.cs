using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using M=System.Numerics.Matrix4x4;
using Patriot.Walker;

namespace Patriot {
    // A raster depends on visible damage sections and local joint matrices.
    // Map position, shadows, individual gun reports and dust remain per walker.
    // A referenced frame is immutable. Changing a gun, hip, door or foot breaks
    // sharing before the next draw. No angle snapping or animation time slicing.
    internal sealed class PaintedPose {
        readonly struct Key:IEquatable<Key>{
            readonly M[] joints;
            readonly (Loss,Loss,int,LampState,SteelFinish,bool,(bool,sbyte,RoofKit,ArmWeapon,ArmWeapon,PlateKit,ArmFrame,ArmFrame)) appearance;
            internal Key(M[] joints,(Loss,Loss,int,LampState,SteelFinish,bool,(bool,sbyte,RoofKit,ArmWeapon,ArmWeapon,PlateKit,ArmFrame,ArmFrame)) appearance){this.joints=joints;this.appearance=appearance;}
            public bool Equals(Key other)=>appearance==other.appearance&&joints.AsSpan().SequenceEqual(other.joints);
            public override bool Equals(object other)=>other is Key k&&Equals(k);
            public override int GetHashCode()=>HashCode.Combine(joints[0],joints[1],joints[2],joints[3],joints[5],joints[15],joints[25],appearance);
        }
        static readonly Dictionary<Key,PaintedPose> near=new(),medium=new(),distant=new();
        static Dictionary<Key,PaintedPose> Active(int pixels)=>pixels==140?distant:pixels==280?medium:near;
        internal readonly int size,pixels;
        // A short history lets a follower reuse a recently released gait pose.
        // The key still includes every joint. Never evict or overwrite a live image.
        // Only distant poses enter history. At most 64 textures (~6.4 MiB plus GPU copy).
        static readonly LinkedList<PaintedPose> history=new();
        readonly LinkedListNode<PaintedPose> node;
        static int budget;
        static PaintedPose spare;
        readonly M[] joints;
        (Loss,Loss,int,LampState,SteelFinish,bool,(bool,sbyte,RoofKit,ArmWeapon,ArmWeapon,PlateKit,ArmFrame,ArmFrame)) appearance;
        internal EffectMask[] masks;
        // Lens pixels depend only on this pose, including its lamp state.
        // Copy the worker's patch once before reuse. Cached draws and other
        // walkers sharing the pose need only their own world-space origin.
        struct Lens {
            internal PostLightTile tile;
            internal float step;
            System.Numerics.Vector2 center;
            internal void Publish(LampPatch patch){
                step=0;
                if(patch==null||!patch.visible)return;
                tile??=new PostLightTile(patch.side,patch.side,true);
                tile.Upload(patch.pixels);
                center=patch.center;step=patch.step;
            }
            internal void Draw(Vector3 origin){
                if(step>0)tile.Draw(origin,center,step);
            }
        }
        Lens headlights,tailLights,rightSink,leftSink;
        internal VaporDepth vapor;
        internal bool HasLamps=>headlights.step>0||tailLights.step>0||rightSink.step>0||leftSink.step>0;
        internal void DrawLamps(Vector3 origin){
            headlights.Draw(origin);tailLights.Draw(origin);rightSink.Draw(origin);leftSink.Draw(origin);
        }
        Key Identity=>new Key(joints,appearance);
        readonly Texture2D texture;
        internal readonly Material sprite;
        internal float width;
        internal Vector3 offset;
        internal int clients;
        internal static int ActiveCount=>near.Count+medium.Count+distant.Count-history.Count;
        internal static int CachedCount=>history.Count+(spare==null?0:1);
        internal static int Recovered;
        internal static int Allocations;
        PaintedPose(int size,int pixels,int bones){
            this.size=size;this.pixels=pixels;
            node=new LinkedListNode<PaintedPose>(this);
            joints=new M[bones];
            texture=new Texture2D(pixels,pixels,TextureFormat.RGBA32,true,false){
                name="EXO-45 | active pose",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            // Solid lit pass avoids the roof triangle left by the effect pass.
            sprite=new Material(ShaderDatabase.Cutout){mainTexture=texture,color=Color.white,renderQueue=2450};
            Allocations++;
        }
        static void FreeSpare(){
            if(spare==null)return;
            spare.headlights.tile?.Dispose();spare.tailLights.tile?.Dispose();
            spare.rightSink.tile?.Dispose();spare.leftSink.tile?.Dispose();
            UnityEngine.Object.Destroy(spare.texture);UnityEngine.Object.Destroy(spare.sprite);spare=null;
        }
        static void Recycle(PaintedPose p){
            Active(p.pixels).Remove(p.Identity);
            FreeSpare();spare=p;
        }
        static void Prune(){
            while(history.Count>budget){
                var old=history.First.Value;
                history.RemoveFirst();
                Recycle(old);
            }
        }
        internal static void Limit(bool wide,int fleet){
            // A single walker already owns the active image. Additional history
            // is useful only for groups at distant zoom. Empty it on zoom-in.
            budget=wide&&fleet>=5?Math.Min(64,fleet*2):0;
            Prune();
        }
        internal static void Trim(){
            budget=0;Prune();FreeSpare();
        }
        internal static void Release(ref PaintedPose pose){
            if(pose==null)return;
            var p=pose;pose=null;
            if(--p.clients!=0)return;
            if(p.size==280&&budget!=0){
                history.AddLast(p.node);
                Prune();
            }else Recycle(p);
        }
        internal bool Same(Stride key)=>appearance==key.Appearance&&joints.AsSpan().SequenceEqual(key.Joints);
        internal static bool Share(ref PaintedPose pose,Stride key,int pixels){
            if(!Active(pixels).TryGetValue(new Key(key.Joints,key.Appearance),out var next))return false;
            if(next.clients==0){
                history.Remove(next.node);
                Recovered++;
            }
            next.clients++;Release(ref pose);pose=next;return true;
        }
        // Workers prepared every hull mip. Texture creation, uploads and
        // the smaller lamp tiles' mip generation stay on the game thread.
        internal static void UploadLevels(Texture2D texture,Raster painter,int pixels){
            var levels=painter.Mips;
            int first=pixels==painter.Size?0:1;
            for(int i=first;i<levels.Length;i++)texture.SetPixelData(levels[i],i-first,0);
            texture.Apply(false,false);
        }
        internal static void Publish(ref PaintedPose pose,Stride key,Raster painter,int pixels){
            Release(ref pose);
            if(spare!=null&&spare.pixels!=pixels)FreeSpare();
            var next=spare??new PaintedPose(painter.Size,pixels,key.Joints.Length);
            spare=null;
            try{
                UploadLevels(next.texture,painter,pixels);
                next.headlights.Publish(painter.Headlights);
                next.tailLights.Publish(painter.TailLights);
                next.rightSink.Publish(painter.RightSink);
                next.leftSink.Publish(painter.LeftSink);
                key.Joints.CopyTo(next.joints,0);next.appearance=key.Appearance;
                painter.MaskEffects(key,ref next.masks);
                painter.CaptureVapor(key,ref next.vapor);
                next.width=painter.QuadWidth*Stride.Unit;
                next.offset=new Vector3(painter.OffsetX,0,painter.OffsetY)*Stride.Unit;
                Active(next.pixels).Add(next.Identity,next);next.clients=1;pose=next;
            }catch{
                spare=next;throw;
            }
        }
    }
}
