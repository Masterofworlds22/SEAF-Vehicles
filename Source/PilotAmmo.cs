using System.Globalization;
using UnityEngine;
using Verse;

namespace Patriot {
    static partial class Scene {
        // The counters are purely visual. Keep the pointer on the actual aim
        // point even when one instrument needs to move inside the screen.
        static readonly Color GaugeShade=new(.035f,.045f,.065f,.54f);
        static readonly Color GaugeWhite=new(1f,1f,1f,.89f);
        static readonly Color GaugeRail=new(1f,1f,1f,.71f);
        static readonly Color GaugeEmpty=new(1f,.44f,.31f,.96f);
        static readonly string[] Counts=BuildCounts();
        static string[] BuildCounts(){
            var labels=new string[1001];
            for(int i=0;i<labels.Length;i++)labels[i]=i.ToString("N0",CultureInfo.InvariantCulture);
            return labels;
        }
        // Keep both gauges aligned to physical pixels at fractional UI scales.
        static float pixelScale;
        static Vector2 pivot;
        static float X(float offset)=>(pivot.x+Mathf.Round(offset*pixelScale))/pixelScale;
        static float Y(float offset)=>(pivot.y+Mathf.Round(offset*pixelScale))/pixelScale;
        static void Ink(float x,float y,float w,float h,Color color){
            Widgets.DrawBoxSolid(Rect.MinMaxRect(X(x),Y(y),X(x+w),Y(y+h)),color);
        }
        static void Cartridge(float x,float y,bool rocket,Color color){
            if(rocket){
                Ink(x-2,y-5,4,11,color);Ink(x-1,y-7,2,2,color);
                Ink(x-4,y+2,1,4,color);Ink(x+3,y+2,1,4,color);
                Ink(x-5,y+4,1,2,color);Ink(x+4,y+4,1,2,color);
            }else{
                for(int i=-5;i<=5;i+=5){
                    Ink(x+i-1,y-3,3,7,color);Ink(x+i,y-5,1,2,color);
                    Ink(x+i-1,y+5,3,1,color);
                }
            }
        }
        static void Gauge(float x,float y,int arm,int count){
            const float length=72;
            int dir=arm==1?-1:1;
            float edge=x-dir*6-1,tip=arm==1?edge-10:edge;
            Ink(edge-1,y-1,4,length+4,GaugeShade);
            Ink(tip-1,y-1,14,4,GaugeShade);Ink(tip-1,y+length-1,14,4,GaugeShade);
            Ink(edge,y,2,length+2,GaugeRail);
            Ink(tip,y,12,2,GaugeRail);Ink(tip,y+length,12,2,GaugeRail);
            Ink(x-4,y+3,8,length-4,GaugeShade);
            // Keep the cursor bracket even when this socket has no weapon.
            // An installed gun at zero and a disabled gun still have icons.
            var kind=input.Kind(arm);
            if(kind==ArmWeapon.Empty)return;
            bool rocket=kind==ArmWeapon.Rockets;
            float icon=x+dir*15;
            bool gone=!input.Working(arm);
            if(gone)count=0;
            var tone=count>0?GaugeWhite:GaugeEmpty;
            float fill=Mathf.Round(Mathf.Clamp01(count/(float)input.Socket(arm).def.magazineCapacity)*(length-6));
            if(count>0){
                fill=Mathf.Max(1f,fill);
                Ink(x-3,y+length-2-fill,6,fill,tone);
            }
            Cartridge(icon+1,y+38,rocket,GaugeShade);
            Cartridge(icon,y+37,rocket,tone);
            var number=gone?"--":Counts[Mathf.Clamp(count,0,Counts.Length-1)];
            var label=new Rect(X(x-24),Y(y+length+1),48,22);
            GUI.color=new Color(.02f,.02f,.03f,.88f);
            Widgets.Label(new Rect(label.x+1,label.y+1,label.width,label.height),number);
            Widgets.Label(new Rect(label.x-1,label.y,label.width,label.height),number);
            GUI.color=tone;
            Widgets.Label(label,number);
            GUI.color=Color.white;
        }
        internal static void DrawPilotAmmo(){
            if(Event.current.type!=EventType.Repaint||!Piloting||!Available||Find.Targeter.IsTargeting||
                Find.WindowStack.AnyWindowAbsorbingAllInput)return;
            var p=PointerPos;
            if(!PointerOnMap(p))return;
            pixelScale=Prefs.UIScale;
            pivot=new Vector2(Mathf.Round(p.x*pixelScale),Mathf.Round(p.y*pixelScale));
            float x=pivot.x/pixelScale,y=pivot.y/pixelScale;
            float top=Mathf.Clamp(-37,4-y,UI.screenHeight-134-y);
            float left=-64,right=64;
            if(x+left<24){left=40;right=92;}
            if(x+right>UI.screenWidth-24){right=-40;left=-92;}
            var before=GUI.color;var font=Text.Font;var anchor=Text.Anchor;bool wrap=Text.WordWrap;
            try{
                Text.Font=GameFont.Small;Text.Anchor=TextAnchor.MiddleCenter;Text.WordWrap=false;
                GUI.color=Color.white;
                Gauge(left,top,1,input.Pod.shellCount);
                Gauge(right,top,0,input.Gun.shellCount);
            }finally{
                Text.Font=font;Text.Anchor=anchor;Text.WordWrap=wrap;GUI.color=before;
            }
        }
    }
}
