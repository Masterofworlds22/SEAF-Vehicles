using RimWorld;
using UnityEngine;
using Verse;
using Patriot.Walker;

namespace Patriot {
    static partial class Scene {
        static LiveDriver unit;
        static float zoom=>Find.CameraDriver.RootSize;
        static void LoadView(){
            if(soft==null){soft=Shade(.29f);contact=Shade(.74f);cast=CastShadow();}
        }
        static void Shadows(LiveDriver unit){
            var root=unit.Input.Center;
            float layer=AltitudeLayer.Shadows.AltitudeFor();
            var sun=GenCelestial.GetLightSourceInfo(Map,GenCelestial.LightType.Shadow);
            var dir=new Vector3(sun.vector.x,0,sun.vector.y);
            if(dir.magnitude>1)dir=dir.normalized;
            float c=Mathf.Abs(Mathf.Cos(unit.Pose.Body*Mathf.Deg2Rad));
            var groundRoot=root.WithY(layer);
            float k=Stride.Scale;
            Segment(groundRoot-dir*(.22f*k),groundRoot+dir*(1.87f*k),cast,(1.24f+.29f*c)*k);
            Quad(soft,groundRoot+dir*(.42f*k),(2.25f+c*.67f)*k,(2.19f-c*.69f)*k);
            foreach(var f in unit.Pose.Feet){
                float rad=f.Yaw*Mathf.Deg2Rad;
                var toe=new Vector3(Mathf.Sin(rad),0,Stride.Depth*Mathf.Cos(rad));
                var ankle=unit.GroundAt(f).WithY(layer)-toe*(.095f*k);
                float a=Mathf.Abs(Mathf.Cos(rad));
                float ground=Mathf.Clamp01(1-f.Lift*3.8f);
                Quad(soft,ankle+dir*(.10f*k),(1.34f-a*.40f)*k,(.83f+a*.34f)*k);
                var half=toe*((.30f+.48f*ground)*k);
                Segment(ankle-half,ankle+half,contact,(.34f+.54f*ground)*k);
            }
        }
        internal static void Draw(){
            float y=AltitudeLayer.Pawn.AltitudeFor()+.001f;
            LiveDriver.SetZoom(zoom,fleet.Count);
            DrawParked(y);
            Shadows(unit);
            unit.Draw(y+.002f);
            FireView(y+.007f);
        }
    }
}
