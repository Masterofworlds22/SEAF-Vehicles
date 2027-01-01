using System;
using System.Globalization;
using Patriot.Walker;
using UnityEngine;
using Verse;

namespace Patriot {
    public sealed partial class PatriotUpgrades {
        // ITabs are shared. Only the selected hull owns applied paint.
        readonly PaintPreview preview=new();
        bool painting,validHex;
        PaintScheme draft;
        PaintZone zone;
        string hex;
        int view;
        static readonly string[] zoneNames={"Chassis","Panels","Accent","Left arm","Left stripe","Right arm","Right stripe"};
        static readonly string[] parents={"Factory","Chassis","Chassis","Panels","Accent","Panels","Accent"};
        static readonly string[] zoneTips={
            "Cab, roof and fitted body armor. Linked colors follow this swatch.",
            "Shoulders, knee plates and leg armor. Both arm housings follow this color by default.",
            "Hatch and knee markings. Both arm stripes follow this color by default.",
            "Pilot's left shoulder, housing and fitted armor. Stays with the socket after a swap.",
            "Bands and stripes on the pilot's left arm.",
            "Pilot's right shoulder, housing and fitted armor. Stays with the socket after a swap.",
            "Bands and stripes on the pilot's right arm."
        };
        static readonly string[] presetNames={"Factory","Emancipator","Lumberer","Breakthrough"};
        static readonly PaintScheme[] presets={
            default,Exosuits.Finish(49),Exosuits.Finish(51),Exosuits.Finish(55)
        };
        static readonly int[] swatches={
            0xf0eee3,0xd0d9df,0x959b9e,0x686f77,0x3c414a,0x1e2022,0x7f0a0a,0xca3831,
            0xf99334,0xfad538,0xb7ac9e,0x909a60,0x448070,0x357ba5,0x30507e,0x834c8b
        };
        static readonly string[] views={"Front","Front quarter","Side","Rear quarter","Rear","Rear quarter","Side","Front quarter"};
        static readonly string[] channelNames={"R","G","B"};
        static Color Chip(int rgb)=>new(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f);
        static int Swatch(PaintScheme p,PaintZone z,bool steel){
            int value=p.Resolve(z);
            if(value!=0)return value&0xffffff;
            return z is PaintZone.Accent or PaintZone.LeftAccent or PaintZone.RightAccent?0xf5c631:
                steel?0x696969:0x7c7e80;
        }
        static bool PaintButton(Rect r,string caption,string control,bool emphasis=false,bool enabled=true){
            bool hover=enabled&&Mouse.IsOver(r);
            Frame(r,hover?Hover:enabled&&emphasis?Brown:Surface,enabled&&emphasis?Gold:hover?Pale:Line);
            Center(r,caption,!enabled?Muted:emphasis?Gold:Pale);
            return Click(r,control,enabled);
        }
        void OpenPaint(SealedTank suit){
            painting=true;view=0;zone=PaintZone.Chassis;draft=suit.Paint;
            scroll=Vector2.zero;
            RefreshHex(suit.steel);
        }
        void LeavePaint(){
            if(!painting)return;
            painting=false;preview.Release();draft=default;scroll=Vector2.zero;
        }
        void RefreshHex(bool steel){
            hex=Swatch(draft,zone,steel).ToString("X6",CultureInfo.InvariantCulture);
            validHex=true;
            if(GUI.GetNameOfFocusedControl()=="PatriotPaintRGB")GUI.FocusControl(null);
        }
        void SetColor(int stored,bool steel){
            draft=draft.With(zone,stored);
            RefreshHex(steel);
        }
        void DrawPaint(SealedTank suit,float mid,float w,float h){
            // At 720p with a large UI the inspect pane leaves about 240
            // logical pixels. Put the actions under the preview in that case.
            bool shortTab=h<350;
            float top=shortTab?38:h<420?45:52,bottom=h<420?7:14;
            float available=h-top-bottom;
            var area=new Rect(14,top,mid-22,available-(shortTab?39:0));
            Label(new Rect(18,shortTab?1:5,mid-126,36),Exosuits.Name(suit.factoryId),Pale,GameFont.Medium);
            Right(new Rect(mid-106,shortTab?3:8,96,32),"Paint",Gold,GameFont.Medium);
            Frame(area,new Color(.06f,.091f,.114f),Line);
            float y=shortTab?area.center.y-15:area.yMax-40;
            if(PaintButton(new Rect(area.x+12,y,46,30),"<","Paint.Prev"))view=(view+7)%8;
            if(PaintButton(new Rect(area.xMax-58,y,46,30),">","Paint.Next"))view=(view+1)%8;
            if(!shortTab)Center(new Rect(area.x+62,y,area.width-124,30),views[view],Muted);
            float x=mid+9,width=w-mid-26;
            // Presets set colors only. Armament, fitted plates, jobs and costs
            // remain native VF state. All changes stay local until Apply.
            float step=(width-22)/4;
            for(int i=0;i<presets.Length;i++){
                var r=new Rect(x+i*step,shortTab?5:9,step-4,shortTab?28:30);
                // Slot zero restores this chassis. Its regular slot offers Patriot gray instead.
                int own=suit.factoryId switch{49=>1,51=>2,55=>3,_=>0};
                int index=i==0?own:i==own?0:i;
                string label=i!=0&&index==0?"Patriot":presetNames[i];
                if(PaintButton(r,label,"Paint.Preset."+i,draft==presets[index])){
                    draft=presets[index];RefreshHex(suit.steel);
                }
            }
            float listWidth=Mathf.Floor(width*.417f);
            var list=new Rect(x,top,listWidth,available-(shortTab?0:46));
            var editor=new Rect(list.xMax+9,top,width-listWidth-9,list.height);
            DrawZones(list,suit.steel);
            DrawPicker(editor,suit.steel,Exosuits.Finish(suit.factoryId).Chassis);
            var stage=shortTab?new Rect(area.x+62,area.y+5,area.width-124,area.height-10)
                :new Rect(area.x+12,area.y+10,area.width-24,area.height-60);
            if(!preview.Draw(suit,draft,view,stage))Center(stage,"Preview unavailable",Muted);
            if(shortTab){x=area.x;width=area.width;y=area.yMax+6;}
            if(!validHex)Label(new Rect(x,y,width-222,32),shortTab?"Six hex digits":"Enter six hex digits",Rust);
            else Label(new Rect(x,y,width-222,32),draft!=suit.Paint?"Unsaved paint":"Current paint",Muted);
            if(PaintButton(new Rect(x+width-217,y,91,33),"Cancel","Paint.Cancel"))LeavePaint();
            if(PaintButton(new Rect(x+width-119,y,119,33),"Apply paint","Paint.Apply",true,validHex&&draft!=suit.Paint)){
                suit.Paint=draft;
                LeavePaint();
            }
        }
        void DrawZones(Rect box,bool steel){
            Frame(box,Surface,Line);
            Label(new Rect(box.x+12,box.y+2,100,24),"ZONE",Muted,GameFont.Tiny);
            Right(new Rect(box.xMax-86,box.y+2,74,24),"SOURCE",Muted,GameFont.Tiny);
            float height=(box.height-32)/zoneNames.Length;
            for(int i=0;i<zoneNames.Length;i++){
                var z=(PaintZone)i;
                var row=new Rect(box.x+4,Mathf.Round(box.y+27+i*height),box.width-8,Mathf.Floor(height)-1);
                bool selected=zone==z;
                if(selected||Mouse.IsOver(row))Box(row,selected?Brown:Hover);
                if(selected)Box(new Rect(row.x,row.y,3,row.height),Gold);
                if(i==3||i==5)Box(new Rect(row.x,row.y-1,row.width,1),Line);
                float size=Mathf.Min(25,row.height-8);
                var color=new Rect(row.x+8,row.center.y-size/2,size,size);
                Frame(color,Chip(Swatch(draft,z,steel)),selected?Gold:Line);
                Label(new Rect(color.xMax+7,row.y,row.width-size-70,row.height),zoneNames[i],selected?Gold:Pale);
                bool pinned=draft.Raw(z)!=0;
                Right(new Rect(row.xMax-63,row.y,56,row.height),pinned?"Custom":parents[i],pinned?Green:Muted,GameFont.Tiny);
                if(Mouse.IsOver(row))TooltipHandler.TipRegion(row,zoneTips[i]);
                if(Click(row,"Paint.Zone."+z)){zone=z;RefreshHex(steel);}
            }
        }
        void ReadHex(string input){
            hex=input.StartsWith("#")?input.Substring(1):input;
            validHex=false;
            if(hex.Length==6&&int.TryParse(hex,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int rgb)){
                validHex=true;
                draft=draft.With(zone,PaintScheme.Store(rgb));
            }
        }
        void DrawPicker(Rect box,bool steel,int factoryChassis){
            Frame(box,Surface,Line);
            bool tight=box.height<242;
            float pad=tight?9:12,x=box.x+pad,w=box.width-2*pad,top=box.y+(tight?4:10);
            float entry=tight?79:89;
            Label(new Rect(x,top,w-entry-14,30),zoneNames[(int)zone],Pale,tight?GameFont.Small:GameFont.Medium);
            Right(new Rect(x+w-entry-17,top,15,30),"#",Muted);
            Text.Font=GameFont.Small;Text.Anchor=TextAnchor.MiddleLeft;
            GUI.SetNextControlName("PatriotPaintRGB");
            string typed=Widgets.TextField(new Rect(x+w-entry,top,entry,tight?27:30),hex,7);
            if(typed!=hex)ReadHex(typed);
            int current=Swatch(draft,zone,steel);
            float stride=(w+4)/8,chip=Mathf.Min(stride-4,(box.height-(tight?152:163))/2);
            float swatchY=top+(tight?31:Mathf.Clamp((box.height-210)/6,38,53));
            for(int i=0;i<swatches.Length;i++){
                var r=new Rect(x+i%8*stride,swatchY+(i/8)*(chip+4),stride-4,chip);
                bool selected=swatches[i]==current;
                Frame(r,Chip(swatches[i]),selected?Gold:Mouse.IsOver(r)?Pale:Line);
                if(selected){
                    Box(new Rect(r.x+3,r.yMax-6,r.width-6,4),Surface);
                    Box(new Rect(r.x+5,r.yMax-5,r.width-10,2),Gold);
                }
                if(Click(r,"Paint.Color."+i))SetColor(PaintScheme.Store(swatches[i]),steel);
            }
            float start=swatchY+2*chip+11;
            var follow=new Rect(x,box.yMax-(tight?32:40),w,tight?27:30);
            float band=(follow.y-4-start)/3;
            int before=Swatch(draft,zone,steel),after=0;
            for(int i=0;i<3;i++){
                int shift=(2-i)*8,n=(before>>shift)&255;
                float y=start+band*(i+.5f)-12;
                Label(new Rect(x,y,20,24),channelNames[i],Pale);
                Text.Anchor=TextAnchor.MiddleLeft;
                int level=Mathf.RoundToInt(Widgets.HorizontalSlider(new Rect(x+21,y,w-57,24),n,0,255,true,roundTo:1));
                Right(new Rect(x+w-34,y,34,24),level.ToString(),Pale);
                after|=level<<shift;
            }
            if(after!=before)SetColor(PaintScheme.Store(after),steel);
            bool linked=zone!=PaintZone.Chassis&&draft.Raw(zone)==0&&validHex;
            string source=parents[(int)zone].ToLowerInvariant();
            string label=zone==PaintZone.Chassis?"Use factory finish":linked?"Unlink from "+source:"Match "+source;
            // A linked swatch can be pinned before changing its parent. An
            // untouched factory material has no single RGB until painted.
            int reset=zone==PaintZone.Chassis?factoryChassis:0;
            if(PaintButton(follow,label,"Paint.Link",false,draft.Resolve(zone)!=reset||!validHex))
                SetColor(linked?PaintScheme.Store(current):reset,steel);
        }
    }
}
