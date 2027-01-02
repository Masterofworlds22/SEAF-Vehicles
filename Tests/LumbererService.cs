using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Patriot;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;
using Verse.Sound;
using RigMatrix=System.Numerics.Matrix4x4;

namespace RetrofitProof {
    // Test assembly only. The footage and checkpoints come from the real
    // work giver, target reservation, pickup, wait and final transfer.
    internal static partial class Program {
        static bool LumberTest=>mode.StartsWith("lumber",StringComparison.Ordinal)&&!mode.StartsWith("lumberer");
        static readonly List<string> recorded51=new();
        static void ObserveLumberer(Harmony h){
            h.Patch(AccessTools.Method(typeof(SampleOneShot),nameof(SampleOneShot.TryMakeAndPlay)),
                postfix:new HarmonyMethod(typeof(Program),nameof(LumbererVoice)));
        }
        static void LumbererVoice(SubSoundDef def,AudioClip clip,SampleOneShot __result){
            var name=def.parentDef.defName;
            if(!name.StartsWith(AudioPrefix+"51",StringComparison.Ordinal))return;
            var source=__result?.source;
            var key=name.Substring(AudioPrefix.Length);
            bool playing=source!=null&&source.clip==clip&&source.isPlaying;
            var line=FormattableString.Invariant($"Voice {key} tick={Tick} played={playing} clip={clip?.name} volume={source?.volume:R} pitch={source?.pitch:R} cell={__result?.Info.Maker.Cell}");
            LogLine(line);
            if(playing)recorded51.Add(key);
        }
        static object ServiceArm(int hand)=>((Array)Get(Get(Driver(v),"Pose"),"Arms")).GetValue(hand);
        static int ServiceValue(int hand,string name)=>(int)Get(Get(ServiceArm(hand),"Factory"),"<"+name+">k__BackingField");
        static float Angle51(int hand,int n,int basis){
            var joints=(RigMatrix[])Get(ServiceArm(hand),"motion");
            Require(RigMatrix.Invert(joints[basis],out var inverse),"singular service basis");
            var m=joints[n]*inverse;
            return Mathf.Acos(Mathf.Clamp((m.M11+m.M22+m.M33-1)*.5f,-1f,1f))*Mathf.Rad2Deg;
        }
        static int Cursor51(int hand)=>ServiceValue(hand,"Reload");
        static int WorkLeft51=>((JobDriver)JobOf(v)).ticksLeftThisToil;
        static ThingDef Rounds51=>Def("Ammo_SEAF_EXO45_Lumberer");
        static ThingDef Heavy51=>Def("Ammo_SEAF_EXO45_AT");
        static string[] Contacts51(int hand,int count,int length,int after=0,int through=int.MaxValue){
            string[] list=Kit(v,hand)==ArmWeapon.Lumberer?
                new[]{"Catch:23","Open:69","Tray:149","Feed:218","Shut:281","Latch:327"}:
                new[]{"TurnA:32","VentA:81","GuideA:201","SeatA:264","LockA:315",
                    "TurnB:332","VentB:381","GuideB:501","SeatB:564","LockB:615"}.Take(count>25?10:5).ToArray();
            return list.Select(c=>c.Split(':')).Where(p=>int.Parse(p[1])>after&&int.Parse(p[1])<=through)
                .Select(p=>"51"+p[0]+"@"+(length-int.Parse(p[1]))).ToArray();
        }
        static void Check51(int hand,int expected){
            var t=Socket(v,hand);
            Require(t.def.defName=="SEAF_EXO45_Lumberer"&&t.def.magazineCapacity==25&&t.shellCount==expected,
                "medium cannon count "+t.shellCount+" expected "+expected);
            Require(t.savedAmmoType==Rounds51&&t.loadedAmmo==Rounds51&&t.def.projectile==Def("SEAF_EXO45_LumbererShot"),
                $"75 mm type {t.savedAmmoType} / {t.loadedAmmo} / {t.def.projectile}");
            Equal(Rounds51.GetStatValueAbstract(StatDefOf.Mass),1f,"75 mm mass");
            Equal(Heavy51.GetStatValueAbstract(StatDefOf.Mass),22.3f,"120 mm mass");
            Require(Rounds51.stackLimit==25&&Heavy51.stackLimit==6,"stack limits");
            var product=DefDatabase<RecipeDef>.GetNamed("SEAF_LoadLumbererShells").products.Single();
            Require(product.thingDef==Rounds51&&product.count==5,"machining table batch");
#if SD_CE
            var p=(CombatExtended.ProjectilePropertiesCE)t.def.projectile.projectile;
            Equal(p.GetDamageAmount(1f,null),206,"75 mm direct damage");
            Equal(p.diameter.min,75,"75 mm projectile");
            Equal(p.armorPenetrationSharp,120,"medium sharp");
            var heavy=(CombatExtended.ProjectilePropertiesCE)Def("SEAF_EXO45_ATShot").projectile;
            Equal(heavy.GetDamageAmount(1f,null),405,"120 mm direct damage");
            Equal(heavy.diameter.min,120,"120 mm projectile");
            Equal(heavy.armorPenetrationSharp,420,"heavy sharp");
            var set=DefDatabase<CombatExtended.AmmoSetDef>.GetNamed("SEAF_EXO45_LumbererSet").ammoTypes.Single();
            Require(set.ammo==Rounds51&&set.projectile==t.def.projectile,"CE shell link");
#else
            Equal(t.def.projectile.projectile.GetDamageAmount(1f,null),100,"75 mm blast damage");
            Equal(Def("SEAF_EXO45_ATShot").projectile.GetDamageAmount(1f,null),180,"120 mm blast damage");
#endif
        }
        static IEnumerable<int> Begin51(Pawn worker,int hand,int n,int length,bool old=false){
            var item=Kit(v,hand)==ArmWeapon.Torch?ThingDefOf.Chemfuel:old?Heavy51:Rounds51;
            int before=Rounds(hand),other=Rounds(1-hand);
            Supply(worker,item,n);Start(worker,v,item,n);
            Require(worker.CurJob.dutyTag=="SEAF.Patriot."+sides[hand],"wrong loading port");
            foreach(var f in Step(2200,()=>JobOf(v)!=null||worker.CurJobDef?.defName!=Reload))yield return 0;
            Require(worker.jobs.curDriver==JobOf(v)&&JobOf(v)!=null,"hauler did not reach hull");
            LogLine($"Start51 hand={hand} n={n} left={WorkLeft51} tick={Tick} stack={worker.carryTracker.CarriedThing?.stackCount} stock={before} facing={Heading()}");
            Require((WorkLeft51==length-1||WorkLeft51==length)&&((Toil)Get(JobOf(v),"work")).defaultDuration==length,"initial wait "+WorkLeft51+" / "+length);
            Require(worker.carryTracker.CarriedThing?.stackCount==n&&Rounds(hand)==before&&Rounds(1-hand)==other,"early credit or incomplete carry");
            foreach(var f in Wait(4))yield return 0;
        }
        static IEnumerable<int> During51(int hand,int progress,int n,int length){
            int target=length-progress;
            Require(JobOf(v)!=null&&WorkLeft51>=target,"invalid seek "+progress);
            foreach(var f in Step(WorkLeft51-target))yield return 0;
            foreach(var f in Wait(4))yield return 0;
            Require(WorkLeft51==target&&Cursor51(hand)==progress+1&&Cursor51(1-hand)==0&&Stroke(v)==0,
                $"wait mismatch {WorkLeft51} cursor={Cursor51(hand)} expected={progress+1} opposite={Cursor51(1-hand)} stroke={Stroke(v)}");
            Require(ServiceValue(hand,"Incoming")==n,"partial delivery");
        }
        static IEnumerable<int> Finish51(Pawn worker,int hand,int n,int length,int after=0,bool legacy=false){
            bool cannon=Kit(v,hand)==ArmWeapon.Lumberer;
            var def=cannon?(legacy?Heavy51:Rounds51):ThingDefOf.Chemfuel;
            int stock=Total(def),before=Rounds(hand),other=Rounds(1-hand),remaining=WorkLeft51,now=Tick;
            foreach(var f in Step(remaining-1))yield return 0;
            Require(WorkLeft51==1&&Rounds(hand)==before&&Total(def)==stock,"transfer before completion");
            foreach(var f in Step(1))yield return 0;
            Require(JobOf(v)==null&&worker.CurJobDef?.defName!=Reload&&Tick-now==remaining,"job still active");
            foreach(var f in Wait(6))yield return 0;
            Require(Total(def)==stock-n&&Rounds(hand)==before+n*(cannon?1:10)&&Rounds(1-hand)==other,"single transfer and independent arm");
            if(cannon)Check51(hand,Rounds(hand));
            Require(Cursor51(0)==0&&Cursor51(1)==0&&Stroke(v)==0,"service did not close");
            if(legacy)Sounds();else Sounds(Contacts51(hand,n,length,after));
            LogLine($"Complete51 {v.ThingID} hand={hand} {def.defName} x{n} tick={Tick} before={before} after={Rounds(hand)} other={other} stock={stock}->{Total(def)} remaining={remaining} legacy={legacy}");
        }
        // Use two separate orientations on the same isolated map. Both units
        // use the landing path's stock loadout. Only the fixture issues refits.
        static VehiclePawn Bay51(int i){
            var hull=(VehiclePawn)Call("NewPatriot",At(i==0?-5:5,0),map,i==0?Rot4.East:Rot4.West,false);
            if(mode!="lumberprofile")hull.FullRotation=i==0?SmashTools.Rot8.SouthEast:SmashTools.Rot8.NorthWest;
            AccessTools.Method(typeof(SealedTank),"Deliver").Invoke(Tank(hull),new object[]{51});
            return hull;
        }
        static IEnumerable<int> Movie51(bool film){
            site=PavedSite(map.Center+new IntVec3(0,0,-23));
            var worker=Workers(1)[0];
            // Leave empty space on both sides of the receiver. The camera
            // follows the second vehicle without moving the model or hauler.
            var bays=new[]{Bay51(0),Bay51(1)};
            Focus(bays[0].Position,3.2f);
            foreach(var f in Step(125))yield return 0;
            for(int hand=0;hand<2;hand++){
                v=bays[hand];
                bool cannon=hand==0;
                string name=cannon?"cannon":"flame";
                Focus(v.Position,3.2f);
                int n=cannon?25:50;
                int duration=cannon?360:660;
                worker.pather.StopDead();
                worker.Position=v.Position+new IntVec3(cannon?4:-4,0,1);
                worker.Notify_Teleported();
                Check51(0,25);
                Socket(v,hand).shellCount=0;
                Require(Offer(worker,v)==null,"factory service must be locked");
                if(!film)foreach(var f in Shot(name+"-factory"))yield return 0;
                Unlock(v,2);
                Unlock(v,cannon?11:12);
                foreach(var f in Step(18))yield return 0;
                if(mode is "lumberangle" or "lumberfilm"){
                    v.FullRotation=cannon?SmashTools.Rot8.SouthEast:SmashTools.Rot8.NorthWest;
                    LogLine($"Park51 {hand} requested={v.FullRotation.AsAngle} input={Get(Get(Driver(v),"Input"),"Heading")}");
                    foreach(var f in Step(166))yield return 0;
                    LogLine($"Park51 {hand} VF={v.FullRotation.AsAngle} movement={Get(Get(Driver(v),"Input"),"Heading")} physical={Get(Get(Driver(v),"Input"),"Physical")} heading={Heading()}");
                }
                var fuel=Tank(v).Fuel;
                foreach(var f in Begin51(worker,hand,n,duration))yield return 0;
                if(film){
                    string path=Path.Combine(root,name);
                    Directory.CreateDirectory(path);
                    var rows=new List<string>{"frame,tick,remaining,progress,right,left,hand,outer,inner"};
                    int start=Tick,initial=WorkLeft51;
                    for(int i=0;i<duration/2;i++){
                        if(i!=0){Find.TickManager.DoSingleTick();Find.TickManager.DoSingleTick();}
                        Require(WorkLeft51==initial-2*i&&Rounds(hand)==0&&Tick==start+2*i,"early service credit");
                        ScreenCapture.CaptureScreenshot(Path.Combine(path,i.ToString("D3")+".png"));
                        yield return 0;
                        // Read the joints after the draw that produced the PNG.
                        Require(Tick==start+2*i,"capture clock advanced");
                        float outer=cannon?Angle51(0,21,2):Angle51(1,23,3);
                        float inner=cannon?0:Angle51(1,24,3);
                        rows.Add(FormattableString.Invariant($"{i},{Tick},{WorkLeft51},{Cursor51(hand)},{Rounds(0)},{Rounds(1)},{hand},{outer:F2},{inner:F2}"));
                    }
                    File.WriteAllLines(Path.Combine(root,name+".csv"),rows);
                }else{
                    foreach(int t in cannon?new[]{1,97,171,215,312}:new[]{1,96,150,237,392,465,568}){
                        foreach(var f in During51(hand,t,n,duration))yield return 0;
                        float first=cannon?Angle51(0,21,2):Angle51(1,23,3);
                        float second=cannon?0:Angle51(1,24,3);
                        LogLine($"Pose51 {name} t={t} angle={first} second={second} heading={Heading()}");
                        if(t==97||t==96||t==171||t==150)Require(Math.Abs(first-90)<.05&&second<.05,"quarter-turn outer");
                        if(t==465)Require(Math.Abs(second-90)<.05&&first<.05,"quarter-turn inner");
                        foreach(var f in Shot(name+"-"+t))yield return 0;
                    }
                }
                foreach(var f in Finish51(worker,hand,n,duration))yield return 0;
                Equal(Tank(v).Fuel,fuel,"engine fuel");
                Require((int)Get(Driver(v),"Rejected")==0,"renderer fallback");
                foreach(var f in Shot(name+"-loaded"))yield return 0;
            }
            Require(recorded51.Count==16,"native voices "+string.Join(",",recorded51));
        }
        static IEnumerable<int> Save51(){
            bool old=mode.StartsWith("lumberold"),legacy=old||mode.StartsWith("lumbercarry");
            bool resume=mode.StartsWith("lumbercarry")||mode.StartsWith("lumberresume");
            int hand=mode.EndsWith("c",StringComparison.Ordinal)?0:1;
            bool gun=hand==0;
            int n=gun?4:37;
            int length=legacy?(gun?596:90):(gun?360:660);
            int elapsed=legacy?(gun?307:49):(gun?217:380);
            Require((Environment.GetEnvironmentVariable("PR_LEGACY46")=="1")==old,"wrong player installation");
            v=Variant(51);
            Focus(v.Position,3.8f);
            if(resume){
                using var reader=System.Xml.XmlReader.Create(Path.Combine(root,"profile","Saves","autostart.rws"));
                Require(reader.ReadToFollowing("ticksGame"),"missing seed tick");
                int saved=reader.ReadElementContentAsInt(),boot=Tick-saved;
                var op=map.mapPawns.FreeColonists.Single(x=>x.CurJobDef?.defName==Reload);
                foreach(var f in Wait(10))yield return 0;
                var driver=op.jobs.curDriver;
                LogLine($"Wait51 expected={length-elapsed} actual={driver.ticksLeftThisToil} saved={saved} boot={boot} bound={JobOf(v)==driver} sequence={Get(driver,"sequence")}");
                Require(boot>=0&&boot<=1&&JobOf(v)==driver&&driver.ticksLeftThisToil+boot==length-elapsed,"wait restoration");
                Check51(0,gun?21:25);
                Require(Rounds(1)==(gun?500:130),"saved fuel load");
                if(!legacy)foreach(var f in During51(hand,elapsed+boot,n,length))yield return 0;
                foreach(var f in Shot("resumed"))yield return 0;
                LogLine($"Resumed51 old={legacy} tick={Tick} left={WorkLeft51} cursor={Cursor51(hand)}");
                foreach(var f in Finish51(op,hand,n,length,elapsed,legacy))yield return 0;
                Require(Rounds(0)==25&&Rounds(1)==500,"migrated magazines");
                if(legacy){
                    Gun(v).shellCount--;
                    Supply(op,Heavy51,1);
                    Require(Offer(op,v)==null,"legacy ammo leaked to new order");
                    foreach(var f in Begin51(op,0,1,360))yield return 0;
                    foreach(var f in Finish51(op,0,1,360))yield return 0;
                }
                Save();
                yield break;
            }
            foreach(var f in Step(16))yield return 0;
            var pawn=Workers(1)[0];
            Unlock(v,2);
            Unlock(v,11);
            Socket(v,hand).shellCount-=gun?n:n*10;
            foreach(var f in Begin51(pawn,hand,n,length,old))yield return 0;
            foreach(var f in Step(WorkLeft51-(length-elapsed)))yield return 0;
            Require(WorkLeft51==length-elapsed,"wait checkpoint");
            if(old)Sounds();else{
                foreach(var f in During51(hand,elapsed,n,length))yield return 0;
                Sounds(Contacts51(hand,n,length,0,elapsed));
            }
            LogLine($"Saved51 old={old} tick={Tick} left={WorkLeft51} R={Rounds(0)} L={Rounds(1)}");
            Save();
        }
        static IEnumerable<int> Mixed51(){
            foreach(var f in NewCrew())yield return 0;
            foreach(var f in Step(150))yield return 0;
            // VF caches the CE set on each definition's extension. Confirm
            // both swaps even if the fallback projectile could still fire.
            SetWeapon(1,ArmWeapon.Empty);
            foreach(var kind in new[]{ArmWeapon.AntiTank,ArmWeapon.Lumberer,ArmWeapon.AntiTank}){
                SetWeapon(0,kind);
                var t=Socket(v,0);
                int qty=kind==ArmWeapon.Lumberer?25:6;
                if(t.shellCount==0)t.shellCount=qty;
                var expected=kind==ArmWeapon.Lumberer?Rounds51:Heavy51;
                Require(t.loadedAmmo==expected&&t.savedAmmoType==expected&&t.def.magazineCapacity==qty,"refit charge");
                foreach(var f in Step(15))yield return 0;
                foreach(var f in SeatTrial("exchange-"+kind+"-"+t.shellCount))yield return 0;
                Hold(0,true);Hold(0,false);
                foreach(var f in FireTicks(87))yield return 0;
                EndFire(1,0);
#if SD_CE
                var extension=t.def.modExtensions.Single(x=>x.GetType().Name=="CETurretDataDefModExtension");
                var cache=Get(extension,"_ammoSet") as CombatExtended.AmmoSetDef;
                var expectedSet=kind==ArmWeapon.Lumberer?"SEAF_EXO45_LumbererSet":"SEAF_EXO45_ATSet";
                Require(cache!=null,"missing VF cached set");
                LogLine($"Ammunition51 {t.def} {t.loadedAmmo} resolved={cache} projectile={Round(kind)}");
                Require(cache.defName==expectedSet,"stale CE ammo set "+cache);
#endif
                foreach(var f in ParkTrial())yield return 0;
            }
            SetWeapon(0,ArmWeapon.Torch);SetWeapon(1,ArmWeapon.Lumberer);
            foreach(var f in Step(14))yield return 0;
            var worker=Workers(1)[0];
            Require(Rounds(0)==0&&Rounds(1)==0,"free ammo on swap");
            foreach(int i in new[]{1,0}){
                int n=i==1?3:25;
                foreach(var f in Begin51(worker,i,n,360))yield return 0;
                foreach(var f in During51(i,154,n,360))yield return 0;
                float angle=i==1?Angle51(i,21,2):Angle51(i,23,3);
                Require(Math.Abs(angle-90)<.05f,"mirror service");
                foreach(var f in Shot("mirrored-"+sides[i]))yield return 0;
                foreach(var f in Finish51(worker,i,n,360))yield return 0;
            }
            Require(Rounds(1)==3&&Rounds(0)==250,"swapped load");
            Save();
        }
        static IEnumerable<int> Interrupt51(){
            foreach(var f in Step(30))yield return 0;
            v=Variant(51);Focus(v.Position,3.3f);
            Check51(0,25);
            var worker=Workers(1)[0];
            Unlock(v,2);
            Unlock(v,11);
            foreach(var f in Step(15))yield return 0;
            Gun(v).shellCount=1;
            Supply(worker,Heavy51,2);
            Require(Offer(worker,v)==null,"anti-tank rounds accepted as 75 mm");
            foreach(int i in new[]{0,1}){
                int n=i==0?2:25;
                int t=i==0?176:143;
                var def=i==0?Rounds51:ThingDefOf.Chemfuel;
                if(i==1)Pod(v).shellCount=250;
                int stock=Total(def),before=Rounds(i);
                foreach(var f in Begin51(worker,i,n,360))yield return 0;
                foreach(var f in During51(i,t,n,360))yield return 0;
                Require(Math.Abs((i==0?Angle51(0,21,2):Angle51(1,23,3))-90)<.05f,"inactive service pose");
                foreach(var f in Shot("active-"+i))yield return 0;
                int at=Tick;
                worker.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                foreach(var f in Shot("cancel-"+i))yield return 0;
                Require(Tick==at&&JobOf(v)==null&&Cursor51(i)==0&&Rounds(i)==before&&Total(def)==stock+n,"paused cancel");
                Require((i==0?Angle51(0,21,2):Angle51(1,23,3))<.05f,"stale service pose");
                foreach(var f in Step(45))yield return 0;
                Sounds(Contacts51(i,n,360,0,t));
                LogLine($"Cancelled51 hand={i} at={at} stock={Total(def)} unchanged={Rounds(i)}");
                // RimWorld can route unused stock back via HaulToCell.
                foreach(var f in Done(worker,v))yield return 0;
                Require(Total(def)==stock+n,"return lost supply");
                Start(worker,v,def,n);
                foreach(var f in ToWork(worker,v,350))yield return 0;
                foreach(var f in Finish51(worker,i,n,360))yield return 0;
            }
            Require(Rounds(0)==3&&Rounds(1)==500,"partial deliveries");
            ChooseSocket(1,ArmWeapon.Torch,ArmWeapon.AntiTank);
            foreach(var f in Step(16))yield return 0;
            var order=Offer(worker,v);
            Require(order?.dutyTag=="SEAF.Patriot.Left"&&order.targetB.Thing.def==Heavy51,"wrong mixed-ammo socket");
            Start(worker,v,Heavy51,2);
            foreach(var f in ToWork(worker,v,487))yield return 0;
            Require(Cursor51(0)==0,"anti-tank service moved the other hatch");
            foreach(var f in Step(530,()=>JobOf(v)==null))yield return 0;
            Require(Rounds(0)==3&&Rounds(1)==2&&cues.Count==0,"heavy load crossed feeds");
            Check51(0,3);
            Save();
        }
        static IEnumerable<int> Payload51(){
            foreach(var f in Step(26))yield return 0;
            v=Variant(51);
            var worker=Workers(1)[0];
            Unlock(v,2);
            ChooseSocket(1,ArmWeapon.Torch,ArmWeapon.AntiTank);
            foreach(var f in Step(12))yield return 0;
            Require(Kit(v,0)==ArmWeapon.Lumberer&&Kit(v,1)==ArmWeapon.AntiTank&&Rounds(1)==0,"wrong payload pair");
            Gun(v).shellCount=0;
            Check51(0,0);
            var fuel=Tank(v).Fuel;
            Supply(worker,Heavy51,6);
            Supply(worker,Rounds51,25);
            for(int hand=0;hand<2;hand++){
                var def=hand==0?Rounds51:Heavy51;
                int capacity=hand==0?25:6;
                int other=Rounds(1-hand);
                float mass=def.GetStatValueAbstract(StatDefOf.Mass);
                for(int trips=0;Rounds(hand)<capacity&&trips<capacity;trips++){
                    int before=Rounds(hand),stock=Total(def);
                    var order=Offer(worker,v);
                    Require(order!=null&&order.dutyTag=="SEAF.Patriot."+sides[hand]&&order.targetB.Thing.def==def,"missing load "+def);
                    Start(worker,v,def,order.count);
                    foreach(var f in Step(2200,()=>JobOf(v)!=null||worker.CurJobDef?.defName!=Reload))yield return 0;
                    var stack=worker.carryTracker.CarriedThing;
                    Require(JobOf(v)!=null&&stack?.def==def&&stack.stackCount>0,"unreachable load "+def);
                    int carried=stack.stackCount;
                    LogLine(FormattableString.Invariant($"Haul51 {def.defName} carried={carried} kg={mass*carried:F1} wait={WorkLeft51} before={before}"));
                    foreach(var f in Step(1000,()=>JobOf(v)==null))yield return 0;
                    Require(JobOf(v)==null&&Rounds(hand)==before+carried&&Total(def)==stock-carried,"stock mismatch "+def);
                    Require(Rounds(1-hand)==other,"changed wrong socket");
                    foreach(var f in Wait(3))yield return 0;
                }
                Require(Rounds(hand)==capacity&&Total(def)==0&&Socket(v,hand).loadedAmmo==def,"incomplete magazine");
            }
            Check51(0,25);
            Require(Offer(worker,v)==null&&Rounds(1)==6,"overstock");
            Equal(Tank(v).Fuel,fuel,"fuel changed");
            LogLine("Haul51 finished 75mm=25 120mm=6");
            Save();
        }
        // Optional comparison fixture. VVE is never a production dependency.
        static IEnumerable<int> Compare51(){
            var rows=new List<string>{"group,projectile,def,damage,radius,sharp,blunt,secondary,secondaryRadius,ammo,kg"};
            void AddShell(string group,ThingDef shot,ThingDef ammo=null){
                var props=shot.projectile;
                var splash=shot.comps?.FirstOrDefault(c=>c.GetType().Name=="CompProperties_ExplosiveCE");
                object power=splash==null?null:Get(splash,"damageAmountBase");
                object radius=splash==null?null:Get(splash,"explosiveRadius");
                float? mass=ammo?.GetStatValueAbstract(StatDefOf.Mass);
                float? sharp=null,blunt=null;
#if SD_CE
                if(props is CombatExtended.ProjectilePropertiesCE ce){
                    sharp=ce.armorPenetrationSharp;
                    blunt=ce.armorPenetrationBlunt;
                }
#endif
                rows.Add(FormattableString.Invariant($"{group},{shot.defName},{props.damageDef?.defName},{props.GetDamageAmount(1f,null)},{props.explosionRadius},{sharp},{blunt},{power},{radius},{ammo?.defName},{mass}"));
            }
            foreach(var key in new[]{"Roadkill_MainTurret","Tango_MainTurret","Bulldog_MainTurret","Marshal_MainTurret",
                    "SEAF_EXO45_Autocannon","SEAF_EXO45_Lumberer","SEAF_EXO45_AntiTank"}){
                var gun=DefDatabase<VehicleTurretDef>.GetNamed(key);
                Require(gun?.projectile?.projectile!=null,"missing tank projectile "+key);
                var ext=gun.modExtensions?.FirstOrDefault(x=>x.GetType().Name=="CETurretDataDefModExtension");
                var set=ext==null?null:Get(ext,"ammoSet");
                LogLine($"Tank51 {key} capacity={gun.magazineCapacity} default={gun.projectile.defName} set={set}");
                AddShell(key,gun.projectile);
            }
#if SD_CE
            foreach(var name in new[]{"20x102mmNATO","25x137mmNATO","37x223mmR","40x365mmBofors","57x307mmR","57x348mmSR",
                    "75x350mmR","762x385mmRCannonShell","90mmCannonShell","100x695mmRCannonShell","105x617mmRCannonShell","120mmCannonShell",
                    "AC","Lumberer","AT"}){
                var key=char.IsDigit(name[0])?"AmmoSet_"+name:"SEAF_EXO45_"+name+"Set";
                var set=DefDatabase<CombatExtended.AmmoSetDef>.GetNamed(key);
                Require(set?.ammoTypes?.Count>0,"empty comparison group "+key);
                foreach(var pair in set.ammoTypes)AddShell(key,pair.projectile,pair.ammo);
            }
#endif
            File.WriteAllLines(Path.Combine(root,"shells.csv"),rows);
            LogLine("Tank rows "+(rows.Count-1));
            // A read-only comparison can finish before VF has built the
            // extra VVE world grids. Let that worker finish before quitting.
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var grid=Vehicles.World.WorldVehiclePathGrid.Instance;
            Require(grid!=null,"missing vehicle path grid");
            while(!grid.Initialized||Get(grid,"curTask") is System.Threading.Tasks.Task { IsCompleted:false }){
                if(clock.Elapsed.TotalSeconds>20)throw new TimeoutException("Vehicle path grid still calculating");
                yield return 0;
            }
            LogLine("Vehicle path grid ready after "+clock.ElapsedMilliseconds+" ms");
        }
        static IEnumerable<int> LumbererService(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
#if SD_CE
            bool enabled=CombatExtended.Controller.settings.EnableAmmoSystem;
            LogLine("CE ammunition system enabled="+enabled);
            string requested=Environment.GetEnvironmentVariable("PR_AMMOLESS");
            if(requested=="0"||requested=="1")Require(enabled==(requested=="0"),"unexpected CE ammunition mode");
#endif
            if(mode=="lumbershells")return Compare51();
            if(mode=="lumberpayload")return Payload51();
            if(mode is "lumberfilm" or "lumberproof" or "lumberprofile" or "lumberangle")
                return Movie51(mode is "lumberfilm" or "lumberprofile");
            if(mode=="lumberinterrupt")return Interrupt51();
            if(mode=="lumberswap")return Mixed51();
            return Save51();
        }
    }
}
