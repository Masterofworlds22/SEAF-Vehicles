using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Vehicles;
using UnityEngine;
using Patriot;

namespace RetrofitProof {
    public sealed class Proof:Mod {
        public Proof(ModContentPack pack):base(pack){
            var root=Environment.GetEnvironmentVariable("PATRIOT_PROBE");
            if(string.IsNullOrWhiteSpace(root)||!Directory.Exists(root)||
                !Environment.GetCommandLineArgs().Contains("-NoWindow")||
                !Environment.GetCommandLineArgs().Any(x=>x.Contains(Path.Combine(root,"profile"),StringComparison.OrdinalIgnoreCase)))return;
            Program.Init(new Harmony("seaf.local.retrofitproof"),root);
        }
    }

    internal static partial class Program {
        static string root,mode,seed,backend;
        static Map map;
        static int done=-1,frame=0,assertions;
        static IEnumerator<int> test;
        static Type Scene=>typeof(PatriotMod).Assembly.GetType("Patriot.Scene",true);
        static int Tick=>Find.TickManager.TicksGame;
        static void LogLine(string s)=>File.AppendAllText(Path.Combine(root,"probe.log"),s+"\n");
        static void Require(bool ok,string why){if(!ok)throw new Exception("FAILED "+why);assertions++;}
        static void Equal(float n,float expected,string desc)=>Require(Math.Abs(n-expected)<.002f,desc+" was "+n+" expected "+expected);
        internal static void Init(Harmony h,string folder){
            root=folder;mode=Environment.GetEnvironmentVariable("PATRIOT_CASE");
            seed=Environment.GetEnvironmentVariable("PR_SEED");backend=Environment.GetEnvironmentVariable("PR_BACKEND");
            LogLine("Begin "+backend+" "+mode+" seed="+seed);
            Listen(h);
            if(LumberTest)ObserveLumberer(h);
            if(HangarTest)HangarHooks(h);
            if(mode.StartsWith("plates"))ObservePlateReservations(h);
            if(mode.StartsWith("battle"))BattleHooks(h);
            h.Patch(AccessTools.Method(typeof(UIRoot_Play),nameof(UIRoot_Play.UIRootOnGUI)),prefix:new HarmonyMethod(typeof(Program),nameof(Hide)));
            h.Patch(AccessTools.Method(typeof(Root_Play),"Update"),postfix:new HarmonyMethod(typeof(Program),nameof(Update)){priority=Priority.Last});
        }
        static void Update(){
            if(done>=0){if(++done>=5)Application.Quit();return;}
            if(Current.ProgramState!=ProgramState.Playing||LongEventHandler.AnyEventNowOrWaiting||Find.CurrentMap?.Disposed!=false)return;
            try{
                if(test==null){
                    map=Find.CurrentMap;Find.TickManager.Pause();
                    LogLine("Ready size="+map.Size+" tick="+Tick+" workers="+string.Join(" ",map.mapPawns.FreeColonists.Select(x=>x.ThingID+"@"+x.Position)));
                    test=Run().GetEnumerator();
                }
                if(++frame<14)return;
                if(mode=="ui"||HangarTest)TooltipHandler.ClearTooltipsFrom(new Rect(0,0,UI.screenWidth,UI.screenHeight));
                if(test.MoveNext())return;
                LogLine("Checks "+assertions+" frame "+frame+" tick "+Tick+"\nPASS");
                done=0;
            }catch(Exception ex){LogLine(ex.ToString());done=0;}
        }
        static void Save(){
            string saves=Path.GetFullPath(GenFilePaths.SavedGamesFolderPath);
            Require(string.Equals(saves.TrimEnd(Path.DirectorySeparatorChar),Path.Combine(root,"profile","Saves"),StringComparison.OrdinalIgnoreCase),"nonprivate path");
            GameDataSaveLoader.SaveGame("RetrofitProof");
            Require(File.Exists(Path.Combine(saves,"RetrofitProof.rws")),"save not found");
        }
        static ThingDef Def(string name)=>DefDatabase<ThingDef>.GetNamed(name);
        static List<VehiclePawn> Fleet()=>map.mapPawns.AllPawnsSpawned.OfType<VehiclePawn>().OrderBy(v=>v.thingIDNumber).ToList();
        static VehiclePawn Add(){
            var site=GenRadial.RadialCellsAround(map.Center,40,true).First(c=>
                CellRect.CenteredOn(c,3).All(q=>q.InBounds(map)&&q.Standable(map)&&!q.Fogged(map)&&q.GetEdifice(map)==null&&q.GetFirstPawn(map)==null)
                &&!Fleet().Any(v=>v.Position.DistanceTo(c)<8));
            var v=(VehiclePawn)AccessTools.Method(Scene,"NewPatriot").Invoke(null,new object[]{site,map,Rot4.South,false});
            LogLine("Placed "+v.ThingID+" at "+site);
            return v;
        }
        static SealedTank Tank(VehiclePawn v)=>(SealedTank)v.CompFueledTravel;
        static VehicleTurret Gun(VehiclePawn v)=>v.CompVehicleTurrets.GetTurret("rotary");
        static VehicleTurret Pod(VehiclePawn v)=>v.CompVehicleTurrets.GetTurret("rockets");
        static float Speed(VehiclePawn v)=>v.GetStatValue(VehicleStatDefOf.MoveSpeed);
        static float Mass(VehiclePawn v)=>v.GetStatValue(VehicleStatDefOf.Mass);
        static float Repair(VehiclePawn v)=>v.GetStatValue(VehicleStatDefOf.RepairRate);
        static float Sharp(VehiclePawn v,int i=0)=>v.statHandler.components[i].ArmorRating(DamageArmorCategoryDefOf.Sharp,out _);
        static float Blunt(VehiclePawn v,int i=0)=>v.statHandler.components[i].ArmorRating(DamageDefOf.Blunt.armorCategory,out _);
        static void State(VehiclePawn v){
            var t=Tank(v);
            LogLine($"{v.ThingID} speed={Speed(v)} mass={Mass(v)} repair={Repair(v)} armor={Sharp(v)}/{Sharp(v,2)} blunt={Blunt(v)} fuel={t.Props.fuelType.defName} {t.Fuel}/{t.FuelCapacity} allow={t.allowAutoRefuel} target={t.TargetFuelPercent} gun={Gun(v).shellCount} pod={Pod(v).shellCount} hp={string.Join("/",v.statHandler.components.Select(x=>x.Health))}");
        }
        static string[] keys={"SEAF_Steel","SEAF_Chemfuel","SEAF_Rearm","SEAF_SeamlessWelds","SEAF_AuxMachineGun","SEAF_AuxLaser","SEAF_AuxFlamer","SEAF_LeftGatling","SEAF_RightMissiles","SEAF_LeftBlank","SEAF_RightBlank","SEAF_Bolted","SEAF_Welded","SEAF_WeldBolted"};
        static UpgradeNode Node(VehiclePawn v,int i)=>v.CompUpgradeTree.Props.def.GetNode(keys[i]);
        static void Unlock(VehiclePawn v,int i){
            var comp=v.CompUpgradeTree;var node=Node(v,i);
            Require(!comp.NodeUnlocked(node)&&comp.PrerequisitesMet(node)&&!comp.Disabled(node),"initial "+keys[i]);
            comp.StartUnlock(node);
            comp.FinishUnlock(node);comp.ClearUpgrade();
            Require(comp.NodeUnlocked(node),"unlock "+keys[i]);
        }
        static void Uninstall(VehiclePawn v,int idx){
            var c=v.CompUpgradeTree;var n=Node(v,idx);
            Require(c.NodeUnlocked(n),"expected "+n.key);
            c.RemoveUnlock(n);c.FinishUnlock(n);c.ClearUpgrade();
            Require(!c.NodeUnlocked(n),"refund "+n.key);
        }
        static IEnumerable<int> Step(int maxTicks,Func<bool> until=null,int batch=16){
            int start=Tick;
            while(Tick-start<maxTicks){
                for(int j=0;j<batch&&Tick-start<maxTicks;j++){
                    if(until?.Invoke()==true)yield break;
                    Find.TickManager.DoSingleTick();
                }
                yield return 0;
            }
        }
        static bool Hide()=>mode=="ui"||HangarTest||mode.StartsWith("factory")||mode.StartsWith("shipgroup");
        static object Get(object obj,string name)=>AccessTools.Field(obj.GetType(),name).GetValue(obj);
        static object Driver(VehiclePawn v)=>((System.Collections.IDictionary)AccessTools.Field(Scene,"fleet").GetValue(null))[v];
        static (object frame,byte[] bytes) Paint(VehiclePawn v,int mask,int pixels){
            var d=Driver(v);Require(d!=null,"unregistered");
            var pose=Get(d,"Pose");var frame=Get(d,"frame");
            Require(frame!=null&&((int)Get(d,"Rejected"))==0,"unrendered");
            bool steel=(mask&1)==1;
            Require((Get(pose,"Finish").ToString()!="Factory")==steel&&(bool)Get(Tank(v),"steel")==steel,"steel state");
            Require((bool)AccessTools.Method(frame.GetType(),"Same").Invoke(frame,new object[]{pose}),"stale frame");
            var tex=(Texture2D)Get(frame,"texture");
            LogLine($"Rendered {v.ThingID} steel={steel} texture={tex.GetInstanceID()} width={tex.width} tick={Tick}");
            Require(tex.width==pixels,"texture size");
            return (frame,tex.GetRawTextureData());
        }
        static IEnumerable<int> Wait(int n){for(int i=0;i<n;i++)yield return 0;}
        static IntVec3 PavedSite(IntVec3 target){
            var site=GenRadial.RadialCellsAround(target,42,true).Where(c=>c.InBounds(map)&&!c.Fogged(map)).First(c=>
                CellRect.CenteredOn(c,13,7).All(q=>q.InBounds(map)&&q.Standable(map)&&!q.Fogged(map)&&!q.Roofed(map)&&q.GetEdifice(map)==null&&q.GetFirstPawn(map)==null&&!q.GetThingList(map).Any(t=>t.def.category==ThingCategory.Item)));
            foreach(var c in CellRect.CenteredOn(site,11,5)){
                c.GetPlant(map)?.Destroy();
                map.terrainGrid.SetTerrain(c,DefDatabase<TerrainDef>.GetNamed("PavedTile"));
            }
            return site;
        }
static object Call(string name,params object[] args)=>AccessTools.Method(Scene,name).Invoke(null,args);
        static string Motion(VehiclePawn v)=>Get(Get(Driver(v),"Cab"),"motion").ToString();
        static float Open(VehiclePawn v)=>(float)Get(Get(Get(Driver(v),"Pose"),"Cabin"),"Doors");
        static IEnumerable<int> Shot(string label){
            foreach(var f in Wait(6))yield return 0;
            ScreenCapture.CaptureScreenshot(Path.Combine(root,label+".png"));
            foreach(var f in Wait(5))yield return 0;
        }
        static void Focus(IntVec3 site,float zoom=3.48f){
            var cam=Find.CameraDriver;
            cam.config.sizeRange=new FloatRange(3f,65);
            cam.SetRootPosAndSize(site.ToVector3Shifted()+Vector3.forward*.96f,zoom);
        }
const string Reload="SEAF_RearmPatriot";
        static List<string> cues=new();
        const string AudioPrefix="SEAF_Patriot_Rearm";
        static void Listen(Harmony h){PilotHooks(h);
            var play=AccessTools.Method(typeof(Verse.Sound.SoundStarter),"PlayOneShot",new[]{typeof(SoundDef),typeof(Verse.Sound.SoundInfo)});
            h.Patch(play,prefix:new HarmonyMethod(typeof(Program),nameof(Cue)));
        }
        static void Cue(SoundDef __0,Verse.Sound.SoundInfo __1){
            if(__0?.defName?.StartsWith(AudioPrefix,StringComparison.Ordinal)!=true)return;
            var source=__1.Maker;
            // The game can advance a single tick after loading before the
            // first Update. Include a cue due on that exact tick.
            if(LumberTest&&map==null)map=source.Map;
            var holder=Fleet().Single(v=>v.Position==source.Cell);
            var driver=(JobDriver)JobOf(holder);
            var name=__0.defName.Substring(AudioPrefix.Length);
            string key=name+"@"+driver.ticksLeftThisToil;
            cues.Add(key);
            LogLine($"Cue {key} gameTick={Tick} vehicle={holder.ThingID} onMap={source.Map==map} camera={__1.IsOnCamera}");
            Require(source.Map==map&&!__1.IsOnCamera,"wrong sound source");
        }
        static void Sounds(params string[] expected){
            Require(cues.SequenceEqual(expected),"audio "+string.Join(",",cues)+" expected "+string.Join(",",expected));
            cues.Clear();
        }
        static ThingDef Bullets=>Def("Ammo_SEAF_EXO45_AP");
        static ThingDef Missiles=>Def("Ammo_SEAF_EXO45_HEAT");
        static Job Offer(Pawn p,VehiclePawn v)=>((WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed(Reload).Worker).JobOnThing(p,v,false);
        static int Total(ThingDef def)=>map.listerThings.ThingsOfDef(def).Where(t=>t.Spawned&&!t.Destroyed).Sum(t=>t.stackCount)+
            map.mapPawns.AllPawnsSpawned.Sum(x=>(x.carryTracker?.CarriedThing?.def==def?x.carryTracker.CarriedThing.stackCount:0)+
                (x.inventory?.innerContainer.TotalStackCountOfDef(def)??0));
        static void Supply(Pawn p,ThingDef def,int n){
            var item=ThingMaker.MakeThing(def);item.stackCount=n;
            Require(n<=def.stackLimit&&GenPlace.TryPlaceThing(item,p.Position,map,ThingPlaceMode.Near,out _),"supply "+def);
        }
        static void Switch(VehiclePawn v)=>Tank(v).CompGetGizmosExtra().OfType<Command_Toggle>().Single(x=>x.defaultLabel=="Auto-rearm").toggleAction();
        static object JobOf(VehiclePawn v)=>Get(Tank(v),"Service");
        static void Start(Pawn p,VehiclePawn v,ThingDef ammo,int n){
            var order=Offer(p,v);
            Require(order!=null&&order.targetB.Thing.def==ammo&&order.count==n,"order "+ammo+" from "+p.CurJobDef+" carrying="+p.carryTracker.CarriedThing+" found="+order);
            order.playerForced=true;p.jobs.StartJob(order,JobCondition.InterruptForced);
            Require(p.CurJobDef?.defName==Reload,"start "+ammo);
            LogLine("Job "+p.ThingID+" -> "+v.ThingID+" "+ammo+" x"+n+" at "+Tick);
        }
        static Pawn[] Workers(int count){
            var free=map.mapPawns.FreeColonists.Where(p=>p.Spawned&&!p.Downed).ToList();
            foreach(var p in free)p.drafter.Drafted=true;
            var pawns=free.Where(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)).Take(count).ToArray();
            Require(pawns.Length==count,"haulers");
            foreach(var p in pawns){
                p.drafter.Drafted=false;
                p.workSettings.EnableAndInitializeIfNotAlreadyInitialized();
                p.workSettings.DisableAll();
                p.needs.food.CurLevelPercentage=1;p.needs.rest.CurLevelPercentage=1;
            }
            return pawns;
        }
        static IEnumerable<int> ToWork(Pawn p,VehiclePawn v,int n){
            foreach(var f in Step(2200,()=>JobOf(v)!=null&&p.jobs.curDriver.ticksLeftThisToil<=n||p.CurJobDef?.defName!=Reload))yield return 0;
            Require(JobOf(v)!=null&&JobOf(v)==p.jobs.curDriver&&p.jobs.curDriver.ticksLeftThisToil==n,"not in wait "+p.CurJobDef+" "+p.Position+" "+p.jobs.curDriver?.ticksLeftThisToil);
            foreach(var f in Wait(5))yield return 0;
        }
        static bool manual,record;
        static readonly bool[] down=new bool[2];
        static int direction=0,atFrame,fromTick;
        static VehiclePawn v;
        static Pawn operatorPawn;
        static IntVec3 site;
        static Vector3 target;
        static readonly int[] fires=new int[2],impacts=new int[2],dials=new int[2],symbols=new int[2];
        static readonly Dictionary<int,int> ordnance=new();
        static int hudArm=-1;
        static string failure;
        static string clip;
        static IntVec3 At(int x,int z)=>site+new IntVec3(x,0,z);
        static readonly List<string> table=new(),audioEvents=new();
        static void PilotHooks(Harmony h){
            HarmonyMethod P(string name)=>new HarmonyMethod(typeof(Program),name);
            h.Patch(AccessTools.Method(typeof(Verse.Sound.SoundStarter),"PlayOneShot",new[]{typeof(SoundDef),typeof(Verse.Sound.SoundInfo)}),prefix:P(nameof(ReportCue)));
            h.Patch(AccessTools.PropertyGetter(Scene,"HasFocus"),prefix:P(nameof(Focused)));
            h.Patch(AccessTools.PropertyGetter(Scene,"PointerPos"),prefix:P(nameof(Pointer)));
            h.Patch(AccessTools.PropertyGetter(Scene,"MouseTile"),prefix:P(nameof(Tile)));
            h.Patch(AccessTools.Method(Scene,"Key"),prefix:P(nameof(Key)));
            h.Patch(AccessTools.Method(Scene,"PilotFrame"),transpiler:P(nameof(ReplaceButton)));
            h.Patch(AccessTools.Method(typeof(TickManager),"TickManagerUpdate"),prefix:P(nameof(Clock)));
            h.Patch(AccessTools.Method(typeof(SelectionDrawer),"DrawSelectionOverlays"),prefix:P(nameof(Hide)));
            h.Patch(AccessTools.Method(typeof(UIRoot_Play),nameof(UIRoot_Play.UIRootOnGUI)),postfix:P(nameof(Ammo)));
            h.Patch(AccessTools.Method(Scene,"Fired"),postfix:P(ArmTrial?nameof(TrialLaunch):nameof(Arm)));
            h.Patch(AccessTools.Method(Scene,"Impact"),prefix:P(nameof(OnHit)));
            h.Patch(AccessTools.Method(Scene,"Gauge"),prefix:P(nameof(ReadGauge)));
            if(FactoryPilot)FactoryHooks(h);
            if(ArmTrial)ArmHooks(h);
            else h.Patch(AccessTools.Method(Scene,"Cartridge"),prefix:P(nameof(ReadIcon)));
        }
        static void ReportCue(SoundDef __0,Verse.Sound.SoundInfo __1){
            if(serviceCapture&&__0?.defName is string cue&&cue.StartsWith("SEAF_Patriot_")&&
                (cue.StartsWith("SEAF_Patriot_ACR")||cue.StartsWith("SEAF_Patriot_AT")))
                serviceLog.Add((Tick,cue.Substring("SEAF_Patriot_".Length)));
            if(record&&__0!=null&&(__1.Maker.Cell==v.Position||__0.defName.StartsWith("SD_")||__0.defName.StartsWith("SEAF_")))
                Emit("cue",-1,__0.defName);
        }
        static bool Clock()=>!manual;
        static bool Focused(ref bool __result){__result=true;return false;}
        static bool Pointer(ref Vector2 __result){__result=UI.MapToUIPosition(target);return false;}
        static void Ammo(){
            if(record&&mode!="ui"&&Event.current.type==EventType.Repaint)Call("DrawPilotAmmo");
        }
        static bool Tile(ref Vector3 ___pointerWorld,ref IntVec3 __result){___pointerWorld=target;__result=target.ToIntVec3();return false;}
        static bool Key(KeyCode __0,ref bool __result){
            __result=direction>0&&__0==KeyCode.W||direction<0&&__0==KeyCode.S;
            return false;
        }
        static bool Button(int i)=>(i==0||i==1)&&down[1-i];
        static IEnumerable<CodeInstruction> ReplaceButton(IEnumerable<CodeInstruction> ops){
            int replaced=0;
            foreach(var op in ops){
                if(op.operand is MethodInfo m&&m.DeclaringType==typeof(Input)&&m.Name=="GetMouseButton"){
                    op.operand=AccessTools.Method(typeof(Program),nameof(Button));replaced++;
                }
                yield return op;
            }
            if(replaced!=1)throw new Exception("Unexpected PilotFrame button count");
        }
        static void Hold(int side,bool state){
            down[side]=state;
            var e=new Event{type=state?EventType.MouseDown:EventType.MouseUp,button=1-side,mousePosition=UI.MapToUIPosition(target)};
            Call("PilotMouse",e);Emit(state?"press":"release",side);
        }
        static void Pilot(){
            var c=v.GetGizmos().OfType<Command_Action>().FirstOrDefault(x=>x.defaultLabel=="Pilot mode");
            Require(c!=null&&!c.Disabled,"pilot control "+c?.disabledReason);c.action();
            Require(Piloting,"pilot activation");
        }
        static bool Is(string property)=>(bool)AccessTools.PropertyGetter(Scene,property).Invoke(null,null);
        static bool Piloting=>Is("Piloting");
        static void Enter(){
            foreach(var w in Find.WindowStack.Windows.Where(w=>w.GetType().Name=="EditWindow_Log"||w is Dialog_MessageBox).ToArray())w.Close(false);
            Find.Selector.ClearSelection();Find.Selector.Select(v,false,false);
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            LogLine($"HUD {Screen.width}x{Screen.height} sky={map.skyManager.CurSkyGlow} center={site} {v.ThingID} pilot={v.AllPawnsAboard.Single().ThingID} windows={string.Join(",",Find.WindowStack.Windows.Select(w=>w.GetType().Name))}");
        }

        static void Fault(string s){if(failure==null){failure=s;LogLine("Violation "+s);}}
        static void Emit(string action,int side=-1,string note=""){
            if(record)audioEvents.Add($"{clip},{atFrame},{Tick-fromTick},{action},{side},{note}");
        }
        static void ReadGauge(float __0,int __2,int __3){
            if(!record)return;
            int i=hudArm=__2;
            dials[i]++;
            int reading=Kit(v,i)==ArmWeapon.Shield?Mathf.CeilToInt(Mount(v,i).HealthPercent*100):
                Kit(v,i)==ArmWeapon.GatlingLaser?ExpectedHeat(i):Socket(v,i).shellCount;
            // At either edge both instruments move to the open side. Keep the
            // right arm to the right of the left arm in all three layouts.
            float x=Mathf.Round(UI.MapToUIPosition(target).x*Prefs.UIScale)/Prefs.UIScale;
            float expected=x<88?(i==0?92:40):x>UI.screenWidth-88?(i==0?-40:-92):(i==0?64:-64);
            if((Kit(v,i)==ArmWeapon.Empty&&__3!=0)||__3!=reading||__0!=expected||x+__0<24||x+__0>UI.screenWidth-24)
                Fault("gauge "+clip+" arm="+i+" x="+__0+" value="+__3);
        }
        static void ReadIcon(bool __2){
            if(!record)return;
            if(hudArm<0||Kit(v,hudArm)==ArmWeapon.Empty||__2!=(Kit(v,hudArm)==ArmWeapon.Rockets))Fault("wrong symbol "+clip);
            else symbols[hudArm]++;
        }
        static void Arm(Thing __0,Thing __1,int __2,Vector3 __4,LocalTargetInfo __6){
            if(!record||__1!=v)return;
            int i=__2;
            var active=AccessTools.Field(typeof(PatriotMod).Assembly.GetType("Patriot.BrokenArm"),"firing").GetValue(null);
            var t=Socket(v,i);
            if(!ReferenceEquals(active,t))Fault("unscoped "+__0+" socket="+i);
            bool gun=Kit(v,i)==ArmWeapon.Gun;
            if(Kit(v,i)==ArmWeapon.Empty||Mount(v,i).Health<=0||t.ComponentDisabled)Fault("disabled fired");
            if(!FactoryPilot&&__0.def.defName!=(gun?"SEAF_EXO45_Round":"SEAF_EXO45_Rocket"))Fault("wrong round "+__0.def+" on "+i);
            var pos=(Vector3)Call("ExitFor",v,i,Vector3.zero);
            var opposite=(Vector3)Call("ExitFor",v,1-i,Vector3.zero);
            if((pos-__4).sqrMagnitude>.00001f||(opposite-__4).sqrMagnitude<.20f)Fault("projectile exit "+i+" ground="+__4+" native="+pos+" other="+opposite);
            var pose=Get(Driver(v),"Pose");
            if(gun&&(float)AccessTools.Method(pose.GetType(),"Runout").Invoke(pose,new object[]{i})>.00002f)Fault("off-axis barrel "+i);
            fires[i]++;ordnance[__0.thingIDNumber]=i;
            Emit("launch",i,$"{__0.def.defName} {__0.thingIDNumber} {__4.x-site.x-.5f:F4} {__4.z-site.z-.5f:F4}");
        }
        static void OnHit(Thing __0,Thing __1){
            if(!record||!ordnance.TryGetValue(__0.thingIDNumber,out int side))return;
            impacts[side]++;
            if(ArmTrial&&__1!=null)hitThings.Add(__1.thingIDNumber);
            Emit("impact",side,$"{__0.thingIDNumber} {__1?.ThingID} {__0.Position.x-site.x} {__0.Position.z-site.z}");
        }
        static void WriteData(){
            File.WriteAllLines(Path.Combine(root,"pilot.csv"),table);
            File.WriteAllLines(Path.Combine(root,"events.csv"),audioEvents);
        }
        static void TraceFrame(){
            var p=(Vector3)Get(Get(Driver(v),"Input"),"Center");
            var aim=UI.MapToUIPosition(target);
            var pose=Get(Driver(v),"Pose");
            int heat=(int)Get(pose,"Heated");
            table.Add($"{clip},{atFrame},{Tick-fromTick},{Piloting},{down[0]},{down[1]},{Kit(v,0)},{Kit(v,1)},{Gun(v).shellCount},{Pod(v).shellCount},{Mount(v,0).Health},{Mount(v,1).Health},{fires[0]},{fires[1]},{heat},{p.x-site.x-.5f:F3},{p.z-site.z-.5f:F3},{aim.x:F1},{aim.y:F1},{dials[0]},{dials[1]}");
            if(!Piloting)Fault("lost pilot "+clip+" at "+atFrame);
        }
        static void ClearStats(){
            Array.Clear(fires);Array.Clear(impacts);Array.Clear(dials);Array.Clear(symbols);
            ordnance.Clear();hudArm=-1;
        }

        static int Option(int side,ArmWeapon kind)=>kind==(ArmWeapon)side?-1:
            kind==ArmWeapon.Empty?(side==0?EmptyRight:EmptyLeft):side==0?Missile:Gat;
        static void Fit(int side,ArmWeapon weapon){
            int old=Option(side,Kit(v,side));
            if(old>=0)Uninstall(v,old);
            int next=Option(side,weapon);
            if(next>=0)Unlock(v,next);
            Require(Kit(v,side)==weapon,"fit "+side+" "+weapon);
            var mount=Socket(v,side);
            // Only the range fixture preloads these belts. The other scenes
            // exercise real hauling, including jobs shared by identical arms.
            mount.shellCount=weapon==ArmWeapon.Empty?0:weapon==ArmWeapon.Gun?(side==0?843:576):(side==0?12:9);
            Check(v,side,weapon,mount.shellCount);
        }
        static IEnumerable<int> NewCrew(){
            manual=true;
            Require(Fleet().Count==0,"fresh seed");
            site=PavedSite(map.Center+new IntVec3(0,0,-23));
            foreach(var cell in CellRect.CenteredOn(site,15,11))cell.GetPlant(map)?.Destroy();
            Focus(site,mode=="lineup"?4.12f:mode=="reel"?4.72f:5.32f);
            Rand.PushState(90795);
            try{v=(VehiclePawn)Call("NewPatriot",site,map,mode=="lineup"?Rot4.South:Rot4.East,false);}
            finally{Rand.PopState();}
            var pilot=map.mapPawns.FreeColonistsSpawned.First(x=>x is not VehiclePawn&&(bool)Call("Fit",x)&&v.GetHandler("pilot").CanOperateRole(x));
            target=At(6,-2).ToVector3Shifted();
            foreach(var f in Step(32))yield return 0;
            foreach(var f in Wait(6))yield return 0;
            if(ArmTrial)VerifyArmLocks();
            Unlock(v,0);Unlock(v,2);
            foreach(var f in Step(10))yield return 0;
            operatorPawn=pilot;pilot.drafter.Drafted=true;
            table.Add("clip,frame,tick,pilot,rightHeld,leftHeld,right,left,rightAmmo,leftAmmo,rightHP,leftHP,rightShots,leftShots,hot,x,z,pointerX,pointerY,rightGauges,leftGauges");
            audioEvents.Add("clip,frame,tick,event,side,note");
        }
        static void CheckControls(){
            var g=v.GetGizmos().OfType<Command>().ToArray();
            for(int i=0;i<2;i++){
                bool gun=Kit(v,i)==ArmWeapon.Gun;
                string title=(i==0?"R  ":"L  ")+(gun?"Burst  ":"Rocket  ");
                Require(g.Count(x=>x.defaultLabel?.StartsWith(title)==true)==(Kit(v,i)==ArmWeapon.Empty?0:1),"arm controls "+clip+" "+title+" "+string.Join(",",g.Select(x=>x.defaultLabel)));
                var kind=(ArmWeapon)i;
                Require(g.Count(x=>x.defaultLabel==(i==0?"Auto minigun":"Auto rockets"))==(Kit(v,0)==kind||Kit(v,1)==kind?1:0),"automatic toggle "+clip);
            }
        }
        static IEnumerable<int> Arrange(ArmWeapon right,ArmWeapon left){
            if(Piloting)Call("LeavePilot");
            var pilot=operatorPawn;
            if(v.AllPawnsAboard.Contains(pilot)){
                v.ignition.Drafted=false;
                if(v.AllPawnsAboard.Contains(pilot))v.DisembarkPawn(pilot);
                pilot.drafter.Drafted=true;
            }
            foreach(var f in Step(147))yield return 0;
            Require(pilot.Spawned&&v.AllPawnsAboard.Count==0,"parked for service");
            for(int i=0;i<2;i++)if(Mount(v,i).Health==0)RepairSocket(v,i);
            Fit(0,right);Fit(1,left);
            foreach(var f in Step(16))yield return 0;
            foreach(var f in Wait(4))yield return 0;
            pilot.drafter.Drafted=true;
            Require(v.TryAddPawn(pilot,v.GetHandler("pilot")),"entry");
            v.ignition.Drafted=true;
            foreach(var f in Step(134))yield return 0;
            Require(v.Drafted&&v.AllPawnsAboard.Contains(pilot),"operator boarded");
            foreach(var f in Wait(5))yield return 0;
            Enter();
            foreach(var f in Wait(4))yield return 0;
            CheckControls();
            Pilot();
            if(mode=="reel"){
                focusEnemy=Hostile(target.ToIntVec3());
                target=focusEnemy.DrawPos.Yto0();
            }
            foreach(var f in Step(110))yield return 0;
            for(int j=0;j<9;j++){Find.TickManager.DoSingleTick();yield return 0;}
            Require(Piloting,"pilot mode "+clip);
            if(right!=ArmWeapon.Empty||left!=ArmWeapon.Empty){
                for(int i=0;i<2;i++)if(Kit(v,i)!=ArmWeapon.Empty){
                    var t=Socket(v,i);
                    LogLine($"Ready {clip} {i} {Kit(v,i)} ammunition={t.shellCount} aim={t.targetInfo} ready={t.ReadyToFire} locked={t.TargetLocked} aligned={t.RotationAligned} draft={v.Drafted}");
                    Require(t.targetInfo.IsValid,"target "+clip+" "+i);
                }
            }
        }
        static Pawn focusEnemy;
        static IEnumerable<int> SceneTest(string name,ArmWeapon right,ArmWeapon left,int ticks,int breakSide=-1,int damageAt=-1){
            clip=name;
            bool guns=name=="gatlings",missiles=name=="pods";
            bool film=mode=="reel";
            int dx=name=="leftgun"||name=="reversed"?-5:5;
            target=(film?At(dx,guns?-3:-2):At(6,guns?-3:missiles?-2:-1)).ToVector3Shifted();
            foreach(var f in Arrange(right,left))yield return 0;
            ClearStats();
            int[] start={Gun(v).shellCount,Pod(v).shellCount};
            int lost=0,survivor=0,cease=0,continueLeft=0;
            fromTick=Tick;record=true;
            if(film)Directory.CreateDirectory(Path.Combine(root,name));
            for(atFrame=0;atFrame<ticks;atFrame++){
                int f=atFrame;
                if(film&&focusEnemy?.Spawned==true&&!focusEnemy.Dead)target=focusEnemy.DrawPos.Yto0();
                if(guns){
                    if(f==10)Hold(0,true);
                    if(f==54)Hold(1,true);
                    if(f==111){Hold(0,false);cease=fires[0];continueLeft=fires[1];}
                    if(f==147){
                        Require(fires[1]>continueLeft&&(backend!="CE"||fires[0]==cease),"independent release "+fires[0]+"/"+cease+" L "+fires[1]+"/"+continueLeft);
                        Hold(0,true);
                    }
                    if(f==252){Hold(0,false);Hold(1,false);}
                }else if(missiles){
                    if(f==12||f==89||f==155){Hold(0,true);Hold(0,false);}
                    if(f==40||f==89||f==155){Hold(1,true);Hold(1,false);}
                }else{
                    if(f==10||f==78)for(int i=0;i<2;i++){
                        if(f==78&&Kit(v,i)==ArmWeapon.Gun)continue;
                        Hold(i,true);if(Kit(v,i)!=ArmWeapon.Gun)Hold(i,false);
                    }
                    if(f==120){Hold(0,false);Hold(1,false);}
                }
                if(f==damageAt){
                    lost=fires[breakSide];survivor=fires[1-breakSide];
                    DamageSocket(v,breakSide);Emit("disabled",breakSide);
                }
                Find.TickManager.DoSingleTick();
                TraceFrame();
                if(film)ScreenCapture.CaptureScreenshot(Path.Combine(root,name,atFrame.ToString("D3")+".png"));
                else if(f==46||f==94||f==damageAt+30&&damageAt>0||f==ticks-8)ScreenCapture.CaptureScreenshot(Path.Combine(root,name+"-"+f+".png"));
                yield return 0;
                if(failure!=null){WriteData();Require(false,failure);}
            }
            record=false;WriteData();
            LogLine($"{clip} R={right} {start[0]}->{Gun(v).shellCount} L={left} {start[1]}->{Pod(v).shellCount} fired={fires[0]}/{fires[1]} impacts={impacts[0]}/{impacts[1]} gauges={dials[0]}/{dials[1]} icons={symbols[0]}/{symbols[1]}");
            for(int i=0;i<2;i++){
                var t=Socket(v,i);
                bool blank=Kit(v,i)==ArmWeapon.Empty;
                Require(start[i]-t.shellCount==fires[i]&&(blank?fires[i]==0:fires[i]>0),"shot ledger "+clip+" "+i);
                Require(dials[i]==dials[1-i]&&dials[i]>=ticks/2,"HUD missing "+i+" "+dials[i]);
                Require(symbols[i]==(blank?0:2*dials[i]),"icon count "+i);
                Require(blank||impacts[i]>0,"no impacts "+i);
                Require(!t.queuedToFire,"hung queue "+i);
            }
            if(breakSide>=0){
                Require(lost>0&&lost==fires[breakSide]&&Socket(v,breakSide).ComponentDisabled,"broken arm still fired");
                if(Kit(v,1-breakSide)!=ArmWeapon.Empty)Require(fires[1-breakSide]>survivor,"survivor stopped");
            }
            if(missiles)Require(fires[0]==3&&fires[1]==2,"one missile per press");
            if(film&&focusEnemy!=null){
                LogLine($"Hostile {focusEnemy.ThingID} down={focusEnemy.Downed} dead={focusEnemy.Dead} health={focusEnemy.health.summaryHealth.SummaryHealthPercent:F3}");
                if(focusEnemy.Spawned)focusEnemy.Destroy();
                if(focusEnemy.Corpse?.Spawned==true)focusEnemy.Corpse.Destroy();
                focusEnemy=null;
            }
            Require(Tick-fromTick==ticks,"tick drift");
            Call("LeavePilot");
        }

        static IEnumerable<int> Matrix(){
            foreach(var f in NewCrew())yield return 0;
            const ArmWeapon G=ArmWeapon.Gun,R=ArmWeapon.Rockets,E=ArmWeapon.Empty;
            foreach(var f in SceneTest("gatlings",G,G,302,0,206))yield return 0;
            foreach(var f in SceneTest("pods",R,R,212,1,128))yield return 0;
            foreach(var f in SceneTest("leftgun",E,G,174,1,103))yield return 0;
            foreach(var f in SceneTest("rightpod",R,E,174,0,104))yield return 0;
            foreach(var f in SceneTest("reversed",R,G,174))yield return 0;
            if(mode=="reel")yield break;
            foreach(var f in SceneTest("rightgun",G,E,174,0,103))yield return 0;
            foreach(var f in SceneTest("leftpod",E,R,174,1,104))yield return 0;
            foreach(var f in SceneTest("factory",G,R,174))yield return 0;
            foreach(var f in SceneTest("empty",E,E,137))yield return 0;
        }

        static Pawn Hostile()=>Hostile(At(5,-1));
        static Pawn Hostile(IntVec3 loc){
            var p=PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("Mech_CentipedeBlaster"),Faction.OfMechanoids);
            Require(loc.Standable(map)&&loc.GetFirstPawn(map)==null,"blocked hostile "+loc+" "+string.Join(" ",loc.GetThingList(map).Select(t=>t.ThingID)));
            GenSpawn.Spawn(p,loc,map,Rot4.West);
            Require(p.HostileTo(v),"faction");
            var job=JobMaker.MakeJob(JobDefOf.Wait,2400);
            job.playerForced=true;p.jobs.StartJob(job,JobCondition.InterruptForced);
            return p;
        }
        static Command_Toggle Option(string label)=>v.GetGizmos().OfType<Command_Toggle>().Single(x=>x.defaultLabel==label);
        static IEnumerable<int> AutoTest(){
            foreach(var f in NewCrew())yield return 0;
            clip="automatic-guns";
            foreach(var f in Arrange(ArmWeapon.Gun,ArmWeapon.Gun))yield return 0;
            ClearStats();Call("LeavePilot");
            Require(Option("Auto minigun").isActive(),"gun default");
            var hostile=Hostile();record=true;
            foreach(var f in Step(225,()=>fires[0]>0&&fires[1]>0))yield return 0;
            LogLine($"Automatic {hostile.ThingID} shots={fires[0]}/{fires[1]}");
            Require(failure==null&&fires[0]>0&&fires[1]>0,"automatic guns "+failure);
            Option("Auto minigun").toggleAction();
            int a=Gun(v).shellCount,b=Pod(v).shellCount;
            foreach(var f in Step(80))yield return 0;
            Require(Gun(v).shellCount==a&&Pod(v).shellCount==b,"stale auto fire");
            if(hostile.Spawned)hostile.Destroy();
            record=false;
            clip="automatic-pods";
            foreach(var f in Arrange(ArmWeapon.Rockets,ArmWeapon.Rockets))yield return 0;
            ClearStats();Call("LeavePilot");
            Require(!Option("Auto rockets").isActive(),"missile default");
            hostile=Hostile();record=true;
            foreach(var f in Step(150))yield return 0;
            Require(fires[0]+fires[1]==0,"unauthorized rockets");
            Option("Auto rockets").toggleAction();
            foreach(var f in Step(240,()=>fires[0]>0&&fires[1]>0))yield return 0;
            LogLine($"Opt-in {hostile.ThingID} shots={fires[0]}/{fires[1]}");
            Require(failure==null&&fires[0]==1&&fires[1]==1,"automatic pods "+failure);
            Option("Auto rockets").toggleAction();
            foreach(var f in Step(92))yield return 0;
            Require(fires[0]==1&&fires[1]==1&&impacts[0]>0&&impacts[1]>0,"stale projectile or no impact");
            record=false;
            WriteData();
        }

        static IEnumerable<int> HoldSave(){
            foreach(var f in NewCrew())yield return 0;
            clip="held";
            foreach(var f in Arrange(ArmWeapon.Gun,ArmWeapon.Gun))yield return 0;
            Hold(0,true);Hold(1,true);
            foreach(var f in Step(200,()=>Gun(v).shellCount<=841&&Pod(v).shellCount<=574))yield return 0;
            LogLine($"Held before {Gun(v).shellCount}/{Pod(v).shellCount} queued={Gun(v).queuedToFire}/{Pod(v).queuedToFire}");
            Require(Gun(v).shellCount==841&&Pod(v).shellCount==574&&Gun(v).queuedToFire&&Pod(v).queuedToFire,"held timing");
            Save();
        }
        static IEnumerable<int> OrderedSave(){
            v=Fleet().Single();site=v.Position;
            foreach(var f in Step(72))yield return 0;
            Require(v.Drafted&&!Piloting&&!Gun(v).queuedToFire&&!Pod(v).queuedToFire,"held on load");
            int a=841,b=574;
            LogLine($"Held after {Gun(v).shellCount}/{Pod(v).shellCount} expected={a}/{b} queued={Gun(v).queuedToFire}/{Pod(v).queuedToFire}");
            Check(v,0,ArmWeapon.Gun,a);Check(v,1,ArmWeapon.Gun,b);
            Find.Selector.ClearSelection();Find.Selector.Select(v,false,false);
            foreach(var f in Wait(4))yield return 0;
            LogLine($"Retained before manual aim {Gun(v).targetInfo} {Pod(v).targetInfo}");
            Require(!Gun(v).targetInfo.IsValid&&!Pod(v).targetInfo.IsValid,"retained cursor target after load");
            Require((bool)Call("Aim",new LocalTargetInfo(At(6,1)),false),"ordered aim");
            foreach(var f in Step(180,()=>Is("LockForFire")))yield return 0;
            foreach(string hand in new[]{"R","L"}){
                var cmd=v.GetGizmos().OfType<Command_Action>().Single(x=>x.defaultLabel?.StartsWith(hand+"  Burst")==true);
                Require(!cmd.Disabled,"ordered command "+hand+" "+cmd.disabledReason);
                cmd.action();
            }
            foreach(var f in Step(180,()=>Gun(v).shellCount<=a-2&&Pod(v).shellCount<=b-2))yield return 0;
            LogLine($"Ordered before {Gun(v).shellCount}/{Pod(v).shellCount} queued={Gun(v).queuedToFire}/{Pod(v).queuedToFire}");
            Require(Gun(v).shellCount==a-2&&Pod(v).shellCount==b-2&&Gun(v).queuedToFire&&Pod(v).queuedToFire,"ordered timing");
            Save();
        }
        static IEnumerable<int> OrderedLoad(){
            v=Fleet().Single();site=v.Position;
            foreach(var f in Step(90))yield return 0;
            int a=833,b=566;
            LogLine($"Ordered after {Gun(v).shellCount}/{Pod(v).shellCount} expected={a}/{b} queued={Gun(v).queuedToFire}/{Pod(v).queuedToFire}");
            Require(!Piloting&&!Gun(v).queuedToFire&&!Pod(v).queuedToFire,"queue left behind");
            Require(Gun(v).targetInfo==new LocalTargetInfo(At(6,1))&&Pod(v).targetInfo==Gun(v).targetInfo,"lost normal aim");
            Check(v,0,ArmWeapon.Gun,a);Check(v,1,ArmWeapon.Gun,b);
        }

        static IEnumerable<int> ShowService(){
            var op=Workers(1)[0];manual=true;
            site=PavedSite(map.Center+new IntVec3(0,0,-23));
            Focus(site,3.56f);
            var suit=(VehiclePawn)Call("NewPatriot",site,map,Rot4.North,false);
            op.Position=At(-3,3);
            foreach(var f in Step(148))yield return 0;
            foreach(var f in Wait(8))yield return 0;
            Unlock(suit,0);Unlock(suit,2);
            Gun(suit).shellCount=987;Pod(suit).shellCount=11;
            Unlock(suit,Gat);
            foreach(var f in Step(16))yield return 0;
            foreach(var f in ServiceFilm(suit,op,0,Bullets,13,"rightFeed"))yield return 0;
            foreach(var f in ServiceFilm(suit,op,1,Bullets,42,"leftFeed"))yield return 0;
            Uninstall(suit,Gat);Unlock(suit,Missile);
            foreach(var f in Step(16))yield return 0;
            foreach(var f in ServiceFilm(suit,op,0,Missiles,14,"rightRack"))yield return 0;
            foreach(var f in ServiceFilm(suit,op,1,Missiles,3,"leftRack"))yield return 0;
            Check(suit,0,ArmWeapon.Rockets,14);Check(suit,1,ArmWeapon.Rockets,14);
            Uninstall(suit,Missile);Unlock(suit,Gat);
            Check(suit,0,ArmWeapon.Gun,1000);Check(suit,1,ArmWeapon.Gun,42);
            Uninstall(suit,Gat);
            Unlock(suit,4);Fixture(suit,"roofRounds",0);
            foreach(var f in ServiceFilm(suit,op,2,Bullets,36,"roofBelt"))yield return 0;
            Uninstall(suit,4);Unlock(suit,6);Fixture(suit,"jetFuel",0);
            foreach(var f in ServiceFilm(suit,op,3,ThingDefOf.Chemfuel,12,"roofFuel"))yield return 0;
            Require(Belt(suit)==36&&Bottle(suit)==120&&Tank(suit).Fuel==600f,"separate stores");
        }
        static IEnumerable<int> ServiceFilm(VehiclePawn suit,Pawn op,int slot,ThingDef item,int count,string scene){
            string tag=new[]{"Right","Left","Belt","Bottle"}[slot];
            int Stock()=>slot==2?Belt(suit):slot==3?Bottle(suit):Socket(suit,slot).shellCount;
            int before=Stock();
            Directory.CreateDirectory(Path.Combine(root,scene));
            Supply(op,item,count);
            Start(op,suit,item,count);
            Require(op.CurJob.dutyTag=="SEAF.Patriot."+tag,"tag "+tag);
            foreach(var f in ToWork(op,suit,89))yield return 0;
            int max=0;var all=new List<string>{"frame,tick,job,stroke,stock,right,left,roof,flamer,engine"};
            for(int t=0;t<110;t++){
                int stroke=Stroke(suit);
                int sign=slot==0?1:slot==1?-1:0;
                if(stroke!=0&&Math.Sign(stroke)!=sign)throw new Exception("wrong hatch "+slot);
                max=Math.Max(max,Math.Abs(stroke));
                all.Add($"{t},{Tick},{op.CurJob?.dutyTag},{stroke},{Stock()},{Gun(suit).shellCount},{Pod(suit).shellCount},{Belt(suit)},{Bottle(suit)},{Tank(suit).Fuel}");
                ScreenCapture.CaptureScreenshot(Path.Combine(root,scene,t.ToString("D3")+".png"));
                yield return 0;
                Find.TickManager.DoSingleTick();
            }
            File.WriteAllLines(Path.Combine(root,scene+".csv"),all);
            string key=item==Missiles?"Rack":"Feed";
            if(slot<2)Sounds(key+"OutMove@90",key+"OutLatch@73",key+"InMove@20",key+"InLatch@3");
            else Sounds();
            Require(max==(slot<2?20:0)&&Stroke(suit)==0&&Stock()==before+count*(slot==3?10:1)&&Total(item)==0,"service "+scene);
            LogLine($"Film {scene} from {before} to {Stock()} max travel {max}");
        }

        static IEnumerable<int> Lineup(){
            foreach(var f in NewCrew())yield return 0;
            for(int row=0;row<3;row++)for(int col=0;col<3;col++){
                var left=(ArmWeapon)row;
                var right=(ArmWeapon)col;
                clip="view"+row+col;
                target=At(0,-3).ToVector3Shifted();
                foreach(var f in Arrange(right,left))yield return 0;
                ClearStats();
                foreach(var f in Step(200))yield return 0;
                foreach(var f in Wait(6))yield return 0;
                record=true;
                foreach(var f in Shot(clip))yield return 0;
                record=false;
                Require(failure==null,"readout "+failure);
                Require(dials[0]>0&&dials[0]==dials[1]&&symbols[0]==(right==ArmWeapon.Empty?0:2*dials[0])&&
                    symbols[1]==(left==ArmWeapon.Empty?0:2*dials[1]),"visible "+clip);
                var pose=Get(Driver(v),"Pose");
                var yaw=AccessTools.PropertyGetter(pose.GetType(),"ModelHeading").Invoke(pose,null);
                LogLine($"{clip} left={left} right={right} HUD={dials[1]}/{dials[0]} heading={yaw} aim={UI.MapToUIPosition(target)}");
                Call("LeavePilot");
            }
        }

        static IEnumerable<int> UpgradeView(){
            foreach(var f in NewCrew())yield return 0;
            foreach(var w in Find.WindowStack.Windows.Where(w=>w.GetType().Name=="EditWindow_Log"||w is Dialog_MessageBox).ToArray())w.Close(false);
            Fit(1,ArmWeapon.Gun);
            foreach(var f in Step(4))yield return 0;
            Find.Selector.ClearSelection();
            Find.Selector.Select(v,false,false);
            foreach(var f in Wait(4))yield return 0;
            var tab=InspectPaneUtility.OpenTab(typeof(PatriotUpgrades));
            Require(tab is PatriotUpgrades,"VF upgrade UI");
            foreach(var f in Shot("retrofits"))yield return 0;
            var page=(MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow;
            Require(page.OpenTabType==tab.GetType(),"VF upgrades still open");
            LogLine($"Opened {page.OpenTabType} at {Screen.width} x {Screen.height}");
            page.CloseOpenTab();
            clip="native";
            target=At(4,0).ToVector3Shifted();
            foreach(var f in Arrange(ArmWeapon.Rockets,ArmWeapon.Gun))yield return 0;
            ClearStats();record=true;
            foreach(var f in Shot("native-controls"))yield return 0;
            record=false;
            LogLine($"Native hands {dials[1]}/{dials[0]} symbols={symbols[1]}/{symbols[0]} {failure}");
            Require(failure==null&&dials[1]>0&&dials[0]>0&&symbols[1]==2*dials[1]&&symbols[0]==2*dials[0],"native HUD");
            foreach(var f in Arrange(ArmWeapon.Empty,ArmWeapon.Gun))yield return 0;
            foreach(string state in new[]{"single","unloaded","lost","unarmed"}){
                if(state=="unloaded")Pod(v).shellCount=0;
                if(state=="lost")DamageSocket(v,1);
                if(state=="unarmed")foreach(var f in Arrange(ArmWeapon.Empty,ArmWeapon.Empty))yield return 0;
                foreach(var f in Step(40))yield return 0;
                ClearStats();record=true;
                foreach(var f in Shot("native-"+state))yield return 0;
                record=false;
                LogLine($"Rails {state} left={dials[1]} right={dials[0]} symbols={symbols[1]}/{symbols[0]} cursor={UI.MapToUIPosition(target)}");
                Require(failure==null&&dials[1]==dials[0]&&dials[0]>0&&symbols[0]==0&&
                    symbols[1]==(state=="unarmed"?0:2*dials[1]),"rail "+state+" "+failure);
            }
            Call("LeavePilot");
        }

        // No magazine is seeded after a delivery. The same vehicle leaves the
        // worksite and fires its newly serviced guns in pilot mode.
        static IEnumerable<int> SupplyAndFire(){
            var p=Workers(1)[0];
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(142))yield return 0;
            p.drafter.Drafted=false;
            Unlock(v,Gat);Unlock(v,4);
            Require(Kit(v,0)==ArmWeapon.Gun&&Kit(v,1)==ArmWeapon.Gun,"dual belts");
            Gun(v).shellCount=994;Pod(v).shellCount=992;Fixture(v,"roofRounds",170);
            Supply(p,Bullets,19);
            string[] ports={"Right","Left","Belt"};
            int[] shares={6,8,5};
            int spare=19;
            for(int j=0;j<3;j++){
                string slot=ports[j];
                foreach(var f in Voluntary(p,v,slot))yield return 0;
                foreach(var f in ToWork(p,v,42))yield return 0;
                Require(p.carryTracker.CarriedThing.stackCount==shares[j]&&Total(Bullets)==spare,"allocation "+slot);
                Require(Stroke(v)==(j==0?20:j==1?-20:0),"wrong door "+slot);
                foreach(var f in Done(p,v))yield return 0;
                spare-=shares[j];
                Require(Total(Bullets)==spare&&Gun(v).shellCount==1000&&Pod(v).shellCount==(j>0?1000:992)&&
                    Belt(v)==(j==2?175:170),"inventory "+slot);
                LogLine($"Allocated {slot} carried={shares[j]} R={Gun(v).shellCount} L={Pod(v).shellCount} roof={Belt(v)} spare={spare}");
            }
            Require(Offer(p,v)==null&&JobOf(v)==null,"third delivery");
            foreach(var f in ProveDischarge(p,false))yield return 0;
            Uninstall(v,4);Unlock(v,6);
            Uninstall(v,Gat);Unlock(v,Missile);
            Require(Kit(v,0)==ArmWeapon.Rockets&&Kit(v,1)==ArmWeapon.Rockets,"twin pods");
            Gun(v).shellCount=12;Pod(v).shellCount=13;Fixture(v,"jetFuel",0);
            Supply(p,Missiles,3);Supply(p,ThingDefOf.Chemfuel,1);
            float start=Tank(v).Fuel;
            foreach(string name in new[]{"Right","Left","Bottle"}){
                foreach(var f in Voluntary(p,v,name))yield return 0;
                foreach(var f in ToWork(p,v,42))yield return 0;
                foreach(var f in Done(p,v))yield return 0;
                Require(Tank(v).Fuel==start,"engine diverted fuel "+name);
                LogLine($"Allocated {name} R={Gun(v).shellCount} L={Pod(v).shellCount} jets={Bottle(v)} missiles={Total(Missiles)} chem={Total(ThingDefOf.Chemfuel)} engine={Tank(v).Fuel}");
            }
            Require(Gun(v).shellCount==14&&Pod(v).shellCount==14&&Total(Missiles)==0&&Bottle(v)==10&&
                Total(ThingDefOf.Chemfuel)==0&&Offer(p,v)==null,"rocket and fuel stock");
            foreach(var f in ProveDischarge(p,true))yield return 0;
        }
        static IEnumerable<int> ProveDischarge(Pawn worker,bool rockets){
            clip=rockets?"three-ports-flame":"three-ports-mg";
            target=At(6,-2).ToVector3Shifted();
            worker.drafter.Drafted=true;
            operatorPawn.drafter.Drafted=true;
            Require(v.TryAddPawn(operatorPawn,v.GetHandler("pilot")),"live station boarding");
            v.ignition.Drafted=true;
            foreach(var f in Step(142))yield return 0;
            Enter();
            foreach(var f in Wait(6))yield return 0;
            CheckControls();Pilot();
            foreach(var f in Step(140))yield return 0;
            foreach(var f in Wait(5))yield return 0;
            var enemy=Hostile(At(4,3));
            Hold(0,true);Hold(1,true);
            if(rockets){Hold(0,false);Hold(1,false);}
            foreach(var f in Step(95))yield return 0;
            if(!rockets){Hold(0,false);Hold(1,false);}
            foreach(var f in Step(82))yield return 0;
            LogLine($"Expended {clip} R={Gun(v).shellCount} L={Pod(v).shellCount} roof={Belt(v)} jets={Bottle(v)}");
            Require(Piloting&&v.Drafted&&v.AllPawnsAboard.Contains(operatorPawn),"pilot");
            if(rockets)Require(Gun(v).shellCount==13&&Pod(v).shellCount==13&&Bottle(v)<10,"refilled flame or rockets");
            else Require(Gun(v).shellCount<1000&&Pod(v).shellCount<1000&&Belt(v)<175,"refilled guns");
            Call("LeavePilot");
            if(enemy.Spawned)enemy.Destroy();
            if(enemy.Corpse?.Spawned==true)enemy.Corpse.Destroy();
            v.ignition.Drafted=false;
            if(v.AllPawnsAboard.Contains(operatorPawn))v.DisembarkPawn(operatorPawn);
            worker.drafter.Drafted=false;
            foreach(var f in Step(148))yield return 0;
            Require(worker.Spawned&&!v.Drafted,"return");
        }

        static IEnumerable<int> Retake(){
            manual=true;
            v=Fleet().Single();site=v.Position;
            foreach(var f in Step(72))yield return 0;
            Require(v.Drafted&&!Piloting&&!Gun(v).queuedToFire&&!Pod(v).queuedToFire,"held input");
            LogLine($"Retained after Pilot mode R={Gun(v).targetInfo} L={Pod(v).targetInfo}");
            Require(Gun(v).shellCount==841&&Pod(v).shellCount==574,"ghost fire");
            var enemy=Hostile(At(5,2));
            foreach(var f in Step(278,()=>Gun(v).shellCount<841&&Pod(v).shellCount<574))yield return 0;
            LogLine($"Reacquired {enemy.ThingID} R={Gun(v).targetInfo} L={Pod(v).targetInfo} ammo={Gun(v).shellCount}/{Pod(v).shellCount}");
            Require(Gun(v).targetInfo.Thing==enemy&&Pod(v).targetInfo.Thing==enemy&&Gun(v).shellCount<841&&Pod(v).shellCount<574,"stale pilot target");
        }

        static int Meter(VehiclePawn v,string f)=>(int)Get(Tank(v),f);
        static void Fixture(VehiclePawn v,string field,object value)=>AccessTools.Field(typeof(SealedTank),field).SetValue(Tank(v),value);
        static int Belt(VehiclePawn v)=>Meter(v,"roofRounds");
        static int Bottle(VehiclePawn v)=>Meter(v,"jetFuel");
        static int Stroke(VehiclePawn v)=>(((bool,sbyte))Get(Get(Driver(v),"Pose"),"<Supply>k__BackingField")).Item2;
        static void Mark(Pawn p,VehiclePawn v,string label){
            var load=p.CurJobDef?.defName==Reload?p.CurJob:null;
            LogLine($"{label} tick={Tick} worker={p.ThingID} vehicle={v.ThingID} job={load?.dutyTag} remaining={p.jobs.curDriver?.ticksLeftThisToil} carry={p.carryTracker.CarriedThing?.stackCount} arm={Gun(v).shellCount} rockets={Pod(v).shellCount} roof={Belt(v)} bottle={Bottle(v)} fuel={Tank(v).Fuel} AP={Total(Bullets)} chem={Total(ThingDefOf.Chemfuel)}");
        }
        static IEnumerable<int> Done(Pawn p,VehiclePawn v){
            foreach(var f in Step(180,()=>p.CurJobDef?.defName!=Reload))yield return 0;
            foreach(var f in Wait(4))yield return 0;
            Require(p.CurJobDef?.defName!=Reload&&JobOf(v)==null,"job didn't end");
            if(p.carryTracker.CarriedThing!=null){
                LogLine($"Waiting for return of {p.carryTracker.CarriedThing} via {p.CurJobDef}");
                foreach(var f in Step(900,()=>p.carryTracker.CarriedThing==null))yield return 0;
                Require(p.carryTracker.CarriedThing==null,"return still in progress");
            }
        }
        static IEnumerable<int> Voluntary(Pawn p,VehiclePawn v,string tag){
            p.workSettings.SetPriority(WorkTypeDefOf.Hauling,1);
            if(p.CurJob!=null)p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
            foreach(var f in Step(3600,()=>p.CurJobDef?.defName==Reload))yield return 0;
            Mark(p,v,"voluntary");
            Require(p.CurJobDef?.defName==Reload&&p.CurJob.dutyTag=="SEAF.Patriot."+tag&&!p.CurJob.playerForced,"voluntary "+tag+" "+p.CurJob);
            p.workSettings.DisableAll();
        }
        static IEnumerable<int> Initial(){
            var p=Workers(1)[0];
            var v=Add();
            Focus(v.Position,3.3f);
            foreach(var f in Step(150))yield return 0;
            foreach(var f in Wait(6))yield return 0;
            Require(Pod(v).shellCount==14&&Gun(v).shellCount==1000&&Total(Bullets)==0,"stock");
            Unlock(v,4);
            Fixture(v,"roofRounds",0);
            Supply(p,Bullets,31);
            Require(Offer(p,v)==null,"no service without retrofit");
            Unlock(v,2);
            Switch(v);
            Require(Offer(p,v)==null,"automatic service disabled");
            Switch(v);
            Require(Tank(v).CompInspectStringExtra().Contains("Roof MG  0 / 175"),"belt readout");
            Fixture(v,"roofEnabled",false);
            foreach(var f in Voluntary(p,v,"Belt"))yield return 0;
            foreach(var f in ToWork(p,v,45))yield return 0;
            Mark(p,v,"saved-MG");
            Require(Stroke(v)==0&&Belt(v)==0&&Total(Bullets)==31&&cues.Count==0,"roof job moved door or credited early");
            Gun(v).shellCount-=9;
            Save();
        }
        static (Pawn p,VehiclePawn v) Loaded(string tag){
            var v=Fleet().Single();
            var p=map.mapPawns.FreeColonists.Single(x=>x.CurJobDef?.defName==Reload);
            Focus(v.Position,3.3f);
            Mark(p,v,"restored-"+tag);
            Require(p.CurJob.dutyTag=="SEAF.Patriot."+tag&&p.jobs.curDriver.ticksLeftThisToil is 44 or 45&&JobOf(v)==p.jobs.curDriver,"service cursor");
            return (p,v);
        }
        static IEnumerable<int> Next(){
            var (p,v)=Loaded("Belt");
            Require(Gun(v).shellCount==991&&Belt(v)==0&&Total(Bullets)==31,"pending AP");
            foreach(var f in Done(p,v))yield return 0;
            Mark(p,v,"MG-complete");
            Require(Gun(v).shellCount==991&&Belt(v)==31&&Total(Bullets)==0&&cues.Count==0,"credit redirected to arm");
            Require(!((bool)Get(Tank(v),"roofEnabled")),"changed toggle");
            Supply(p,Bullets,9);
            Start(p,v,Bullets,9);
            foreach(var f in ToWork(p,v,50))yield return 0;
            Require(Stroke(v)==20,"wrong door");
            foreach(var f in Done(p,v))yield return 0;
            Sounds("FeedOutMove@90","FeedOutLatch@73","FeedInMove@20","FeedInLatch@3");
            Require(Gun(v).shellCount==1000&&Total(Bullets)==0&&Belt(v)==31,"arm rearm regressed");
            Supply(p,Bullets,23);
            Start(p,v,Bullets,23);
            foreach(var f in ToWork(p,v,55))yield return 0;
            Switch(v);
            foreach(var f in Done(p,v))yield return 0;
            Require(Total(Bullets)==23&&Belt(v)==31&&Offer(p,v)==null,"cancelled MG");
            Switch(v);
            Start(p,v,Bullets,23);
            foreach(var f in ToWork(p,v,70))yield return 0;
            Uninstall(v,4);Unlock(v,5);
            foreach(var f in Done(p,v))yield return 0;
            Require(Offer(p,v)==null&&Belt(v)==31&&Total(Bullets)==23,"stale MG or laser job");
            Uninstall(v,5);Unlock(v,6);
            Mark(p,v,"cancellations");
            Require(Total(ThingDefOf.Chemfuel)==0,"fixture chemfuel");
            Fixture(v,"jetFuel",0);
            Supply(p,ThingDefOf.Chemfuel,15);
            foreach(var f in Voluntary(p,v,"Bottle"))yield return 0;
            foreach(var f in ToWork(p,v,45))yield return 0;
            Mark(p,v,"saved-flame");
            Require(Total(ThingDefOf.Chemfuel)==15&&Bottle(v)==0&&p.carryTracker.CarriedThing.stackCount==12&&Stroke(v)==0&&cues.Count==0,"flamer debit at start");
            Save();
        }
        static IEnumerable<int> Finish(){
            var (p,v)=Loaded("Bottle");
            float fuel=Tank(v).Fuel;
            Require(Total(ThingDefOf.Chemfuel)==15&&Bottle(v)==0&&Belt(v)==31,"pending canister");
            foreach(var f in Done(p,v))yield return 0;
            Mark(p,v,"flame-complete");
            Require(Bottle(v)==120&&Total(ThingDefOf.Chemfuel)==3&&Offer(p,v)==null&&Tank(v).Fuel==fuel,"flame or fuel isolation");
            Fixture(v,"jetFuel",94);
            Start(p,v,ThingDefOf.Chemfuel,2);
            foreach(var f in ToWork(p,v,32))yield return 0;
            Switch(v);
            foreach(var f in Done(p,v))yield return 0;
            Require(Total(ThingDefOf.Chemfuel)==3&&Bottle(v)==94,"bottle interruption");
            Switch(v);
            Start(p,v,ThingDefOf.Chemfuel,2);
            foreach(var f in ToWork(p,v,32))yield return 0;
            foreach(var f in Done(p,v))yield return 0;
            Mark(p,v,"partial-flame");
            Require(Bottle(v)==114&&Total(ThingDefOf.Chemfuel)==1&&Offer(p,v)==null&&Tank(v).Fuel==fuel&&cues.Count==0,"whole loads");
            Require(Tank(v).CompInspectStringExtra().Contains("Roof flamer  114 / 120"),"bottle readout");
            Uninstall(v,6);Unlock(v,4);
            Require(Belt(v)==31&&Bottle(v)==114,"no free refill");
            Fixture(v,"roofRounds",170);
            Start(p,v,Bullets,5);
            foreach(var f in ToWork(p,v,22))yield return 0;
            foreach(var f in Done(p,v))yield return 0;
            Mark(p,v,"belt-full");
            Require(Belt(v)==175&&Total(Bullets)==18&&Offer(p,v)==null&&cues.Count==0,"MG excess");
            Require(Tank(v).Fuel==fuel&&Pod(v).shellCount==14&&Gun(v).shellCount==1000,"engine and arms");
        }

        const int Gat=7,Missile=8,EmptyLeft=9,EmptyRight=10;
        static ArmWeapon Kit(VehiclePawn suit,int i)=>(ArmWeapon)Get(Tank(suit),i==0?"right":"left");
        static VehicleTurret Socket(VehiclePawn suit,int i)=>i==0?Gun(suit):Pod(suit);
        static VehicleComponent Mount(VehiclePawn suit,int i)=>suit.statHandler.GetComponent(i==0?"ArmRight":"ArmLeft");
        static void Check(VehiclePawn suit,int i,ArmWeapon kind,int rounds){
            var t=Socket(suit,i);
            Require(Kit(suit,i)==kind&&t.key==(i==0?"rotary":"rockets")&&t.shellCount==rounds,"slot "+i+" "+Kit(suit,i)+" count "+t.shellCount+" wanted "+kind+" "+rounds);
            if(kind==ArmWeapon.Empty){
                Require(t.loadedAmmo==null&&rounds==0&&!t.HasAmmo,"inert "+i);
                return;
            }
            bool gun=kind==ArmWeapon.Gun;
            Require(t.def.defName==(gun?"SEAF_EXO45_Gun":"SEAF_EXO45_Pod")&&t.def.magazineCapacity==(gun?1000:14),"profile "+i+" "+t.def);
            Require(t.loadedAmmo==(gun?Bullets:Missiles)&&t.HasAmmo==(t.shellCount>0),"ammo "+i+" item="+t.loadedAmmo+" has="+t.HasAmmo);
        }
        static void DamageSocket(VehiclePawn suit,int i){
            var part=Mount(suit,i);
            float adjacent=Mount(suit,1-i).Health;
            Require(part.Health>0,"already damaged "+i);
            part.TakeDamage(suit,new DamageInfo(DamageDefOf.Bullet,part.MaxHealth*2,500f),false);
            LogLine($"VF impact {i} HP={part.Health} opposite={Mount(suit,1-i).Health} tick={Tick}");
            Require(part.Health==0&&Mount(suit,1-i).Health==adjacent&&!suit.Destroyed,"component damage");
        }
        static void RepairSocket(VehiclePawn suit,int i){
            Require((bool)Get(Tank(suit),"steel"),"steel required");
            var part=Mount(suit,i);
            part.HealComponent(part.MaxHealth);
            Require(part.Health==part.MaxHealth&&!Socket(suit,i).ComponentDisabled,"repair "+i);
        }
        static IEnumerable<int> Deliver(Pawn p,VehiclePawn suit,int i,int n,string shot,bool save=false){
            var t=Socket(suit,i);int a=t.shellCount,b=Socket(suit,1-i).shellCount;
            bool gun=Kit(suit,i)==ArmWeapon.Gun;
            var ammo=gun?Bullets:Missiles;
            Require(Total(ammo)==0,"residual "+ammo);
            Supply(p,ammo,n);
            Start(p,suit,ammo,n);
            string tag="SEAF.Patriot."+(i==0?"Right":"Left");
            Require(p.CurJob.dutyTag==tag,"wrong socket "+p.CurJob.dutyTag);
            foreach(var f in ToWork(p,suit,45))yield return 0;
            Require(t.shellCount==a&&Stroke(suit)==(i==0?20:-20),"wrong door "+Stroke(suit)+" count="+t.shellCount);
            Mark(p,suit,shot);
            if(shot!="")foreach(var f in Shot(shot))yield return 0;
            if(save){
                Sounds("RackOutMove@90","RackOutLatch@73");
                Save();yield break;
            }
            foreach(var f in Done(p,suit))yield return 0;
            string h=gun?"Feed":"Rack";
            Sounds(h+"OutMove@90",h+"OutLatch@73",h+"InMove@20",h+"InLatch@3");
            Require(Total(ammo)==0&&t.shellCount==a+n&&Socket(suit,1-i).shellCount==b&&Stroke(suit)==0,"cross credit "+tag);
            Check(suit,i,Kit(suit,i),a+n);
            LogLine($"Delivered {tag} {ammo} x{n} before={a} after={t.shellCount} preserved={b}");
        }
        static IEnumerable<int> Modules(){
            var p=Workers(1)[0];var suit=Add();
            Focus(suit.Position,3.64f);
            foreach(var f in Step(156))yield return 0;
            foreach(var f in Wait(6))yield return 0;
            for(int i=7;i<=10;i++)Require(!suit.CompUpgradeTree.PrerequisitesMet(Node(suit,i)),"rearm prerequisite "+i);
            Unlock(suit,0);Unlock(suit,2);
            Check(suit,0,ArmWeapon.Gun,1000);Check(suit,1,ArmWeapon.Rockets,14);
            Gun(suit).shellCount=995;Pod(suit).shellCount=10;
            Unlock(suit,Gat);
            Require(Node(suit,EmptyLeft).replaces.Contains(Node(suit,Gat).key)&&!suit.CompUpgradeTree.Disabled(Node(suit,EmptyLeft))&&!suit.CompUpgradeTree.Disabled(Node(suit,Missile)),"exclusive left");
            Check(suit,1,ArmWeapon.Gun,0);
            foreach(var f in Step(10))yield return 0;
            foreach(var f in Deliver(p,suit,0,5,"right-feed"))yield return 0;
            foreach(var f in Deliver(p,suit,1,33,"left-feed"))yield return 0;
            Uninstall(suit,Gat);
            Check(suit,1,ArmWeapon.Rockets,10);
            Unlock(suit,Missile);
            Require(Node(suit,EmptyRight).replaces.Contains(Node(suit,Missile).key)&&!suit.CompUpgradeTree.Disabled(Node(suit,EmptyRight))&&!suit.CompUpgradeTree.Disabled(Node(suit,Gat)),"exclusive right");
            Check(suit,0,ArmWeapon.Rockets,0);
            foreach(var f in Step(10))yield return 0;
            foreach(var f in Deliver(p,suit,0,14,"right-pod"))yield return 0;
            foreach(var f in Deliver(p,suit,1,4,"left-pod"))yield return 0;
            Unlock(suit,Gat);
            Check(suit,0,ArmWeapon.Rockets,14);Check(suit,1,ArmWeapon.Gun,33);
            foreach(var f in Step(8))yield return 0;
            foreach(var f in Shot("inverted"))yield return 0;
            DamageSocket(suit,1);
            foreach(var f in Step(12))yield return 0;
            Require(Pod(suit).ComponentDisabled&&!Gun(suit).ComponentDisabled,"left requirement");
            Supply(p,Bullets,12);Require(Offer(p,suit)==null,"broken gun offered");
            Uninstall(suit,Gat);Unlock(suit,EmptyLeft);
            Check(suit,1,ArmWeapon.Empty,0);
            Require(Mount(suit,1).Health==0&&Offer(p,suit)==null,"blank bypass");
            Uninstall(suit,EmptyLeft);Unlock(suit,Gat);
            Require(Mount(suit,1).Health==0&&Offer(p,suit)==null,"refit repaired a socket");
            RepairSocket(suit,1);
            Start(p,suit,Bullets,12);
            foreach(var f in ToWork(p,suit,45))yield return 0;
            Uninstall(suit,Gat);
            foreach(var f in Done(p,suit))yield return 0;
            Check(suit,1,ArmWeapon.Rockets,14);
            Require(Total(Bullets)==12&&Offer(p,suit)==null,"wrong ammunition after swap");
            cues.Clear();Unlock(suit,Gat);
            Start(p,suit,Bullets,12);
            foreach(var f in ToWork(p,suit,45))yield return 0;
            foreach(var f in Done(p,suit))yield return 0;
            Sounds("FeedOutMove@90","FeedOutLatch@73","FeedInMove@20","FeedInLatch@3");
            Check(suit,1,ArmWeapon.Gun,45);
            Require(Total(Bullets)==0,"repaired side failed");
            Gun(suit).shellCount=8;
            foreach(var f in Deliver(p,suit,0,3,"reversed-rack",true))yield return 0;
        }
        static IEnumerable<int> ModuleLoad(){
            var (p,suit)=Loaded("Right");
            Check(suit,0,ArmWeapon.Rockets,8);Check(suit,1,ArmWeapon.Gun,45);
            foreach(var f in Wait(7))yield return 0;
            Require(Stroke(suit)==20,"resumed right door "+Stroke(suit));
            foreach(var f in Done(p,suit))yield return 0;
            Sounds("RackInMove@20","RackInLatch@3");
            Check(suit,0,ArmWeapon.Rockets,11);Check(suit,1,ArmWeapon.Gun,45);
            Require(Total(Missiles)==0&&Stroke(suit)==0,"resumed rocket");
            Mark(p,suit,"reversed resume");
            Uninstall(suit,Gat);Uninstall(suit,Missile);
            Check(suit,0,ArmWeapon.Gun,1000);Check(suit,1,ArmWeapon.Rockets,14);
            Unlock(suit,EmptyRight);Unlock(suit,EmptyLeft);
            Check(suit,0,ArmWeapon.Empty,0);Check(suit,1,ArmWeapon.Empty,0);
            p.workSettings.DisableAll();
            p.drafter.Drafted=true;
            Supply(p,Bullets,5);Supply(p,Missiles,2);
            Require(Offer(p,suit)==null,"empty received delivery");
            foreach(var f in Step(12))yield return 0;
            foreach(var f in Shot("stripped"))yield return 0;
            Uninstall(suit,EmptyLeft);Unlock(suit,Gat);
            p.drafter.Drafted=false;
            // Begin stock availability check
            // Vanilla can send the just-placed belt to storage before the
            // empty vehicle's screenshot. Let this unrelated haul finish.
            Require(Total(Bullets)==5&&Total(Missiles)==2,"reserved stock");
            if(Offer(p,suit)==null){
                LogLine($"Storage {p.CurJobDef} carrying={p.carryTracker.CarriedThing} waiting for AP stock");
                foreach(var f in Step(1500,()=>p.carryTracker.CarriedThing==null&&Offer(p,suit)!=null))yield return 0;
                LogLine($"Stock available {p.CurJobDef} carrying={p.carryTracker.CarriedThing} AP={Total(Bullets)}");
            }
            Require(Total(Bullets)==5&&Total(Missiles)==2&&Pod(suit).shellCount==45,"ammo changed during storage");
            // End stock availability check
            Start(p,suit,Bullets,5);
            foreach(var f in ToWork(p,suit,45))yield return 0;
            foreach(var f in Done(p,suit))yield return 0;
            Sounds("FeedOutMove@90","FeedOutLatch@73","FeedInMove@20","FeedInLatch@3");
            Check(suit,0,ArmWeapon.Empty,0);Check(suit,1,ArmWeapon.Gun,50);
            Uninstall(suit,EmptyRight);Unlock(suit,Missile);
            Uninstall(suit,Gat);Unlock(suit,EmptyLeft);
            Check(suit,0,ArmWeapon.Rockets,11);Check(suit,1,ArmWeapon.Empty,0);
            Start(p,suit,Missiles,2);
            foreach(var f in ToWork(p,suit,45))yield return 0;
            foreach(var f in Done(p,suit))yield return 0;
            Sounds("RackOutMove@90","RackOutLatch@73","RackInMove@20","RackInLatch@3");
            Check(suit,0,ArmWeapon.Rockets,13);Check(suit,1,ArmWeapon.Empty,0);
            Require(Total(Missiles)==0&&Total(Bullets)==0&&Offer(p,suit)==null,"stock count");
            Mark(p,suit,"right-only");
            DamageSocket(suit,0);
            foreach(var f in Step(15))yield return 0;
            Require(Gun(suit).ComponentDisabled&&Pod(suit).shellCount==0,"damaged single");
            Save();
        }
        static IEnumerable<int> DamagedLoad(){
            var suit=Fleet().Single();
            foreach(var f in Step(12))yield return 0;
            Check(suit,0,ArmWeapon.Rockets,13);Check(suit,1,ArmWeapon.Empty,0);
            Require(Mount(suit,0).Health==0&&Gun(suit).ComponentDisabled,"destroyed arm came back");
            Uninstall(suit,EmptyLeft);Unlock(suit,Gat);
            Check(suit,1,ArmWeapon.Gun,50);
            RepairSocket(suit,0);
            Uninstall(suit,Gat);Uninstall(suit,Missile);
            Check(suit,0,ArmWeapon.Gun,1000);Check(suit,1,ArmWeapon.Rockets,14);
            for(int j=0;j<5;j++){
                Unlock(suit,Missile);Unlock(suit,Gat);
                Check(suit,0,ArmWeapon.Rockets,13);Check(suit,1,ArmWeapon.Gun,50);
                Uninstall(suit,Gat);Uninstall(suit,Missile);
                Check(suit,0,ArmWeapon.Gun,1000);Check(suit,1,ArmWeapon.Rockets,14);
            }
            LogLine("5 reversals, preserved factory R1000 L14, stowed R13 L50, no extra ammo.");
        }

        // Only this assembly, under the private -NoWindow guard, supplies
        // deterministic IMGUI events to the game. No OS input is synthesized.
        static bool FactoryTab=>mode=="factoryworkshop"||mode=="factoryinstall";
        static bool HangarTest=>mode.StartsWith("hangar")||mode.StartsWith("plates")||FactoryTab;
        static Vector2 cursor14=new(1160,524);
        static int press14;
        static string received;
        static readonly Dictionary<string,Vector2> controls=new();
        static readonly Dictionary<ExoSlot,Vector2> surfaces=new();
        static PatriotUpgrades screen;
        static ExoSlot[] lastMask;
        static int responses;
        static bool TestDown(int button)=>button==0&&press14==1;
        static bool TestUp(int button)=>button==0&&press14==2;
        static bool TestHeld(int button)=>button==0&&press14 is 1 or 3;
        static void Cursor14(ref Vector2 __result)=>__result=cursor14;
        static IEnumerable<CodeInstruction> ClickSource(IEnumerable<CodeInstruction> source){
            int replaced=0;
            foreach(var op in source){
                if(op.operand is MethodInfo m&&m.DeclaringType.FullName=="UnityEngine.Input"){
                    string replacement=m.Name switch{
                        "GetMouseButtonDown"=>nameof(TestDown),"GetMouseButtonUp"=>nameof(TestUp),
                        "GetMouseButton"=>nameof(TestHeld),_=>null};
                    if(replacement!=null){op.operand=AccessTools.Method(typeof(Program),replacement);replaced++;}
                }
                yield return op;
            }
            if(replaced!=4)throw new Exception("Unexpected input dispatch "+replaced);
        }
        static void SeeControl(Rect __0,string __1,bool __result){
            if(Event.current.type==EventType.Repaint){
                if(__1=="Part.Core")controls.Remove("Action");
                // The 1080p inspect pane can move by a header row between
                // the layout and input passes. Measure the local cursor error
                // in this window before dispatching a simulated click.
                controls[__1]=FactoryTab?
                    cursor14+(__0.center-Event.current.mousePosition)*Prefs.UIScale:
                    GUIUtility.GUIToScreenPoint(__0.center);
            }
            if(__result){received=__1;responses++;}
        }
        static void SeeDiagram(object __instance,Rect __0){
            if(Event.current.type!=EventType.Repaint)return;
            var mask=(ExoSlot[])Get(__instance,"hits");
            if(mask==null||ReferenceEquals(mask,lastMask))return;
            surfaces.Clear();lastMask=mask;
            int w=(int)Get(__instance,"width"),h=(int)Get(__instance,"height");
            var counts=new int[6];
            foreach(var m in mask)counts[(int)m]++;
            for(int i=1;i<=5;i++){
                if((bool)AccessTools.Method(__instance.GetType(),"OpenSocket").Invoke(__instance,new object[]{(ExoSlot)i})){
                    var p0=((Vector2[])Get(__instance,"centers"))[i];
                    surfaces[(ExoSlot)i]=GUIUtility.GUIToScreenPoint(__0.position+Vector2.Scale(__0.size,p0));
                    LogLine($"Empty socket {(ExoSlot)i} at {surfaces[(ExoSlot)i]}");
                    continue;
                }
                int best=0,index=0;
                for(int p=w*4+4;p<mask.Length-4*w-4;p+=3){
                    if((int)mask[p]!=i)continue;
                    int score=0;
                    for(int r=3;r<46&&p-r*w>=0&&p+r*w<mask.Length&&p%w>=r&&p%w+r<w;r+=4){
                        if(mask[p-r]!=mask[p]||mask[p+r]!=mask[p]||mask[p-w*r]!=mask[p]||mask[p+w*r]!=mask[p])break;
                        score=r;
                    }
                    if(score>best){best=score;index=p;}
                }
                if(best==0)continue;
                var point=__0.position+new Vector2((index%w+.5f)/w*__0.width,(index/w+.5f)/h*__0.height);
                surfaces[(ExoSlot)i]=FactoryTab?cursor14+(point-Event.current.mousePosition)*Prefs.UIScale:GUIUtility.GUIToScreenPoint(point);
                LogLine($"Hit area {(ExoSlot)i} pixels={counts[i]} point={surfaces[(ExoSlot)i]} margin={best}");
            }
        }
        static void HangarHooks(Harmony patch){
            var dispatch=AccessTools.TypeByName("RimWorldWaylith.Imgui.ImguiDispatch");
            HarmonyMethod H(string name)=>new HarmonyMethod(typeof(Program),name);
            patch.Patch(AccessTools.Method(dispatch,"ReadPhysMouse"),postfix:H(nameof(Cursor14)));
            patch.Patch(AccessTools.Method(dispatch,"DispatchInput"),transpiler:H(nameof(ClickSource)));
            patch.Patch(AccessTools.Method(typeof(PatriotUpgrades),"Click"),postfix:H(nameof(SeeControl)));
            patch.Patch(AccessTools.Method(AccessTools.TypeByName("Patriot.ArmoryDiagram"),"Draw"),postfix:H(nameof(SeeDiagram)));
        }
        static IEnumerable<int> Tap(string id,ExoSlot slot=ExoSlot.None){
            Require(slot==ExoSlot.None?controls.ContainsKey(id):surfaces.ContainsKey(slot),"missing control "+id+" "+slot);
            var pos=slot==ExoSlot.None?controls[id]:surfaces[slot];
            Require(pos.x>0&&pos.y>0&&pos.x<Screen.width&&pos.y<Screen.height,"outside display "+pos);
            cursor14=pos;received=null;responses=0;
            if(FactoryTab&&slot==ExoSlot.None){
                yield return 0;yield return 0;
                cursor14=pos=controls[id];
            }
            yield return 0;yield return 0;
            press14=1;yield return 0;press14=2;yield return 0;press14=0;
            yield return 0;cursor14=new Vector2(Screen.width-30,Screen.height-180);
            yield return 0;
            var selected=Get(screen,"chosen");
            var caption=selected==null?"-":(string)Get(selected,"caption");
            LogLine($"Clicked {id} {slot} at {pos} received={received} section={Get(screen,"section")} choice={caption}");
            Require(responses==1&&received==id,"one native click for "+id+" received "+received);
            if(slot!=ExoSlot.None)Require((ExoSlot)Get(screen,"section")==slot,"clicked region "+slot);
        }
        static IEnumerable<int> OpenHangar(VehiclePawn suit){
            foreach(var w in Find.WindowStack.Windows.Where(w=>w.GetType().Name=="EditWindow_Log"||w is Dialog_MessageBox).ToArray())w.Close(false);
            Find.Selector.ClearSelection();
            Find.Selector.Select(suit,false,false);
            foreach(var f in Wait(4))yield return 0;
            var tabs=suit.def.inspectorTabsResolved;
            LogLine("Inspect tabs "+string.Join(", ",tabs.Select(x=>x.GetType().Name)));
            Require(tabs.Count(t=>t is PatriotUpgrades)==1&&!tabs.Any(t=>t is ITab_Vehicle_Upgrades),"only one armory tab");
            screen=InspectPaneUtility.OpenTab(typeof(PatriotUpgrades)) as PatriotUpgrades;
            Require(screen!=null&&screen.IsVisible,"opened Patriot equipment menu");
            foreach(var f in Wait(5))yield return 0;
            var page=(MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow;
            Require(page.OpenTabType==typeof(PatriotUpgrades),"armory stayed open");
            LogLine($"Armory {Screen.width}x{Screen.height} real controls {string.Join(",",controls.Keys)}");
        }
        static void FrameWorkshop(VehiclePawn suit){
            // Keep the actual suit visible alongside the inspection pane.
            bool wide=Screen.width>=1600;
            Focus(suit.Position+IntVec3.West*(wide?5:9),wide?6.7f:7.4f);
        }
        static IEnumerable<int> Hangar(){
            manual=true;
            var suit=Add();var tree=suit.CompUpgradeTree;
            FrameWorkshop(suit);
            foreach(var step in Step(156))yield return 0;
            foreach(var step in OpenHangar(suit))yield return 0;
            foreach(var f in Shot("chassis"))yield return 0;
            Require(surfaces.Count==5,"five hit regions");
            var original=lastMask;
            Require(tree.Props.def.nodes.All(n=>n.UpgradeImage!=null&&n.UpgradeImage!=BaseContent.BadTex),"icon load");
            Require(suit.def.inspectorTabs.Count(t=>t==typeof(PatriotUpgrades))==1&&
                !suit.def.inspectorTabs.Contains(typeof(ITab_Vehicle_Upgrades)),"Patriot tab type");
            Require(!DefDatabase<ThingDef>.AllDefsListForReading.Any(d=>d!=suit.def&&
                d.inspectorTabs?.Contains(typeof(PatriotUpgrades))==true),"changed an unrelated def");
            foreach(var f in Tap("SEAF_SeamlessWelds"))yield return 0;
            foreach(var f in Shot("locked"))yield return 0;
            Require(!controls.ContainsKey("Action")&&!tree.Upgrading&&!tree.PrerequisitesMet(Node(suit,3)),"welds still locked");
            foreach(var f in Tap("Required"))yield return 0;
            Require(!tree.Upgrading&&(UpgradeNode)Get(Get(screen,"chosen"),"node")==Node(suit,0),"view steel");
            foreach(var f in Tap("Group.Armor"))yield return 0;
            foreach(var f in Shot("armor"))yield return 0;
            foreach(var slot in new[]{ExoSlot.LeftArm,ExoSlot.RightArm,ExoSlot.Roof,ExoSlot.Legs,ExoSlot.Core}){
                foreach(var f in Tap("Model",slot))yield return 0;
                if(slot!=ExoSlot.Core)foreach(var f in Shot(slot.ToString()))yield return 0;
                if(slot==ExoSlot.LeftArm||slot==ExoSlot.RightArm){
                    foreach(var f in Tap(slot==ExoSlot.LeftArm?keys[7]:keys[8]))yield return 0;
                    Require(!controls.ContainsKey("Action"),"cannot install an arm without rearm");
                    if(slot==ExoSlot.RightArm)foreach(var f in Shot("requires-rearm"))yield return 0;
                    foreach(var f in Tap("Required"))yield return 0;
                    Require(!tree.Upgrading&&(ExoSlot)Get(screen,"section")==ExoSlot.Core&&
                        (UpgradeNode)Get(Get(screen,"chosen"),"node")==Node(suit,2),"view rearm");
                }
            }
            foreach(var f in Tap("SEAF_Chemfuel"))yield return 0;
            foreach(var f in Shot("chemfuel"))yield return 0;
            foreach(var f in Tap("SEAF_Rearm"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(tree.NodeUnlocking==Node(suit,2)&&!tree.upgrade.Removal,"real rearm order");
            foreach(var f in Shot("loading"))yield return 0;
            foreach(var f in Tap("Part.Roof"))yield return 0;
            foreach(var f in Tap("SEAF_AuxMachineGun"))yield return 0;
            Require(!controls.ContainsKey("Action")&&tree.NodeUnlocking==Node(suit,2),"job protected");
            foreach(var f in Tap("Job"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(!tree.Upgrading&&!tree.NodeUnlocked(Node(suit,2)),"cancel");
            Require(ReferenceEquals(original,lastMask),"changed the schematic while browsing");
            var pilot=map.mapPawns.FreeColonistsSpawned.First(x=>x is not VehiclePawn&&(bool)Call("Fit",x)&&suit.GetHandler("pilot").CanOperateRole(x));
            Require(suit.TryAddPawn(pilot,suit.GetHandler("pilot")),"board");
            foreach(var f in Wait(5))yield return 0;
            Require(!controls.ContainsKey("Action")&&suit.AllPawnsAboard.Contains(pilot)&&!tree.Upgrading,"pilot protected");
            foreach(var f in Shot("occupied"))yield return 0;
        }
        static Pawn[] Constructors()=>map.mapPawns.FreeColonists.Where(p=>p is not VehiclePawn&&p.Spawned&&
            !p.Downed&&p.Faction==Faction.OfPlayer&&p.workSettings!=null&&
            !p.WorkTypeIsDisabled(WorkTypeDefOf.Construction)&&!p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)).ToArray();
        static void Shift(VehiclePawn suit){
            foreach(var c in suit.OccupiedRect())map.areaManager.Home[c]=true;
            var workers=Constructors();
            Require(workers.Length>0,"no workers for test");
            foreach(var pawn in workers){
                if(pawn.Drafted)pawn.drafter.Drafted=false;
                pawn.workSettings.EnableAndInitializeIfNotAlreadyInitialized();
                pawn.workSettings.DisableAll();
                pawn.workSettings.SetPriority(WorkTypeDefOf.Construction,1);
                pawn.workSettings.SetPriority(WorkTypeDefOf.Hauling,1);
                for(int i=0;i<24;i++)pawn.timetable.SetAssignment(i,TimeAssignmentDefOf.Work);
                pawn.needs.food.CurLevelPercentage=1;pawn.needs.rest.CurLevelPercentage=1;
                pawn.jobs.StopAll();
            }
            LogLine("Colony shift "+string.Join(" ",workers.Select(p=>p.ThingID)));
        }
        static IEnumerable<int> Labor(VehiclePawn suit,int index,bool takingOff=false,string stopAt=null)=>
            Labor(suit,Node(suit,index),takingOff,stopAt);
        static IEnumerable<int> Labor(VehiclePawn suit,UpgradeNode n,bool takingOff=false,string stopAt=null){
            var tree=suit.CompUpgradeTree;
            Require(tree.NodeUnlocking==n&&tree.upgrade.Removal==takingOff,"expected queued work "+n.key);
            bool carried=false,built=false,progress=false;
            var workers=Constructors();
            int start=Tick;
            foreach(var f in Step(n.work>=6000?54000:24000,()=>!tree.Upgrading,mode.StartsWith("plates")||mode=="hangararms"||mode=="factoryinstall"?80:16)){
                foreach(var pawn in workers){
                    string job=pawn.CurJobDef?.defName;
                    if(job!="UpgradeVehicle"&&job!="LoadUpgradeMaterials")continue;
                    if((job=="UpgradeVehicle"?pawn.CurJob.targetA:pawn.CurJob.targetB).Thing!=suit)continue;
                    if(job=="UpgradeVehicle"?built:carried)continue;
                    Require(!pawn.CurJob.playerForced,"work was forced");
                    if(job=="UpgradeVehicle")built=true;
                    else carried=true;
                    LogLine($"{n.key} {job} worker={pawn.ThingID} tick={Tick}");
                }
                if(!progress&&tree.Upgrading&&tree.upgrade.WorkLeft<n.work*.78f&&tree.upgrade.WorkLeft>0){
                    progress=true;
                    LogLine($"{n.key} remaining={tree.upgrade.WorkLeft} stored={tree.StoredCostSatisfied} tick={Tick}");
                    Require(tree.NodeUnlocked(n)==takingOff,"changed before completion");
                    if(stopAt!=null){
                        Require(built&&carried&&tree.StoredCostSatisfied,"expected materials and construction");
                        foreach(var t in Shot(stopAt))yield return 0;
                        Save();yield break;
                    }
                }
                yield return 0;
            }
            var result=n.key=="SEAF_WeldBolted"?Node(suit,12):n;
            Require(!tree.Upgrading&&tree.NodeUnlocked(result)!=takingOff&&built&&stopAt==null,"finish "+n.key+" "+string.Join(" ",workers.Select(w=>w.CurJobDef?.defName)));
            LogLine($"VF completed {n.key} removal={takingOff} ticks={Tick-start}");
            foreach(var f in Wait(4))yield return 0;
        }
        static IEnumerable<int> WorkshopJob(){
            manual=true;
            var suit=seed=="fresh"?Add():Fleet().Last();
            var tree=suit.CompUpgradeTree;
            var rearm=Node(suit,2);
            FrameWorkshop(suit);
            if(seed=="fresh"){
                foreach(var f in Step(84))yield return 0;
                Shift(suit);
                var p=Constructors().OrderBy(x=>x.Position.DistanceTo(suit.Position)).First();
                foreach(var ingredient in rearm.ingredients){
                    int count=ingredient.count;
                    while(count>0){
                        int stack=Math.Min(count,ingredient.thingDef.stackLimit);
                        Supply(p,ingredient.thingDef,stack);count-=stack;
                    }
                }
                foreach(var f in OpenHangar(suit))yield return 0;
                foreach(var f in Tap("SEAF_Rearm"))yield return 0;
                foreach(var f in Tap("Action"))yield return 0;
                foreach(var f in Labor(suit,2,false,"work"))yield return 0;
                Require(tree.Upgrading&&!tree.NodeUnlocked(rearm),"saved in progress");
                yield break;
            }
            Require(tree.Upgrading&&tree.NodeUnlocking==rearm&&tree.upgrade.WorkLeft<.8f*rearm.work&&
                tree.StoredCostSatisfied&&!tree.NodeUnlocked(rearm),"paid work did not survive reload");
            LogLine($"Restored {tree.NodeUnlocking.key} workLeft={tree.upgrade.WorkLeft} tick={Tick}");
            foreach(var f in OpenHangar(suit))yield return 0;
            Require((ExoSlot)Get(screen,"section")==ExoSlot.Core&&controls.ContainsKey("Action")&&
                (UpgradeNode)Get(Get(screen,"chosen"),"node")==rearm,"tab resumes pending task");
            foreach(var f in Shot("restored"))yield return 0;
            foreach(var f in Labor(suit,2))yield return 0;
            Require((bool)Get(Tank(suit),"rearm"),"missing service ports");
            foreach(var f in Shot("installed"))yield return 0;
            foreach(var f in Tap("Part.LeftArm"))yield return 0;
            foreach(var f in Tap("SEAF_LeftBlank"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            int left=Pod(suit).shellCount,right=Gun(suit).shellCount;
            foreach(var f in Labor(suit,9))yield return 0;
            Require(Kit(suit,1)==ArmWeapon.Empty&&Gun(suit).shellCount==right,"stowed pod");
            foreach(var f in Tap("Part.Core"))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.LeftArm))yield return 0;
            foreach(var f in Shot("empty"))yield return 0;
            foreach(var f in Tap("SEAF_LeftGatling"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(tree.NodeUnlocked(Node(suit,9))&&Kit(suit,1)==ArmWeapon.Empty,"early replacement");
            foreach(var f in Tap("Action"))yield return 0;
            Require(!tree.Upgrading&&tree.NodeUnlocked(Node(suit,9))&&Kit(suit,1)==ArmWeapon.Empty,"replacement cancel");
            foreach(var f in Tap("Action"))yield return 0;
            foreach(var f in Labor(suit,7))yield return 0;
            Require(Kit(suit,1)==ArmWeapon.Gun&&Pod(suit).shellCount==0&&Gun(suit).shellCount==right&&
                !tree.NodeUnlocked(Node(suit,9)),"single order swap");
            foreach(var f in Shot("twin"))yield return 0;
            foreach(var f in Tap("Part.Core"))yield return 0;
            foreach(var f in Tap("SEAF_Rearm"))yield return 0;
            Require(!controls.ContainsKey("Action"),"installed arm should protect parent");
            foreach(var f in Shot("parent"))yield return 0;
            foreach(var f in Tap("Part.LeftArm"))yield return 0;
            foreach(var f in Tap("StockLeftArm"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            foreach(var f in Labor(suit,7,true))yield return 0;
            Require(Kit(suit,1)==ArmWeapon.Rockets&&Pod(suit).shellCount==left&&Gun(suit).shellCount==right,"ammo after restoring");
            LogLine($"Factory restored. Left {left} right {right}");
            foreach(var f in Tap("Part.Core"))yield return 0;
            foreach(var f in Tap("SEAF_Rearm"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            var confirm=Find.WindowStack.Windows.OfType<Dialog_MessageBox>().SingleOrDefault();
            Require(confirm!=null&&tree.NodeUnlocked(rearm)&&!tree.Upgrading,"confirmation for paid kit");
            confirm.Close(false);
            foreach(var f in Wait(3))yield return 0;
            Require(tree.NodeUnlocked(rearm)&&!tree.Upgrading,"dismissed refund");
        }
        static IEnumerable<int> WorkshopSets(){
            manual=true;
            var suit=Add();var tree=suit.CompUpgradeTree;
            FrameWorkshop(suit);
            foreach(var f in Step(85))yield return 0;
            Shift(suit);
            // Fixture only. All changes from here on are regular UI orders.
            Unlock(suit,0);Unlock(suit,2);Unlock(suit,4);Unlock(suit,8);
            foreach(var f in OpenHangar(suit))yield return 0;
            foreach(var f in Tap("SEAF_SeamlessWelds"))yield return 0;
            Require(controls.ContainsKey("Action")&&tree.PrerequisitesMet(Node(suit,3)),"welds still locked after steel");
            foreach(var f in Shot("unlocked"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            foreach(var f in Labor(suit,3))yield return 0;
            Require((bool)Get(Tank(suit),"seamless"),"missing finish");
            foreach(var f in Tap("SEAF_Steel"))yield return 0;
            Require(!controls.ContainsKey("Action"),"steel refund through welds");
            foreach(var f in Shot("steel-parent"))yield return 0;
            foreach(var f in Tap("Group.Armor"))yield return 0;
            foreach(var f in Shot("steel-armor"))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.RightArm))yield return 0;
            Check(suit,0,ArmWeapon.Rockets,0);Check(suit,1,ArmWeapon.Rockets,14);
            foreach(var f in Shot("pods"))yield return 0;
            foreach(var f in Tap("SEAF_RightBlank"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(tree.NodeUnlocking==Node(suit,10)&&tree.NodeUnlocked(Node(suit,8)),"right switch");
            foreach(var f in Tap("Action"))yield return 0;
            Check(suit,0,ArmWeapon.Rockets,0);
            foreach(var f in Tap("Model",ExoSlot.Roof))yield return 0;
            foreach(var f in Shot("roof-mg"))yield return 0;
            foreach(var f in Tap("SEAF_AuxLaser"))yield return 0;
            foreach(var f in Shot("replace"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require((bool)Get(Tank(suit),"roofMG")&&!(bool)Get(Tank(suit),"roofLaser"),"MG lost before replacement");
            foreach(var f in Labor(suit,5))yield return 0;
            Require(!(bool)Get(Tank(suit),"roofMG")&&(bool)Get(Tank(suit),"roofLaser")&&
                !tree.NodeUnlocked(Node(suit,4))&&!tree.NodeUnlocked(Node(suit,6)),"roof replacement");
            foreach(var f in Shot("roof-laser"))yield return 0;
            foreach(var f in Tap("SEAF_AuxFlamer"))yield return 0;
            foreach(var f in Shot("roof-flamer"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(tree.NodeUnlocking==Node(suit,6)&&tree.NodeUnlocked(Node(suit,5)),"flamer order");
            foreach(var f in Tap("Action"))yield return 0;
            foreach(var f in Tap("StockRoof"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            foreach(var f in Labor(suit,5,true))yield return 0;
            Require((new[]{4,5,6}).All(i=>!tree.NodeUnlocked(Node(suit,i)))&&!(bool)Get(Tank(suit),"roofLaser"),"roof clear");
            foreach(var f in Shot("bare-roof"))yield return 0;
            var second=Add();
            foreach(var f in OpenHangar(second))yield return 0;
            Require((ExoSlot)Get(screen,"section")==ExoSlot.Core&&controls.ContainsKey("Action")&&
                !second.CompUpgradeTree.NodeUnlocked(Node(second,0))&&tree.NodeUnlocked(Node(suit,3)),"second suit state");
            foreach(var f in Tap("SEAF_Chemfuel"))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(second.CompUpgradeTree.NodeUnlocking==Node(second,1)&&!tree.Upgrading,"order assigned to another suit");
            foreach(var f in Tap("Action"))yield return 0;
            Require(!second.CompUpgradeTree.Upgrading,"chemfuel cancel");
        }
        static IEnumerable<int> WorkshopLegacy(){
            manual=true;
            var suit=Fleet().Single();
            FrameWorkshop(suit);
            foreach(var f in Step(12))yield return 0;
            Check(suit,0,ArmWeapon.Rockets,13);Check(suit,1,ArmWeapon.Empty,0);
            Require(Mount(suit,0).Health==0&&Gun(suit).ComponentDisabled,"legacy arm damage");
            foreach(int i in new[]{0,2,8,9})Require(suit.CompUpgradeTree.NodeUnlocked(Node(suit,i)),"legacy "+keys[i]);
            foreach(var f in OpenHangar(suit))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.RightArm))yield return 0;
            Require((UpgradeNode)Get(Get(screen,"chosen"),"node")==Node(suit,8),"wrong damaged side");
            foreach(var f in Shot("broken"))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.LeftArm))yield return 0;
            Require((UpgradeNode)Get(Get(screen,"chosen"),"node")==Node(suit,9),"wrong empty side");
            foreach(var f in Shot("stowed"))yield return 0;
            Require(!suit.CompUpgradeTree.Upgrading&&Mount(suit,0).Health==0&&Gun(suit).shellCount==13,"inspecting mutated old fit");
        }
        static IEnumerable<int> Run()=>mode switch{
            _ when mode.StartsWith("shipgroup")=>ShipGroup(),
            "factoryinstall"=>InstallPair(),
            _ when LumberTest=>LumbererService(),
            "factoryworkshop"=>FactoryWorkshop(),
            "factorysockets" or "factorysocketsload"=>SocketTrial(),
            "factorymirror"=>MirrorCombat(),
            "factorycustom"=>CustomLegacy(),
            "factorymix" or "factorymixload" or "factorymixair" or "factorymixairload"=>MixedHire(),
            "factorynative" or "factorynativeload"=>NativeFire(),
            "factorycombat" or "factorycombatload"=>FactoryCombat(),
            "factorycalls" or "factoryresume" or "factorymigration" or "factorylanded" or "factorydirect" or "factoryqueue" or "factoryflight" or "factorybare"=>FactoryCalls(),
            _ when mode.StartsWith("hangarpaint")=>PaintChecks(),
            _ when ArmTrial=>ArmTrials(),
            _ when mode.StartsWith("battle")=>ArmorBattles(),
            _ when mode.StartsWith("plates")=>PlateChecks(),
            "hangararms"=>WorkshopArms(),"hangarlegacy"=>WorkshopLegacy(),"hangarsets"=>WorkshopSets(),"hangarjob" or "hangarresume"=>WorkshopJob(),"hangar" or "hangarfull"=>Hangar(),"retake"=>Retake(),"combined"=>SupplyAndFire(),"ui"=>UpgradeView(),"lineup"=>Lineup(),"service"=>ShowService(),"auto"=>AutoTest(),"held"=>HoldSave(),"ordered"=>OrderedSave(),"queues"=>OrderedLoad(),"matrix" or "reel"=>Matrix(),"modules"=>Modules(),"modload"=>ModuleLoad(),"damaged"=>DamagedLoad(),"roof"=>Initial(),"resume"=>Next(),"finish"=>Finish(),_=>throw new Exception(mode)};
    }
}
