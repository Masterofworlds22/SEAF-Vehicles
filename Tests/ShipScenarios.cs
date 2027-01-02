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
        // One fresh disposable world per group. One Eagle order per hire avoids
        // waiting for a second sortie. The three former aliases have their own
        // paid contract and reload test in NativeStratagems.
        static K[] ShipLoadout(int group){
            int[] ids=group switch{
                1=>new[]{1,2,4,5},2=>new[]{3,6,29,31},3=>new[]{7,11,30,32},
                4=>new[]{39,40,41,42},5=>new[]{43,44,47,48},
                6=>new[]{46,52,53,54},7=>new[]{50,56,57,58},8=>new[]{59,60,61,62},
                9=>new[]{38},
                10=>new[]{8,12,13,14},11=>new[]{15,16,17,18},
                12=>new[]{19,20,33,34},13=>new[]{36,37},
                14 or 16=>new[]{1}, // The pickup is a service on an ordinary hire.
                15=>new[]{8}, // CE legacy generic resupply from a paid MG-43 manifest.
                _=>throw new ArgumentOutOfRangeException(nameof(group))
            };
            return ids.Select(i=>(K)i).ToArray();
        }

        static IEnumerable<int> ShipWalk(Pawn p,IntVec3 destination){
            if(p.Position==destination)yield break;
            p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,destination));
            foreach(var f in Step(3600,()=>p.Position==destination))yield return 0;
            Require(p.Position==destination,"range movement "+p.Position+" -> "+destination+" "+p.CurJobDef);
            foreach(var f in Step(4))yield return 0;
        }

        // Pelican validates its entire nine-by-three pad again on approach and
        // on touchdown. Select an isolated pad away from roaming animals and
        // their current destinations. Leave both the map and the AI running.
        static IntVec3 PickupSite(Pawn p){
            var traffic=map.mapPawns.AllPawnsSpawned.Select(q=>q.Position).Concat(
                map.mapPawns.AllPawnsSpawned.Where(q=>q.pather?.Moving==true)
                    .Select(q=>q.pather.Destination.Cell).Where(c=>c.IsValid)).ToArray();
            IntVec3 site=IntVec3.Invalid;
            int best=0;
            for(int r=42;r>=22;r-=2)for(int i=0;i<64;i++){
                float a=i*Mathf.PI/32;
                var c=p.Position+new IntVec3(Mathf.RoundToInt(r*Mathf.Cos(a)),0,Mathf.RoundToInt(r*Mathf.Sin(a)));
                if(!c.InBounds(map)||c.Fogged(map))continue;
                int distance=traffic.Min(q=>q.DistanceToSquared(c));
                if(distance<=best||!SDCommands.ValidateTarget(p,K.Pelican,c,SDCommands.Heading(p,c),out _))continue;
                site=c;best=distance;
            }
            Require(site.IsValid,"no physical pickup pad");
            LogLine($"Pelican pad {site} nearest pawn or destination {Mathf.Sqrt(best):F1} cells");
            return site;
        }

        // Search open lanes without modifying the terrain or relocating pawns.
        // A barrage cannot use NativeSite: the 380 preview is wider than a throw.
        static (IntVec3 origin,IntVec3 target,IntVec3 retreat) ShipLane(Pawn p,K k,List<IntVec3> used){
            if(k==K.Pelican)return (p.Position,PickupSite(p),p.Position);
            bool barrage=OrbitalBarrages.IsBarrage(k),equipment=EquipmentCatalogue.IsEquipment(k);
            bool pod=equipment||SentrySupport.IsSentry(k)||(int)k==47;
            int clearance=barrage?52:pod?5:(int)k>=59?17:25;
            var protectedCells=map.mapPawns.AllPawnsSpawned.Where(q=>q!=p&&q.Faction==Faction.OfPlayer).Select(q=>q.Position)
                .Concat(map.listerThings.AllThings.Where(t=>t is Building&&t.Faction==Faction.OfPlayer).Select(t=>t.Position)).Distinct().ToArray();
            bool Open(IntVec3 c)=>c.InBounds(map)&&!c.Fogged(map)&&!c.Roofed(map)&&c.Standable(map)&&!c.GetTerrain(map).IsWater&&c.GetEdifice(map)==null;
            IntVec3 Offset(int i,int r)=>new IntVec3(Mathf.RoundToInt(r*Mathf.Cos(i*Mathf.PI/16)),0,Mathf.RoundToInt(r*Mathf.Sin(i*Mathf.PI/16)));
            for(int ring=0;ring<=6;ring++)for(int j=0;j<(ring==0?1:16);j++){
                var origin=p.Position+Offset(j*2,ring*16);
                if(!Open(origin))continue;
                for(int i=0;i<32;i++){
                    var target=origin+Offset(i,barrage?44:38);
                    if(!Open(target)||target.GetFirstPawn(map)!=null||used.Any(c=>c.DistanceTo(target)<(pod?8:34)))continue;
                    if(equipment&&!EquipmentSupport.ValidateLanding(map,target,out _))continue;
                    if((SentrySupport.IsSentry(k)||(int)k is 47 or >=59)&&!SentrySupport.ValidateLanding(map,target,out _))continue;
                    var end=k==K.BarrageWalking?target+Offset(i,99):target;
                    if(!end.InBounds(map)||!Thing_SDSignalBall.ClearThrowPath(map,origin.ToVector3Shifted(),target.ToVector3Shifted(),false,true))continue;
                    bool Near(IntVec3 c)=>protectedCells.Any(cell=>cell.DistanceToSquared(c)<clearance*clearance);
                    if(Near(target)||end!=target&&(Near(end)||Near(target+Offset(i,50))))continue;
                    var retreat=barrage?origin-Offset(i,24):origin;
                    if(!Open(retreat)||!p.CanReach(origin,PathEndMode.OnCell,Danger.Some)||
                        barrage&&!p.CanReach(retreat,PathEndMode.OnCell,Danger.Some))continue;
                    return (origin,target,retreat);
                }
            }
            throw new InvalidOperationException("No isolated firing lane for "+k+" from "+p.Position);
        }

        static void ShipDebit(ContractRecord h,CallRecord c){
            var k=c.kind;
            if(EagleService.IsEagle(k))
                Require(EagleService.Stock(h,k)==EagleService.MaximumStock(k)-1,"one Eagle charge "+k);
            else if(SDService.UsesStoredCooldown(k)||k==K.Precision||k==K.Gatling||k==K.Laser)
                Require(h.ReadyTick(k)==c.committedTick+StratagemDef.For(k).cooldownTicks&&
                    (k!=K.Laser||h.laserCharges==2),"native cooldown "+k);
            else if(EquipmentCatalogue.IsWeapon(k))Require(EquipmentCatalogue.WeaponSpent(h,k),"weapon charge "+k);
            else if(EquipmentCatalogue.IsResupply(k))Require(EquipmentCatalogue.ResupplySpent(h,k),"supply charge "+k);
        }

        static void ShipOutcome(ContractRecord h,CallRecord c){
            var k=c.kind;
            var here=c.beacon.GetThingList(map);
            Require(c.phase==CallPhase.Complete&&c.startTick-c.landedTick==StratagemDef.For(k).callInTicks&&
                c.map==map&&c.owner==h.owner&&Fleet().Count==0,"native completion "+k+" "+c.result);
            if(k==K.Pelican){
                var plane=map.listerThings.AllThings.Single(t=>t.GetType().Name=="Thing_ConceptPelican");
                Require(plane.Spawned&&(int)AccessTools.Property(plane.GetType(),"CallId").GetValue(plane)==c.id&&
                    (bool)AccessTools.Property(plane.GetType(),"BoardingOpen").GetValue(plane),"physical pickup open");
            }else if(SentrySupport.IsSentry(k)){
                Require(c.result=="sentry_deployed"&&here.Any(t=>t.def.defName==SentrySupport.DefName(k)),"sentry "+k);
            }else if((int)k==47){
                Require(c.result=="relay_deployed"&&here.Any(t=>t.GetType().Name=="Building_SDShieldRelay"&&(int)Get(t,"callId")==c.id),"relay");
            }else if((int)k is >=59 and <=62){
                int n=map.listerThings.AllThings.Count(t=>t.GetType().Name=="Building_SDMine"&&(int)Get(t,"callId")==c.id&&(K)Get(t,"kind")==k);
                LogLine($"Minefield {k} active devices={n}");
                Require(c.result=="minefield_deployed"&&n>0,"minefield "+k);
            }else if(EquipmentCatalogue.IsEquipment(k)){
                var manifest=EquipmentCatalogue.ManifestForCall(h,k);
                string name=EquipmentCatalogue.IsResupply(k)?"SD_SupplyPack":manifest.weaponDefName;
                Require(c.result=="equipment_deployed"&&GenRadial.RadialCellsAround(c.beacon,3,true).Any(cell=>cell.InBounds(map)&&
                    cell.GetThingList(map).Any(t=>t.def.defName==name||k==K.SupportCQC1&&t.GetType().Name=="Building_FullPlantedFlag")),"physical cargo "+name);
            }else if((int)k==40){
                Require(c.emissionCursor==1&&(c.result=="rail_ground"||c.result=="rail_hit"),"rail slug "+c.result);
            }else{
                Require(c.result=="effect_finished"&&c.emissionCursor>0,"native emissions "+k);
                if(OrbitalBarrages.IsBarrage(k)){
                    var shots=c.barrage.shots;
                    Require(c.emissionCursor==shots.Count&&shots.Count==((int)k==52?30:18)&&
                        shots.Any(s=>s.state==OrbitalBarrageShotState.Impacted)&&shots.All(s=>s.state!=OrbitalBarrageShotState.Missing),"barrage impacts "+k);
                }else if(EagleAirstrikes.IsAirstrike(k)){
                    var shots=c.airstrike.shots;
                    Require(c.emissionCursor==shots.Count&&shots.Any(s=>s.state==EagleAirstrikeShotState.Impacted||s.state.ToString()=="Dispersed")&&
                        shots.All(s=>s.state!=EagleAirstrikeShotState.Missing),"Eagle impacts "+k);
                }else if(k==K.Bomb500)Require(c.emissionCursor==1&&c.bomb500.phase==Eagle500Phase.Detonated,"500 kg detonation");
                else if((int)k==44)Require(c.emissionCursor==4,"airburst carriers");
            }
        }

        static IEnumerable<int> ShipFleetOrder(ContractRecord ticket){
            var reg=SDService.Registry;var p=ticket.owner;
            var occupied=map.listerThings.AllThings.Where(t=>t is Pawn&&t.Faction==Faction.OfPlayer||t is Building&&t.Faction==Faction.OfPlayer)
                .Select(t=>t.Position).Distinct().ToList();
            var mark=new[]{new IntVec3(52,0,52),new IntVec3(map.Size.x-53,0,52),new IntVec3(52,0,map.Size.z-53),new IntVec3(map.Size.x-53,0,map.Size.z-53)}
                .OrderByDescending(c=>occupied.Min(x=>x.DistanceToSquared(c))).First();
            Require(p.Position.DistanceTo(mark)>90&&occupied.All(x=>x.DistanceTo(mark)>68),"isolated fleet target "+mark);
            Require(reg.TryReserve(p,ticket,K.AbsoluteDemocracy,out var why),"fleet reserve "+why);
            Require(reg.CommitRelease(p,ticket,K.AbsoluteDemocracy,mark,SDCommands.Heading(p,mark),out var root,out why),"fleet order "+why);
            var children=reg.calls.Where(c=>c.fleetOrderId==root.id&&c.id!=root.id).ToArray();
            Require(root.phase==CallPhase.Beacon&&ticket.state==ContractState.Directing&&children.Select(c=>c.orbitSlot).Distinct().Count()==4,"four-ship order");
            Focus(mark,35);
            foreach(var f in Step(2400,()=>Tick>=root.startTick+650,8))yield return 0;
            foreach(var f in Shot("fleet-active"))yield return 0;
            foreach(var f in Step(4400,()=>root.phase==CallPhase.Complete&&children.All(c=>c.phase==CallPhase.Complete||c.phase==CallPhase.Cancelled),8))yield return 0;
            LogLine($"Fleet {root.id} result={root.result} aims={children.Length} completed={children.Count(c=>c.phase==CallPhase.Complete)} emissions={children.Sum(c=>c.emissionCursor)}");
            Require(root.result=="fleet_completed"&&ticket.state==ContractState.Terminated&&Fleet().Count==0&&
                children.Where(c=>c.emissionCursor>0).Select(c=>c.orbitSlot).Distinct().Count()==4&&
                children.Any(c=>c.kind==K.Bomb500&&c.bomb500.phase==Eagle500Phase.Detonated),"fleet execution");
            foreach(var f in Shot("fleet-finished"))yield return 0;
        }

        // A separate negative control in a throwaway colony. Invalidate one
        // outer cell while entering the code, then during physical approach.
        // This checks refusal, holding and recovery without adjusting SD state.
        static IEnumerable<int> BlockPickup(Pawn p,ContractRecord hire,IntVec3 target,CallRecord incoming){
            var cell=target+new IntVec3(4,0,0);
            var original=cell.GetTerrain(map);
            object plane=null;
            if(incoming!=null){
                foreach(var f in Step(800,()=>incoming.phase==CallPhase.Effect,4))yield return 0;
                plane=map.listerThings.AllThings.Single(t=>t.GetType().Name=="Thing_ConceptPelican");
            }
            try{
                map.terrainGrid.SetTerrain(cell,DefDatabase<TerrainDef>.GetNamed("WaterShallow"));
                if(incoming==null){
                    Require(!TransportSupport.ValidateLanding(map,target,out var why)&&!string.IsNullOrEmpty(why),"blocked pad accepted");
                    foreach(var f in Step(800,()=>SDSequencer.Inspect(p).Count==0,4))yield return 0;
                    Require(SDSequencer.Inspect(p).Count==0&&!hire.reservation&&
                        !SDService.Registry.calls.Any(c=>c.contractId==hire.id&&c.kind==K.Pelican),"invalid pickup spent a call");
                    LogLine($"Controlled refusal before release at {cell}. {why}");
                }else{
                    var phase=AccessTools.Property(plane.GetType(),"Phase");
                    foreach(var f in Step(540,()=>phase.GetValue(plane).ToString()=="RecoveryHold",4))yield return 0;
                    string why=(string)AccessTools.Property(plane.GetType(),"LastReason").GetValue(plane);
                    Require(phase.GetValue(plane).ToString()=="RecoveryHold"&&!string.IsNullOrEmpty(why)&&
                        incoming.phase==CallPhase.Effect&&!TransportSupport.Complete(incoming),"expected physical holding state "+why);
                    LogLine($"Controlled hold after release at {cell}. {why}");
                    foreach(var f in Shot("ship-hold"))yield return 0;
                }
            }finally{map.terrainGrid.SetTerrain(cell,original);}
            if(incoming==null){
                Require(SDSequencer.TryEnqueue(p,hire,K.Pelican,target,out var why),"clear pad retry "+why);
            }else{
                var args=new object[]{target,null};
                Require((bool)AccessTools.Method(plane.GetType(),"TryRetarget").Invoke(plane,args),"physical retry "+args[1]);
            }
        }

        static IEnumerable<int> ShipGroup(){
            manual=true;
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            CloseRangeLog();
            int group=int.Parse(mode.Substring("shipgroup".Length));
            var kinds=ShipLoadout(group);
            var reg=SDService.Registry;
            Require(Fleet().Count==0&&kinds.All(k=>Enum.IsDefined(typeof(K),k)&&SDService.CatalogueKinds.Contains(k)),"fresh range and eligible ship group "+group);
            foreach(var f in Step(12))yield return 0;
            foreach(var f in BuyFactoryContract(kinds))yield return 0;
            var hire=reg.contracts.Single(h=>h.loadout!=null&&h.loadout.SequenceEqual(kinds)&&h.state==ContractState.Queued);
            if(group==9){
                foreach(var f in ShipFleetOrder(hire))yield return 0;
                yield break;
            }
            var p=hire.owner;
            var used=new List<IntVec3>();
            var activation=ShipLane(p,K.Activate,used);
            foreach(var f in ShipWalk(p,activation.origin))yield return 0;
            var signal=FactoryRelease(hire,K.Activate,activation.target);
            foreach(var f in Step(1800,()=>hire.state==ContractState.Operational))yield return 0;
            Require(reg.Active(p)==hire&&signal.phase==CallPhase.Complete,"ship on station");
            if(group==15){
                // The current store always sells per-weapon support. Construct
                // the retired combined allowance with SD's own manifest helper.
                // This is a compatibility fixture, not a current store option.
                Require(hire.perWeaponResupply&&EquipmentCatalogue.HasResupply(K.SupportMG43),"legacy CE fixture");
                hire.equipmentResupply=EquipmentCatalogue.CreateResupplyManifest(hire.equipmentManifests);
                Require(hire.equipmentResupply!=null,"missing paid ammunition manifest");
                hire.perWeaponResupply=false;
                LogLine("Constructed legacy CE allowance from this hire's actual paid MG-43 manifest.");
            }
            var orders=group is 14 or 16?new[]{K.Pelican}:EquipmentCatalogue.CommandKinds(hire).ToArray();
            if(group==15)Require(orders.SequenceEqual(new[]{K.SupportMG43,K.Resupply}),"legacy order list");
            else if(group!=14&&group!=16)Require(orders.Where(k=>!EquipmentCatalogue.IsResupply(k)).SequenceEqual(kinds)&&
                kinds.Where(EquipmentCatalogue.HasResupply).Select(EquipmentCatalogue.ResupplyForWeapon).SequenceEqual(orders.Where(EquipmentCatalogue.IsResupply)),"paid commands");
            // Avoid deploying a shield, a sentry or a minefield into a later attack.
            foreach(var k in orders.OrderBy(k=>SentrySupport.IsSentry(k)||(int)k==47?1:0)){
                var lane=ShipLane(p,k,used);
                foreach(var f in ShipWalk(p,lane.origin))yield return 0;
                Require(reg.Available(p,hire,k,out var why),"ready "+k+" "+why);
                LogLine($"{Tick} queue {k} from {p.Position} to {lane.target}");
                Require(SDSequencer.TryEnqueue(p,hire,k,lane.target,out why),"queue "+k+" "+why);
                if(group==16)foreach(var f in BlockPickup(p,hire,lane.target,null))yield return 0;
                CallRecord Released()=>reg.calls.SingleOrDefault(c=>c.contractId==hire.id&&c.kind==k);
                foreach(var f in Step(1600,()=>Released()!=null,8))yield return 0;
                var call=Released();
                if(call==null||call.phase!=CallPhase.Flight||call.requested!=lane.target){
                    bool valid=SDCommands.ValidateTarget(p,k,lane.target,SDCommands.Heading(p,lane.target),out var reason);
                    LogLine($"{Tick} {k} phase={call?.phase} result={call?.result} actual={call?.requested} queued={SDSequencer.Inspect(p).Count} job={p.CurJobDef} valid={valid} reason={reason}");
                }
                Require(call!=null&&call.phase==CallPhase.Flight&&call.requested==lane.target,"signal "+k);
                ShipDebit(hire,call);
                LogLine($"Group {group} hire={hire.id} {k} call={call.id} released={call.committedTick} from={lane.origin} to={lane.target}");
                used.Add(lane.target);
                Focus(lane.target,OrbitalBarrages.IsBarrage(k)?32f:12f);
                if(group==16)foreach(var f in BlockPickup(p,hire,lane.target,call))yield return 0;
                if(lane.retreat!=lane.origin)foreach(var f in ShipWalk(p,lane.retreat))yield return 0;
                foreach(var f in Step(4600,()=>call.phase is CallPhase.Complete or CallPhase.Cancelled,12))yield return 0;
                if((int)k is >=59 and <=62)foreach(var f in Step(220))yield return 0;
                LogLine($"Group {group} {k} phase={call.phase} result={call.result} landed={call.landedTick} start={call.startTick} end={call.endTick} emissions={call.emissionCursor} contact={call.presentationFirstContactTick}");
                if(k==K.Pelican)foreach(var t in map.listerThings.AllThings.Where(t=>t.GetType().Name=="Thing_ConceptPelican"))
                    LogLine($"{Tick} pickup {t.Position} {t.GetInspectString()}");
                ShipOutcome(hire,call);
                foreach(var f in Shot("ship-"+k))yield return 0;
            }
            Require(SDSequencer.Inspect(p).Count==0&&Fleet().Count==0,"ship queue drained without vehicles");
            LogLine($"Ship group {group} paid={hire.paidValue} calls={orders.Length} vehicles=0");
        }
    }
}
