using System;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.Sound;
using Job=Patriot.Fittings.Job;

namespace Patriot {
    public sealed partial class PatriotUpgrades:ITab {
        static readonly Color Gold=new(1,.805f,.31f),Pale=new(.91f,.95f,.97f),Muted=new(.64f,.73f,.78f),
            Green=new(.51f,.89f,.67f),Rust=new(1,.59f,.42f),Line=new(.24f,.31f,.35f),Surface=new(.105f,.135f,.157f),
            Blue=new(.12f,.18f,.22f),Hover=new(.18f,.26f,.30f),Brown=new(.242f,.204f,.116f);
        static readonly ExoSlot[] parts={ExoSlot.Core,ExoSlot.Roof,ExoSlot.RightArm,ExoSlot.Legs,ExoSlot.LeftArm};
        static readonly string[] partLabels={"Chassis","Roof","Right arm","Legs","Left arm"};
        const int PageSize=4;
        readonly ArmoryDiagram diagram=new();
        Fittings menu;
        Fitting chosen;
        ExoSlot section;
        int owner=-1,page;
        Vector2 scroll,details;
        public PatriotUpgrades(){
            labelKey="VF_TabUpgrades";
            size=new Vector2(920,516);
        }
        public override bool IsVisible=>Fittings.Eligible(SelPawn as VehiclePawn);
        protected override void UpdateSize(){
            size=new Vector2(Math.Min(936,UI.screenWidth),Mathf.Clamp(PaneTopY-38,1,514));
        }
        public override void OnOpen(){
            base.OnOpen();owner=-1;LeavePaint();
        }
        protected override void CloseTab(){
            LeavePaint();base.CloseTab();
        }
        public override void Notify_ClearingAllMapsMemory(){
            diagram.Release();LeavePaint();owner=-1;chosen=null;menu=null;
            base.Notify_ClearingAllMapsMemory();
        }
        void Choose(CompUpgradeTree tree,ExoSlot slot,Fitting target=null){
            section=slot;
            var list=menu.For(slot);
            var active=menu.Pending(tree);
            chosen=target??(active?.slot==slot?active:null);
            if(chosen==null&&list.Count!=0)
                chosen=Fitting.Single(slot)?menu.Equipped(tree,slot):list[0];
            page=chosen==null?0:list.IndexOf(chosen)/PageSize;
            details=Vector2.zero;
        }
        static void Box(Rect rect,Color color)=>Widgets.DrawBoxSolid(rect,color);
        static void Frame(Rect rect,Color fill,Color line)=>Widgets.DrawBoxSolidWithOutline(rect,fill,line,1);
        static void Label(Rect r,string value,Color color,GameFont font=GameFont.Small,
                          TextAnchor align=TextAnchor.MiddleLeft,bool wrap=false){
            var old=GUI.color;
            GUI.color=color; Text.Font=font;Text.Anchor=align;Text.WordWrap=wrap;
            Widgets.Label(r,value);
            GUI.color=old;
        }
        static void Center(Rect r,string value,Color color,GameFont font=GameFont.Small)=>
            Label(r,value,color,font,TextAnchor.MiddleCenter);
        static void Right(Rect r,string value,Color color,GameFont font=GameFont.Small)=>
            Label(r,value,color,font,TextAnchor.MiddleRight);
        static bool Click(Rect rect,string control,bool active=true){
            if(!Widgets.ButtonInvisible(rect)||!active)return false;
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            return true;
        }
        static void LineTo(Vector2 a,Vector2 b,Color tint,float width=1f){
            if(Event.current.type==EventType.Repaint&&(b-a).sqrMagnitude>.25f)Widgets.DrawLine(a,b,tint,width);
        }
        protected override void FillTab(){
            var v=SelPawn as VehiclePawn;
            if(!Fittings.Eligible(v))return;
            var tree=v.CompUpgradeTree;
            var tank=(SealedTank)v.CompFueledTravel;
            bool rebuild=menu==null||menu.tree!=tree.Props.def||menu.factoryId!=tank.factoryId;
            if(rebuild||v.thingIDNumber!=owner){
                if(rebuild)menu=new Fittings(tree.Props.def,tank.factoryId);
                LeavePaint();owner=v.thingIDNumber;
                var active=menu.Pending(tree);
                Choose(tree,active?.slot??ExoSlot.Core,active);
                scroll=Vector2.zero;
            }
            var tint=GUI.color;var anchor=Text.Anchor;var font=Text.Font;bool wrap=Text.WordWrap;
            // Keep Install and Replace visible at 720p. Long descriptions
            // can scroll independently of the schematic and action row.
            const float minimum=238;
            bool overflow=size.y<minimum||size.x<832;
            float w=Mathf.Max(812,size.x-(overflow?18:0)),h=Mathf.Max(minimum,size.y-(size.x<832?18:0));
            if(overflow)Widgets.BeginScrollView(new Rect(0,0,size.x,size.y),ref scroll,new Rect(0,0,w,h));
            try{
                float mid=Mathf.Round(w*.434f);
                if(painting){
                    DrawPaint(tank,mid,w,h);
                    return;
                }
                Label(new Rect(17,7,mid-(menu.Pending(tree)==null?100:182),36),Exosuits.Name(tank.factoryId),Pale,tank.factoryId!=45&&menu.Pending(tree)!=null?GameFont.Small:GameFont.Medium);
                var status=new Rect(mid-164,10,77,29);
                if(menu.Pending(tree) is {} pending){
                    Frame(status,Brown,Gold);Center(status,"View job",Gold);
                    if(Click(status,"Job"))Choose(tree,pending.slot,pending);
                }
                if(PaintButton(new Rect(mid-81,9,73,31),"Paint","Paint.Open",true))
                    OpenPaint(tank);
                // At high UI scale a 720p screen can have just 241 logical
                // pixels above the inspect pane. Keep every action reachable.
                bool shortTab=h<392;
                float top=shortTab?45:52,bottom=shortTab?5:14;
                var diagramRect=new Rect(14,top,mid-22,h-top-bottom);
                if(Event.current.type==EventType.Repaint)diagram.Ensure(tank);
                DrawDiagram(tree,diagramRect);
                var panel=new Rect(mid+10,0,w-mid-26,h-bottom);
                DrawHeader(tree,panel);
                if(chosen!=null){
                    float choices=shortTab?32:83,split=shortTab?82:146;
                    DrawOptions(tree,new Rect(panel.x,top,panel.width,choices));
                    DrawDetails(v,new Rect(panel.x,split,panel.width,panel.height-split));
                }else DrawProvision(v,new Rect(panel.x,top,panel.width,panel.height-top));
            }finally{
                if(overflow)Widgets.EndScrollView();
                Text.WordWrap=wrap;Text.Font=font;Text.Anchor=anchor;GUI.color=tint;
            }
        }
        void DrawDiagram(CompUpgradeTree tree,Rect r){
            Frame(r,new Color(.06f,.091f,.114f),Line);
            var grid=new Color(.14f,.208f,.24f,.48f);
            for(float x=r.center.x-24*Mathf.Floor((r.width/2-2)/24);x<r.xMax-1;x+=24)
                Box(new Rect(x,r.y+1,1,r.height-2),grid);
            for(float y=r.y+22;y<r.yMax-1;y+=24)Box(new Rect(r.x+1,y,r.width-2,1),grid);
            Rect Badge(int i){
                float width=i==3?68:90;
                float x=i switch{0 or 2=>r.x+12,3=>r.center.x-width/2,_=>r.xMax-12-width};
                return new Rect(x,i<2?r.y+12:r.yMax-42,width,30);
            }
            var image=diagram.Fit(new Rect(r.x+25,r.y+49,r.width-50,r.height-98));
            var hit=diagram.Hit(image,Event.current.mousePosition);
            var hover=hit;
            for(int i=0;i<parts.Length;i++)if(Mouse.IsOver(Badge(i)))hover=parts[i];
            var active=Fitting.Region(section);
            diagram.Draw(image,active,hover);
            if(!diagram.Ready)Center(image,"Select a part using the labels",Muted);
            for(int i=0;i<parts.Length;i++){
                var slot=parts[i];var badge=Badge(i);
                var color=slot==active?Gold:slot==hover?Pale:new Color(.42f,.56f,.62f);
                if(diagram.Ready)Leader(image,badge,slot,color);
                Frame(badge,slot==active?Brown:slot==hover?Hover:Surface,color);
                Center(badge,partLabels[i],slot==active?Gold:Pale);
                if(Click(badge,"Part."+slot))Choose(tree,slot);
            }
            // Keep the same IMGUI control when a drag leaves a lit pixel.
            if(Click(image,"Model",hit!=ExoSlot.None))Choose(tree,hit);
        }
        void Leader(Rect image,Rect badge,ExoSlot slot,Color tint){
            if(Event.current.type!=EventType.Repaint)return;
            var tip=diagram.Point(image,slot);
            void Dot(Vector2 p){
                Box(new Rect(p.x-3,p.y-3,7,7),Surface);
                Box(new Rect(p.x-2,p.y-2,5,5),tint);
            }
            void Wire(Vector2 a,Vector2 b){
                LineTo(a,b,new Color(.02f,.04f,.06f,.75f),3);
                LineTo(a,b,tint,1.5f);
            }
            if(slot==ExoSlot.Legs){
                var other=diagram.Point(image,slot,true);
                var branch=new Vector2(badge.center.x,tip.y);
                Wire(new Vector2(badge.center.x,badge.y),branch);
                Wire(tip,other);Dot(other);
            }else if(slot==ExoSlot.Core||slot==ExoSlot.Roof){
                float x=slot==ExoSlot.Core?badge.xMax-12:badge.x+12;
                var elbow=new Vector2(tip.x,Mathf.Min(tip.y,badge.yMax+Mathf.Abs(tip.x-x)));
                Wire(new Vector2(x,badge.yMax),elbow);Wire(elbow,tip);
            }else{
                bool right=slot==ExoSlot.RightArm;
                var elbow=new Vector2(right?image.x-11:image.xMax+11,tip.y);
                var bend=new Vector2(elbow.x,badge.y-26);
                Wire(bend,new Vector2(Mathf.Clamp(elbow.x+(right?26:-26),badge.x+8,badge.xMax-8),badge.y));
                Wire(bend,elbow);Wire(elbow,tip);
                if(diagram.OpenSocket(slot)){
                    Frame(diagram.Socket(image,slot),Surface,tint);
                    Box(new Rect(tip.x-7,tip.y-1,14,2),tint);
                    Box(new Rect(tip.x-1,tip.y-7,2,14),tint);
                    return;
                }
            }
            Dot(tip);
        }
        void DrawHeader(CompUpgradeTree tree,Rect r){
            bool core=section==ExoSlot.Core||section==ExoSlot.Armor;
            string title=section switch{
                ExoSlot.LeftArm=>"Left arm",ExoSlot.RightArm=>"Right arm",
                ExoSlot.Roof=>"Roof station",ExoSlot.Legs=>"Legs",_=>"Chassis"
            };
            Label(new Rect(r.x,7,r.width-200,37),title,Pale,GameFont.Medium);
            if(core){
                for(int i=0;i<2;i++){
                    var slot=i==0?ExoSlot.Core:ExoSlot.Armor;
                    var tab=new Rect(r.xMax-201+i*89,9,89,32);
                    bool on=section==slot;
                    if(on||Mouse.IsOver(tab))Box(tab,on?Brown:Hover);
                    if(on)Box(new Rect(tab.x,tab.yMax-2,tab.width,2),Gold);
                    Center(tab,i==0?"Core refits":"Armor",on?Gold:Pale);
                    if(Click(tab,"Group."+slot))Choose(tree,slot);
                }
            }else{
                string hint=section switch{
                    ExoSlot.LeftArm=>"Pilot fire    LMB",ExoSlot.RightArm=>"Pilot fire    RMB",
                    ExoSlot.Roof=>"Independent targeting",_=>"Drive motors"
                };
                Right(new Rect(r.xMax-215,10,188,32),hint,Muted);
            }
        }
        void DrawOptions(CompUpgradeTree tree,Rect r){
            var list=menu.For(section);
            bool paging=list.Count>PageSize;
            if(paging){
                for(int dir=-1;dir<=1;dir+=2){
                    var arrow=new Rect(dir<0?r.x:r.xMax-19,r.y,19,r.height);
                    if(page+dir<0||(page+dir)*PageSize>=list.Count)continue;
                    Frame(arrow,Mouse.IsOver(arrow)?Hover:Surface,Line);
                    Center(arrow,dir<0?"<":">",Pale);
                    if(Click(arrow,dir<0?"Back":"Next"))Choose(tree,section,list[(page+dir)*PageSize]);
                }
                r.x+=23;r.width-=46;
            }
            const float gap=7;
            int count=Math.Min(PageSize,list.Count);
            float width=(r.width-gap*(count-1))/count;
            for(int i=0;i<count&&page*PageSize+i<list.Count;i++){
                var option=list[page*PageSize+i];
                var cell=new Rect(r.x+i*(width+gap),r.y,width,r.height);
                bool on=option==chosen,over=Mouse.IsOver(cell);
                bool current=menu.Installed(tree,option),active=option==menu.Pending(tree);
                string locked=Fittings.Locked(tree,option.node);
                Frame(cell,on?Brown:over?Hover:Surface,on?Gold:over?Muted:Line);
                var tone=on?Gold:locked!=null?Muted:Pale;
                bool icons=cell.height>50;
                if(icons)Icon(new Rect(cell.center.x-22,cell.y+6,44,43),option,locked!=null);
                Center(new Rect(cell.x+1,cell.yMax-30,cell.width-2,26),option.caption,tone);
                var at=new Vector2(cell.xMax-15,cell.y+13);
                if(!icons){
                    if(current)Box(new Rect(cell.x+1,cell.y+1,cell.width-2,3),Green);
                }else if(current){
                    Widgets.DrawTextureFitted(new Rect(at.x-9,at.y-9,18,18),Widgets.CheckboxOnTex,1);
                }else if(locked!=null){
                    Frame(new Rect(at.x-4,at.y-6,8,9),Surface,Muted);
                    Box(new Rect(at.x-6,at.y-1,12,9),Muted);
                    Box(new Rect(at.x-1,at.y+1,2,5),Surface);
                }
                if(active)Box(new Rect(cell.x+1,cell.yMax-4,cell.width-2,3),Gold);
                if(locked!=null&&over)TooltipHandler.TipRegion(cell,locked);
                if(Click(cell,option.Id))Choose(tree,section,option);
            }
        }
        static void Icon(Rect r,Fitting f,bool locked){
            var previous=GUI.color;
            if(f.slot==ExoSlot.Armor&&!f.Factory){
                // Tiny overlapping plates with exposed bolts, or a continuous
                // shell. Keep both glyphs legible at the smallest tab size.
                bool bolted=f.node.key==PlateConversion.Bolted;
                Color edge=locked?Muted:Pale;
                Frame(new Rect(r.x+7,r.y+5,30,31),Line,edge);
                Box(new Rect(r.x+9,r.y+7,26,3),Muted);
                if(bolted){
                    Box(new Rect(r.x+7,r.y+20,30,2),Surface);
                    for(int i=0;i<4;i++)
                        Box(new Rect(r.x+11+18*(i%2),r.y+12+15*(i/2),4,4),edge);
                }else{
                    Box(new Rect(r.x+12,r.y+14,20,13),Surface);
                    Box(new Rect(r.x+15,r.y+17,14,7),Gold);
                }
            }else if(f.node?.key is "SEAF_RightBlank" or "SEAF_LeftBlank"||f.Factory&&f.slot is ExoSlot.Roof or ExoSlot.Armor){
                GUI.color=locked?Muted:Pale;
                Widgets.DrawTextureFitted(r.ContractedBy(5),TexButton.Minus,1);
            }else{
                var image=f.node!=null?f.node.UpgradeImage:f.stockWeapon==ArmWeapon.Autocannon?
                    ContentFinder<Texture2D>.Get("UI/Patriot/Arms/Autocannon"):Scene.WeaponIcon(f.stockWeapon);
                GUI.color=locked?new Color(.56f,.56f,.56f):Color.white;
                if(image!=null)Widgets.DrawTextureFitted(r,image,1);
            }
            GUI.color=previous;
        }
        static void StationReadout(VehiclePawn v,ExoSlot slot,Rect r){
            var fuel=(SealedTank)v.CompFueledTravel;
            string status,reading;
            if(slot==ExoSlot.Armor){
                string Rating(string key){
                    float value=v.statHandler.GetComponent(key).ArmorRating(DamageArmorCategoryDefOf.Sharp,out _);
#if SD_CE
                    return value.ToString("0.#")+" mm";
#else
                    return value.ToString("P0");
#endif
                }
                status=fuel.steel?"Repairable steel":"Titanium alloy";
                reading="Hull  "+Rating("Hull")+"    Limb  "+Rating("LegLeft");
            }else if(slot==ExoSlot.Roof){
                status=fuel.Station==Walker.RoofKit.Empty?"Empty mount":fuel.roofEnabled?"Auto-targeting on":"Auto-targeting off";
                reading=fuel.Station switch{
                    Walker.RoofKit.MachineGun=>$"Belt  {fuel.roofRounds} / {RoofDrive.Capacity}",
                    Walker.RoofKit.Flamer=>$"Fuel  {fuel.jetFuel} / {SealedTank.JetCapacity}",
                    Walker.RoofKit.Laser=>$"Heat  {fuel.HeatPercent}%",
                    _=>""
                };
            }else{
                bool left=slot==ExoSlot.LeftArm;
                var part=v.statHandler.GetComponent(left?"ArmLeft":"ArmRight");
                var turret=v.CompVehicleTurrets.GetTurret(left?"rockets":"rotary");
                status=part?.HealthPercent>0?"Socket  "+part.HealthPercent.ToString("P0"):"Socket destroyed";
                reading=fuel.Installed(left?1:0) switch{
                    ArmWeapon.Empty=>"No weapon",
                    ArmWeapon.Shield=>"Ballistic shield",
                    ArmWeapon.Flak=>$"Loaded  {turret.shellCount} / 6    Reserve  {fuel.FlakSpare(left?1:0)}",
                    ArmWeapon.Torch=>$"Fuel  {turret.shellCount} / 500",
                    ArmWeapon.GatlingLaser=>turret.shellCount>0?$"Heat  {CannonState.Limit-turret.shellCount} / {CannonState.Limit}":"Cooling",
                    _=>$"Ammo  {turret.shellCount:N0} / {turret.def.magazineCapacity:N0}"
                };
            }
            Label(new Rect(r.x,r.y,r.width*.5f,r.height),status,Muted);
            Right(new Rect(r.center.x,r.y,r.width*.5f,r.height),reading,Pale);
        }
        void DrawDetails(VehiclePawn v,Rect panel){
            var tree=v.CompUpgradeTree;
            var choice=chosen;
            var request=menu.Resolve(v,choice);
            var current=menu.Equipped(tree,section);
            bool fitted=menu.Installed(tree,choice),pending=request.job==Job.Cancel;
            bool restoring=choice.Factory&&!fitted&&current?.node!=null;
            bool removing=restoring||(pending?tree.upgrade.Removal:request.job==Job.Remove);
            bool needs=Fittings.Locked(tree,choice.node)!=null;
            var cost=request.node??menu.Bill(choice,current);
            bool conversion=cost?.key==PlateConversion.Order;
            string state=pending?"In progress":fitted?"Installed":needs?"Locked":
                request.job==Job.None?"Unavailable":"Available";
            float x=panel.x+14,w=panel.width-28,y=panel.y;
            Frame(panel,Surface,Line);
            bool small=panel.height<232,compact=panel.height<290;
            float title=small?26:46;
            Label(new Rect(x,y+(small?1:7),w-110,small?24:32),choice.title,Pale,small?GameFont.Small:GameFont.Medium);
            Right(new Rect(x+w-112,y+(small?1:9),112,small?24:30),state,pending?Gold:fitted?Green:needs?Muted:Pale);
            float floor=panel.yMax-(small?43:compact?60:68);
            float supplies=floor-(small?58:compact?73:84);
            var body=new Rect(x,y+title,w,supplies-y-title-(small?2:5));
            string description=conversion?cost.description:choice.description;
            Paragraph(body,description);
            if(small&&Mouse.IsOver(body))TooltipHandler.TipRegion(body,description);
            float line=supplies+(small?0:6),items=supplies+(small?23:35);
            Box(new Rect(x,supplies,w,1),Line);
            if(fitted&&Fitting.Single(section)&&!pending){
                Label(new Rect(x,line,w,25),section==ExoSlot.Armor?"Sharp armor at full condition":
                    choice.Factory?"Factory configuration":"Current configuration",Muted);
                StationReadout(v,section,new Rect(x,items,w,35));
                Box(new Rect(x,floor,w,1),Line);
                Label(new Rect(x,floor+(small?1:9),w,small?41:49),tree.Upgrading?"Finish or cancel the current job first.":
                    section==ExoSlot.Armor?"Select another option above to change the armor.":
                    "Select another option above to change this "+(section==ExoSlot.Roof?"mount.":"arm."),Muted,wrap:true);
                return;
            }
            bool service=cost!=null&&(!fitted||removing||pending);
            string subtext=pending?"Work left  "+tree.upgrade.WorkLeft.ToStringWorkAmount():
                service?"Work  "+cost.work.ToStringWorkAmount():"";
            Label(new Rect(x,line,w*.56f,25),subtext,Muted);
            float value=cost==null?0:Retrofit.MaterialValue(cost);
            if(value>0){
                string amount=removing?"-"+value.ToString("N0"):"+"+value.ToString("N0");
                Right(new Rect(x+w*.38f,line,w*.62f,25),"Market value  "+amount,removing?Rust:Green);
            }else if(Fitting.Single(section)&&current!=null)
                Right(new Rect(x+w*.36f,line,w*.64f,25),"Fitted  "+current.caption,Muted);
            var row=new Rect(x,items,w,35);
            if(removing||restoring)Label(row,section==ExoSlot.Armor?"Keeps the hull material. Some supplies will be lost.":
                choice.Factory?"Restores the standard loadout for this slot.":
                value>0?"Some materials are lost on removal.":"Restores the original finish.",Muted);
            else if(cost?.ingredients?.Count>0){
                int n=cost.ingredients.Count;
                for(int i=0;i<n;i++){
                    var m=cost.ingredients[i];
                    float span=Mathf.Min(w/n,113);
                    var item=new Rect(row.x+i*span,row.y,span,34);
                    Widgets.ThingIcon(new Rect(item.x,item.y+2,29,29),m.thingDef);
                    int held=pending?cost.MatchedItemCount(v,m.thingDef):0;
                    string label=pending?held+"/"+m.count:m.count.ToString();
                    Label(new Rect(item.x+34,item.y,item.width-34,34),label,held>=m.count?Green:Pale);
                    if(Mouse.IsOver(item))TooltipHandler.TipRegion(item,m.thingDef.LabelCap+"  × "+m.count);
                }
            }else if(service)Label(row,"No materials required",Muted);
            else if(fitted)Label(row,choice.Factory?"Standard configuration":"Fitted to this suit",Muted);
            Box(new Rect(x,floor,w,1),Line);
            var action=new Rect(x+w-158,floor+(small?5:14),158,small?33:40);
            var info=new Rect(x,floor+(small?1:8),w-172,small?41:51);
            if(pending){
                float left=tree.upgrade.WorkLeft;
                float done=1-Mathf.Clamp01(left/Math.Max(1,cost.work));
                string task=removing?restoring?"Removing "+current.caption:"Removing":
                    tree.StoredCostSatisfied?"Fitting":"Awaiting materials";
                Label(new Rect(info.x,info.y,info.width,28),task,Gold);
                Right(new Rect(info.x,info.y,info.width,28),done.ToString("P0"),Pale);
                var bar=new Rect(info.x,info.y+34,info.width,5);
                Box(bar,Line);bar.width*=done;Box(bar,Gold);
            }else{
                string hint=request.reason??(conversion?"Credits the fitted bolted kit.":
                    request.job==Job.Replace?"Replaces "+current.caption+" on completion.":
                    request.job==Job.Remove&&choice.Factory?"Removes "+current.caption+".":
                    request.job==Job.Fit&&value>0?"Haulers and constructors will fit this kit.":"");
                if(hint.Length>0)Label(info,hint,needs?Gold:Muted,wrap:true);
            }
            // Opening a prerequisite is navigation only. No job starts until
            // the player inspects that option and explicitly orders it.
            if(needs&&!tree.Upgrading&&menu.Find(Fittings.Missing(tree,choice.node)) is {} prior){
                Frame(action,Mouse.IsOver(action)?Hover:Blue,Muted);
                Center(action,"View "+prior.caption,Pale);
                if(Click(action,"Required"))Choose(tree,prior.slot,prior);
                return;
            }
            bool enabled=request.job!=Job.None;
            string verb=request.job switch{
                Job.Cancel=>"Cancel job",Job.Remove=>section==ExoSlot.Armor?"Remove plates":
                    choice.Factory?section==ExoSlot.Roof?"Remove weapon":"Restore factory":"Remove",
                Job.Replace=>conversion?"Weld plates":"Replace",Job.Fit=>"Install",_=>fitted?"Installed":needs?"Locked":"Unavailable"
            };
            bool warning=request.job is Job.Remove or Job.Cancel;
            var ink=enabled?(warning?Rust:Gold):Muted;
            Frame(action,enabled?(warning?new Color(.25f,.15f,.125f):Brown):Surface,enabled?ink:Line);
            if(enabled&&Mouse.IsOver(action))Box(action.ContractedBy(2),new Color(1,1,1,.08f));
            Center(action,verb,ink);
            if(enabled&&Click(action,"Action")){
                var targetMenu=menu;
                void Confirm(){
                    if(targetMenu.Execute(v,choice,request))SoundDefOf.Click.PlayOneShotOnCamera();
                    else SoundDefOf.ClickReject.PlayOneShotOnCamera();
                }
                if(request.job==Job.Remove&&value>0){
                    string fuel=cost.key=="SEAF_Chemfuel"?" Any remaining chemfuel will be lost.":"";
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "Remove "+cost.label+"? Only part of the materials will be recovered."+fuel,Confirm,true));
                }else Confirm();
            }
        }
        void Paragraph(Rect r,string text){
            Text.WordWrap=true;Text.Font=GameFont.Small;
            bool scrollable=Text.CalcHeight(text,r.width)>r.height;
            if(scrollable){
                // Show complete lines at rest even in the shortest scaled tabs.
                r.height=Mathf.Max(1,Mathf.Floor(r.height/Text.LineHeight))*Text.LineHeight;
                var viewport=new Rect(0,0,r.width-18,Text.CalcHeight(text,r.width-18)+2);
                Widgets.BeginScrollView(r,ref details,viewport);
                Label(viewport,text,Pale,GameFont.Small,TextAnchor.UpperLeft,true);
                Widgets.EndScrollView();
            }else Label(r,text,Pale,GameFont.Small,TextAnchor.UpperLeft,true);
        }
        void DrawProvision(VehiclePawn v,Rect r){
            Frame(r,Surface,Line);
            float x=r.x+16,w=r.width-32,y=r.y+12;
            Label(new Rect(x,y,w-111,34),"Stock motors",Pale,GameFont.Medium);
            Right(new Rect(x+w-100,y+2,100,30),"Installed",Green);
            Label(new Rect(x,y+44,w,84),"Destroying either leg makes the suit limp. The Steel retrofit lets constructors rebuild destroyed legs.",
                Pale,GameFont.Small,TextAnchor.UpperLeft,true);
            if(r.height<317){
                // Keep the motor status above the tab edge with scaled UI.
                for(int side=0;side<2;side++){
                    float health=v.statHandler.GetComponent(side==0?"LegLeft":"LegRight")?.HealthPercent??0;
                    float dx=x+side*w*.5f;
                    Label(new Rect(dx,y+119,w*.5f-10,25),(side==0?"Left leg   ":"Right leg   ")+health.ToString("P0"),health>0?Green:Rust);
                    Box(new Rect(dx,y+147,w*.5f-10,5),Line);
                    Box(new Rect(dx,y+147,(w*.5f-10)*Mathf.Clamp01(health),5),Green);
                }
                return;
            }
            Box(new Rect(x,y+127,w,1),Line);
            for(int i=0;i<2;i++){
                float top=y+144+i*56;
                float health=v.statHandler.GetComponent(i==0?"LegLeft":"LegRight")?.HealthPercent??0;
                Label(new Rect(x,top,160,24),i==0?"Left leg":"Right leg",Pale);
                Right(new Rect(x+w-110,top,110,24),health.ToString("P0"),health>0?Green:Rust);
                Box(new Rect(x,top+30,w,5),Line);
                Box(new Rect(x,top+30,w*Mathf.Clamp01(health),5),Green);
            }
            Label(new Rect(x,y+262,w,48),"Motor upgrades cannot be fitted yet.",Muted,wrap:true);
        }
    }
}
