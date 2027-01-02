using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using SuperDestroyer;
using UnityEngine;
using Verse;
using Verse.AI;
using K=SuperDestroyer.StratagemKind;

namespace RetrofitProof {
    internal static partial class Program {
        // Compile against either ship. Keep the unstable-only names out of metadata.
        static readonly K[] nativeKinds={(K)49,(K)51,(K)55};
        static void NativeCatalogue(){
            const string stable="Activate Precision Gatling Laser Strafe SentryGatling SentryAutocannon SentryRocket SupportMG43 Resupply Pelican Barrage380 "+
                "SupportGR8 SupportEAT17 SupportAC8 SupportAPW1 SupportLAS98 SupportGL21 SupportMG206 SupportFLAM40 SupportARC3 "+
                "ResupplyMG43 ResupplyGR8 ResupplyAC8 ResupplyAPW1 ResupplyLAS98 ResupplyGL21 ResupplyMG206 ResupplyFLAM40 "+
                "Airstrike Bomb500 Barrage120 BarrageWalking SupportLAS99 SupportM105 ResupplyM105 SupportCQC1 SupportMLS4X AbsoluteDemocracy";
            const string extra="SentryMachineGun Railcannon OrbitalSmoke EagleSmoke RocketPods Airburst - ClusterBomb ShieldRelay OrbitalEMS OrbitalGas "+
                "EagleGas EagleNapalm OrbitalNapalm SentryMortar SentryMortarEMS SentryMortarGas SentryFlame SentryLaser SentryTesla MineAP MineAT MineFire MineGas";
            bool unstable=Enum.IsDefined(typeof(K),(K)39);
            var names=(unstable?stable+" "+extra:stable).Split(' ');
            var roster=Enum.GetValues(typeof(K)).Cast<K>().ToArray();
            Require(roster.Length==(unstable?62:39)&&roster.Distinct().Count()==roster.Length,"native roster size");
            var catalogue=SDService.CatalogueKinds.ToList();
            var picker=Dialog_SDContract.AllEligibleKinds;
            var defs=DefDatabase<StratagemDef>.AllDefsListForReading;
            int offered=0;
            bool Art(Texture t)=>t!=null&&t!=BaseContent.WhiteTex&&t!=BaseContent.BadTex;
            foreach(var k in roster){
                int id=(int)k;
                Require(id>=0&&id<names.Length&&names[id]==k.ToString()&&!factoryKinds.Contains(k),"native ID "+id+" "+k);
                Require(defs.Count(d=>d.kind==k)==1,"native def "+k);
                var def=StratagemDef.For(k);
                bool support=names[id].StartsWith("Support");
                bool purchase=k!=K.Activate&&k!=K.Pelican&&!names[id].StartsWith("Resupply");
                Require(EquipmentCatalogue.IsWeapon(k)==support&&SDService.SupportedKinds.Count(x=>x==k)==(purchase?1:0),"native registration "+k);
                bool allowed=SDService.NewPurchaseAllowed(k);
                Require(allowed==purchase||k==K.SupportLAS99,"native purchase policy "+k);
                bool eligible=allowed&&(!support||EquipmentCatalogue.Available(k,out _));
                bool quoted=SDService.TryQuote(new[]{k},out int cost,out var reason);
                Require(quoted==eligible&&(!quoted||cost>0),"native quote "+k+" "+cost+" "+reason);
                Require(catalogue.Count(x=>x==k)==(eligible?1:0)&&picker.Count(x=>x==k)==(eligible?1:0),"native picker "+k);
                if(eligible)offered++;
                bool defense=names[id].StartsWith("Sentry")||names[id].StartsWith("Mine")||id==47;
                var category=support?SDLoadoutCategory.Supply:defense?SDLoadoutCategory.Defensive:
                    k==K.AbsoluteDemocracy?SDLoadoutCategory.Legendary:SDLoadoutCategory.Offensive;
                if(purchase)Require(Dialog_SDContract.CategoryFor(k)==category,"native category "+k);
                var icon=SDCommands.Icon(k);
                Require(Art(icon)&&Art(SDCommands.WhiteIcon(k))&&icon==ContentFinder<Texture2D>.Get(def.iconPath,false)&&
                    !string.IsNullOrEmpty(SDCommands.ShortLabel(k)),"native art or label "+k+" "+def.iconPath);
                Require(def.callInTicks>=0&&def.effectTicks>=0&&def.cooldownTicks>=0&&!string.IsNullOrEmpty(def.code),"native timing/code "+k);
                LogLine($"Native {id} {k} {def.code} {def.iconPath} picker={eligible} quote={cost} call/effect/cooldown={def.callInTicks}/{def.effectTicks}/{def.cooldownTicks}");
            }
            Require(catalogue.Count==offered+factoryKinds.Length&&picker.Count==catalogue.Count,"unexpected catalogue additions");
            if(!unstable)return;
            foreach(var k in nativeKinds){
                var d=StratagemDef.For(k);
                var (delay,duration,cooldown,price)=(int)k switch{49=>(180,26,4500,450),51=>(120,72,900,650),_=>(252,60,7200,550)};
                Require((d.callInTicks,d.effectTicks,d.cooldownTicks,d.inclusionCost)==(delay,duration,cooldown,price),"native terms "+k);
                Require(SDService.UsesStoredCooldown(k)==((int)k!=51)&&EagleService.IsEagle(k)==((int)k==51)&&
                    SentrySupport.IsSentry(k)==((int)k==55),"native release policy "+k);
                var preview=SDCommands.Footprint(map,k,map.Center,Vector3.forward,false);
                Require((int)k==55?preview.Count==1&&preview[0]==map.Center:preview.Count>9,"native targeting "+k+" "+preview.Count);
                Require(!Dialog_SDContract.StatisticsText(d).Contains("1 delivery per hire"),"vehicle statistics on "+k);
            }
        }

        // Only the unstable ship has these map components. Inspect their actual
        // live records without adding an unstable type dependency to the proof.
        static int NativeOutcome(CallRecord call){
            if((int)call.kind==55)return call.beacon.GetThingList(map).Count(t=>t.def.defName=="SD_SentryMortarGas"&&t.Spawned);
            bool gas=(int)call.kind==49;
            string type=gas?"MapComponent_SDFields":"MapComponent_SDNapalm";
            var component=map.GetComponent(typeof(SDService).Assembly.GetType("SuperDestroyer."+type,true));
            var active=(System.Collections.IEnumerable)AccessTools.Property(component.GetType(),"Active").GetValue(component);
            return active.Cast<object>().Count(x=>gas?
                (int)Get(x,"callId")==call.id&&((ThingDef)Get(x,"gasSource"))?.defName=="SD_OrbitalGasShell":
                (int)Get(x,"started")>=call.startTick&&((ThingDef)Get(x,"payload"))?.defName=="SD_EagleNapalmBomb"&&
                ((List<IntVec3>)Get(x,"cells")).Count>0);
        }

        static IntVec3 NativeSite(Pawn caller,K k,List<IntVec3> used){
            // Keep effects away from colonists. A gas cloud can include trees or fences.
            var pawns=map.mapPawns.AllPawnsSpawned.Where(p=>p.Faction==Faction.OfPlayer).ToArray();
            for(int r=44;r>=18;r-=2)for(int i=0;i<72;i++){
                float a=i*Mathf.PI/36;
                var pos=caller.Position+new IntVec3(Mathf.RoundToInt(r*Mathf.Sin(a)),0,Mathf.RoundToInt(r*Mathf.Cos(a)));
                if(!pos.InBounds(map)||pos.Fogged(map)||pos.Roofed(map)||!pos.Standable(map)||pos.GetTerrain(map).IsWater||
                    used.Any(c=>c.DistanceTo(pos)<((int)k==49?20:32)))continue;
                var heading=SDCommands.Heading(caller,pos);
                if(!SDCommands.ValidateTarget(caller,k,pos,heading,out _))continue;
                var area=SDCommands.Footprint(map,k,pos,heading,false);
                if(area.Any(c=>!c.InBounds(map)||((int)k!=49&&(c.GetEdifice(map)!=null||c.Roofed(map)))||
                    pawns.Any(p=>p.Position.DistanceToSquared(c)<36)))continue;
                return pos;
            }
            throw new InvalidOperationException("No clear native range for "+k+" from "+caller.Position);
        }

        static void NativeDebits(ContractRecord hire,CallRecord call){
            var k=call.kind;
            Require((int)k==51?EagleService.Stock(hire,k)==2&&!hire.sentryReadyTicks.ContainsKey(k):
                hire.ReadyTick(k)==call.committedTick+StratagemDef.For(k).cooldownTicks,"native debit "+k);
        }

        // Two charges can use the same printed EXO number on a single hire.
        // Save while the vehicles are airborne and a named ship order owns
        // the hold job. Its targetB cell is numeric even on a modern save.
        static IEnumerable<int> MixedHire(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            bool air=mode.StartsWith("factorymixair"),load=mode.EndsWith("load");
            var vehicles=air?new[]{factoryKinds[2]}:new[]{factoryKinds[3],factoryKinds[1]};
            var ships=air?new[]{(K)51}:new[]{(K)55,(K)49};
            var kinds=vehicles.Zip(ships,(v,s)=>new[]{v,s}).SelectMany(x=>x).ToArray();
            var reg=SDService.Registry;
            foreach(var f in Step(12))yield return 0;
            Require(ships.All(k=>Enum.IsDefined(typeof(K),k))&&Fleet().Count==0,"unstable mixed range");
            if(!load)foreach(var f in BuyFactoryContract(kinds))yield return 0;
            var hire=reg.contracts.Single(h=>h.loadout!=null&&h.loadout.SequenceEqual(kinds));
            var p=hire.owner;
            Require(SDService.TryQuote(kinds,out int quote,out _)&&hire.paidValue==quote,"mixed price");
            if(!load){
                if(p.Position.Roofed(map)){
                    var outside=GenRadial.RadialCellsAround(p.Position,22,true).First(c=>c.InBounds(map)&&c.Standable(map)&&
                        !c.Roofed(map)&&!c.Fogged(map)&&p.CanReach(c,PathEndMode.OnCell,Danger.Some));
                    foreach(var f in ShipWalk(p,outside))yield return 0;
                }
                var mid=FactorySite(p);
                var signal=FactoryRelease(hire,K.Activate,mid);
                foreach(var f in Step(1800,()=>hire.state==ContractState.Operational))yield return 0;
                Require(signal.phase==CallPhase.Complete,"mixed ship activation");
                var used=new List<IntVec3>();
                for(int i=0;i<vehicles.Length;i++){
                    var pos=FactoryCell(mid,i+1);
                    FactoryRelease(hire,vehicles[i],pos);
                    used.Add(pos);
                    Require(reg.Available(p,hire,ships[i],out _),"vehicle spent native charge "+ships[i]);
                }
                foreach(var k in ships){
                    var goal=NativeSite(p,k,used);
                    Require(SDSequencer.TryEnqueue(p,hire,k,goal,out var reason),"mixed enqueue "+k+" "+reason);
                    used.Add(goal);
                }
                foreach(var f in Step(6))yield return 0;
            }
            var head=SDSequencer.Inspect(p);
            var flying=FactoryRecords(hire);
            Require(reg.Active(p)==hire&&hire.reservation&&head.Kind==ships[0]&&head.Count==ships.Length&&
                hire.preparedKind==ships[0]&&p.CurJob?.targetB.Cell.x==(int)ships[0]&&SDSequencer.OwnsHoldJob(p,p.CurJob),"mixed native hold job");
            Require(flying.Select(c=>c.kind).SequenceEqual(vehicles)&&flying.All(c=>c.phase==CallPhase.Flight&&hire.sentryReadyTicks[c.kind]==c.committedTick),
                "mixed incoming vehicles");
            LogLine($"Mixed hire={hire.id} load={load} price={quote} loadout={string.Join(",",kinds)} queue={head.Count} job={p.CurJob.targetB} flights={flying.Length}");
            if(!load)Save();
            foreach(var f in Step(3800,()=>reg.calls.Count(c=>c.contractId==hire.id&&kinds.Contains(c.kind)&&c.phase==CallPhase.Complete)==kinds.Length,4))yield return 0;
            Require(SDSequencer.Inspect(p).Count==0&&Fleet().Count==vehicles.Length&&
                    reg.calls.Count(c=>c.contractId==hire.id&&kinds.Contains(c.kind))==kinds.Length,"mixed final counts");
            for(int i=0;i<vehicles.Length;i++){
                var drop=flying[i];
                var call=reg.calls.Single(c=>c.contractId==hire.id&&c.kind==ships[i]);
                NativeDebits(hire,call);
                int outcomes=NativeOutcome(call);
                Require(drop.phase==CallPhase.Complete&&drop.emissionCursor==2&&drop.target is Vehicles.VehiclePawn suit&&suit.Spawned&&
                    Meter(suit,"factoryId")== (int)ships[i]&&drop.requested==suit.Position&&!reg.Available(p,hire,drop.kind,out _),"mixed delivered "+drop.kind);
                Require(call.phase==CallPhase.Complete&&outcomes>0,"mixed ship effect "+call.kind);
                LogLine($"Mixed EXO-{(int)ships[i]} slot={(int)drop.kind} {drop.result} and {call.kind} {call.result} outcomes={outcomes}.");
            }
            Focus(flying[0].beacon,10);
            foreach(var f in Shot("mixed-arrivals"))yield return 0;
        }

        static IEnumerable<int> NativeFire(){
            manual=true;
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            CloseRangeLog();
            Require(Enum.IsDefined(typeof(K),(K)49)&&Fleet().Count==0,"factorynative requires unstable and an empty range");
            FactoryCatalogue();
            foreach(var f in Step(12))yield return 0;
            bool reload=mode=="factorynativeload";
            if(!reload)foreach(var f in BuyFactoryContract(nativeKinds))yield return 0;
            var reg=SDService.Registry;
            var hire=reg.contracts.Single(h=>h.loadout!=null&&h.loadout.SequenceEqual(nativeKinds));
            var caller=hire.owner;
            Require(SDService.TryQuote(nativeKinds,out int quote,out _)&&hire.paidValue==quote,"native hire price");
            if(reload){
                Require(reg.Active(caller)==hire&&hire.state==ContractState.Operational,"saved native hire");
                foreach(var k in nativeKinds){
                    var saved=reg.calls.Single(c=>c.contractId==hire.id&&c.kind==k);
                    NativeDebits(hire,saved);
                    Require(saved.phase==CallPhase.Complete&&saved.map==map&&saved.owner==caller&&
                        saved.result==((int)k==55?"sentry_deployed":"effect_finished"),"saved native call "+k);
                    int count=NativeOutcome(saved);
                    LogLine($"Reload native {k} hire={hire.id} call={saved.id} paid={quote} result={saved.result} active={count} ready={hire.ReadyTick(k)}");
                    Require(count>0,"saved native outcome "+k);
                    Focus(saved.beacon,(int)k==55?7f:16f);
                    foreach(var f in Shot("native-loaded-"+k))yield return 0;
                }
                Require(SDSequencer.Inspect(caller).Count==0&&Fleet().Count==0,"no replay or exosuits on reload");
                yield break;
            }
            if(caller.Position.Roofed(map)){
                var outside=GenRadial.RadialCellsAround(caller.Position,22,true).First(p=>p.InBounds(map)&&p.Standable(map)&&
                    !p.Roofed(map)&&!p.Fogged(map)&&caller.CanReach(p,PathEndMode.OnCell,Danger.Some));
                caller.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,outside));
                foreach(var f in Step(1400,()=>caller.Position==outside))yield return 0;
                Require(caller.Position==outside,"native operator outdoors");
            }
            var used=new List<IntVec3>();
            var activation=FactoryRelease(hire,K.Activate,NativeSite(caller,K.Activate,used));
            foreach(var f in Step(1800,()=>hire.state==ContractState.Operational))yield return 0;
            Require(reg.Active(caller)==hire&&activation.phase==CallPhase.Complete,"native ship on station");
            // Fire the short-lived gas field last to retain it across the reload.
            foreach(var k in nativeKinds.Reverse()){
                var target=NativeSite(caller,k,used);
                used.Add(target);
                Require(reg.Available(caller,hire,k,out var why)&&StratagemPhases.For(hire,k,map).Phase==SDStratagemPhase.Ready,"native readiness "+k+" "+why);
                Require(SDSequencer.TryEnqueue(caller,hire,k,target,out why),"native enqueue "+k+" "+why);
                CallRecord Released()=>reg.calls.SingleOrDefault(c=>c.contractId==hire.id&&c.kind==k);
                foreach(var f in Step(1600,()=>Released()!=null,8))yield return 0;
                var call=Released();
                Require(call!=null&&call.phase==CallPhase.Flight&&call.requested==target,"native release "+k);
                var def=StratagemDef.For(k);
                NativeDebits(hire,call);
                Focus(target,(int)k==55?7f:16f);
                foreach(var f in Step(1800,()=>call.phase is CallPhase.Complete or CallPhase.Cancelled,8))yield return 0;
                LogLine($"Native {k} call={call.id} cell={call.beacon} phase={call.phase} result={call.result} release={call.committedTick} landed={call.landedTick} start={call.startTick} end={call.endTick}");
                Require(call.phase==CallPhase.Complete&&call.result==((int)k==55?"sentry_deployed":"effect_finished")&&
                    call.startTick-call.landedTick==def.callInTicks&&Fleet().Count==0,"native completion "+k);
                int outcomes=NativeOutcome(call);
                LogLine($"Native {k} live outcomes={outcomes} vehicles=0");
                Require(outcomes>0,"missing native effect "+k);
                foreach(var f in Shot("native-"+k))yield return 0;
            }
            Require(SDSequencer.Inspect(caller).Count==0&&Fleet().Count==0,"native queue drained without exosuits");
            Save();
        }
    }
}
