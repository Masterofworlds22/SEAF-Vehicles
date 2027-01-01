using Patriot.Walker;
using UnityEngine;
using Verse;

namespace Patriot {
    // Only small, already occlusion-tested regions bypass the map's lighting.
    // Keep the body in the cutout pass, and never register a map light.
    internal sealed class PostLightTile {
        readonly Texture2D texture;
        readonly Material material;
        readonly int width,height;
        readonly bool mips;
        internal PostLightTile(int width,int height,bool lens=false){
            mips=lens;
            this.width=width;this.height=height;
            texture=new Texture2D(width,height,TextureFormat.RGBA32,mips,false){
                name=lens?"EXO-45 | lamp faces":"EXO-45 | limb effect",
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            material=new Material(ShaderDatabase.TransparentPostLight){
                mainTexture=texture,color=Color.white,renderQueue=SuperDestroyer.Effects.SignalRenderQueue+3};
        }
        internal void Upload(uint[] data){
            texture.SetPixelData(data,0,0);
            texture.Apply(mips,false);
        }
        internal void Draw(Vector3 origin,System.Numerics.Vector2 offset,float step){
            origin.x+=offset.X;origin.z+=offset.Y;
            Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(origin,Quaternion.identity,
                new Vector3(width*step,1,height*step)),material,0);
        }
        internal void Dispose(){
            Object.Destroy(material);Object.Destroy(texture);
        }
    }

    internal sealed partial class LiveDriver {
        // Tiny per-suit cutouts share the immutable masks in PaintedPose.
        // Repaint only on pose/animation changes, never on a paused redraw.
        sealed class Layer {
            readonly PostLightTile tile;
            // Shared staging buffers, only touched by the game thread.
            static readonly uint[] fire=new uint[EffectMask.Area],hot=new uint[EffectMask.HotSide*EffectMask.HotSide];
            readonly uint[] pixels;
            EffectMask prior;
            int version,phase=-1,flashAge=-1,spark=-1;
            bool visible;

            internal Layer(bool gun){
                pixels=gun?hot:fire;
                tile=new PostLightTile(gun?EffectMask.HotSide:EffectMask.Width,gun?EffectMask.HotSide:EffectMask.Height);
            }
            internal void Draw(EffectMask mask,int slot,int frameNumber,float heat,Vector3 center,int burst,int shower){
                if(prior!=mask||mask.version!=version||frameNumber!=phase||burst!=flashAge||shower!=spark){
                    flashAge=burst;spark=shower;
                    prior=mask;version=mask.version;phase=frameNumber;
                    // A damaged, functioning part has no underlying fire.
                    // Clear shared staging pixels before its first streak.
                    if(phase<0){System.Array.Clear(pixels);visible=false;}
                    else visible=LimbEffects.Paint(mask,slot,phase,heat,pixels);
                    if(burst>=0)visible|=LimbEffects.Flash(mask,burst,PartBreak.FlashTicks,pixels);
                    if(shower>=0)visible|=LimbEffects.Sparks(mask,shower,phase>=0,pixels);
                    if(visible)tile.Upload(pixels);
                }
                if(visible)tile.Draw(center,mask.center,mask.step);
            }
            internal void Dispose()=>tile.Dispose();
        }
        Layer[] layers;
        void DrawEffects(float y){
            var masks=frame.masks;
            if(masks==null&&Fire.arms[0].ventTick<0&&Fire.arms[1].ventTick<0&&Fire.arms[0].steam==null&&Fire.arms[1].steam==null&&!frame.HasLamps)return;
            var v=Input.Vehicle;
            if(v.Position.Fogged(v.Map))return;
            if(frame.HasLamps)frame.DrawLamps(Input.Center.WithY(y+.011f));
            int tick=Find.TickManager.TicksGame;
            for(int hand=0;hand<2;hand++){
                var arm=Fire.arms[hand];
                if(arm.ventTick>=0)AirEffects.RotaryVent(arm,tick-arm.ventTick,v);
                if(arm.steam!=null&&arm.steam.end>tick){
                    steamLayers??=new SteamLayer[2];
                    (steamLayers[hand]??=new SteamLayer()).Draw(arm.steam,tick,v,Input.Center.WithY(y+.014f),frame);
                }
            }
            if(masks==null)return;
            for(int i=0;i<masks.Length;i++){
                var mask=masks[i];
                if(mask==null||!mask.visible)continue;
                bool gun=i is EffectMask.Barrel or EffectMask.PortBarrel;
                int arm=i==EffectMask.Barrel?0:1;
                float heat=gun?Cab.heat[arm].At(tick):0;
                if(gun&&(!Input.Working(arm)||Input.Kind(arm)!=ArmWeapon.Gun||heat<=BarrelHeat.Visible))continue;
                bool failed=EffectMask.Active(i,Input.Failed);
                int spark=LimbEffects.SparkFrame(tick,v.thingIDNumber,i,failed);
                if(!failed&&spark<0)continue;
                layers??=new Layer[masks.Length];
                var layer=layers[i]??=new Layer(gun);
                int phase=gun?Mathf.RoundToInt(heat*255):failed?LimbEffects.Phase(tick,v.thingIDNumber,i):-1;
                layer.Draw(mask,i,phase,heat,Input.Center.WithY(y+.012f),FlashAge(i,tick),spark);
            }
        }
    }
}
