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
        static void WeaponMark(float x,float y,ArmWeapon kind,Color tone){
            if(kind==ArmWeapon.Autocannon){
                for(int i=-3;i<=3;i+=6){
                    Ink(x+i-2,y-4,4,9,tone);Ink(x+i-1,y-6,2,2,tone);
                    Ink(x+i-2,y+6,4,1,tone);
                }
            }else if(kind==ArmWeapon.Shield){
                Ink(x-5,y-6,10,8,tone);Ink(x-4,y+2,8,2,tone);Ink(x-2,y+4,4,2,tone);
            }else if(kind==ArmWeapon.Flak){
                for(int i=-1;i<=1;i++)Ink(x+4*i-1,y-5+2*Mathf.Abs(i),3,3,tone);
                Ink(x-3,y+1,6,5,tone);Ink(x-4,y+6,8,1,tone);
            }else if(kind==ArmWeapon.Torch){
                Ink(x-1,y-6,2,3,tone);Ink(x-2,y-3,4,3,tone);Ink(x-4,y,8,5,tone);Ink(x-2,y+5,4,2,tone);
            }else if(kind is ArmWeapon.AntiTank or ArmWeapon.Lumberer){
                Ink(x-3,y-3,6,8,tone);Ink(x-2,y-5,4,2,tone);
                Ink(x-1,y-7,2,2,tone);Ink(x-4,y+6,8,2,tone);
            }else if(kind==ArmWeapon.GatlingLaser){
                for(int i=0;i<5;i++){
                    Ink(x+1-i,y-7+i,4,2,tone);
                    Ink(x+2-i,y+i,4,2,tone);
                }
                Ink(x-4,y-2,9,2,tone);Ink(x-3,y+5,3,2,tone);
            }else Cartridge(x,y,kind==ArmWeapon.Rockets,tone);
        }
        static Color HeatTone(int heat){
            float u=Mathf.Clamp01(heat/(float)CannonState.Limit);
            var hot=new Color(1f,.57f,.20f,.97f);
            return u<.64f?Color.Lerp(GaugeWhite,hot,u/.64f):
                Color.Lerp(hot,new Color(1f,.105f,.065f,1),(u-.64f)/.36f);
        }
        static int Instrument(int hand)=>input.Kind(hand)==ArmWeapon.Shield?
            Mathf.CeilToInt(100f*input.Vehicle.statHandler.GetComponent(hand==0?"ArmRight":"ArmLeft").HealthPercent):
            input.Kind(hand)==ArmWeapon.GatlingLaser?
            unit.Fire.orders.Cannons[hand].DisplayHeat(Now):input.Socket(hand).shellCount;
        static void Gauge(float x,float y,int arm,int count){
            const float length=72;
            var kind=input.Kind(arm);
            bool gone=!input.Working(arm);
            bool laser=kind==ArmWeapon.GatlingLaser&&!gone;
            var tone=laser?HeatTone(count):gone||count<=0?GaugeEmpty:GaugeWhite;
            var rail=laser?tone:GaugeRail;
            int dir=arm==1?-1:1;
            float edge=x-dir*6-1,tip=arm==1?edge-10:edge;
            Ink(edge-1,y-1,4,length+4,GaugeShade);
            Ink(tip-1,y-1,14,4,GaugeShade);Ink(tip-1,y+length-1,14,4,GaugeShade);
            Ink(edge,y,2,length+2,rail);
            Ink(tip,y,12,2,rail);Ink(tip,y+length,12,2,rail);
            Ink(x-4,y+3,8,length-4,GaugeShade);
            // Keep the cursor bracket even when this socket has no weapon.
            // An installed gun at zero and a disabled gun still have icons.
            if(kind==ArmWeapon.Empty)return;
            float icon=x+dir*15;
            if(gone)count=0;
            float fill=Mathf.Round(Mathf.Clamp01(count/(kind==ArmWeapon.Shield?100f:input.Socket(arm).def.magazineCapacity))*(length-6));
            if(count>0){
                fill=Mathf.Max(1f,fill);
                Ink(x-3,y+length-2-fill,6,fill,tone);
            }
            WeaponMark(icon+1,y+38,kind,GaugeShade);
            WeaponMark(icon,y+37,kind,tone);
            var number=gone?"--":Counts[Mathf.Clamp(count,0,Counts.Length-1)];
            if(!gone&&kind==ArmWeapon.Flak)number+="+"+Counts[unit.Fire.orders.FlakSpare(arm)];
            if(!gone&&kind==ArmWeapon.Shield)number+="%";
            var label=new Rect(X(x-28),Y(y+length+1),56,22);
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
                Gauge(left,top,1,Instrument(1));
                Gauge(right,top,0,Instrument(0));
            }finally{
                Text.Font=font;Text.Anchor=anchor;Text.WordWrap=wrap;GUI.color=before;
            }
        }
    }
}
