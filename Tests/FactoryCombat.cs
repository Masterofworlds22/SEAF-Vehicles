using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Patriot;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;

namespace RetrofitProof {
    // Uses EXOs that arrived on a paid contract and were loaded from disk.
    // PilotHooks drives only the disposable game, never OS input.
    internal static partial class Program {
        static int streams,contacts,deposits,shards;
        static void FactoryHooks(Harmony h){
            void ListenTo(string name,string hook)=>h.Patch(AccessTools.Method(Scene,name),
                prefix:new HarmonyMethod(typeof(Program),hook));
            ListenTo("JetLaunch",nameof(FactoryStream));
            ListenTo("JetContact",nameof(FactoryContact));
            ListenTo("JetDeposit",nameof(FactoryDeposit));
            ListenTo("Impact",nameof(FactoryShard));
        }
        static void FactoryStream(Thing __1){if(record&&__1.def.defName=="SEAF_EXO45_AuxFlame")streams++;}
        static void FactoryContact(Thing __0){if(record&&__0.def.defName=="SEAF_EXO45_AuxFlame")contacts++;}
        static void FactoryDeposit(Thing __0,IntVec3 __1){
            if(record&&__0.def.defName=="SEAF_EXO45_AuxFlame"&&__1.DistanceTo(target.ToIntVec3())<=3f)deposits++;
        }
        static void FactoryShard(Thing __0){if(record&&__0.def.defName=="SEAF_EXO45_FlakShard")shards++;}
        static VehiclePawn Variant(int id)=>Fleet().Single(s=>Meter(s,"factoryId")==id);
        static float Heading()=>(float)Get(Get(Driver(v),"Pose"),"<ModelHeading>k__BackingField");
        static void CheckGuard(int hand=1){
            var hull=v.statHandler.GetComponent("Hull");
            var shield=Mount(v,hand);
            float before=shield.Health,core=hull.Health;
            void Attack(float angle){
                var dinfo=new DamageInfo(DamageDefOf.Bullet,50f,500f,Mathf.Repeat(angle,360),weapon:Def("Gun_AssaultRifle"));
#if SD_CE
                var method=AccessTools.Method(AccessTools.TypeByName("CombatExtended.Compatibility.VehiclesCompat.VehicleArmorPatch"),
                    "DamageComponent",new[]{typeof(VehicleComponent),typeof(float),typeof(DamageInfo),typeof(VehicleComponent.Penetration)});
                Require(method!=null&&method.IsStatic,"CE armor callback");
                method.Invoke(null,new object[]{hull,50f,dinfo,VehicleComponent.Penetration.Penetrated});
#else
                hull.TakeDamage(v,dinfo,false);
#endif
            }
            var internalHit=new DamageInfo(DamageDefOf.Bullet,50f,500f,Mathf.Repeat(Heading()+180,360));
            Require((float)Call("Guard",hull,internalHit,50f)==50f&&shield.Health==before,"source-free damage intercepted");
            Attack(Heading()+180);
            LogLine($"Front hit at {Heading()} shield cost={before-shield.Health} hull cost={core-hull.Health}");
            Require(shield.Health<before&&hull.Health<core&&core-hull.Health<25,"front interception");
            float guarded=shield.Health;
            core=hull.Health;
            Attack(Heading());
            LogLine($"Rear hit shield cost={guarded-shield.Health} hull cost={core-hull.Health}");
            Require(shield.Health==guarded&&hull.Health<core-25,"rear bypass");

            foreach(float delta in new[]{-61f,-59f,59f,61f}){
                var hit=new DamageInfo(DamageDefOf.Bullet,50f,500f,Mathf.Repeat(Heading()+180f+delta,360),weapon:Def("Gun_AssaultRifle"));
                float remaining=(float)Call("Guard",hull,hit,50f);
                Equal(remaining,Math.Abs(delta)<60f?10f:50f,"shield angle "+delta);
                shield.SetHealth(guarded);
            }
            // Replicate the absence of a render driver during a map change.
            // No frame or tick can run between removal and restoration.
            var registry=(System.Collections.IDictionary)AccessTools.Field(Scene,"fleet").GetValue(null);
            object driver=registry[v];
            float facing=Heading();
            registry.Remove(v);
            try{Attack(facing+180);}
            finally{registry.Add(v,driver);}
            Equal(guarded-shield.Health,40,"unobserved-map shield cost");
            LogLine("Frontal protection with the driver detached matched active protection.");
            // Test the bypass amount with a hit larger than the shield's
            // remaining health without destroying a socket in this fixture.
            var heavy=new DamageInfo(DamageDefOf.Bullet,1000f,500f,Mathf.Repeat(facing+180,360),weapon:Def("Gun_AssaultRifle"));
            float left=shield.Health;
            Equal((float)Call("Guard",hull,heavy,1000f),1000f-left,"no overblock at low shield health");
            shield.SetHealth(left);
        }
        static void CheckFlakLanes(){
            var fire=Get(Driver(v),"Fire");
            bool Lane(Vector3 from,Vector3 to)=>(bool)Call("ClearFlak",fire,from,to,0);
            var mid=GenRadial.RadialCellsAround(map.Center,40,true).First(c=>{
                var last=c+new IntVec3(40,0,0);
                var near=c+new IntVec3(22,0,-3);
                return last.InBounds(map)&&near.InBounds(map)&&near.Standable(map)&&near.GetFirstPawn(map)==null&&
                    !near.Fogged(map)&&Lane(c.ToVector3Shifted(),last.ToVector3Shifted());
            });
            var start=mid.ToVector3Shifted();
            var target=start+Vector3.right*40f;
            var outer=(Vector3)Call("FlakAim",start,target,10,0);
            var cell=Vector3.Lerp(start,outer,.55f).ToIntVec3();
            var ally=PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist,Faction.OfPlayer);
            GenSpawn.Spawn(ally,cell,map);
            try{
                Require(ally.Spawned&&!ally.HostileTo(v)&&cell.DistanceTo(target.ToIntVec3())>3&&Math.Abs(mid.z-cell.z)==3,"ally in outer lane");
                Require(!Lane(start,target),"auto-flak permitted through allied pawn");
            }finally{if(ally.Spawned)ally.Destroy();}
            Require(Lane(start,target),"auto-flak failed to clear again");
            LogLine("Forty-cell flak fan held with ally three cells off-axis and cleared on removal.");
        }
        static IEnumerable<int> FactoryWorkshop(){
            manual=true;
            CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            foreach(var f in Step(32))yield return 0;
            Require(Fleet().Count==4,"expected all four arrivals");
            var worker=Workers(1)[0];
            foreach(int id in new[]{49,51,55,45}){
                v=Variant(id);
                FrameWorkshop(v);
                controls.Clear();
                foreach(var f in OpenHangar(v))yield return 0;
                var original=Scheme(v);
                Require((int)Get(Get(screen,"menu"),"factoryId")==id,"wrong menu model");
                for(int hand=0;hand<2;hand++){
                    var slot=hand==0?ExoSlot.RightArm:ExoSlot.LeftArm;
                    foreach(var f in Tap("Model",slot))yield return 0;
                    Require(controls.ContainsKey("Stock"+slot),"missing stock choice "+slot);
                    var selected=Get(screen,"chosen");
                    Require(Get(selected,"node")==null&&(ArmWeapon)Get(selected,"stockWeapon")==Kit(v,hand),"factory arm selection "+slot);
                    foreach(var f in Shot("workshop-"+id+"-"+hand))yield return 0;
                }
                foreach(var f in Tap("Model",ExoSlot.Core))yield return 0;
                foreach(var f in PaintTaps("Open","Color.13","Preset.0"))yield return 0;
                Require(Get(screen,"draft").Equals(original),"factory color reset "+id);
                foreach(var f in Shot("finish-"+id))yield return 0;
                foreach(var f in PaintTaps("Cancel"))yield return 0;
                Require(Scheme(v).Equals(original),"inspection changed finish");
                Find.Selector.ClearSelection();
                foreach(var f in Wait(6))yield return 0;
                if(id==45)continue;
                var oldWeapons=new[]{Kit(v,0),Kit(v,1)};
                var prior=new[]{Rounds(0),Rounds(1)};
                Gun(v).shellCount--;
                if(id!=55)Pod(v).shellCount-=id==51?10:1;
                if(id==55)AccessTools.Field(typeof(SealedTank),"flakSpare").SetValue(Tank(v),61);
                Require(Offer(worker,v)==null,"sealed before rearm");
                Unlock(v,2);
                foreach(var f in Step(8))yield return 0;
                Require(Rounds(0)==prior[0]-1,"rearm changed factory ammunition");
                foreach(int hand in new[]{0,1}){
                    int idx=hand==0?EmptyRight:EmptyLeft;
                    int before=Rounds(hand);
                    Unlock(v,idx);
                    Check(v,hand,ArmWeapon.Empty,0);
                    Uninstall(v,idx);
                    Require(Kit(v,hand)==oldWeapons[hand]&&Rounds(hand)==before,"swap lost factory load "+id+" hand "+hand);
                    var comp=v.CompUpgradeTree;
                    var node=comp.Props.def.GetNode(hand==0?"SEAF_RightGatling":"SEAF_LeftMissiles");
                    comp.StartUnlock(node);comp.FinishUnlock(node);comp.ClearUpgrade();
                    Require(comp.NodeUnlocked(node)&&Kit(v,hand)==(ArmWeapon)hand&&Rounds(hand)==0,"free magazine from Patriot conversion");
                    comp.RemoveUnlock(node);comp.FinishUnlock(node);comp.ClearUpgrade();
                    Require(Kit(v,hand)==oldWeapons[hand]&&Rounds(hand)==before,"refund lost factory load "+id+" hand "+hand);
                }
                foreach(var f in Step(10))yield return 0;
                foreach(int hand in new[]{0,1}){
                    if(id==55&&hand==1)continue;
                    var ammo=id==49?Def("Ammo_SEAF_EXO45_AC"):id==55?Def("Ammo_SEAF_EXO45_Flak"):hand==0?Def("Ammo_SEAF_EXO45_Lumberer"):ThingDefOf.Chemfuel;
                    int n=id==55?3:1;
                    Supply(worker,ammo,n);
                    Start(worker,v,ammo,n);
                    foreach(var f in Step(3350,()=>worker.CurJobDef?.defName!=Reload,16))yield return 0;
                    Require(worker.CurJobDef?.defName!=Reload,"service timed out");
                    if(id==55)Require(Meter(v,"flakSpare")==64&&Rounds(0)==5,"flak stock");
                    else Require(Rounds(hand)==prior[hand],"service total "+id+" hand "+hand+" was "+Rounds(hand));
                }
                if(id==51){
                    var comp=v.CompUpgradeTree;
                    var node=comp.Props.def.GetNode("SEAF_LeftAntiTank");
                    comp.StartUnlock(node);comp.FinishUnlock(node);comp.ClearUpgrade();
                    foreach(var f in Step(5))yield return 0;
                    Require(Kit(v,0)==ArmWeapon.Lumberer&&Kit(v,1)==ArmWeapon.AntiTank,"mixed heavy cannons");
                    var right=(Command_Toggle)Call("AutoCommand",Driver(v),Kit(v,0));
                    var left=(Command_Toggle)Call("AutoCommand",Driver(v),Kit(v,1));
                    Require(right.defaultLabel!=left.defaultLabel&&!right.isActive()&&!left.isActive(),"separate cannon commands");
                    right.toggleAction();
                    Require(right.isActive()&&!left.isActive(),"linked right toggle");
                    right.toggleAction();left.toggleAction();
                    Require(left.isActive()&&!right.isActive(),"linked left toggle");
                    left.toggleAction();
                    comp.RemoveUnlock(node);comp.FinishUnlock(node);comp.ClearUpgrade();
                    foreach(var f in Step(5))yield return 0;
                    Require(Kit(v,1)==ArmWeapon.Torch&&Rounds(1)==500,"torch after mixed guns");
                    LogLine("Independent heavy cannon toggles on mixed EXO-51.");
                }
                Require(Offer(worker,v)==null,"spurious job after full service "+id);
                Require(Scheme(v).Equals(original),"refit changed colors");
                LogLine($"Restored {id} factory sockets, conserved ammunition and hauled actual service loads.");
            }
        }
        static bool FactoryPilot=>mode is "factorycombat" or "factorymirror";
        // Start with the four real, hauler-supplied conversions from SocketTrial.
        static IEnumerable<int> MirrorCombat(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            foreach(var f in Step(12))yield return 0;
            operatorPawn=map.mapPawns.FreeColonistsSpawned.First(p=>p is not VehiclePawn&&(bool)Call("Fit",p)&&
                Variant(45).GetHandler("pilot").CanOperateRole(p));
            foreach(int id in new[]{49,51,55,45}){
                v=Variant(id);site=v.Position;
                Focus(At(1,-1),7.95f);
                foreach(var f in SeatTrial("refit-"+id))yield return 0;
                LogLine($"Converted EXO-{id} R={Kit(v,0)} L={Kit(v,1)} {Rounds(0)}/{Rounds(1)}");
                Require(ExosuitAPI.TryGetConfiguration(v,out var cfg)&&cfg.FactoryId==id&&cfg.Rearm&&
                    cfg.RightArm==Kit(v,0)&&cfg.LeftArm==Kit(v,1),"configuration after refit");
                var pose=Get(Driver(v),"Pose");
                ExosuitAPI.RefreshVisualState(Driver(v));
                Require(((ArmWeapon[])Get(pose,"Kits")).SequenceEqual(new[]{cfg.RightArm,cfg.LeftArm}),"mirrored kits");
                foreach(var f in Shot("sockets-"+id))yield return 0;
                if(id==49){
                    SocketCount(0,ArmWeapon.Lumberer,2);SocketCount(1,ArmWeapon.Lumberer,3);
                    Hold(1,true);
                    foreach(var f in Step(40,()=>Rounds(1)==2,1))yield return 0;
                    Hold(1,false);
                    foreach(var f in Shot("left-cannon"))yield return 0;
                    foreach(var f in Step(175))yield return 0;
                    Require(Rounds(0)==2&&Rounds(1)==2&&fires[1]==1&&impacts[1]==1,"independent left cannon");
                    Hold(0,true);
                    foreach(var f in Step(40,()=>Rounds(0)==1,1))yield return 0;
                    Hold(0,false);
                    foreach(var f in Step(85))yield return 0;
                    Require(Rounds(0)==1&&Rounds(1)==2&&fires[0]==1&&impacts[0]==1,"independent right cannon");
                }else if(id==51){
                    SocketCount(0,ArmWeapon.Torch,20);SocketCount(1,ArmWeapon.Torch,500);
                    Hold(0,true);Hold(1,true);
                    foreach(var f in Step(40,null,2))yield return 0;
                    foreach(var f in Shot("dual-torch"))yield return 0;
                    Hold(0,false);Hold(1,false);
                    foreach(var f in Step(65))yield return 0;
                    Require(streams>=8&&deposits>0&&Rounds(0)<20&&Rounds(1)<500&&
                        Rounds(0)+Rounds(1)==520-streams,"independent torch fuel");
                }else{
                    foreach(var f in Step(280))yield return 0;
                    int left=id==55?4:3;
                    SocketReserves(id==55?64:2,0);
                    SocketCount(1,ArmWeapon.Flak,left);
                    if(id==45)CheckGuard(0);
                    int prior=shards;
                    Hold(1,true);
                    foreach(var f in Step(48,()=>Rounds(1)==left-1,1))yield return 0;
                    Hold(1,false);
                    foreach(var f in Shot("left-flak-"+id))yield return 0;
                    foreach(var f in Step(58))yield return 0;
                    Require(Rounds(1)==left-1&&shards>prior,"independent left fan");
                    if(id==55){
                        SocketCount(0,ArmWeapon.Flak,6);
                        DamageSocket(v,1);
                        foreach(var f in Step(12))yield return 0;
                        Hold(0,true);Hold(1,true);
                        foreach(var f in Step(35,()=>Rounds(0)<6,1))yield return 0;
                        Hold(0,false);Hold(1,false);
                        Require(Rounds(0)==5&&Rounds(1)==left-1&&Pod(v).ComponentDisabled,"right survives broken left");
                    }else{
                        target=At(0,-5).ToVector3Shifted();
                        foreach(var f in Step(116))yield return 0;
                        Hold(0,true);Hold(0,false);
                        Require(Meter(v,"bashStart")>=0&&Meter(v,"bashHand")==0,"right bash");
                        foreach(var f in Step(68,null,2))yield return 0;
                        foreach(var f in Shot("right-bash"))yield return 0;
                        Require((bool)Get(Tank(v),"contacted"),"right shield contact tick");
                        foreach(var f in Step(92))yield return 0;
                    }
                }
                Require(failure==null&&dials.All(x=>x>0),"pilot gauges "+failure);
                LogLine($"EXO-{id} fired R/L={fires[0]}/{fires[1]} remaining={Rounds(0)}/{Rounds(1)} gauges={dials[0]}/{dials[1]} streams={streams} shards={shards}");
                record=false;
                foreach(var f in ParkTrial())yield return 0;
            }
            ChooseSocket(1,ArmWeapon.Rockets,ArmWeapon.Shield);
            foreach(var f in SeatTrial("twin-shields",true))yield return 0;
            foreach(var f in Shot("dual-shield"))yield return 0;
            var hull=v.statHandler.GetComponent("Hull");
            foreach(float angle in new[]{-20f,20f}){
                int side=angle>0?0:1;
                float right=Mount(v,0).Health,left=Mount(v,1).Health;
                var hit=new DamageInfo(DamageDefOf.Bullet,50,500,Mathf.Repeat(Heading()+180+angle,360),weapon:Def("Gun_AssaultRifle"));
                Equal((float)Call("Guard",hull,hit,50f),10f,"single frontal reduction");
                Equal(right-Mount(v,0).Health,side==0?40:0,"right share");
                Equal(left-Mount(v,1).Health,side==1?40:0,"left share");
            }
            Hold(1,true);Hold(1,false);Hold(0,true);Hold(0,false);
            Require(Meter(v,"bashStart")>=0&&Meter(v,"bashHand")==1,"two shields share one bash");
            foreach(var f in Step(140))yield return 0;
            Require(failure==null&&dials.All(x=>x>0),"twin shield HUD "+failure);
            LogLine("Dual shield frontal hits charged one plate each. Shared bash and both gauges verified.");
            record=false;
            foreach(var f in ParkTrial())yield return 0;
        }
        static IEnumerable<int> FactoryCombat(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            foreach(var f in Step(12))yield return 0;
            Require(Fleet().Count==4,"paid fleet missing");
            if(mode=="factorycombatload"){
                v=Variant(55);
                Require(Gun(v).shellCount<6&&Meter(v,"feedStart")>=0,"mid-feed save");
                Require(Gun(v).shellCount+Meter(v,"flakSpare")==64,"save duplicated shells");
                foreach(var f in Step(430))yield return 0;
                Require(Rounds(0)==6&&Meter(v,"flakSpare")==58&&Meter(v,"feedStart")==-1,"finish feed once");
                Require(Gun(Variant(49)).shellCount<100&&Pod(Variant(49)).shellCount<100&&
                    Gun(Variant(51)).shellCount==24&&Pod(Variant(51)).shellCount<500,"spent ammo after reload");
                LogLine("Spent cannon and torch counts preserved. Mid-feed reload ended at 6+58.");
                yield break;
            }
            operatorPawn=map.mapPawns.FreeColonistsSpawned.First(p=>p is not VehiclePawn&&(bool)Call("Fit",p)&&
                Variant(49).GetHandler("pilot").CanOperateRole(p));
            foreach(int id in new[]{49,51,55}){
                v=Variant(id);site=v.Position;
                Focus(At(1,-1),7.95f);
                Require(v.Name?.ToString().Contains("EXO-"+id)==true,"saved model name "+id);
                foreach(var f in SeatTrial("exo"+id))yield return 0;
                LogLine($"Pilot {id} {v.Label} at {site} weapons={Kit(v,0)}/{Kit(v,1)} ammo={Rounds(0)}/{Rounds(1)}");
                foreach(var f in Shot("pilot-"+id))yield return 0;
                if(id==49){
                    Hold(0,true);Hold(1,true);
                    foreach(var f in Step(100,null,2))yield return 0;
                    Hold(0,false);Hold(1,false);
                    foreach(var f in Step(54))yield return 0;
                    for(int i=0;i<2;i++){
                        LogLine($"EXO49 socket {i} fire={fires[i]} impact={impacts[i]} available={Rounds(i)} next={Cannon(i,"NextBore")}");
                        Require(fires[i]>=2&&impacts[i]>0&&Rounds(i)+fires[i]==100,"independent AC "+i);
                        Require(Cannon(i,"NextBore")==fires[i]%2,"barrel alternation "+i);
                    }
                }
                if(id==51){
                    Hold(1,true);
                    foreach(var f in Step(40,null,2))yield return 0;
                    foreach(var f in Shot("torch"))yield return 0;
                    Hold(1,false);
                    foreach(var f in Step(65))yield return 0;
                    LogLine($"EXO51 launch={streams} contacts={contacts} ground deposits={deposits} available={Rounds(1)}");
                    // An open-ground burst can end at the CE range cutoff without
                    // colliding with a thing. Require fuel in the intended area.
                    Require(streams>=4&&deposits>0&&Rounds(1)==500-streams&&Rounds(0)==25,"arm torch");
                    Hold(0,true);
                    foreach(var f in Step(70,()=>fires[0]>0,1))yield return 0;
                    Hold(0,false);
                    foreach(var f in Step(3))yield return 0;
                    foreach(var f in Shot("lumberer-cannon"))yield return 0;
                    Require(Cannon(0,"atReady")>Tick,"Lumberer cooldown");
                    Require(!ChassisHeld(),"factory Lumberer stopped the chassis");
                    foreach(var f in Step(90))yield return 0;
                    LogLine($"EXO51 cannon fire={fires[0]} impact={impacts[0]} available={Rounds(0)}");
                    Require(fires[0]==1&&impacts[0]==1&&Rounds(0)==24,"Lumberer cannon");
                }
                if(id==55){
                    CheckGuard();
                    CheckFlakLanes();
                    for(int n=1;n<=6;n++){
                        Hold(0,true);
                        foreach(var f in Step(60,()=>Rounds(0)==6-n,1))yield return 0;
                        Hold(0,false);
                        Require(Rounds(0)==6-n,"flak press "+n+" "+Rounds(0));
                        foreach(var f in Step(4))yield return 0;
                        if(n==1)foreach(var f in Shot("flak"))yield return 0;
                        foreach(var f in Step(43))yield return 0;
                    }
                    LogLine($"EXO55 flak contacts={shards} cylinder={Rounds(0)} reserve={Meter(v,"flakSpare")} feed={Meter(v,"feedStart")}");
                    Require(shards>=60&&Meter(v,"feedStart")>=0,"flak fan and automatic feed");
                    Save();
                    foreach(var f in Step(405))yield return 0;
                    Require(Rounds(0)==6&&Meter(v,"flakSpare")==58,"six-shell feed");
                    // Turn down the open lane before the lunge.
                    target=At(0,-5).ToVector3Shifted();
                    foreach(var f in Step(115))yield return 0;
                    DamageSocket(v,0);
                    foreach(var f in Step(8))yield return 0;
                    Require(Kit(v,1)==ArmWeapon.Shield&&!Pod(v).ComponentDisabled&&Piloting,"surviving shield");
                    var center=ExoPosition();
                    Hold(1,true);Hold(1,false);
                    int began=Meter(v,"bashStart");
                    Require(began>=0,"bash after losing flak");
                    foreach(var f in Step(75,()=>Tick-began>=61,1))yield return 0;
                    float angle=Heading()*Mathf.Deg2Rad;
                    var where=(ExoPosition()+new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*3f).ToIntVec3();
                    var foe=RifleTarget(where);
                    float prior=foe.health.summaryHealth.SummaryHealthPercent;
                    foreach(var f in Step(6,null,1))yield return 0;
                    foreach(var f in Shot("shield-bash"))yield return 0;
                    float travel=(ExoPosition()-center).magnitude;
                    LogLine($"EXO55 bash at {Tick-began} travel={travel:F2} target={where} hp={prior}->{foe.health.summaryHealth.SummaryHealthPercent} dead={foe.Dead}");
                    Require((bool)Get(Tank(v),"contacted")&&(foe.Dead||foe.health.summaryHealth.SummaryHealthPercent<prior),"shield contact");
                    Require(travel>.1f,"VP did not advance");
                    if(foe.Spawned)foe.Destroy();
                    foreach(var f in Step(90))yield return 0;
                    Require(Meter(v,"bashStart")==-1,"bash recovery");
                    DamageSocket(v,1);
                    foreach(var f in Step(12))yield return 0;
                    Hold(1,true);Hold(1,false);
                    Require(Meter(v,"bashStart")==-1,"destroyed shield still bashes");
                }
                Require(failure==null&&dials.All(n=>n>0),"HUD "+failure);
                LogLine($"HUD {id} gauges={dials[0]}/{dials[1]}");
                record=false;
                foreach(var f in ParkTrial())yield return 0;
            }
            WriteData();
        }
    }
}
