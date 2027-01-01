using System;
using UnityEngine;
using Verse;
using Patriot.Walker;
using SuperDestroyer;

namespace Patriot {
    static partial class Scene {
        // The effects below are emitted only by real projectile and SD events.
        // Positions and lifetime are measured in simulation ticks, including
        // when the cameras are held for two exposures of the same tick.
        static Material flash,core,flame,amber,lit,trail,bodyDark,metal,nose,heat,cool,blue;
        static (Material halo,Material ray,Material center) rotaryFlash;
        static Material[] smoke;
        static Texture2D Glow(){
            const int n=64;
            var t=new Texture2D(n,n,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
            var a=new Color[n*n];
            for(int i=0;i<a.Length;i++){
                float x=(i%n+.5f)/32-1,y=(i/n+.5f)/32-1;
                float w=Mathf.Max(0,1-Mathf.Sqrt(x*x+y*y));
                a[i]=new Color(1,1,1,w*w*(3-2*w));
            }
            t.SetPixels(a);t.Apply(true,true);return t;
        }
        static void LoadFireView(){
            var glow=Glow();var flat=BaseContent.WhiteTex;
            smoke=new Material[6];
            for(int i=0;i<smoke.Length;i++)
                smoke[i]=Surface(glow,new Color(.84f,.82f,.76f,.37f*(6-i)/6f),2973);
            bodyDark=Surface(flat,new Color(.135f,.135f,.15f,.97f),2975);
            metal=Surface(flat,new Color(.63f,.64f,.65f,1),2976);
            nose=Surface(flat,new Color(.93f,.31f,.12f,1),2976);
            heat=Surface(glow,new Color(1,.34f,.04f,.68f),2974);
            trail=Surface(flat,new Color(1,.47f,.06f,.49f),2974);
            amber=Surface(flat,new Color(1,.73f,.16f,.92f),2975);
            lit=Surface(flat,new Color(1,1,.78f,.99f),2976);
            flash=Surface(glow,new Color(1,.64f,.13f,.81f),2977);
            flame=Surface(flat,new Color(1,.57f,.075f,.95f),2978);
            core=Surface(flat,new Color(1,.98f,.8f,1f),2979);
            // Same lighting pass as the sentry tracers, below fog. Keep the
            // original materials for rockets, signal balls and hit flashes.
            Material Bright(Material source,int queue)=>new Material(ShaderDatabase.TransparentPostLight){
                mainTexture=source.mainTexture,color=source.color,renderQueue=queue};
            rotaryFlash=(Bright(flash,3100),Bright(flame,3101),Bright(core,3102));
            cool=Surface(glow,new Color(.20f,.85f,1,.78f),2977);
            blue=Surface(flat,new Color(.68f,1,1,.96f),2979);
        }
        static void Puff(Vector3 where,float size,int age,float y,int seed){
            if(age<0||age>=30)return;
            float u=age/30f;
            var p=where.WithY(y)+new Vector3(.16f*u,(float)0,.42f*u+.075f*Mathf.Sin(seed*2.4f));
            float s=size*(.50f+u*1.4f);
            Quad(smoke[age/5],p,s,s*.92f);
        }
        static void Flare(Vector3 p,Vector3 axis,float size,int variant,(Material halo,Material ray,Material center) light){
            var side=new Vector3(axis.z,0,-axis.x);
            Quad(light.halo,p+axis*(.17f*size),1.36f*size,1.18f*size);
            float n=.39f+.025f*(variant%5);
            Segment(p-axis*.05f*size,p+axis*n*size,light.ray,.119f*size);
            Segment(p-axis*.09f*size,p+axis*n*size*.87f,light.center,.060f*size);
            for(int i=-1;i<2;i+=2){
                var end=axis*(i==1?.25f:.30f)+side*(i*(.12f+.024f*((variant+i+6)%3)));
                Segment(p+axis*.045f*size,p+end*size,light.ray,.038f*size);
                Segment(p+axis*.06f*size,p+end*size*.70f,light.center,.024f*size);
            }
        }
        static bool VisibleMuzzle(Vehicles.VehiclePawn hull,Vector3 muzzle){
            var cell=new IntVec3(Mathf.FloorToInt(muzzle.x),0,Mathf.FloorToInt(muzzle.z));
            return hull.Spawned&&hull.Map==Map&&!hull.Position.Fogged(Map)&&cell.InBounds(Map)&&!cell.Fogged(Map);
        }
        static void FireView(float y){
            if(flash==null)LoadFireView();
            float px=zoom/450f;
            var view=Find.CameraDriver.CurrentViewRect.ExpandedBy(5);
            var sky=SDMapLighting.AmbientTintFor(Map);
            Wind(view,sky);
            DrawLasers(y,px,view);
            DrawJets(y,view);
            foreach(var s in flights.Values){
                var at=s.point.WithY(y);
                var dir=(s.point-s.tail).Yto0();
                if(dir.sqrMagnitude<.00001f)dir=(s.dest+Vector3.forward*Stride.PlateRise-s.screen).Yto0();
                dir=dir.normalized;
                int age=Now-s.tick;
                if(!s.heavy&&age<(s.rocket?4:2)&&view.Contains(s.screen.ToIntVec3())){
                    var muzzle=s.source.Project(s.arm==RoofShot?s.source.Pose.RoofTip:s.source.Pose.Muzzles[s.arm]).WithY(y);
                    if(s.rocket||VisibleMuzzle(s.source.Input.Vehicle,muzzle))
                        Flare(muzzle,dir,(s.arm==RoofShot?.72f:s.rocket?1.54f:1.06f)*(1-.18f*age),s.serial,!s.rocket?rotaryFlash:(flash,flame,core));
                }
                if(s.rocket&&age<24&&view.Contains(s.rear.ToIntVec3())){
                    AirEffects.BackBlast(s.rear,(s.screen-s.rear).Yto0().normalized,age,s.serial,sky);
                }
                if(!view.Contains(at.ToIntVec3()))continue;
                if(s.end>=0){
                    int after=Now-s.end;
                    if(!s.rocket&&after<4){
                        var p=at+Vector3.forward*Stride.PlateRise;
                        Quad(heat,p,.64f-.09f*after,.64f-.09f*after);
                        if(after<2)Quad(core,p,.083f,.078f);
                    }
                    continue;
                }
                float length=(s.point-s.screen).Yto0().magnitude;
                // The first vanilla update can move a fraction of a pixel. A
                // shutter trace needs length. A burning motor already has thrust.
                if(length<.025f&&(!s.rocket||age==0))continue;
                if(!s.rocket){
                    // A short shutter trace. Never draw a full barrel-to-target line.
                    float len=Mathf.Min(length,s.arm==RoofShot?.78f:.99f);
                    Segment(at-dir*len,at,trail,Mathf.Max(.050f,1.92f*px));
                    Segment(at-dir*len*.84f,at,amber,Mathf.Max(.039f,1.43f*px));
                    Segment(at-dir*len*.59f,at,lit,Mathf.Max(.026f,1.05f*px));
                }else{
                    var tail=at-dir*.22f;
                    AirEffects.Exhaust(tail,dir,age,s.serial);
                    Segment(tail,at+dir*.24f,bodyDark,.15f);
                    Segment(tail+dir*.025f,at+dir*.15f,metal,.087f);
                    Segment(at+dir*.12f,at+dir*.215f,nose,.098f);
                }
            }
            if(launchTick>=0&&Now>=launchTick&&Now-launchTick<28){
                int age=Now-launchTick;
                var pos=Launcher.Visual.WithY(y);
                var dir=(Drop.ToVector3Shifted()-Launcher.Ground).Yto0().normalized;
                if(age<4)Flare(pos,(dir+Vector3.forward*.82f).normalized,1.05f-.12f*age,3,(cool,blue,blue));
                Puff(pos,.87f,age,y,9);
            }
        }

    }
}
