using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Vehicles;
using Verse;

namespace RetrofitProof {
    internal static partial class Program {
        static readonly string[] GuardName={"None","Bolted","Welded"};
        static readonly int[] GuardKg={0,120,200},GuardCost={0,584,1196};
        static readonly int[] GuardHealth={1080,240,480,480,330,330};

        static void ObservePlateReservations(Harmony h){
            h.Patch(AccessTools.Method(typeof(VehicleTargetReservation),nameof(VehicleTargetReservation.VerifyAndValidateClaimants)),
                prefix:new HarmonyMethod(typeof(Program),nameof(InspectClaim)){priority=Priority.First});
        }
        static void InspectClaim(VehicleTargetReservation __instance,Dictionary<Pawn,LocalTargetInfo> ___claimants){
            if(__instance.Vehicle?.def?.defName!="SEAF_EXO45_Patriot")return;
            foreach(var pawn in ___claimants.Keys){
                if(!pawn.Spawned||pawn.Dead||pawn.CurJob!=null)continue;
                LogLine($"Stale claim on {__instance.Vehicle.ThingID} for {__instance.JobDef?.defName} pawn={pawn.ThingID} alive and spawned without a current job at tick {Tick}");
            }
        }

        static void CheckPlates(VehiclePawn suit,int tier,bool steel=false,bool chem=false,bool intact=true){
            var tree=suit.CompUpgradeTree;
            var tank=Tank(suit);
            Require(Get(tank,"plates").ToString()==GuardName[tier]&&(bool)Get(tank,"steel")==steel,"vehicle-local kit");
            Require(tree.NodeUnlocked(Node(suit,11))==(tier==1)&&tree.NodeUnlocked(Node(suit,12))==(tier==2)&&
                !tree.NodeUnlocked(Node(suit,13)),"one canonical node");
            float factor=(steel?.8f:1f)+tier*.2f;
            for(int i=0;i<6;i++){
                Equal(Sharp(suit,i),factor*(backend=="CE"?(i<2?25f:12f):(i<2?1.25f:.75f)),"sharp part "+i);
                Equal(Blunt(suit,i),factor*(backend=="CE"?24f:.45f),"blunt part "+i);
                var part=suit.statHandler.components[i];
                Equal(part.ArmorRating(DefDatabase<DamageArmorCategoryDef>.GetNamed("Heat"),out _),.6f,"heat "+i);
                Equal(part.props.health,GuardHealth[i],"max HP "+i);
                if(intact)Equal(part.Health,GuardHealth[i],"current HP "+i);
            }
            Equal(Mass(suit),2200+(steel?440:0)+GuardKg[tier],"mass");
            Equal(Repair(suit),steel?12:0,"repair");
            if(intact){
                Equal(Speed(suit),chem?2.96f:3.7f,"top speed");
                int price=1800+(steel?857:0)+(chem?1159:0)+GuardCost[tier];
                Equal(suit.MarketValue,price,"market value");
                Equal(suit.GetStatValue(StatDefOf.MarketValue,true,300),price,"cached value");
                var detail=StatDefOf.MarketValue.Worker.GetExplanationFull(StatRequest.For(suit),ToStringNumberSense.Absolute,price);
                for(int i=1;i<=2;i++){
                    string row=Node(suit,i+10).label+"  "+((float)GuardCost[i]).ToStringMoneyOffset();
                    Require(detail.Split(new[]{row},StringSplitOptions.None).Length-1==(tier==i?1:0),"value explanation "+i);
                }
            }
            LogLine($"Plate {suit.ThingID} {GuardName[tier]} steel={steel} chem={chem} kg={Mass(suit)} sharp={Sharp(suit)}/{Sharp(suit,2)} blunt={Blunt(suit)} value={suit.MarketValue}");
        }
        static (float mass,float speed,float reverse,float accel) GuardPhysics(VehiclePawn suit){
            var engine=AccessTools.TypeByName("CH4AcKO3.VehicleTurretStabilizer.VehiclePhysicsEngine");
            var p=AccessTools.Method(engine,"GetCachedProfile").Invoke(null,new object[]{suit});
            float N(string name)=>(float)Get(p,name);
            var result=(N("EffectiveMassKg"),N("MaxSpeed"),N("MaxReverseSpeed"),N("MaxAccel"));
            LogLine("VP "+suit.ThingID+" kg, speed, reverse, acceleration "+result);
            return result;
        }
        static IEnumerable<int> PlateChecks(){
            manual=true;
            if(mode=="platesclaim"){
                foreach(var f in InterruptedConstructor())yield return f;
                yield break;
            }
#if SD_CE
            if(mode=="platesrounds"){
                foreach(var f in CalibratePlates())yield return f;
                yield break;
            }
#endif
            if(mode=="platesjob"||mode=="platesresume"||mode=="platesdone"){
                foreach(var f in PlateLabor())yield return f;
                yield break;
            }
            bool fresh=seed=="fresh";
            if(fresh){
                Require(Fleet().Count==0,"clean armor matrix");
                // Both orders, on different vehicles sharing the same definitions.
                for(int i=0;i<6;i++){
                    var suit=Add();
                    int tier=i%3;
                    CheckPlates(suit,0);
                    if(i==4)Unlock(suit,0);
                    if(tier>0)Unlock(suit,tier+10);
                    if(i==3||i==5)Unlock(suit,0);
                    CheckPlates(suit,tier,i>=3);
                }
            }
            var fleet=Fleet();
            Require(fleet.Count==6,"matrix size");
            foreach(var f in Step(120))yield return f;
            var basis=GuardPhysics(fleet[0]);
            Equal(basis.accel,7.5f,"stock acceleration");
            for(int i=0;i<6;i++){
                int tier=i%3;bool steel=i>=3;
                var suit=fleet[i];
                CheckPlates(suit,tier,steel);
                var profile=GuardPhysics(suit);
                Equal(profile.mass-basis.mass,GuardKg[tier]+(steel?440:0),"VP mass");
                Equal(profile.speed,basis.speed,"VP full speed");
                Equal(profile.reverse,basis.reverse,"VP reverse");
                Equal(profile.accel,7.5f*(1f-tier*.05f),"VP acceleration");
            }
            if(fresh){
                Save();
                yield break;
            }
            foreach(int i in new[]{1,2,4,5}){
                var suit=fleet[i];int tier=i%3;
                Unlock(suit,1);Tank(suit).Refuel(600);
                foreach(var f in Step(22))yield return f;
                CheckPlates(suit,tier,i>=3,true);
                var chem=GuardPhysics(suit);
                Equal(chem.speed/basis.speed,.8f,"chemfuel speed");
                Equal(chem.accel,6f*(1-tier*.05f),"chemfuel acceleration");
                Uninstall(suit,1);
                if(i>=3){
                    Uninstall(suit,0);CheckPlates(suit,tier);
                    Unlock(suit,0);CheckPlates(suit,tier,true);
                }
                suit.statHandler.components[0].SetHealth(454);
                suit.statHandler.components[2].SetHealth(0);
                suit.statHandler.components[4].SetHealth(51);
                var prior=suit.statHandler.components.Select(p=>p.Health).ToArray();
                foreach(var f in Wait(4))yield return f;
                Uninstall(suit,tier+10);CheckPlates(suit,0,i>=3,false,false);
                Unlock(suit,tier+10);CheckPlates(suit,tier,i>=3,false,false);
                Require(prior.SequenceEqual(suit.statHandler.components.Select(p=>p.Health)),"armor changed current HP");
            }
            CheckPlates(fleet[0],0);
            LogLine("All six profiles survived load, chemfuel and damaged re-fit checks.");
        }

        // Exercise VF's reservation verifier in the interval after a job
        // ends and before RimWorld gives the worker a new job. Keep a second,
        // active constructor in the same reservation for the isolation check.
        static IEnumerable<int> InterruptedConstructor(){
            var suit=Add();
            foreach(var f in Step(96))yield return 0;
            Shift(suit);
            var node=Node(suit,11);
            SupplyBill(suit,node);
            suit.CompUpgradeTree.StartUnlock(node);
            var workers=Constructors();
            Pawn Active()=>workers.FirstOrDefault(p=>!p.Drafted&&p.CurJobDef==JobDefOf_Vehicles.UpgradeVehicle&&
                p.CurJob.targetA.Thing==suit);
            foreach(var f in Step(12000,()=>Active()!=null,60))yield return 0;
            var working=Active();
            Require(working!=null,"expected an active constructor");
            var job=working.CurJob;
            var others=workers.Where(p=>p!=working&&p.Spawned&&!p.Dead&&!p.Downed).Take(2).ToArray();
            Require(others.Length==2,"interruption fixture");
            var claims=new VehicleTargetReservation(suit,job,3);
            Require(claims.AddClaimant(working,job.targetB),"keep active claimant");
            foreach(var p in others){
                p.jobs.StopAll();
                Require(p.CurJob==null&&claims.AddClaimant(p,p.Position),"between jobs");
            }
            Require(claims.TotalClaimants==3,"three distinct claims");
            claims.VerifyAndValidateClaimants();
            Require(claims.TotalClaimants==1&&claims.ReservedBy(working,job.targetB)&&working.CurJob==job,
                "valid worker must stay on the job");
            claims.VerifyAndValidateClaimants();
            Require(claims.TotalClaimants==1,"stable reservation");
            foreach(var f in Step(18000,()=>!suit.CompUpgradeTree.Upgrading,80))yield return 0;
            Require(suit.CompUpgradeTree.NodeUnlocked(node),"order after interrupted workers");
            CheckPlates(suit,1);
            LogLine("Removed two idle claims, kept the active constructor and completed the order.");
        }

#if SD_CE
        // Separate measurement from the enemy fights. Use the installed CE
        // projectile def at its nominal values, on a specified fresh section.
        // This intentionally bypasses aim, range and equipment modifiers.
        static IEnumerable<int> CalibratePlates(){
            // A local grid coordinate can still route through adjacent cells.
            // Start directly at CE's component resolver to keep the part fixed.
            var hitPart=AccessTools.Method(AccessTools.TypeByName(
                "CombatExtended.Compatibility.VehiclesCompat.VehicleArmorPatch"),"HitComponent");
            Require(hitPart!=null,"CE component resolver");
            using var rows=new StreamWriter(Path.Combine(root,"panels.csv"));
            rows.WriteLine("kit,part,projectile,damage,penetration,armor,loss");
            foreach(var kit in battleKits){
                v=Add();
                BattleUpgrade(kit);
                foreach(var f in Step(18))yield return f;
                var parts=v.statHandler.components;
                foreach(string round in new[]{"556x45mmNATO_FMJ","762x51mmNATO_FMJ","50BMG_FMJ","50BMG_AP","50BMG_Sabot","12x64mmCharged"}){
                    var def=Def("Bullet_"+round);
                    var props=(CombatExtended.ProjectilePropertiesCE)def.projectile;
                    float damage=props.GetDamageAmount(1f,null),ap=props.armorPenetrationSharp;
                    for(int j=0;j<parts.Count;j++){
                        var part=parts[j];
                        Require(part.props.key==battleParts[j],"part order");
                        var hit=new DamageInfo(DamageDefOf.Bullet,damage,ap,-1f,null,null,def);
                        hitPart.Invoke(null,new object[]{part,hit,null});
                        float loss=part.MaxHealth-part.Health;
                        Require(v.Spawned&&loss>=0&&parts.All(p=>p==part||p.Health==p.MaxHealth),
                            "wrong part for "+round+" "+battleParts[j]+" hp "+string.Join("/",parts.Select(p=>p.Health)));
                        float rating=Sharp(v,j);
                        if(ap<=rating*.4f)Equal(loss,0,"low penetration wear");
                        if(ap>rating*.4f)Require(loss>0,"expected wear or penetration "+kit+" "+battleParts[j]+" "+round);
                        rows.WriteLine($"{kit},{battleParts[j]},{round},{Num(damage)},{Num(ap)},{Num(rating)},{Num(loss)}");
                        if(round.StartsWith("50BMG")&&(j==0||j==2))LogLine($"{kit} {battleParts[j]} {round} loss {Num(loss)}");
                        part.SetHealth(part.MaxHealth);
                    }
                }
            }
        }
#endif
        static void SupplyBill(VehiclePawn suit,UpgradeNode order){
            var p=Constructors().OrderBy(x=>x.Position.DistanceTo(suit.Position)).First();
            foreach(var ingredient in order.ingredients){
                int count=ingredient.count;
                while(count>0){
                    int stack=Math.Min(count,ingredient.thingDef.stackLimit);
                    Supply(p,ingredient.thingDef,stack);count-=stack;
                }
            }
        }
        static IEnumerable<int> PlateLabor(){
            var suit=seed=="fresh"?Add():Fleet().Single();
            var tree=suit.CompUpgradeTree;
            var bolts=Node(suit,11);var weld=Node(suit,12);var convert=Node(suit,13);
            FrameWorkshop(suit);
            var items=weld.ingredients.Select(m=>m.thingDef).ToArray();
            int[] Supplies()=>items.Select(Total).ToArray();
            void Balance(int[] previous,int[] spent){
                var after=Supplies();
                var delta=previous.Zip(after,(a,b)=>a-b).ToArray();
                LogLine("Net cost "+string.Join("/",delta));
                Require(delta.SequenceEqual(spent),"hauling or unexpected refund");
            }
            Require(items.Select(t=>t.defName).SequenceEqual(new[]{"Steel","ComponentIndustrial","Plasteel"}),"bill order");
            Require(bolts.work==3000&&weld.work==6000&&convert.work==3000,"work costs");
            Require(convert.hidden&&!bolts.hidden&&!weld.hidden,"menu nodes");
            if(mode=="platesjob"){
                foreach(var f in Step(96))yield return f;
                Shift(suit);
                CheckPlates(suit,0);
                SupplyBill(suit,weld);
                var start=Supplies();
                foreach(var f in OpenHangar(suit))yield return f;
                foreach(var f in Tap("Group.Armor"))yield return f;
                Require(controls.ContainsKey("StockArmor")&&controls.ContainsKey(bolts.key)&&
                    controls.ContainsKey(weld.key)&&!controls.ContainsKey(convert.key),"armor options");
                foreach(var f in Tap(weld.key))yield return f;
                foreach(var f in Shot("direct"))yield return f;
                foreach(var f in Tap("Action"))yield return f;
                Require(tree.NodeUnlocking==weld,"direct order");
                foreach(var f in Tap("Action"))yield return f;
                Require(!tree.Upgrading,"cancel direct");
                foreach(var f in Tap(bolts.key))yield return f;
                foreach(var f in Shot("bolts"))yield return f;
                foreach(var f in Tap("Action"))yield return f;
                foreach(var f in Labor(suit,11))yield return f;
                CheckPlates(suit,1);
                Balance(start,new[]{240,4,0});
                foreach(var f in Shot("bolted"))yield return f;
                foreach(var f in Tap(weld.key))yield return f;
                foreach(var f in Shot("convert"))yield return f;
                foreach(var f in Tap("Action"))yield return f;
                Require(tree.NodeUnlocking==convert&&tree.NodeUnlocked(bolts),"delta order");
                foreach(var f in Step(4500,()=>convert.ingredients.Any(m=>convert.MatchedItemCount(suit,m.thingDef)>0)))yield return f;
                Require(convert.ingredients.Any(m=>convert.MatchedItemCount(suit,m.thingDef)>0),"real delivery before cancel");
                foreach(var f in Tap("Part.Roof"))yield return f;
                foreach(var f in Tap("Job"))yield return f;
                Require((UpgradeNode)Get(Get(screen,"chosen"),"node")==weld,"pending conversion resolves to welded");
                foreach(var f in Tap("Action"))yield return f;
                foreach(var f in Step(120))yield return f;
                Require(!tree.Upgrading,"cancel conversion");
                CheckPlates(suit,1);
                Balance(start,new[]{240,4,0});
                foreach(var f in Tap("Action"))yield return f;
                foreach(var f in Labor(suit,13,false,"welding"))yield return f;
                CheckPlates(suit,1);
                yield break;
            }
            if(mode=="platesresume"){
                Require(tree.Upgrading&&tree.NodeUnlocking==convert&&tree.upgrade.WorkLeft<.8f*convert.work&&
                    tree.StoredCostSatisfied&&!tree.NodeUnlocked(weld),"paid conversion lost on reload");
                CheckPlates(suit,1);
                var stored=Supplies();
                foreach(var f in OpenHangar(suit))yield return f;
                Require((UpgradeNode)Get(Get(screen,"chosen"),"node")==weld,"resume selected conversion");
                foreach(var f in Labor(suit,13))yield return f;
                CheckPlates(suit,2);
                Balance(stored,new[]{0,0,0});
                foreach(var f in Shot("welded"))yield return f;
                foreach(var f in Tap(bolts.key))yield return f;
                Require(!controls.ContainsKey("Action"),"cannot stack bolted on welded");
                foreach(var f in Tap("StockArmor"))yield return f;
                foreach(var f in Tap("Action"))yield return f;
                var dialog=Find.WindowStack.Windows.OfType<Dialog_MessageBox>().Single();
                Require(Get(dialog,"text").ToString().Contains(weld.label),"removal names the actual kit");
                dialog.Close(false);
                Require(!tree.Upgrading&&tree.NodeUnlocked(weld),"dismissed removal");
                Save();
                yield break;
            }
            CheckPlates(suit,2);
            Require(!tree.Upgrading,"installed after second reload");
            foreach(var f in OpenHangar(suit))yield return f;
            foreach(var f in Tap("Group.Armor"))yield return f;
            int[] before=Supplies();
            foreach(var f in Tap("StockArmor"))yield return f;
            foreach(var f in Tap("Action"))yield return f;
            var confirm=Find.WindowStack.Windows.OfType<Dialog_MessageBox>().Single();
            ((Action)Get(confirm,"buttonAAction"))();confirm.Close(false);
            foreach(var f in Labor(suit,12,true))yield return f;
            CheckPlates(suit,0);
            var refund=Supplies().Zip(before,(a,b)=>a-b).ToArray();
            LogLine("Full welded refund "+string.Join("/",refund));
            Require(refund[0]>0&&refund[0]<400&&refund[2]>0&&refund[2]<20,"VF removal refund");
            SupplyBill(suit,weld);
            before=Supplies();
            foreach(var f in Tap(weld.key))yield return f;
            foreach(var f in Tap("Action"))yield return f;
            foreach(var f in Labor(suit,12))yield return f;
            CheckPlates(suit,2);
            Balance(before,new[]{400,8,20});
            foreach(var f in Shot("direct-welded"))yield return f;
        }
    }
}
