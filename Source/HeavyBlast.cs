using Patriot.Walker;
using SuperDestroyer;
using UnityEngine;
using Verse;
using V=System.Numerics.Vector3;

namespace Patriot {
    internal sealed partial class LiveDriver {
        // At most one live discharge per cannon. Close impacts can consume
        // the projectile immediately, while the brake is still venting.
        struct Discharge {
            internal int until,seed;
            internal Vector3 origin,bore,port;
        }
        readonly Discharge[] blasts=new Discharge[2];
        static Vector3 Plane(V direction)=>new(direction.X,0,Stride.Depth*direction.Y+Stride.Rise*direction.Z);
        internal void Blast(int arm,int tick,Vector3 at,int seed){
            blasts[arm]=new Discharge{
                until=tick+AirEffects.BlastTicks,seed=seed,origin=at,bore=Plane(Pose.Rays[arm]),
                port=Plane(V.TransformNormal(V.UnitX,Pose.Joints[2+arm]))};
        }
        void DrawBlasts(float y){
            int tick=Find.TickManager.TicksGame;
            for(int arm=0;arm<2;arm++){
                ref readonly var shot=ref blasts[arm];
                if(tick>=shot.until)continue;
                int age=tick-shot.until+AirEffects.BlastTicks;
                var v=Input.Vehicle;
                var cell=shot.origin.ToIntVec3();
                if(!cell.InBounds(v.Map)||cell.Fogged(v.Map)||v.Position.Fogged(v.Map))continue;
                var muzzle=Project(Pose.Muzzles[arm]);
                var tip=muzzle.ToIntVec3();
                bool lit=age<8&&Input.Working(arm)&&Input.Kind(arm) is (ArmWeapon.AntiTank or ArmWeapon.Lumberer)&&tip.InBounds(v.Map)&&!tip.Fogged(v.Map);
                AirEffects.HeavyBlast(age,shot.seed,shot.origin.WithY(y),shot.bore,shot.port,SDMapLighting.AmbientTintFor(v.Map),
                    lit,muzzle.WithY(y),Plane(Pose.Rays[arm]),Plane(V.TransformNormal(V.UnitX,Pose.Joints[arm+2])));
            }
        }
    }

    static partial class AirEffects {
        internal const int BlastTicks=25;
        // Use the sentry gas and bloom materials around the existing modeled
        // core. Preserve the projected length, including on steep shots.
        internal static void HeavyBlast(int age,int seed,Vector3 at,Vector3 path,Vector3 lateral,Color sky,
            bool lit,Vector3 lip,Vector3 axis,Vector3 cross){
            float t=age/(float)BlastTicks;
            float pulse=Mathf.Exp(-age*age/11f);
            float bloom=1-Mathf.Exp(-.188f*(age+1));
            float fade=1-Ramp(t);
            float extent=1.33f+.26f*Flutter(seed);
            var vapor=Color.Lerp(sky,Color.white,.22f+.73f*Mathf.Exp(-age*age/31f))*new Color(.8f,.77f,.73f);
            void Jet(Material mat,Vector3 from,Vector3 direction,float distance,float width,float length,Color color,float opacity){
                Stamp(mat,from+distance*direction,width,length*direction.magnitude,direction.AngleFlat(),color,opacity);
            }
            try{
                if(lit){
                    float reach=extent*(1+age*.054f);
                    Stamp(glow,lip,4.05f,4.05f,0,ember,.79f*pulse);
                    Jet(fire,lip,axis,.48f*reach,.80f,1.59f*reach,Color.white,pulse);
                    Jet(glow,lip,axis,.49f*reach,.87f,2.03f*reach,gold,1.87f*pulse);
                    Jet(glow,lip,axis,.49f,.31f,2.19f,Color.white,2.58f*pulse);
                }
                for(int i=-1;i<=1;i+=2){
                    float spread=.87f+.19f*Flutter(seed+i);
                    if(lit){
                        var port=lip-axis*.13f+cross*(i*.08f);
                        var fan=cross*i-axis*.19f;
                        Jet(fire,port,fan,.39f*spread,.45f,1.29f*spread,Color.white,.92f*pulse);
                        Jet(glow,port,fan,.34f*spread,.56f,1.75f*spread,gold,1.42f*pulse);
                    }
                    var pos=at-path*.13f+(lateral*i-path*.19f)*(.12f+1.04f*bloom*spread)+Vector3.forward*(.46f*t*t);
                    float w=.23f+.92f*bloom;
                    Stamp(smoke,pos,w,w*1.35f,(lateral*i).AngleFlat()+age*i,vapor,.65f*bloom*fade);
                }
                var drift=at+path*(.35f+1.01f*bloom)+Vector3.forward*(.47f*t*t);
                Stamp(ash,drift,.41f+1.02f*bloom,1.42f+1.53f*bloom,path.AngleFlat(),vapor,.54f*bloom*fade);
            }finally{lights.Flush();}
        }
    }
}
