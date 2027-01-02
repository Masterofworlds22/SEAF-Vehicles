using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Patriot;
using RimWorld;
using SuperDestroyer;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;
using K=SuperDestroyer.StratagemKind;

namespace RetrofitProof {
    // Only the isolated range loads this assembly. No direct vehicle spawning or
    // SD contract injection. Pay at the table, activate a ship and release balls.
    internal static partial class Program {
        static readonly K[] factoryKinds={(K)45,(K)20001,(K)20002,(K)20003};
        static readonly int[] factoryIds={45,49,51,55};
        static int FactoryNumber(K k){
            Require(ExosuitAPI.TryGetFactoryId(k,out int id)&&id==factoryIds[Array.IndexOf(factoryKinds,k)],"factory registry "+k);
            return id;
        }
        static readonly string[] factoryIcons={"Patriot45","Emancipator49","Lumberer51","Breakthrough55"};
        static IntVec3 FactoryCell(IntVec3 middle,int index)=>middle+new IntVec3(index*6-9,0,0);
        static void FactoryCatalogue(){
            if(mode=="factorybare"){
                Require(!ModsConfig.IsActive("mow.seafweapons.lite"),"unexpected Lite");
                LogLine("Minimal active packages "+string.Join(", ",LoadedModManager.RunningModsListForReading.Select(m=>m.PackageId)));
            }
            NativeCatalogue();
            RegistryChecks();
            foreach(int old in factoryIds.Skip(1))Require(!ExosuitAPI.TryGetFactoryId((K)old,out _),"retired ID "+old);
            var codes=new[]{"LDRULDD","LDRULDU","LDRURLU","LDRLRDU"};
            var supply=Dialog_SDContract.EligibleKinds(SDLoadoutCategory.Supply);
            var textures=new HashSet<Texture>();
            for(int i=0;i<factoryKinds.Length;i++){
                var k=factoryKinds[i];
                Require(SDService.CatalogueKinds.Count(x=>x==k)==1&&supply.Count(x=>x==k)==1,"supply catalogue "+k);
                var defs=DefDatabase<StratagemDef>.AllDefsListForReading;
                Require(defs.Count(entry=>entry.kind==k)==1,"kind collision "+k);
                var d=StratagemDef.For(k);
                Require(d.defName=="SEAF_EXO"+FactoryNumber(k)+"_Deployment","definition mapping "+k);
                Require(d.authoredCode&&d.code==codes[i]&&defs.Count(x=>x.code==d.code)==1,"distinct code "+k+" "+d.code);
                Require(d.inclusionCost==2500&&d.callInTicks==96&&d.effectTicks==144&&d.cooldownTicks==0,"terms "+k);
                Require(SDService.UsesStoredCooldown(k)&&!EquipmentCatalogue.IsWeapon(k),"independent charge "+k);
                Require(SDService.TryQuote(new[]{k},out int quote,out var why)&&quote==3500,"default single quote "+k+" "+quote+" "+why);
                string name=factoryIcons[i];
                Require(d.iconPath=="UI/"+name,"icon binding "+k);
                Require(SDCommands.ShortLabel(k)==name.Substring(0,name.Length-2),"compact model caption "+k);
                Texture2D Load(string part){
                    var icon=ContentFinder<Texture2D>.Get("UI/"+part+name,false);
                    Require(icon!=null&&icon!=BaseContent.BadTex&&icon!=BaseContent.WhiteTex&&icon.width==icon.height&&textures.Add(icon),
                        "missing, shared or non-square art "+part+name);
                    return icon;
                }
                var main=Load("");var white=Load("White/");
                Require(SDCommands.Icon(k)==main&&SDCommands.WhiteIcon(k)==white,"catalogue/white binding "+k);
                Require(SDStratagemButton.CommandPhaseTexture(main,false)==Load("Phases/Native/")&&
                        SDStratagemButton.CommandPhaseTexture(main,true)==Load("Phases/Ivory/"),"phase fallback "+k);
                Require(SDCommands.IconFrameColor(k)==SDCommands.IconFrameColor(factoryKinds[0]),"support border "+k);
                LogLine($"EXO {k} {d.code} {d.iconPath} {main.width}px {quote} including ship");
            }
            Require(SDService.TryQuote(factoryKinds,out int all,out var reason)&&all==11000,"default combined quote "+all+" "+reason);
            Require(!SDService.TryQuote(new[]{factoryKinds[0],factoryKinds[0]},out _,out _),"duplicate rejected");
        }

        static IEnumerable<int> BuyFactoryContract(K[] kinds=null){
            kinds??=factoryKinds;
            Require(SDService.TryQuote(kinds,out int price,out var reason),"quote "+reason);
            var terminal=map.listerThings.AllThings.Single(t=>t.def.defName=="SD_GalacticWarTable");
            Require(SDService.ContractTablePowered(terminal),"powered Galactic War Table");
            var buyer=map.mapPawns.FreeColonistsSpawned.Where(p=>p is not VehiclePawn&&GameComponent_SD.ConsoleReady(p,terminal)
                &&p.jobs.IsCurrentJobPlayerInterruptible()&&p.CurJob?.def.forceCompleteBeforeNextJob!=true)
                .OrderBy(p=>p.Position.DistanceTo(terminal.Position)).FirstOrDefault();
            Require(buyer!=null,"uncontracted operator");
            Find.Selector.ClearSelection();
            Find.Selector.Select(terminal,false,false);
            Focus(terminal.Position,10);
            Require(SDContractAccess.RequestSelection(terminal,buyer),"operator opens War Table");
            var panel=Find.WindowStack.Windows.OfType<Dialog_SDContract>().Single();
            foreach(var f in Step(4200,()=>ContractTableSessions.AtOwnedStation(buyer,terminal)))yield return 0;
            Require(ContractTableSessions.AtOwnedStation(buyer,terminal),"operator reached table "+buyer.Position+" "+buyer.CurJobDef);
            // The supplied start has about 6,000 silver. Add loose silver only
            // in this disposable map. SD must still validate and debit it.
            int Available()=>GameComponent_SD.AvailableSilver(buyer).Sum(t=>t.stackCount);
            for(int n=0;n<80&&Available()<price;n++)Supply(buyer,ThingDefOf.Silver,ThingDefOf.Silver.stackLimit);
            int before=Available();
            Require(before>=price,"reachable test funds "+before);
            Require(panel.OpenPicker(0,0),"open picker");
            if(kinds!=factoryKinds){
                foreach(var k in kinds){
                    panel.SetPickerCategory(Dialog_SDContract.CategoryFor(k));
                    foreach(var f in Wait(4))yield return 0;
                    Require(panel.TryChoose(k,out var why),"native pick "+k+" "+why);
                    foreach(var f in Wait(4))yield return 0;
                }
            }else{
                panel.SetPickerCategory(SDLoadoutCategory.Supply);
                foreach(var f in Wait(6))yield return 0;
                var l=panel.LastLayout;
                Require(l!=null&&factoryKinds.All(k=>l.PickerIcons.ContainsKey(k)),"all four picker icons");
                var scroll=l.PickerScroll;
                float row=factoryKinds.Average(k=>l.PickerIcons[k].center.y);
                scroll.y=Mathf.Clamp(scroll.y+row-l.PickerGrid.center.y,l.CategoryStarts[SDLoadoutCategory.Supply],l.PickerContentHeight-l.PickerGrid.height);
                AccessTools.Field(typeof(Dialog_SDContract),"pickerScroll").SetValue(panel,scroll);
                foreach(var f in Wait(5))yield return 0;
                l=panel.LastLayout;
                LogLine($"War Table {Screen.width}x{Screen.height} scale={Prefs.UIScale} viewport={l.PickerGrid} scroll={l.PickerScroll}");
                foreach(var f in Shot("factory-supply"))yield return 0;
                foreach(var k in factoryKinds){
                    // A scrollable picker can show fewer rows than the family
                    // occupies at 720p with the larger in-game UI scale.
                    l=panel.LastLayout;
                    var icon=l.PickerIcons[k];
                    if(icon.yMin<l.PickerGrid.yMin||icon.yMax+20>l.PickerGrid.yMax){
                        scroll=l.PickerScroll;
                        float extra=Mathf.Clamp(l.PickerGrid.height-icon.height,0,20);
                        scroll.y=Mathf.Clamp(scroll.y+icon.center.y+extra/2-l.PickerGrid.center.y,0,l.PickerContentHeight-l.PickerGrid.height);
                        AccessTools.Field(typeof(Dialog_SDContract),"pickerScroll").SetValue(panel,scroll);
                        foreach(var f in Wait(4))yield return 0;
                        l=panel.LastLayout;
                        icon=l.PickerIcons[k];
                    }
                    LogLine($"Pointer area {k} {icon} within {l.PickerGrid}");
                    Require(l.PickerGrid.Contains(icon.center),"picker cannot reach "+k);
                    Require(panel.TryChoose(k,out var why),"pick "+k+" "+why);
                    foreach(var f in Wait(4))yield return 0;
                    var layout=panel.LastLayout;
                    Require(panel.DetailsKind==k,"wrong details "+k);
                    LogLine($"Picker {k} {layout.PickerIcons[k]} details={panel.DetailsKind} description={layout.DescriptionFits} stats={layout.StatisticsFits}");
                    if(k!=factoryKinds[0]||!layout.DescriptionFits||!layout.StatisticsFits)
                        foreach(var f in Shot("factory-detail-"+FactoryNumber(k)))yield return 0;
                    Require(layout.DescriptionFits&&layout.StatisticsFits,"catalogue text clipped "+k);
                    Require(layout.StatisticsText.Contains("1 delivery per hire")&&layout.StatisticsText.Contains((FactoryNumber(k) switch{49=>"100 rounds",51=>"25 shells",55=>"64 in reserve",_=>"14 rockets"})),"wrong ammo stats "+k);
                }
            }
            Require(panel.SelectedKinds.SequenceEqual(kinds),"selected slots retained");
            panel.BackToCards();
            foreach(var f in Shot(kinds==factoryKinds?"factory-contract":"native-contract"))yield return 0;
            Require(panel.Session.TryPreview(0,out int quote,out int balance,out string error)&&quote==price&&balance==before,"checkout "+error);
            Require(panel.PayReady(0,out error),"pay "+error);
            var paid=SDService.Registry.Queued(buyer).Single();
            Require(paid.paidValue==quote&&before-Available()==quote&&paid.loadout.SequenceEqual(kinds),"actual payment "+paid.paidValue);
            LogLine($"Paid contract {paid.id} at {terminal.Position} for {buyer.ThingID} at {buyer.Position}. Silver {before} -> {Available()}");
            panel.Close();
            buyer.drafter.Drafted=true;
            Find.Selector.ClearSelection();Find.Selector.Select(buyer,false,false);
            foreach(var f in Step(4))yield return 0;
        }

        static void FactoryStock(ContractRecord hire,int spent){
            var commands=SDCommands.Gizmos(hire.owner).OfType<Command_SDStatus>().ToArray();
            for(int i=0;i<factoryKinds.Length;i++){
                var k=factoryKinds[i];bool used=i<spent;
                var button=commands.Single(g=>g.icon==SDCommands.Icon(k)&&g.defaultLabel==SDCommands.ShortLabel(k));
                Require(button.whiteIcon==SDCommands.WhiteIcon(k)&&button.TopRightLabel==(used?"0/1":"1/1"),"gizmo stock "+k);
                Require(hire.sentryReadyTicks.ContainsKey(k)==used,"stamp "+k);
                Require(button.status().ready!=used&&SDService.Registry.Available(hire.owner,hire,k,out _)!=used,"availability "+k);
            }
        }

        static IntVec3 FactorySite(Pawn buyer){
            // A clear row keeps the four actual impact footprints independent.
            // Check the throw paths again after the ship has reached orbit.
            bool Clear(IntVec3 c)=>c.InBounds(map)&&!c.Fogged(map)&&c.Standable(map)&&!c.Roofed(map)&&
                c.GetEdifice(map)==null&&c.GetFirstPawn(map)==null&&!c.GetTerrain(map).IsWater&&
                !c.GetThingList(map).Any(t=>t.def.category==ThingCategory.Item);
            var start=buyer.Position+new IntVec3(0,0,-17);
            foreach(var mid in GenRadial.RadialCellsAround(start,18,true)){
                if(mid.DistanceTo(buyer.Position)<10||!CellRect.CenteredOn(mid,21,5).All(Clear))continue;
                if(!SDCommands.ValidateTarget(buyer,K.Activate,mid,SDCommands.Heading(buyer,mid),out _))continue;
                if(!factoryKinds.Select((k,i)=>(k,pos:FactoryCell(mid,i)))
                    .All(q=>SDCommands.ValidateTarget(buyer,q.k,q.pos,SDCommands.Heading(buyer,q.pos),out _)))continue;
                foreach(var c in CellRect.CenteredOn(mid,21,5)){
                    c.GetPlant(map)?.Destroy();
                    map.terrainGrid.SetTerrain(c,DefDatabase<TerrainDef>.GetNamed("PavedTile"));
                }
                LogLine($"Four-drop row at {mid}, operator at {buyer.Position}");
                return mid;
            }
            throw new InvalidOperationException("No visible four-drop row in reach of "+buyer.Position);
        }
        static CallRecord FactoryRelease(ContractRecord hire,K kind,IntVec3 cell){
            var registry=SDService.Registry;var buyer=hire.owner;
            Require(registry.TryReserve(buyer,hire,kind,out var why),"reserve "+kind+" "+why);
            Require(registry.CommitRelease(buyer,hire,kind,cell,SDCommands.Heading(buyer,cell),out var call,out why),"throw "+kind+" "+why);
            Require(call!=null&&call.kind==kind&&call.phase==CallPhase.Flight&&call.requested==cell,"signal ball "+kind);
            LogLine($"{Tick} release {kind} call={call.id} at {cell}");
            return call;
        }
        static void FactoryLimit(ContractRecord hire){
            var options=(PatriotSettings)AccessTools.Field(typeof(PatriotMod),"Options").GetValue(null);
            bool enabled=options.enabled;int maximum=options.maximum;
            try{
                options.enabled=true;options.maximum=1;
                foreach(var k in factoryKinds.Skip(1))
                    Require(!SDService.Registry.Available(hire.owner,hire,k,out _),"shared inbound limit "+k);
            }finally{options.enabled=enabled;options.maximum=maximum;}
        }
        static CallRecord[] FactoryRecords(ContractRecord hire)=>SDService.Registry.calls
            .Where(c=>c.contractId==hire.id&&factoryKinds.Contains(c.kind)).OrderBy(c=>c.id).ToArray();
        static void FactoryGrounded(ContractRecord hire){
            var arms=new[,]{{ArmWeapon.Gun,ArmWeapon.Rockets},{ArmWeapon.Autocannon,ArmWeapon.Autocannon},
                {ArmWeapon.Lumberer,ArmWeapon.Torch},{ArmWeapon.Flak,ArmWeapon.Shield}};
            int[,] count={{1000,14},{100,100},{25,500},{6,0}};
            int[] chassis={-1,0xfad538,0xb7ac9e,0x687f90},accent={-1,0x1e2022,0xf5a832,0xf5c631};
            var records=FactoryRecords(hire);
            var installed=AccessTools.Method(typeof(SealedTank),"Installed");
            Require(Fleet().Count==4&&records.Length==4&&records.Select(c=>c.target).Distinct().Count()==4,"four unique deliveries");
            for(int i=0;i<4;i++){
                var c=records[i];var k=factoryKinds[i];var suit=c.target as VehiclePawn;
                Require(c.kind==k&&c.phase==CallPhase.Complete&&c.emissionCursor==2&&c.presentationFirstContactTick==c.startTick+144,
                    "touchdown "+k+" "+c.phase+" "+c.result);
                Require(suit!=null&&suit.Spawned&&suit.Map==map&&suit.Position==c.requested&&suit.AllPawnsAboard.Count==0,"landed hull "+k);
                var tank=Tank(suit);
                LogLine($"Name {suit.Name} label {suit.Label} short {suit.LabelShort}");
                Require(Meter(suit,"factoryId")== FactoryNumber(k)&&!((bool)Get(tank,"rearm"))&&!((bool)Get(tank,"steel")),"factory state "+k);
                Require(Meter(suit,"rightGun")==0&&Meter(suit,"leftPod")==0,"no hidden factory magazines "+k);
                Require(Meter(suit,"flakSpare")== (i==3?64:0),"reserve shells "+k);
                for(int side=0;side<2;side++){
                    var arm=(ArmWeapon)installed.Invoke(tank,new object[]{side});
                    var socket=Socket(suit,side);
                    LogLine($"EXO {k} {suit.ThingID} at {suit.Position} side={side} {arm} {socket.def.defName} ammo={socket.shellCount}");
                    Require(arm==arms[i,side]&&socket.shellCount==count[i,side],"installed weapon and rounds "+k+" side "+side);
                    Require(arm==ArmWeapon.Shield?socket.loadedAmmo==null:socket.loadedAmmo!=null&&socket.def.magazineCapacity==socket.shellCount,
                        "correct magazine "+k+" side "+side);
                }
                Colors(Scheme(suit),chassis[i],-1,accent[i],-1,-1,-1,-1);
                Require(ExosuitAPI.TryGetConfiguration(suit,out var config)&&config.FactoryId==factoryIds[i]&&
                    config.RightArm==arms[i,0]&&config.LeftArm==arms[i,1]&&config.Roof=="Empty"&&config.Armor=="None"&&
                    !config.Steel&&!config.Chemfuel&&!config.Rearm&&config.Chassis==chassis[i]&&config.Accent==accent[i]&&
                    config.LeftColor==chassis[i]&&config.RightAccent==accent[i],"extension model snapshot "+k);
                ExosuitAPI.RefreshVisualState(Driver(suit));
                PaintFrame(suit);
                var pose=Get(Driver(suit),"Pose");
                Require((int)Get(pose,"FactoryId")== FactoryNumber(k)&&((ArmWeapon[])Get(pose,"Kits")).SequenceEqual(new[]{arms[i,0],arms[i,1]}),
                    "rendered factory loadout "+k);
                Require(!SDService.Registry.TryReserve(hire.owner,hire,k,out _)&&!SDSequencer.CanQueue(hire.owner,hire,k,out _),"spent "+k);
                Require(!SDService.Registry.CommitRelease(hire.owner,hire,k,c.beacon,c.heading,out var replay,out _)&&replay==null,"no replay "+k);
            }
            FactoryStock(hire,4);
            Require(!hire.reservation&&FactoryRecords(hire).Length==4,"no duplicate calls");
        }

        // factorycalls saves four simultaneous descents, then watches the live
        // landings. factoryresume repeats the arrivals from disk and saves once
        // parked. factorylanded loads the parked state. factorydirect instead
        // runs the native sequential queue from a fresh map, without a reload.
        static void CloseRangeLog(){
            // External Workshop metadata warnings may open this on load.
            // Keep the original player log and inspect it in the run audit.
            foreach(var window in Find.WindowStack.Windows.Where(w=>w.GetType().Name=="EditWindow_Log").ToArray())window.Close(false);
        }
        static IEnumerable<int> FactoryCalls(){
            manual=true;
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            bool resume=mode is "factoryresume" or "factorymigration",landed=mode=="factorylanded",direct=mode=="factorydirect";
            bool queued=mode=="factoryqueue",flight=mode=="factoryflight";
            var reg=SDService.Registry;
            CloseRangeLog();
            FactoryCatalogue();
            if(!resume&&!landed&&!queued&&!flight){
                Require(Fleet().Count==0,"empty range");
                foreach(var f in Step(12))yield return 0;
                foreach(var f in BuyFactoryContract())yield return 0;
            }
            var hire=reg.contracts.Single(h=>h.loadout!=null&&h.loadout.SequenceEqual(factoryKinds));
            var caller=hire.owner;
            IntVec3 mid;
            if(!resume&&!landed&&!queued&&!flight){
                if(caller.Position.Roofed(map)){
                    var outside=GenRadial.RadialCellsAround(caller.Position,22,true).First(p=>p.InBounds(map)&&p.Standable(map)&&
                        !p.Roofed(map)&&!p.Fogged(map)&&caller.CanReach(p,PathEndMode.OnCell,Danger.Some));
                    caller.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,outside));
                    foreach(var f in Step(1400,()=>caller.Position==outside))yield return 0;
                    Require(caller.Position==outside,"operator outdoors");
                }
                mid=FactorySite(caller);
                var activation=FactoryRelease(hire,K.Activate,mid);
                foreach(var f in Step(1800,()=>hire.state==ContractState.Operational))yield return 0;
                Require(reg.Active(caller)==hire&&activation.phase==CallPhase.Complete,"ship on station "+activation.phase+" "+activation.result);
                FactoryStock(hire,0);
                Focus(mid,9f);
                foreach(var f in Shot("factory-ready"))yield return 0;

                Require(reg.TryReserve(caller,hire,factoryKinds[0],out var why),"reserve and cancel "+why);
                reg.ReleaseReservation(hire,caller);
                FactoryStock(hire,0);
                for(int i=0;i<4;i++){
                    var k=factoryKinds[i];var cell=FactoryCell(mid,i);
                    var heading=SDCommands.Heading(caller,cell);
                    Require(SDCommands.ValidateTarget(caller,k,cell,heading,out var err),"target "+k+" "+err);
                    var area=SDCommands.Footprint(map,k,cell,heading);
                    Require(area.Count==9&&CellRect.CenteredOn(cell,3,3).All(p=>area.Contains(p)),"3x3 preview "+k);
                    if(direct){
                        Require(SDSequencer.TryEnqueue(caller,hire,k,cell,out err),"queue "+k+" "+err);
                        Require(!SDSequencer.CanQueue(caller,hire,k,out _),"no duplicate in queue "+k);
                    }else{
                        var signal=FactoryRelease(hire,k,cell);
                        Require(hire.sentryReadyTicks[k]==signal.committedTick,"debit on release "+k);
                        FactoryStock(hire,i+1);
                        if(i==0){
                            FactoryLimit(hire);
                            Require(!SDCommands.ValidateTarget(caller,factoryKinds[1],cell,heading,out _),"shared overlap gate");
                        }
                    }
                }
                if(direct){
                    Require(SDSequencer.Inspect(caller).Count==4,"four orders");
                    foreach(var f in Shot("factory-queue"))yield return 0;
                    foreach(var f in Step(3800,()=>SDSequencer.Inspect(caller).Count==0,8))yield return 0;
                    var list=FactoryRecords(hire);
                    Require(list.Length==4&&list.Select(c=>c.committedTick).Distinct().Count()==4,"four sequential releases "+list.Length);
                }else{
                    var list=FactoryRecords(hire);
                    Require(list.Length==4,"four paid calls");
                    foreach(var f in Step(620,()=>list.All(c=>c.phase==CallPhase.Effect&&Tick-c.startTick>=63),4))yield return 0;
                }
            }else{
                var saved=FactoryRecords(hire);
                Require(saved.Length==(queued?1:4),"saved call count "+saved.Length);
                mid=saved[0].requested+new IntVec3(9,0,0);
                if(queued){
                    var head=SDSequencer.Inspect(caller);var job=caller.CurJob;
                    Require(head.Count==3&&head.Kind==factoryKinds[1]&&head.ContractId==hire.id&&hire.reservation&&
                        hire.preparedKind==head.Kind&&job?.def.defName=="SD_EnterCode"&&job.count==hire.id&&
                        job.targetB.Cell.x==(int)head.Kind&&SDSequencer.OwnsHoldJob(caller,job),"restored code, queue and hold job");
                    Require(saved[0].kind==factoryKinds[0],"first signal");
                    LogLine($"Restored {head.Count} orders, active {head.Kind} at {head.EntryElapsed}/{head.EntryTicks}, job {job.targetB}.");
                    Save();
                    foreach(var f in Step(3800,()=>SDSequencer.Inspect(caller).Count==0,8))yield return 0;
                    var list=FactoryRecords(hire);
                    Require(list.Length==4&&list.Select(c=>c.committedTick).Distinct().Count()==4,"resumed queue "+list.Length);
                }
                if(flight){
                    Require(saved.All(c=>c.phase==CallPhase.Flight),"four active thrown beacons");
                    Save();
                    foreach(var f in Step(620,()=>saved.All(c=>c.phase==CallPhase.Effect&&Tick-c.startTick>=63),4))yield return 0;
                }
            }
            var calls=FactoryRecords(hire);
            Require(reg.Active(caller)==hire&&hire.paidValue==11000&&hire.state==ContractState.Operational,"retained contract");
            Require(calls.Length==4&&calls.Select(c=>c.kind).SequenceEqual(factoryKinds),"call order");
            for(int i=0;i<calls.Length;i++){
                var c=calls[i];
                LogLine($"{Tick} call={c.id} kind={c.kind} phase={c.phase} release={c.committedTick} beacon={c.landedTick} descent={c.startTick} age={Tick-c.startTick} result={c.result}");
                Require(c.map==map&&c.requested==FactoryCell(mid,i)&&hire.sentryReadyTicks[c.kind]==c.committedTick,"stock and target "+c.kind);
            }
            CloseRangeLog();
            if(!landed&&!direct&&!queued){
                Require(Fleet().Count==0,"no early arrival");
                foreach(var c in calls){
                    Require(c.phase==CallPhase.Effect&&c.emissionCursor==1&&Tick-c.startTick>=60&&Tick-c.startTick<144&&
                        c.startTick-c.landedTick==96&&c.endTick==c.startTick+144&&c.beacon==c.requested,"in flight "+c.kind);
                    var state=StratagemPhases.For(hire,c.kind,map);
                    Require(state.Phase==SDStratagemPhase.Inbound&&state.CallId==c.id,"inbound indicator "+c.kind+" "+state.Phase);
                }
                FactoryStock(hire,4);
                if(!resume&&!flight)Save();
                foreach(var f in Step(100,()=>calls.Max(c=>Tick-c.startTick)>=122,2))yield return 0;
                var centers=calls.Select(c=>(Vector3)Call("FlightAt",c,(float)(Tick-c.startTick),Vector3.zero,0f)).ToArray();
                var center=centers.Aggregate(Vector3.zero,(a,b)=>a+b)/centers.Length;
                float zoom=Mathf.Max(8f,centers.Max(p=>Mathf.Max(Mathf.Abs(p.x-center.x)*.59f,Mathf.Abs(p.z-center.z)))+3f);
                Focus(center.ToIntVec3(),zoom);
                foreach(var f in Shot("factory-descent"))yield return 0;
            }
            Find.Selector.ClearSelection();
            Focus(mid,8.2f);
            if(!landed)foreach(var f in Step(640,()=>calls.All(c=>c.phase is CallPhase.Complete or CallPhase.Cancelled),4))yield return 0;
            foreach(var f in Step(210))yield return 0;
            foreach(var f in Shot("factory-lineup"))yield return 0;
            FactoryGrounded(hire);
            if(resume)Save();
            Find.Selector.Select(caller,false,false);
            foreach(var f in Shot("factory-used"))yield return 0;
            LogLine($"Four distinct factory arrivals, correctly stocked, no repeat delivery. {mode} at {Tick}");
        }
    }
}
