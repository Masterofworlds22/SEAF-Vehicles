using System;
using System.Collections.Generic;
using System.Linq;
using V=System.Numerics.Vector3;
using static System.MathF;
namespace Patriot.Walker {
    internal sealed partial class SteelLayout {
        // All profiles are in undeformed positions. A surface can never
        // sample a path from another weapon, a different limb or the cab.
        static Profile Pelvis(){
            var f=new Profile(Case.Hip);
            f.Run(.036f,new V(-.280f,.436f,2.072f),new V(-.341f,.215f,2.520f),
                new V(.341f,.215f,2.520f),new V(.280f,.436f,2.072f));
            f.Run(.036f,new V(-.280f,.436f,2.072f),new V(.280f,.436f,2.072f));
            f.Run(.033f,new V(-.355f,-.923f,2.546f),new V(-.348f,-.932f,2.196f),
                new V(-.090f,-.929f,1.984f),new V(.090f,-.929f,1.984f),
                new V(.348f,-.932f,2.196f),new V(.330f,-.944f,2.538f));
            return f;
        }
        static Profile ThighPlate(float x){
            var f=new Profile(Case.Thigh);
            foreach(int s in new[]{-1,1}){
                float a=x+s*.2825f;
                f.Run(.041f,new V(a,-.73f,2.024f),new V(a,-.439f,2.556f),new V(a,1.094f,1.71f));
            }
            f.Run(.038f,new V(x-.2825f,-.439f,2.556f),new V(x+.2825f,-.439f,2.556f));
            return f;
        }
        static Profile GuardPlate(float x){
            var f=new Profile(Case.Guard);
            foreach(int s in new[]{-1,1}){
                float a=x+s*.3205f;
                f.Run(.043f,new V(a,.50f,2.19f),new V(a,.887f,1.998f),
                    new V(a,1.098f,1.71f),new V(a,.838f,1.277f));
            }
            f.Run(.039f,new V(x-.3205f,.887f,1.998f),new V(x+.3205f,.887f,1.998f));
            return f;
        }
        static Profile ShinPlate(float x){
            var f=new Profile(Case.Shin);
            foreach(int s in new[]{-1,1}){
                float a=x+s*DisplayMesh.GuardHalf;
                f.Run(.036f,new V(a,DisplayMesh.GuardBack,1.443f),new V(a,.115f,1.474f),
                      new V(a,.205f,1.369f),new V(a,.255f,1.165f));
                // The blade terminates below the cap. Never follow an ankle
                // cylinder or cross from the shin to the separate boot bone.
                f.Run(.032f,new V(x+s*.199f,.341f,.165f),new V(x+s*.199f,.207f,1.210f));
            }
            f.Run(.036f,new V(x-.304f,.115f,1.474f),new V(x+.304f,.115f,1.474f));
            return f;
        }
        static Profile BootPlate(float x){
            var f=new Profile(Case.Boot);
            foreach(int s in new[]{-1,1}){
                float a=x+s*.304f;
                f.Run(.032f,new V(a,-.506f,.226f),new V(a,-.397f,.300f),
                    new V(a,.196f,.300f),new V(a,.323f,.138f));
            }
            f.Run(.032f,new V(x-.304f,.196f,.300f),new V(x+.304f,.196f,.300f));
            return f;
        }
        // The stock pod is an extruded octagon. Read its actual perimeter
        // from the casing. The independent front/rear disks stay untouched.
        static Profile RocketCasing(DisplayMesh mesh,int section){
            var span=mesh.Sections[section];
            var rib=new List<(V front,V rear)>();
            for(int i=span.first;i<span.until;i++){
                var v=mesh.Vertices[i];
                if(v.Joint!=3||v.Detail!=0)continue;
                if(i+1>=span.until)return null;
                var r=mesh.Vertices[++i];
                if(r.Joint!=3||r.Detail!=0||Abs(V.Distance(r.P,v.P)-1.302f)>.004f)return null;
                rib.Add((v.P,r.P));
            }
            if(rib.Count!=8)return null;
            var f=new Profile(Case.Launcher);
            for(int i=0;i<8;i++){
                var u=rib[i];var v=rib[(i+1)%8];
                f.Run(.037f,u.front,v.front);
                f.Run(.037f,u.rear,v.rear);
                if(i is 0 or 3 or 4 or 7)f.Run(.040f,u.front,u.rear);
            }
            return f;
        }
        static bool HasAnchors(DisplayMesh mesh,int section,int bone,params V[] test){
            var span=mesh.Sections[section];
            foreach(var anchor in test){
                bool found=false;
                for(int i=span.first;i<span.until&&!found;i++){
                    ref readonly var v=ref mesh.Vertices[i];
                    if(v.Joint==bone&&V.DistanceSquared(v.P,anchor)<.000009f)found=true;
                }
                if(!found)return false;
            }
            return true;
        }
        // The rotary shoulder belongs to the cab joint, yet is removed with
        // the gun. A different housing falls back to unadorned steel.
        static Profile RotaryCasing(DisplayMesh mesh,int section){
            var lf=new V(1.0534f,.150f,3.5845f);var rf=new V(1.5395f,.1493f,3.583f);
            var lb=new V(1.0505f,-.6231f,3.5679f);var rb=new V(1.54f,-.6238f,3.5665f);
            if(!HasAnchors(mesh,section,1,lf,rf,lb,rb))return null;
            var f=new Profile(Case.Shoulder);
            f.Run(.043f,lb,lf,new V(1.0513f,.4105f,3.3269f));
            f.Run(.043f,rb,rf,new V(1.5408f,.4098f,3.3255f));
            f.Run(.038f,lf,new V(1.1474f,.0833f,3.6498f),new V(1.4456f,.0828f,3.6489f),rf);
            f.Run(.038f,lb,new V(1.1466f,-.541f,3.6493f),new V(1.4445f,-.5414f,3.6484f),rb);
            f.Run(.035f,lb,new V(1.049f,-.6282f,3.0901f));
            f.Run(.035f,rb,new V(1.5386f,-.6289f,3.0887f));
            return f;
        }
        static Profile RotaryCradle(DisplayMesh mesh,int section){
            V l=new V(1.1233f,.3756f,3.2374f),r=new V(1.4682f,.3751f,3.2363f);
            V chin=new V(1.163f,.4997f,2.8097f),other=new V(1.4612f,.5163f,2.8087f);
            if(!HasAnchors(mesh,section,2,l,r,chin,other))return null;
            var f=new Profile(Case.Cradle);
            f.Run(.035f,l,chin,other,r);
            f.Run(.035f,l,new V(1.269f,-.5718f,2.8975f));
            f.Run(.035f,r,new V(1.4756f,-.5603f,2.8967f));
            return f;
        }
    }
}
