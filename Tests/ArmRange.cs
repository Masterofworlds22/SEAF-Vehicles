using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Patriot;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;

namespace RetrofitProof {
    internal static partial class Program {
        static IEnumerable<int> WorkshopArms(){
            manual=true;
            v=Add();var tree=v.CompUpgradeTree;
            FrameWorkshop(v);
            foreach(var f in Step(85))yield return 0;
            Shift(v);
            foreach(var f in OpenHangar(v))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.RightArm))yield return 0;
            foreach(var f in Tap("SEAF_RightAutocannon"))yield return 0;
            Require(!controls.ContainsKey("Action"),"AC available before rearm");
            foreach(var f in Tap("Next"))yield return 0;
            Require(!controls.ContainsKey("Action"),"AT available before rearm");
            foreach(var f in Tap("SEAF_RightGatlingLaser"))yield return 0;
            Require(!controls.ContainsKey("Action"),"laser available before rearm");
            foreach(var f in Shot("locked"))yield return 0;
            Unlock(v,2);
            foreach(var f in Wait(5))yield return 0;
            foreach(var f in Tap("Back"))yield return 0;
            foreach(var f in PaidArm(0,ArmWeapon.Autocannon))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.LeftArm))yield return 0;
            foreach(var f in Tap("Next"))yield return 0;
            foreach(var f in PaidArm(1,ArmWeapon.AntiTank))yield return 0;
            foreach(var f in Tap("Model",ExoSlot.RightArm))yield return 0;
            foreach(var f in Tap("Next"))yield return 0;
            foreach(var f in PaidArm(0,ArmWeapon.GatlingLaser))yield return 0;
            Require(!tree.NodeUnlocked(WeaponNode(0,ArmWeapon.Autocannon)),"replacement left old AC installed");
            Profile(0,ArmWeapon.GatlingLaser,75);Profile(1,ArmWeapon.AntiTank,0);
            Require(surfaces.ContainsKey(ExoSlot.LeftArm)&&surfaces.ContainsKey(ExoSlot.RightArm),"arm schematic hit test");
        }
        static IEnumerable<int> PaidArm(int hand,ArmWeapon kind){
            var tree=v.CompUpgradeTree;
            var node=WeaponNode(hand,kind);
            var prior=Kit(v,hand);
            float value=v.MarketValue+Bill(node)-(prior==(ArmWeapon)hand?0:Bill(WeaponNode(hand,prior)));
            var pawn=Constructors().OrderBy(p=>p.Position.DistanceTo(v.Position)).First();
            foreach(var ingredient in node.ingredients){
                int count=ingredient.count;
                while(count>0){
                    int stack=Math.Min(count,ingredient.thingDef.stackLimit);
                    Supply(pawn,ingredient.thingDef,stack);count-=stack;
                }
            }
            foreach(var f in Tap(node.key))yield return 0;
            foreach(var f in Shot("menu-"+kind))yield return 0;
            foreach(var f in Tap("Action"))yield return 0;
            Require(Kit(v,hand)==prior,"changed before paid job "+kind);
            foreach(var f in Labor(v,node))yield return 0;
            VerifyPrice(value,node.key);
            if(socketOptions.Contains(kind))SocketCount(hand,kind,0);
            else Profile(hand,kind,kind==ArmWeapon.GatlingLaser?75:0);
            foreach(var f in Shot("fitted-"+kind))yield return 0;
        }
        static bool autoTrial;
        static Pawn RifleTarget(IntVec3 place){
            var faction=Faction.OfPirates??Find.FactionManager.AllFactionsListForReading.First(f=>
                !f.def.hidden&&!f.defeated&&f.def.humanlikeFaction&&f.HostileTo(Faction.OfPlayer));
            var enemy=PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                DefDatabase<PawnKindDef>.GetNamed("Mercenary_Gunner"),faction,forceGenerateNewPawn:true,
                canGeneratePawnRelations:false,mustBeCapableOfViolence:true,allowPregnant:false,
                allowAddictions:false,forcedXenotype:XenotypeDefOf.Baseliner,biocodeWeaponChance:0f));
            foreach(var gear in enemy.apparel.WornApparel.ToArray()){
                enemy.apparel.Remove(gear);gear.Destroy();
            }
            Require(place.Standable(map)&&place.GetFirstPawn(map)==null,"occupied target "+place);
            GenSpawn.Spawn(enemy,place,map,Rot4.West);
            Require(enemy.HostileTo(v),"friendly range target");
            var job=JobMaker.MakeJob(JobDefOf.Wait,2400);
            job.playerForced=true;enemy.jobs.StartJob(job,JobCondition.InterruptForced);
            return enemy;
        }
        static IEnumerable<int> ArmTargets(){
            controlledLane=false;
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(145))yield return 0;
            for(int i=0;i<2;i++)SetWeapon(i,ArmWeapon.GatlingLaser);
            foreach(var f in SeatTrial("laser-contact"))yield return 0;
            var pawn=RifleTarget(target.ToIntVec3());
            foreach(var f in FireTicks(35))yield return 0;
            Require(Socket(v,0).targetInfo.Thing==pawn,"failed to acquire pawn under cursor");
            float starting=pawn.health.summaryHealth.SummaryHealthPercent;
            Hold(0,true);
            foreach(var f in FireTicks(39,1))yield return 0;
            Hold(0,false);
            float current=pawn.health.summaryHealth.SummaryHealthPercent;
            LogLine($"Laser contact {pawn.ThingID} health {starting:F4} to {current:F4} hits={impacts[0]}");
            Require(hitThings.Contains(pawn.thingIDNumber)&&current<starting,"no native laser damage");
            EndFire(1,0);
            if(pawn.Spawned)pawn.Destroy();
            Call("LeavePilot");
            Require(!Piloting&&Option("Auto laser").isActive(),"automatic laser default");
            foreach(var f in Step(90))yield return 0;
            autoTrial=true;clip="automatic-lasers";fromTick=Tick;ClearStats();
            record=true;
            var enemy=RifleTarget(At(5,1));
            foreach(var f in Step(1080,()=>enemy.Downed||enemy.Dead||failure!=null,1))yield return 0;
            int used=fires.Sum();
            Require(failure==null&&fires[0]>0&&fires[1]>0&&(enemy.Dead||enemy.Downed),
                $"automatic lasers against {enemy.ThingID} shots={fires[0]}/{fires[1]} {failure}");
            foreach(var f in Step(48))yield return 0;
            Require(failure==null&&fires.Sum()==used,"late automatic pulse "+failure);
            LogLine($"Automatic laser stop at {fires[0]}/{fires[1]} dead={enemy.Dead} down={enemy.Downed}");
            record=autoTrial=false;WriteData();
            if(enemy.Spawned)enemy.Destroy();
#if SD_CE
            foreach(var f in ParkTrial())yield return 0;
            foreach(var f in WallShots())yield return 0;
#endif
        }
#if SD_CE
        static IEnumerable<int> WallShots(){
            var plates=new List<Thing>();
            foreach(var kind in new[]{ArmWeapon.Autocannon,ArmWeapon.AntiTank,ArmWeapon.GatlingLaser}){
                SetWeapon(0,kind);SetWeapon(1,ArmWeapon.Empty);
                if(kind!=ArmWeapon.GatlingLaser)Socket(v,0).shellCount=1;
                foreach(var f in Step(25))yield return 0;
                foreach(var f in SeatTrial("intercept-"+kind))yield return 0;
                for(int z=-3;z<=2;z++){
                    var wall=ThingMaker.MakeThing(ThingDefOf.Wall,ThingDefOf.Plasteel);
                    GenSpawn.Spawn(wall,At(4,z),map);plates.Add(wall);
                }
                foreach(var f in FireTicks(18))yield return 0;
                Hold(0,true);
                foreach(var f in FireTicks(10,1))yield return 0;
                Hold(0,false);
                foreach(var f in FireTicks(52))yield return 0;
                var hit=plates.FirstOrDefault(w=>hitThings.Contains(w.thingIDNumber));
                LogLine($"Wall shot {kind} hits={impacts[0]} blasts={explosions[0]} wall={hit?.ThingID} hp={hit?.HitPoints}");
                Require(hit!=null&&(hit.Destroyed||hit.HitPoints<hit.MaxHitPoints),"missed wall "+kind);
                EndFire(1,0);
                foreach(var wall in plates)if(wall.Spawned)wall.Destroy();
                plates.Clear();
                foreach(var f in ParkTrial())yield return 0;
            }
        }
#endif
        // A private 60 Hz timeline recorded at two or three ticks per frame.
        // The source events are native launch, impact and SoundDef calls.
        static IEnumerable<int> CaptureTicks(int ticks,int spacing,bool firing){
            foreach(var f in Step(ticks,null,spacing)){
                if(firing)TraceFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(root,clip+"-"+atFrame.ToString("D4")+".png"));
                atFrame++;
                yield return 0;
                if(failure!=null){WriteData();Require(false,failure);}
            }
        }
        static IEnumerable<int> ServiceFootage(Pawn worker,ArmWeapon kind){
            clip=kind+"-service";
            Focus(site,3.14f);
            // Stage the hauler behind the drum, outside the suit silhouette.
            // The colony's normal hauling and service job does the rest.
            worker.Position=At(-4,-2);
            worker.drafter.Drafted=false;
            var ammo=TrialAmmo(kind);
            int n=Capacity(kind);
            Supply(worker,ammo,n);Start(worker,v,ammo,n);
            foreach(var f in Step(2200,()=>JobOf(v)!=null||worker.CurJobDef?.defName!=Reload,1))yield return 0;
            Require(JobOf(v)!=null&&worker.carryTracker.CarriedThing?.stackCount==n,"no worker for "+clip);
            fromTick=Tick;atFrame=0;record=true;
            foreach(var f in CaptureTicks(ServiceTicks(kind)+24,3,false))yield return 0;
            record=false;WriteData();
            Require(Rounds(0)==n&&Total(ammo)==0,"missing ammunition "+clip);
            worker.drafter.Drafted=true;
            LogLine($"{clip} frames={atFrame} ticks={Tick-fromTick} supply={n}");
        }
        // Store only the returns from this swap in the filming fixture.
        static void FilmFit(int hand,ArmWeapon kind){
            Thing[] Nearby()=>CellRect.CenteredOn(site,7)
                .SelectMany(c=>c.GetThingList(map))
                .Where(t=>t.Spawned&&t.def.category==ThingCategory.Item).ToArray();
            var prior=Nearby();
            SetWeapon(hand,kind);
            int reclaimed=0;
            foreach(var item in Nearby().Except(prior)){
                item.DeSpawn();
                Require(GenPlace.TryPlaceThing(item,At(-12,3),map,ThingPlaceMode.Near,out _),"store returned parts");
                reclaimed++;
            }
            LogLine($"Prepared {kind} lane with {reclaimed} returned stacks stored");
        }
        static IEnumerable<int> ArmShow(){
            var worker=Workers(1)[0];
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(145))yield return 0;
            FilmFit(1,ArmWeapon.Empty);
            foreach(var kind in new[]{ArmWeapon.Autocannon,ArmWeapon.AntiTank,ArmWeapon.GatlingLaser}){
                FilmFit(0,kind);
                foreach(var f in Step(25))yield return 0;
                if(kind!=ArmWeapon.GatlingLaser)
                    foreach(var f in ServiceFootage(worker,kind))yield return 0;
                Find.CameraDriver.SetRootPosAndSize(site.ToVector3Shifted()+new Vector3(2f,0,.70f),4.40f);
                foreach(var f in SeatTrial(kind+"-fire"))yield return 0;
                foreach(var f in CaptureTicks(30,2,true))yield return 0;
                Hold(0,true);
                if(kind==ArmWeapon.AntiTank){
                    foreach(var f in CaptureTicks(24,2,true))yield return 0;
                    Hold(0,false);
                    foreach(var f in CaptureTicks(148,2,true))yield return 0;
                    Hold(0,true);
                    foreach(var f in CaptureTicks(24,2,true))yield return 0;
                }else{
                    int length=kind==ArmWeapon.Autocannon?188:528;
                    foreach(var f in CaptureTicks(length,2,true))yield return 0;
                }
                Hold(0,false);
                if(kind==ArmWeapon.GatlingLaser){
                    Require(fires[0]==75&&Cannon(0,"LockUntil")>Tick,"show missed lock");
                    foreach(var f in CaptureTicks(254,2,true))yield return 0;
                    Hold(0,true);
                    foreach(var f in CaptureTicks(14,2,true))yield return 0;
                    Hold(0,false);
                }
                foreach(var f in CaptureTicks(72,2,true))yield return 0;
                EndFire(kind==ArmWeapon.GatlingLaser?76:2,0);
                LogLine($"{clip} frames={atFrame} ticks={Tick-fromTick}");
                foreach(var f in ParkTrial())yield return 0;
            }
        }
        // A fresh fixture for real release, stop and recovery under each driver.
        // Read continuous VP position, since a cell-only assertion misses drift.
        static Vector3 ExoPosition()=>(Vector3)Get(Get(Driver(v),"Input"),"Center");
        static bool ChassisHeld(){
            var patch=typeof(PatriotMod).Assembly.GetType("Patriot.HeavyBrace");
            return !(bool)HarmonyLib.AccessTools.Method(patch,"Prefix").Invoke(null,new object[]{v});
        }
        // Load 12 ticks into a real firing cycle. Swap the weapon without
        // advancing time, then repeat the check in a new game process.
        static IEnumerable<int> HeavyLoad(){
            manual=true;
            v=Fleet().Single();
            int hand=Kit(v,0)==ArmWeapon.Empty?1:0;
            var ledger=SideState(Tank(v),"Cannons",hand);
            var shooter=(ArmWeapon)Get(ledger,"heavySource");
            var installed=Kit(v,hand);
            bool swapped=mode=="heavyswap";
            int deadline=Cannon(hand,"atReady");
            Require(deadline-Tick>90&&deadline-Tick<=150,"outside recovery window");
            Require(shooter is ArmWeapon.Lumberer or ArmWeapon.AntiTank,"missing heavy shot");
            Require((installed!=shooter)==swapped,"wrong shot attribution");
            Require(ChassisHeld()==(!swapped&&shooter==ArmWeapon.AntiTank),"reloaded chassis hold");
            LogLine($"Reload {hand} shot={shooter} fitted={installed} remaining={deadline-Tick} hold={ChassisHeld()}");
            if(!swapped){
                SetWeapon(hand,shooter==ArmWeapon.Lumberer?ArmWeapon.AntiTank:ArmWeapon.Lumberer);
                Save();
            }
            var age=HarmonyLib.AccessTools.Method(ledger.GetType(),"HeavyAge");
            Require((int)age.Invoke(ledger,new object[]{Kit(v,hand),Tick})==-1,"inherited recoil");
            Require(!ChassisHeld()&&Cannon(hand,"atReady")==deadline,"hold or cooldown changed on swap");
            yield break;
        }
        static IEnumerable<int> BraceView(){
            bool mobile=mode is "lumbererright" or "lumbererleft";
            int hand=mode=="lumbererleft"?1:0;
            var weapon=mobile?ArmWeapon.Lumberer:ArmWeapon.AntiTank;
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(148))yield return 0;
            SetWeapon(1-hand,ArmWeapon.Empty);SetWeapon(hand,weapon);
            Socket(v,hand).shellCount=mobile?25:6;
            foreach(var f in Step(20))yield return 0;
            foreach(var f in SeatTrial("brace-pilot"))yield return 0;
            Focus(site,4.62f);
            var start=ExoPosition();
            direction=1;
            foreach(var f in Wait(4))yield return 0;
            int firedAt=-1;
            Vector3 parked=default;
            float minBob=100,maxPitch=0,maxSlip=0,barrel=0;
            int moving=0;
            var previous=start;
            var joint=SideState(Get(Driver(v),"Pose"),"Arms",hand);
            System.Numerics.Vector3 Lip()=>((System.Numerics.Matrix4x4[])Get(joint,"motion"))[3].Translation;
            var rest=mobile?Lip():default;
            foreach(var f in Step(164,null,1)){
                int t=Tick-fromTick;
                if(t==33)Hold(hand,true);
                if(fires[hand]>0&&firedAt<0){
                    firedAt=launchTicks[hand][0];previous=parked=ExoPosition();
                    Hold(hand,false);
                    Require(Cannon(hand,"atReady")==firedAt+150,"heavy cannon cycle");
                    LogLine($"Pilot launched at {firedAt} from {parked} initial {start}");
                    Require((parked-start).magnitude>.06f,"pilot never moving");
                }
                if(firedAt>=0&&Tick-firedAt<=59){
                    var pose=Get(Driver(v),"Pose");
                    float bob=(float)Get(pose,"BodyBob");
                    var joints=(System.Numerics.Matrix4x4[])Get(pose,"Joints");
                    maxPitch=Math.Max(maxPitch,joints[1].M23);
                    minBob=Math.Min(minBob,bob);
                    maxSlip=Math.Max(maxSlip,(parked-ExoPosition()).magnitude);
                    if(ExoPosition().z>previous.z+.0001f)moving++;
                    previous=ExoPosition();
                    if(mobile)barrel=Math.Max(barrel,(Lip()-rest).Length());
                    Require(ChassisHeld()!=mobile,"wrong movement gate at "+(Tick-firedAt));
                    if(mode!="braceview"&&Tick==firedAt+12)Save();
                    if(mode!="braceview"&&Tick-firedAt is 2 or 12 or 57)
                        ScreenCapture.CaptureScreenshot(Path.Combine(root,$"{mode}-{Tick-firedAt}.png"));
                }
                if(t==125)direction=0;
                TraceFrame();
#if SD_CE
                if(mode=="braceview"&&t%2==0)ScreenCapture.CaptureScreenshot(Path.Combine(root,"brace-pilot-"+(t/2-1).ToString("D4")+".png"));
#endif
                atFrame++;
                yield return 0;
            }
            direction=0;
            LogLine($"Pilot {weapon} {hand} travel={maxSlip:F6} advancing={moving}/59 pitch={maxPitch:F3} bob={minBob:F3} barrel={barrel:F4}");
            Require(firedAt>=0&&fires[hand]==1&&!ChassisHeld(),"single shot and recovery");
            if(mobile)Require(moving==59&&maxSlip>.3f&&maxPitch<.12f&&barrel>.01f,"Lumberer motion");
            else Require(maxSlip<.001f&&maxPitch>.16f&&minBob<-.12f,"pilot recoil hold");
            Require(ExoPosition().z-parked.z>.09f,"held direction never resumed");
            EndFire(hand==0?1:0,hand==1?1:0);
            Call("LeavePilot");autoTrial=true;controlledLane=false;
            foreach(var f in Step(64))yield return 0;
            var goal=At(0,-4);
            Require(v.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,goal),JobTag.Misc),"ordered route");
            start=ExoPosition();
            foreach(var f in Step(165,()=>Vector3.Distance(start,ExoPosition())>.13f,1))yield return 0;
            Require(Vector3.Distance(start,ExoPosition())>.12f,"path never moving");
            clip="brace-path";record=true;fromTick=Tick;
            var enemy=Hostile(At(6,-1));
            var auto=Option(mobile?"Auto Lumberer":"Auto AT gun");
            auto.toggleAction();
            foreach(var f in Step(172,()=>fires[hand]>1||failure!=null,1))yield return 0;
            auto.toggleAction();
            Require(failure==null&&fires[hand]==2&&v.vehiclePather.Moving,"route shot "+failure+" "+v.Position);
            int release=launchTicks[hand].Last();
            var onPath=ExoPosition();maxSlip=0;moving=0;previous=onPath;
            foreach(var f in Step(59,null,1)){
                maxSlip=Math.Max(maxSlip,(onPath-ExoPosition()).magnitude);
                if((previous-ExoPosition()).magnitude>.0001f)moving++;
                previous=ExoPosition();
                Require(ChassisHeld()!=mobile,"path hold");
                Require(v.vehiclePather.Moving&&v.CurJob?.def==JobDefOf.Goto,"lost move order");
                yield return 0;
            }
            LogLine($"Route {weapon} {hand} travel={maxSlip:F6} advancing={moving}/59");
            Require(Tick==release+59&&(mobile?maxSlip>.3f&&moving==59:maxSlip<.001f),"route motion "+maxSlip);
            Require(v.vehiclePather.Destination.Cell==goal,"path destination changed during hold");
            foreach(var f in Step(540,()=>!v.vehiclePather.Moving,2))yield return 0;
            LogLine($"Path travel={maxSlip:F6} tick={release} at {onPath}, resumed to {v.Position}, goal {goal}");
            Require(v.OccupiedRect().Contains(goal)&&(onPath-ExoPosition()).magnitude>3f&&
                !v.vehiclePather.Moving&&failure==null,"route never resumed "+failure+" "+ExoPosition());
            autoTrial=record=false;WriteData();
        }

        static float RotorAngle(object rig){
            var matrix=(System.Numerics.Matrix4x4)HarmonyLib.AccessTools.Method(rig.GetType(),"Emitter").Invoke(rig,new object[]{2});
            return Mathf.Atan2(matrix.M31,matrix.M11)*Mathf.Rad2Deg;
        }
        static IEnumerable<int> SteamView(){
            foreach(var f in NewCrew())yield return 0;
            Find.TickManager.DebugSetTicksGame(Tick+Mathf.RoundToInt((23.15f-GenLocalDate.HourFloat(map)+24f)%24f*2500));
            foreach(var f in Step(148))yield return 0;
            int[] covered={0,0},exposed={0,0},lit={0,0},outside={0,0};
            for(int hand=0;hand<2;hand++){
                FilmFit(1-hand,ArmWeapon.Empty);FilmFit(hand,ArmWeapon.GatlingLaser);
                foreach(var f in Step(25))yield return 0;
                Focus(site,3.78f);
                foreach(var f in SeatTrial(hand==0?"vent-near":"vent-far"))yield return 0;
                var d=Driver(v);var arm=SideState(Get(d,"Pose"),"Arms",hand);
                float prior=RotorAngle(arm),max=0,first=0,restart=0;
                Require(map.skyManager.CurSkyGlow<.48f,"fixture not dark "+map.skyManager.CurSkyGlow);
                int images=0;
                foreach(var f in Step(809,null,1)){
                    int t=Tick-fromTick;
                    if(t==8||t==787)Hold(hand,true);
                    if(t==260)Focus(site,5.52f); // Leave room above the far shoulder for rising steam.
                    if(t==543||t==796)Hold(hand,false);
                    float current=RotorAngle(arm);
                    float arc=Mathf.DeltaAngle(prior,current);prior=current;
                    if(t<=40)first=Math.Max(first,arc);
                    if(t>=780)restart=Math.Max(restart,arc);
                    max=Math.Max(max,arc);
                    Require(arc<=15.05f&&arc>=-.05f,$"rotor discontinuity {t} {arc}");
                    if(t>=420&&t<=780&&t%3==0){
                        ScreenCapture.CaptureScreenshot(Path.Combine(root,clip+"-"+images.ToString("D4")+".png"));
                        images++;
                    }
                    if(hand==0&&t<62&&t%2==0)
                        ScreenCapture.CaptureScreenshot(Path.Combine(root,"cold-start-"+(t/2-1).ToString("D4")+".png"));
                    if(t%2==0){TraceFrame();atFrame++;}
                    yield return 0;
                    if(failure!=null)Require(false,failure);
                    if(t>430&&t<676&&Get(d,"steamLayers") is Array layers&&layers.GetValue(hand) is object layer){
                        covered[hand]+=(int)Get(layer,"hidden");exposed[hand]+=(int)Get(layer,"front");
                        outside[hand]+=(int)Get(layer,"outside");
                        var frame=Get(d,"frame");
                        var sink=Get(frame,hand==0?"rightSink":"leftSink");
                        if((float)Get(sink,"step")>0)lit[hand]++;
                    }
                }
                LogLine($"{clip} frames={images} sky={map.skyManager.CurSkyGlow} exposed={exposed[hand]} blocked={covered[hand]} outside={outside[hand]} luminous={lit[hand]} start={first:F3} fast={max:F3} restart={restart:F3} shots={fires[hand]}");
                Require(first>1.5f&&first<1.8f&&restart>1.5f&&restart<1.8f&&max>14.9f&&images==121,"bad spin profile");
                EndFire(hand==0?76:0,hand==1?76:0);
                foreach(var f in ParkTrial())yield return 0;
            }
            Require(lit[0]>40&&lit[1]==0&&exposed[0]>500&&covered[1]>500&&exposed[1]==0&&outside[1]>500,
                "inspect front/back masks");
        }
        static IEnumerable<int> AutoCannons(){
            controlledLane=false;
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(145))yield return 0;
            SetWeapon(0,ArmWeapon.Autocannon);SetWeapon(1,ArmWeapon.AntiTank);
            Socket(v,0).shellCount=10;Socket(v,1).shellCount=4;
            foreach(var f in Step(18))yield return 0;
            foreach(var f in SeatTrial("auto-cannons"))yield return 0;
            Call("LeavePilot");autoTrial=true;
            var ac=Option("Auto twin AC");var at=Option("Auto AT gun");
            Require(!ac.isActive()&&!at.isActive(),"auto explosive defaults");
            var enemy=Hostile(At(6,-1));
            foreach(var f in Step(140))yield return 0;
            Require(fires.Sum()==0,"unauthorized auto fire");
            ac.toggleAction();
            foreach(var f in Step(240,()=>fires[0]>0||failure!=null,1))yield return 0;
            Require(failure==null&&fires[0]==1&&fires[1]==0,"AC opt-in "+failure);
            ac.toggleAction();
            foreach(var f in Step(98))yield return 0;
            Require(fires[0]==1&&fires[1]==0&&impacts[0]==1,"AC opt-out");
            if(enemy.Spawned)enemy.Destroy();
            enemy=Hostile(At(6,1));
            at.toggleAction();
            foreach(var f in Step(240,()=>fires[1]>0||failure!=null,1))yield return 0;
            at.toggleAction();
            foreach(var f in Step(172))yield return 0;
            Require(failure==null&&fires[0]==1&&fires[1]==1&&impacts[1]==1,"AT opt-in or stop "+failure);
            record=autoTrial=false;WriteData();
            LogLine($"Opt-in and cancellation AC {fires[0]}/{impacts[0]} AT {fires[1]}/{impacts[1]}");
        }
    }
}
