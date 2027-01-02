using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Patriot;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;

namespace RetrofitProof {
    internal static partial class Program {
        static bool ArmTrial=>mode is "acarms" or "acresume" or "atarms" or "atresume" or "laserarms" or "laserresume" or "mixedarms" or "armtargets" or "armauto" or "armshow" or "steamview" or "braceview"
            or "lumbererright" or "lumbererleft" or "atcontrol" or "heavyload" or "heavyswap" or "lumberswap";
        static readonly List<int>[] launchTicks={new(),new()};
        static readonly int[] traces=new int[2],explosions=new int[2];
        static readonly HashSet<int> hitThings=new();
        static bool controlledLane=true;
        static void ArmHooks(Harmony h){
            h.Patch(AccessTools.Method(typeof(RoofLaser),"FireArm"),postfix:new HarmonyMethod(typeof(Program),nameof(ReadBeam)));
#if SD_CE
            var explode=AccessTools.GetDeclaredMethods(typeof(CombatExtended.CompExplosiveCE))
                .Single(m=>m.Name=="Explode"&&m.GetParameters().Length>1&&m.GetParameters()[1].ParameterType==typeof(Vector3));
            h.Patch(explode,prefix:new HarmonyMethod(typeof(Program),nameof(ReadBlast)));
#endif
        }
        static void ReadBeam(RoofLaser __instance,LocalTargetInfo __2,Vector3 __4){
            if(!record||!ordnance.TryGetValue(__instance.thingIDNumber,out int side))return;
            var ray=Get(__instance,"trace");
            if(!(bool)Get(ray,"traced")){Fault("missing native trace "+side);return;}
            traces[side]++;
            var end=(Vector3)Get(ray,"contact");
            if(controlledLane&&!__2.HasThing&&(end-__4).Yto0().sqrMagnitude>.0025f)
                Fault($"beam endpoint {end} expected {__4} on {side}");
            Emit("trace",side,$"{end.x-site.x-.5f:F4} {end.z-site.z-.5f:F4}");
        }
        static void ReadBlast(ThingComp __instance,Vector3 __1){
            if(!record||!ordnance.TryGetValue(__instance.parent.thingIDNumber,out int side))return;
            var cell=__1.ToIntVec3();
            explosions[side]++;
            Emit("blast",side,$"{__instance.parent.thingIDNumber} {cell.x-site.x} {cell.z-site.z}");
            if(controlledLane&&cell!=target.ToIntVec3())Fault($"blast at {__1} expected {target} on {side}");
        }
        static readonly int[] previousBore={-1,-1},beforeFire=new int[2];
        static readonly float[] previousHeight=new float[2];
        static readonly string[] sides={"Right","Left"};
        static ThingDef TrialAmmo(ArmWeapon kind)=>kind switch{
            ArmWeapon.Autocannon=>Def("Ammo_SEAF_EXO45_AC"),
            ArmWeapon.AntiTank=>Def("Ammo_SEAF_EXO45_AT"),
            _=>throw new ArgumentOutOfRangeException(nameof(kind))
        };
        static int Capacity(ArmWeapon kind)=>kind==ArmWeapon.AntiTank?6:75;
        static int ServiceTicks(ArmWeapon kind)=>kind==ArmWeapon.AntiTank?704:672;
        static string Round(ArmWeapon kind)=>kind switch{
            ArmWeapon.Autocannon=>"SEAF_EXO45_ACShot",
            ArmWeapon.AntiTank=>"SEAF_EXO45_ATShot",
            ArmWeapon.Lumberer=>"SEAF_EXO45_LumbererShot",
            ArmWeapon.GatlingLaser=>"SEAF_EXO45_LaserShot",
            ArmWeapon.Gun=>"SEAF_EXO45_Round",
            ArmWeapon.Rockets=>"SEAF_EXO45_Rocket",
            _=>null
        };
        static int Rounds(int i)=>Socket(v,i).shellCount;
        static object SideState(object owner,string field,int i)=>((Array)Get(owner,field)).GetValue(i);
        static int Cannon(int i,string field)=>(int)Get(SideState(Tank(v),"Cannons",i),field);
        static void TrialLaunch(Thing __0,Thing __1,int __2,Vector3 __4,LocalTargetInfo __6){
            if(!record||__1!=v)return;
            int i=__2;
            if((uint)i>1){Fault("unknown socket "+i);return;}
            var kind=Kit(v,i);
            var t=Socket(v,i);
            var active=AccessTools.Field(typeof(PatriotMod).Assembly.GetType("Patriot.BrokenArm"),"firing").GetValue(null);
            if(!ReferenceEquals(active,t)||Piloting==autoTrial||Mount(v,i).Health<=0||t.ComponentDisabled)Fault("unexpected firing arm "+i);
            if(autoTrial&&__6.Thing is Pawn p&&(p.Downed||p.Dead))Fault("shot at a disabled pawn "+i);
            if(__0.def.defName!=Round(kind))Fault($"wrong projectile {__0.def} for {kind} on {i}");
            if(!__6.IsValid||!autoTrial&&__6.Cell!=target.ToIntVec3())Fault($"wrong aim {__6} expected {target.ToIntVec3()}");
            if(ordnance.ContainsKey(__0.thingIDNumber))Fault("reused projectile ID "+__0.ThingID);
            var d=Driver(v);
            var pose=Get(d,"Pose");
            var muzzle=((System.Numerics.Vector3[])Get(pose,"Muzzles"))[i];
            var center=(Vector3)Get(Get(d,"Input"),"Center");
            float unit=(float)AccessTools.PropertyGetter(pose.GetType(),"Unit").Invoke(null,null);
            float depth=(float)AccessTools.Field(pose.GetType(),"Depth").GetValue(null);
            // Reconstruct the selected bore's map projection without calling ExitFor on that arm.
            var expected=center+new Vector3(muzzle.X*unit,0,muzzle.Y*unit*depth);
            if((expected-__4).Yto0().sqrMagnitude>.00001f)Fault($"muzzle {i} ground={__4} expected={expected}");
            if(Kit(v,1-i)!=ArmWeapon.Empty){
                var other=(Vector3)Call("ExitFor",v,1-i,Vector3.zero);
                if((other-__4).Yto0().sqrMagnitude<.20f)Fault($"opposite muzzle {i} launch={__4} other={other}");
            }
            int bore=-1;
            if(kind==ArmWeapon.Autocannon){
                var rig=SideState(pose,"Arms",i);
                bore=(int)AccessTools.PropertyGetter(rig.GetType(),"Bore").Invoke(rig,null);
                if((uint)bore>1||bore==previousBore[i])Fault($"AC bore {i} {previousBore[i]} -> {bore}");
                // The stationary, locked gun must alternate physical exits too.
                // A changing index on a fixed muzzle would otherwise pass.
                if(previousBore[i]>=0){
                    float separation=(bore==0?1:-1)*(muzzle.Z-previousHeight[i]);
                    if(!(separation>.02f))Fault($"AC muzzle height {i} {previousHeight[i]} -> {muzzle.Z} bore {bore}");
                }
                previousBore[i]=bore;
                previousHeight[i]=muzzle.Z;
            }
            launchTicks[i].Add(Tick);
            fires[i]++;ordnance[__0.thingIDNumber]=i;
            Emit("launch",i,$"{__0.def.defName} {__0.thingIDNumber} bore={bore} x={__4.x-center.x:F5} z={__4.z-center.z:F5} height={muzzle.Z:F5}");
        }
        static UpgradeNode WeaponNode(int i,ArmWeapon kind){
            string suffix=kind==ArmWeapon.Empty?"Blank":kind.ToString();
            var node=v.CompUpgradeTree.Props.def.GetNode("SEAF_"+sides[i]+suffix);
            Require(node!=null,"missing "+sides[i]+" "+suffix);
            return node;
        }
        static int ExpectedHeat(int hand){
            int lockTick=Cannon(hand,"LockUntil");
            return lockTick>Tick?(int)Math.Ceiling((lockTick-Tick)*75d/240d):Cannon(hand,"Shots");
        }
        static void TestHeatScale(){
            Color Tone(int heat)=>(Color)Call("HeatTone",heat);
            var previous=Tone(0);
            Require(previous.r==1f&&previous.g==1f&&previous.b==1f,"cold heat color");
            for(int i=1;i<=75;i++){
                var color=Tone(i);
                Require(color.r==1f&&color.g<previous.g&&color.b<previous.b,"heat color "+i);
                previous=color;
            }
            Require(previous.g<.15f&&previous.b<.1f,"overheat color");
        }
        static void VerifyArmLocks(){
            var tree=v.CompUpgradeTree;
            Require(!tree.NodeUnlocked(Node(v,2)),"factory unexpectedly converted");
            for(int hand=0;hand<2;hand++)
            foreach(var kind in new[]{ArmWeapon.Autocannon,ArmWeapon.AntiTank,ArmWeapon.GatlingLaser}){
                var n=WeaponNode(hand,kind);
                Require(n.prerequisiteNodes?.Contains("SEAF_Rearm")==true&&!tree.PrerequisitesMet(n),
                    "unlocked before rearm "+n.key);
                var fit=(ArmFit)n.upgrades.Single();
                fit.Unlock(v,false);
                Require(Kit(v,hand)==(ArmWeapon)hand,"unguarded fitting "+n.key);
            }
            Require(Gun(v).shellCount==1000&&Pod(v).shellCount==14,"factory inventory changed");
            LogLine("Factory gates verified for all six weapon upgrades.");
        }
        static float Bill(UpgradeNode n)=>n.ingredients?.Sum(x=>x.count*x.thingDef.BaseMarketValue)??0f;
        static void VerifyPrice(float expected,string label){
            float actual=v.MarketValue;
            Require(Math.Abs(actual-expected)<.05f&&Math.Abs(v.GetStatValue(StatDefOf.MarketValue,true,300)-expected)<.05f,
                $"market value {label} {actual} != {expected}");
        }
        static void SetWeapon(int i,ArmWeapon kind){
            var tree=v.CompUpgradeTree;
            var old=Kit(v,i);
            if(old==kind)return;
            float basis=v.MarketValue;
            if(old!=(ArmWeapon)i){
                var prior=WeaponNode(i,old);
                Require(tree.NodeUnlocked(prior),"missing installed node "+prior.key);
                basis-=Bill(prior);
                tree.RemoveUnlock(prior);tree.FinishUnlock(prior);tree.ClearUpgrade();
                VerifyPrice(basis,"remove "+prior.key);
                Require(!tree.NodeUnlocked(prior)&&Kit(v,i)==(ArmWeapon)i,"refund "+prior.key);
            }
            if(kind==(ArmWeapon)i)return;
            var node=WeaponNode(i,kind);
            Require(!tree.NodeUnlocked(node)&&tree.PrerequisitesMet(node)&&!tree.Disabled(node),"fit blocked "+node.key);
            tree.StartUnlock(node);tree.FinishUnlock(node);tree.ClearUpgrade();
            Require(tree.NodeUnlocked(node)&&Kit(v,i)==kind,"fit "+node.key);
            VerifyPrice(basis+Bill(node),node.key);
            Require(!tree.LastNodeUnlocked(Node(v,2)),"rearm can be removed under "+node.key);
            LogLine($"Equipped {node.key} value +{Bill(node)} total {v.MarketValue}");
        }
        static void Profile(int i,ArmWeapon kind,int count){
            var t=Socket(v,i);
            Require(Kit(v,i)==kind&&t.key==(i==0?"rotary":"rockets")&&t.shellCount==count,
                $"socket {i} expected {kind} x{count} found {Kit(v,i)} x{t.shellCount}");
            if(kind==ArmWeapon.Empty){
                Require(!t.HasAmmo&&t.loadedAmmo==null&&count==0,"armed empty mount "+i);
                return;
            }
            Require(t.def.defName=="SEAF_EXO45_"+kind&&t.def.magazineCapacity==Capacity(kind),"wrong profile "+t.def.defName);
            if(kind!=ArmWeapon.GatlingLaser)
                Require(t.loadedAmmo==TrialAmmo(kind)&&t.HasAmmo==(count>0),"wrong ammunition "+t.loadedAmmo+" on "+i);
        }
        static IEnumerable<int> ParkTrial(){
            if(Piloting)Call("LeavePilot");
            v.ignition.Drafted=false;
            if(v.AllPawnsAboard.Contains(operatorPawn))v.DisembarkPawn(operatorPawn);
            operatorPawn.drafter.Drafted=true;
            foreach(var f in Step(150))yield return 0;
            Require(operatorPawn.Spawned&&!v.Drafted&&v.AllPawnsAboard.Count==0,"operator did not dismount");
        }
        static IEnumerable<int> SeatTrial(string name,bool dry=false){
            clip=name;
            target=FactoryPilot?At(5,-4).ToVector3Shifted():At(6,-1).ToVector3Shifted();
            operatorPawn.drafter.Drafted=true;
            Require(v.TryAddPawn(operatorPawn,v.GetHandler("pilot")),"seat "+clip);
            v.ignition.Drafted=true;
            foreach(var f in Step(145))yield return 0;
            foreach(var f in Wait(5))yield return 0;
            Enter();
            foreach(var f in Wait(4))yield return 0;
            Pilot();
            foreach(var f in Step(118,null,4))yield return 0;
            Require(Piloting&&v.Drafted&&v.AllPawnsAboard.Contains(operatorPawn),"lost pilot "+clip);
            if(FactoryPilot){
                var pointer=UI.MapToUIPosition(target);
                var info=Get(Driver(v),"Input");
                LogLine($"Aim pointer={pointer} onMap={Call("PointerOnMap",pointer)} live={Is("LiveInput")} target={target} targeted={Get(info,"Targeted")} heading={Heading()} canSee={GenSight.LineOfSight(site,target.ToIntVec3(),map,true)}");
                foreach(var f in Shot(clip+"-lock"))yield return 0;
            }
            if(!dry)Require(Is("LockForFire"),"alignment "+clip+" "+Gun(v).targetInfo+" "+Pod(v).targetInfo);
            ClearStats();
            for(int i=0;i<2;i++){
                launchTicks[i].Clear();previousBore[i]=-1;beforeFire[i]=Rounds(i);
                Require(!down[i]&&!Socket(v,i).queuedToFire,"stale input "+clip+" "+i);
            }
            Array.Clear(traces);Array.Clear(explosions);hitThings.Clear();
            fromTick=Tick;atFrame=0;record=true;
        }
        static IEnumerable<int> FireTicks(int ticks,int batch=3){
            foreach(var f in Step(ticks,null,batch)){
                atFrame++;
                TraceFrame();
                for(int i=0;i<2;i++){
                    var times=launchTicks[i];
                    if((times.Count is 1 or 2)&&times[times.Count-1]==Tick){
                        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(root,$"{clip}-{sides[i]}-{times.Count}.png"));
                        break;
                    }
                }
                yield return 0;
                if(failure!=null){WriteData();Require(false,failure);}
            }
        }
        static void EndFire(int minRight,int minLeft){
            record=false;
            WriteData();
            Require(failure==null&&Piloting&&Tick>fromTick,"end "+clip+" "+failure);
            for(int i=0;i<2;i++){
                var kind=Kit(v,i);
                var times=launchTicks[i];
                int minimum=i==0?minRight:minLeft;
                LogLine($"{clip} {sides[i]} {kind} {beforeFire[i]}->{Rounds(i)} shots={fires[i]} impacts={impacts[i]} rays={traces[i]} blasts={explosions[i]} gauges={dials[i]} ticks={string.Join("/",times.Select(t=>t-fromTick))}");
                Require(times.Count==fires[i]&&(minimum==0?fires[i]==0:fires[i]>=minimum),"firing count "+clip+" "+i);
                Require(!down[i]&&!Socket(v,i).queuedToFire,"hung trigger "+clip+" "+i);
                Require(dials[i]>0,"absent gauge "+clip+" "+i);
                if(kind!=ArmWeapon.GatlingLaser)Require(beforeFire[i]-Rounds(i)==fires[i],"round ledger "+clip+" "+i);
                if(kind==ArmWeapon.GatlingLaser){
                    Require(traces[i]==fires[i],"missing laser traces "+clip+" "+i);
#if SD_CE
                    if(controlledLane)Require(impacts[i]==0,"unexpected thing contact on ground "+i);
#else
                    Require(impacts[i]==fires[i],"vanilla ground pulses "+i);
#endif
                }else if(fires[i]>0){
                    Require(impacts[i]>0,"missing impact "+clip+" "+i);
#if SD_CE
                    if(kind is ArmWeapon.Autocannon or ArmWeapon.AntiTank or ArmWeapon.Lumberer)
                        Require(explosions[i]==fires[i],"missing explosion "+clip+" "+i);
#endif
                }
                if(kind==ArmWeapon.Autocannon&&fires[i]>0&&Mount(v,i).Health>0)
                    Require(Cannon(i,"NextBore")==1-previousBore[i],"wrong AC next bore "+i);
            }
        }
        static bool serviceCapture;
        static readonly List<(int tick,string cue)> serviceLog=new();
        static void VerifyMechanism(ArmWeapon kind,int count){
            var expected=new List<(int tick,string cue)>();
            void Add(string tag,int first,int n,int offset=0){
                for(int i=0;i<n;i++)expected.Add((first+24*i,tag+(i+offset).ToString("00")));
            }
            if(kind==ArmWeapon.Autocannon)Add("ACR",56,count==1?11:24);
            else if(count==6)Add("ATR",59,25);
            else{
                Add("ATR",59,4);Add("ATI",155,3);
                for(int k=0;k<count;k++)Add("ATS",175+54*k,3);
                Add("ATR",515-54*(6-count),6,19);
            }
            expected.Sort();
            int baseTick=serviceLog.Count==0?0:serviceLog[0].tick-expected[0].tick;
            var heard=serviceLog.Select(x=>(x.tick-baseTick,x.cue)).ToList();
            Require(expected.SequenceEqual(heard),$"{kind} x{count} service cues {string.Join("/",heard)}");
            LogLine($"{kind} x{count} delivered {heard.Count} timed service cues");
        }
        static IEnumerable<int> LoadArm(Pawn p,int i,ArmWeapon kind,int count,bool save=false){
            var ammo=TrialAmmo(kind);
            int prior=Rounds(i),other=Rounds(1-i),duration=ServiceTicks(kind);
            Require(Total(ammo)==0&&prior+count<=Capacity(kind),"invalid supply "+ammo);
            serviceLog.Clear();serviceCapture=true;
            Supply(p,ammo,count);Start(p,v,ammo,count);
            Require(p.CurJob.dutyTag=="SEAF.Patriot."+sides[i],"misdirected reload "+p.CurJob.dutyTag);
            foreach(var f in Step(2200,()=>JobOf(v)!=null||p.CurJobDef?.defName!=Reload))yield return 0;
            Require(JobOf(v)!=null&&JobOf(v)==p.jobs.curDriver&&p.CurJobDef?.defName==Reload&&
                p.carryTracker.CarriedThing?.def==ammo&&p.carryTracker.CarriedThing.stackCount==count,"failed delivery "+i);
            int length=p.jobs.curDriver.ticksLeftThisToil;
            LogLine($"{kind} {sides[i]} service count={count} work={length} tick={Tick}");
            if(kind==ArmWeapon.AntiTank)duration-=(6-count)*54;
            else if(count==1)duration-=260;
            Require(length==duration||length==duration-1,"wrong service duration "+length);
            Require(length>1,"instant rearm "+i);
            foreach(var f in ToWork(p,v,length/2))yield return 0;
            Require(Rounds(i)==prior&&Rounds(1-i)==other&&Total(ammo)==count,"credited early "+i);
            if(save)Save();
            foreach(var f in Shot(kind+"-"+sides[i]+"-work-"+count))yield return 0;
            foreach(var f in FinishLoad(p,i,kind,count,prior,other))yield return 0;
            serviceCapture=false;VerifyMechanism(kind,count);
        }
        static IEnumerable<int> FinishLoad(Pawn p,int i,ArmWeapon kind,int count,int prior,int other){
            foreach(var f in Step(ServiceTicks(kind)+60,()=>p.CurJobDef?.defName!=Reload))yield return 0;
            Require(p.CurJobDef?.defName!=Reload&&JobOf(v)==null&&Total(TrialAmmo(kind))==0&&Rounds(1-i)==other,
                "wrong completion "+sides[i]+" "+p.CurJobDef+" opposite="+Rounds(1-i));
            Profile(i,kind,prior+count);
        }
        static IEnumerable<int> ResumeArm(ArmWeapon kind){
            manual=true;
            v=Fleet().Single();site=v.Position;Focus(site,4.8f);
            var p=map.mapPawns.FreeColonists.Single(x=>x.CurJobDef?.defName==Reload);
            int left=p.jobs.curDriver.ticksLeftThisToil;
            int n=Capacity(kind);
            Require(p.CurJob.dutyTag=="SEAF.Patriot.Left"&&JobOf(v)==p.jobs.curDriver&&
                left<=ServiceTicks(kind)/2&&left>=ServiceTicks(kind)/2-2,"restored reload cursor "+left);
            Require(p.carryTracker.CarriedThing?.def==TrialAmmo(kind)&&Total(TrialAmmo(kind))==n,"lost carried stack");
            Profile(0,kind,n);Profile(1,kind,0);
            foreach(var f in FinishLoad(p,1,kind,n,0,n))yield return 0;
            Supply(p,TrialAmmo(kind),1);
            Require(Offer(p,v)==null&&Total(TrialAmmo(kind))==1,"duplicate reload");
            LogLine($"Restored {kind} left with {left} ticks left, credited {n} after completion.");
        }
        static IEnumerable<int> EmptyTrial(){
            foreach(var f in SeatTrial("dry",true))yield return 0;
            Hold(0,true);Hold(1,true);
            foreach(var f in FireTicks(90))yield return 0;
            Hold(0,false);Hold(1,false);
            foreach(var f in FireTicks(15))yield return 0;
            EndFire(0,0);
            foreach(var f in ParkTrial())yield return 0;
        }
        static IEnumerable<int> DualAC(){
            foreach(var f in SeatTrial("dual-ac"))yield return 0;
            Hold(0,true);
            foreach(var f in FireTicks(81,1))yield return 0;
            Require(fires[0]>=3&&fires[1]==0,"independent right AC "+fires[0]+"/"+fires[1]);
            Hold(1,true);
            foreach(var f in FireTicks(50,1))yield return 0;
            Require(fires[1]>=2,"left AC did not join");
            Hold(0,false);
            int stopped=fires[0],kept=fires[1];
            foreach(var f in FireTicks(60))yield return 0;
            Require(fires[0]==stopped&&fires[1]>kept,"independent right release");
            Hold(0,true);
            foreach(var f in FireTicks(45))yield return 0;
            Require(fires[0]>stopped,"right AC restart");
            int lost=fires[0],survivor=fires[1];
            DamageSocket(v,0);
            foreach(var f in FireTicks(74))yield return 0;
            Require(fires[0]==lost&&fires[1]>survivor,"disabled AC or surviving AC");
            Hold(0,false);Hold(1,false);
            foreach(var f in FireTicks(70))yield return 0;
            EndFire(5,6);
            foreach(var ticks in launchTicks){
                for(int k=1;k<ticks.Count;k++)Require(ticks[k]-ticks[k-1]>=30,"AC rate exceeded");
                Require(ticks[1]-ticks[0]<=34,"AC held cadence too slow");
            }
        }
        static IEnumerable<int> DualAT(){
            foreach(var f in SeatTrial("dual-at"))yield return 0;
            Hold(0,true);
            foreach(var f in FireTicks(27,1))yield return 0;
            Require(fires[0]==1&&fires[1]==0,"independent right AT");
            Hold(1,true);
            foreach(var f in FireTicks(22,1))yield return 0;
            foreach(var f in FireTicks(198))yield return 0;
            Require(fires[0]==1&&fires[1]==1,"AT repeated on hold");
            Hold(0,false);Hold(1,false);
            for(int i=0;i<2;i++){Hold(i,true);Hold(i,false);}
            foreach(var f in FireTicks(20,1))yield return 0;
            foreach(var f in FireTicks(174))yield return 0;
            Require(fires[0]==2&&fires[1]==2,"simultaneous AT press");
            DamageSocket(v,0);
            foreach(var f in FireTicks(16))yield return 0;
            for(int i=0;i<2;i++){Hold(i,true);Hold(i,false);}
            foreach(var f in FireTicks(99))yield return 0;
            Require(fires[0]==2&&fires[1]==3,"disabled or surviving AT");
            EndFire(2,3);
        }
        static IEnumerable<int> Singles(ArmWeapon kind){
            int[] stock={Rounds(0),Rounds(1)};
            foreach(int side in new[]{1,0}){
                foreach(var f in ParkTrial())yield return 0;
                SetWeapon(1-side,ArmWeapon.Empty);
                SetWeapon(side,kind);
                if(Mount(v,side).Health==0)RepairSocket(v,side);
                Profile(side,kind,stock[side]);Profile(1-side,ArmWeapon.Empty,0);
                foreach(var f in Step(18))yield return 0;
                foreach(var f in SeatTrial(kind+"-"+sides[side]))yield return 0;
                Hold(1-side,true);
                foreach(var f in FireTicks(30))yield return 0;
                Hold(1-side,false);
                Require(fires[0]+fires[1]==0,"blank trigger fired");
                Hold(side,true);Hold(side,false);
                foreach(var f in FireTicks(90))yield return 0;
                Require(fires[side]==1,"tap count "+sides[side]+" "+fires[side]);
                EndFire(side==0?1:0,side==1?1:0);
                stock[side]=Rounds(side);
            }
            foreach(var f in ParkTrial())yield return 0;
            SetWeapon(1,kind);
            Profile(0,kind,stock[0]);Profile(1,kind,stock[1]);
        }
        static IEnumerable<int> BallisticArms(ArmWeapon kind){
            var worker=Workers(1)[0];
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(145))yield return 0;
            foreach(int i in new[]{0,1}){
                SetWeapon(i,kind);Profile(i,kind,0);
            }
            foreach(var f in Step(15))yield return 0;
            foreach(var f in EmptyTrial())yield return 0;
            worker.drafter.Drafted=false;
            for(int i=0;i<2;i++)foreach(var f in LoadArm(worker,i,kind,Capacity(kind),i==1))yield return 0;
            worker.drafter.Drafted=true;
            foreach(var f in (kind==ArmWeapon.Autocannon?DualAC():DualAT()))yield return 0;
            foreach(var f in Singles(kind))yield return 0;
            worker.drafter.Drafted=false;
            foreach(var f in LoadArm(worker,0,kind,1))yield return 0;
        }
        static IEnumerable<int> LaserArms(){
            const ArmWeapon laser=ArmWeapon.GatlingLaser;
            var worker=Workers(1)[0];
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(145))yield return 0;
            for(int i=0;i<2;i++){
                SetWeapon(i,laser);
                Profile(i,laser,75);
            }
            foreach(var f in Step(16))yield return 0;
            foreach(var f in SeatTrial("dual-laser"))yield return 0;
            TestHeatScale();
            foreach(var f in Shot("cold"))yield return 0;
            Hold(0,true);
            int shown=0;
            while(fires[0]<75&&Tick-fromTick<1500){
                foreach(var f in FireTicks(1))yield return 0;
                if(fires[0]!=shown&&fires[0] is 20 or 40 or 60){
                    shown=fires[0];
                    foreach(var f in Shot("heat-"+shown))yield return 0;
                }
            }
            Hold(0,false);
            int locked=Cannon(0,"LockUntil");
            LogLine($"Laser shots {fires[0]}/{fires[1]} heat={Cannon(0,"Shots")} tick={Tick} locked={locked} gauge={Rounds(0)}");
            Require(fires[0]==75&&fires[1]==0&&Rounds(0)==0&&Rounds(1)==75,"independent laser limit");
            Require(Cannon(0,"Shots")==75&&locked==Tick+240&&Cannon(1,"LockUntil")<=Tick,"laser thermal lock");
            var times=launchTicks[0];
            var gaps=times.Skip(1).Select((t,i)=>t-times[i]).ToArray();
            LogLine("Laser intervals "+string.Join("/",gaps));
            Require(gaps.Min()==4&&gaps[0]>4&&gaps.Skip(gaps.Length-8).All(d=>d==4),"laser acceleration");
            Save();
            foreach(var f in Shot("overheat"))yield return 0;
            Hold(0,true);Hold(0,false);
            Hold(1,true);
            foreach(var f in FireTicks(85,1))yield return 0;
            Hold(1,false);
            Require(fires[1]>1&&fires[0]==75,"left laser blocked by right overheat");
            foreach(var f in Shot("venting"))yield return 0;
            foreach(var f in FireTicks(locked-1-Tick))yield return 0;
            Require(Tick==locked-1&&fires[0]==75&&Cannon(0,"LockUntil")==locked,"early thermal reset");
            foreach(var f in FireTicks(18))yield return 0;
            Require(fires[0]==75&&Rounds(0)>0&&Cannon(0,"LockUntil")<=Tick,"laser reset or stale press");
            Hold(0,true);Hold(1,true);
            foreach(var f in FireTicks(62))yield return 0;
            int right=fires[0],left=fires[1];
            Require(right>75,"right laser failed after cooldown");
            DamageSocket(v,0);
            foreach(var f in FireTicks(75))yield return 0;
            Hold(0,false);Hold(1,false);
            foreach(var f in FireTicks(40))yield return 0;
            Require(fires[0]==right&&fires[1]>left,"laser damage isolation");
            EndFire(76,3);
            foreach(var f in ParkTrial())yield return 0;
            worker.drafter.Drafted=false;
            Supply(worker,Bullets,3);
            Require(Offer(worker,v)==null&&Total(Bullets)==3,"laser requested ammunition");
        }
        static IEnumerable<int> ResumeLaser(){
            manual=true;
            v=Fleet().Single();site=v.Position;Focus(site,4.8f);
            int locked=Cannon(0,"LockUntil");
            Require(locked-Tick is >=238 and <=240&&Cannon(0,"Shots")==75,"lost saved thermal lock "+(locked-Tick));
            Profile(0,ArmWeapon.GatlingLaser,0);Profile(1,ArmWeapon.GatlingLaser,75);
            Require(!Piloting&&!Gun(v).queuedToFire&&!Pod(v).queuedToFire,"saved triggers survived");
            foreach(var f in Step(locked-Tick-1))yield return 0;
            Require(Tick==locked-1&&Cannon(0,"LockUntil")==locked&&Rounds(1)==75,"saved lock expired early");
            foreach(var f in Step(18))yield return 0;
            Require(Rounds(0)>0&&Rounds(1)==75&&Cannon(0,"LockUntil")<=Tick,"saved lock did not expire");
            LogLine($"Saved laser cooldown expired at {locked}, gauges {Rounds(0)}/{Rounds(1)} at {Tick}.");
        }
        static IEnumerable<int> MixedPair(string name){
            foreach(var f in Step(18))yield return 0;
            foreach(var f in SeatTrial(name))yield return 0;
            Hold(0,true);Hold(1,true);
            foreach(var f in FireTicks(108,1))yield return 0;
            Hold(0,false);Hold(1,false);
            foreach(var f in FireTicks(74))yield return 0;
            EndFire(Kit(v,0)==ArmWeapon.AntiTank?1:2,Kit(v,1)==ArmWeapon.AntiTank?1:2);
            for(int i=0;i<2;i++)if(Kit(v,i)==ArmWeapon.AntiTank)Require(fires[i]==1,"mixed AT repeated "+i);
            foreach(var f in ParkTrial())yield return 0;
        }
        static IEnumerable<int> MixedArms(){
#if SD_CE
            bool enabled=CombatExtended.Controller.settings.EnableAmmoSystem;
            LogLine("CE ammunition system enabled="+enabled);
            string requested=Environment.GetEnvironmentVariable("PR_AMMOLESS");
            if(requested=="0"||requested=="1")Require(enabled==(requested=="0"),"unexpected CE ammunition mode");
#endif
            const ArmWeapon ac=ArmWeapon.Autocannon,at=ArmWeapon.AntiTank,laser=ArmWeapon.GatlingLaser;
            var worker=Workers(1)[0];
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(145))yield return 0;
            SetWeapon(0,ac);SetWeapon(1,at);
            Profile(0,ac,0);Profile(1,at,0);
            worker.drafter.Drafted=false;
            foreach(var f in LoadArm(worker,0,ac,12))yield return 0;
            foreach(var f in LoadArm(worker,1,at,3))yield return 0;
            worker.drafter.Drafted=true;
            foreach(var f in MixedPair("ac-at"))yield return 0;
            int savedAT=Rounds(1);
            SetWeapon(1,laser);Profile(1,laser,75);
            foreach(var f in MixedPair("ac-laser"))yield return 0;
            int savedAC=Rounds(0);
            SetWeapon(0,laser);SetWeapon(1,at);
            Profile(0,laser,75);Profile(1,at,savedAT);
            foreach(var f in MixedPair("laser-at"))yield return 0;
            SetWeapon(0,ac);Profile(0,ac,savedAC);Profile(1,at,savedAT-1);
            SetWeapon(0,ArmWeapon.Gun);SetWeapon(1,ArmWeapon.Rockets);
            Check(v,0,ArmWeapon.Gun,1000);Check(v,1,ArmWeapon.Rockets,14);
        }
        static IEnumerable<int> ArmTrials()=>mode switch{
            "acarms"=>BallisticArms(ArmWeapon.Autocannon),
            "acresume"=>ResumeArm(ArmWeapon.Autocannon),
            "atarms"=>BallisticArms(ArmWeapon.AntiTank),
            "atresume"=>ResumeArm(ArmWeapon.AntiTank),
            "laserarms"=>LaserArms(),"laserresume"=>ResumeLaser(),"mixedarms"=>MixedArms(),
            "armtargets"=>ArmTargets(),"armauto"=>AutoCannons(),"armshow"=>ArmShow(),
            "steamview"=>SteamView(),
            "braceview" or "atcontrol" or "lumbererright" or "lumbererleft"=>BraceView(),
            "heavyload" or "heavyswap"=>HeavyLoad(),
            _=>throw new Exception("Unknown arm trial "+mode)
        };
    }
}
