using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Vehicles;
using Verse;

namespace Patriot {
    // VehicleDef adds Customize before ThingDef resolves its comps. Keep VF's
    // real upgrade component and swap only the inspect tab on this def.
    public sealed class ArmoryProperties:CompProperties_UpgradeTree {
        public override void ResolveReferences(ThingDef parentDef){
            base.ResolveReferences(parentDef);
            if(parentDef.defName!="SEAF_EXO45_Patriot")return;
            var stock=typeof(ITab_Vehicle_Upgrades);
            var custom=typeof(PatriotUpgrades);
            var types=parentDef.inspectorTabs;
            var tabs=parentDef.inspectorTabsResolved;
            if(types==null||tabs==null||!types.Contains(stock))return;
            var instance=InspectTabManager.GetSharedInstance(custom);
            int pos=types.FindIndex(t=>t==stock||t==custom);
            int real=tabs.FindIndex(t=>t?.GetType()==stock||t?.GetType()==custom);
            types.RemoveAll(t=>t==stock||t==custom);
            tabs.RemoveAll(t=>t?.GetType()==stock||t?.GetType()==custom);
            types.Insert(pos,custom);
            tabs.Insert(real<0?tabs.Count:real,instance);
        }
    }

    // UI metadata only. The node key, costs, work, prerequisites and
    // replacement rules remain native VF data, including in existing saves.
    public enum ExoSlot:byte { None,Core,LeftArm,RightArm,Roof,Legs,Armor }
    public sealed class ExoNode:UpgradeNode {
        public ExoSlot slot;
        public string caption;
        public int order;
        // The old steel and fasteners stay in the new kit. VF normally drops
        // a partial refund on replacement. Never edit the shared node.
        internal ExoNode ReuseMaterials(){
            var spent=(ExoNode)MemberwiseClone();
            spent.ingredients=new List<ThingDefCountClass>();
            return spent;
        }
    }

    // The hidden job is saved and hauled at the incremental cost. At
    // completion only, promote it to the same installed node as a direct fit.
    // That keeps stats, salvage and subsequent removal on the full bill.
    [HarmonyPatch(typeof(CompUpgradeTree),nameof(CompUpgradeTree.FinishUnlock))]
    static class PlateConversion {
        internal const string Bolted="SEAF_Bolted",Welded="SEAF_Welded",Order="SEAF_WeldBolted";
        static bool Prefix(CompUpgradeTree __instance,ref UpgradeNode __0){
            if(__0 is not ExoNode {key:Order}||!SealedTank.Orbital(__instance.Vehicle))return true;
            var tree=__instance;
            var def=tree.Props.def;
            if(tree.NodeUnlocking!=__0||tree.upgrade.Removal||!tree.StoredCostSatisfied||
                def.GetNode(Bolted) is not ExoNode source||!tree.NodeUnlocked(source)||
                def.GetNode(Welded) is not ExoNode target||tree.NodeUnlocked(target)||
                !tree.PrerequisitesMet(target)||tree.Disabled(target))return false;
            tree.ResetUnlock(source.ReuseMaterials());
            __0=target;
            return true;
        }
    }

    // VF checks claims every 120 ticks. A constructor can finish one job
    // and have no replacement yet. Release only those stale Patriot upgrade
    // claims before VF looks at CurJob.def and targetA. Keep its other checks.
    [HarmonyPatch(typeof(VehicleTargetReservation),nameof(VehicleTargetReservation.VerifyAndValidateClaimants))]
    static class UpgradeWorkerClaims {
        static void Prefix(VehicleTargetReservation __instance,Dictionary<Pawn,LocalTargetInfo> ___claimants){
            if(__instance.JobDef!=JobDefOf_Vehicles.UpgradeVehicle||!SealedTank.Orbital(__instance.Vehicle))return;
            List<Pawn> ended=null;
            foreach(var p in ___claimants.Keys)
                if(p.Spawned&&!p.Dead&&p.CurJob==null)(ended??=new List<Pawn>()).Add(p);
            if(ended==null)return;
            foreach(var p in ended)__instance.ReleaseReservationBy(p);
        }
    }

    internal sealed class Fitting {
        internal readonly ExoSlot slot;
        internal readonly UpgradeNode node;
        internal readonly string caption,title,description;
        internal readonly int order;
        internal ArmWeapon stockWeapon;
        internal bool Factory=>node==null;
        internal string Id=>node?.key??"Stock"+slot;
        internal Fitting(UpgradeNode n){
            var info=n as ExoNode;
            node=n;
            slot=info?.slot??ExoSlot.Core;
            caption=info?.caption??n.label;
            order=info?.order??100;
            title=n.label;
            // Retrofit.Init appends a value row for the stock tree. Preserve
            // any other lines and calculate our own row from live prices.
            string text=n.description??"";
            int valueRow=text.LastIndexOf("\n"+StatDefOf.MarketValue.LabelCap+"  ",StringComparison.Ordinal);
            description=valueRow<0?text:text.Substring(0,valueRow);
        }
        internal Fitting(ExoSlot slot,int order,string caption,string title,string description){
            this.slot=slot;this.order=order;this.caption=caption;
            this.title=title;this.description=description;
        }
        internal static bool Single(ExoSlot s)=>s is ExoSlot.LeftArm or ExoSlot.RightArm or ExoSlot.Roof or ExoSlot.Armor;
        internal static ExoSlot Region(ExoSlot s)=>s==ExoSlot.Armor?ExoSlot.Core:s;
    }

    // One menu for the shared tab. No installed state is stored here.
    internal sealed class Fittings {
        internal readonly UpgradeTreeDef tree;
        readonly Dictionary<ExoSlot,List<Fitting>> slots=new();
        internal readonly int factoryId;
        static Fitting Stock(int id,int side){
            var slot=side==0?ExoSlot.RightArm:ExoSlot.LeftArm;
            var arm=Exosuits.Arm(id,side);
            var (order,caption,guide)=arm switch{
                ArmWeapon.Gun=>(10,"Gatling","Hold the right button to fire. The factory belt carries 1,000 rounds."),
                ArmWeapon.Rockets=>(20,"Missiles","Left click fires one of 14 rockets."),
                ArmWeapon.Autocannon=>(30,"Twin AC","Alternating barrels feed from 100 shells per arm. Hold the trigger for repeated fire."),
                ArmWeapon.Lumberer=>(5,"Cannon","The factory gun carries 25 anti-tank shells. Each shot braces the suit."),
                ArmWeapon.Torch=>(5,"Flamer","Hold to project a stream of burning fuel. The separate 500-unit tank can ignite allies and terrain."),
                ArmWeapon.Flak=>(5,"Flak","Six shots with 64 in reserve. The pilot reloads one shell at a time when empty."),
                ArmWeapon.Shield=>(5,"Shield","Guards the front while piloted. Left click to bash with the shield."),
                _=>throw new ArgumentOutOfRangeException()
            };
            var title=(side==0?"Right ":"Left ")+Scene.WeaponName(arm);
            return new Fitting(slot,order,caption,title,arm==ArmWeapon.Shield?guide:guide+" Restoring the original arm preserves its remaining ammunition."){stockWeapon=arm};
        }
        internal Fittings(UpgradeTreeDef def,int factoryId=45){
            this.factoryId=factoryId;
            tree=def;
            foreach(ExoSlot s in Enum.GetValues<ExoSlot>())slots[s]=new List<Fitting>();
            Add(Stock(factoryId,1));
            Add(Stock(factoryId,0));
            Add(new Fitting(ExoSlot.Roof,0,"None","No auxiliary weapon",
                "Leave the roof station empty. The stratagem launcher works independently of the auxiliary mount."));
            Add(new Fitting(ExoSlot.Armor,0,"None","No extra plates",
                "Keep the current hull material and remove any extra armor from the chassis, shoulders and legs. Removing plates leaves existing damage in place."));
            foreach(var n in def.nodes){
                if(n.hidden)continue;
                // Restoring the original weapon removes the installed node.
                // Never offer it a second time as a paid conversion.
                if(factoryId==45&&n.key is "SEAF_RightGatling" or "SEAF_LeftMissiles")continue;
                if(factoryId==49&&n.key is "SEAF_LeftAutocannon" or "SEAF_RightAutocannon")continue;
                Add(new Fitting(n));
            }
            foreach(var options in slots.Values)options.Sort((a,b)=>a.order.CompareTo(b.order));
        }
        void Add(Fitting option)=>slots[option.slot].Add(option);
        internal List<Fitting> For(ExoSlot s)=>slots[s];
        internal Fitting Find(UpgradeNode n){
            if(n==null)return null;
            if(n.key==PlateConversion.Order)n=tree.GetNode(PlateConversion.Welded);
            foreach(var list in slots.Values)foreach(var item in list)if(item.node==n)return item;
            return null;
        }
        internal Fitting Equipped(CompUpgradeTree comp,ExoSlot slot){
            Fitting stock=null;
            foreach(var f in slots[slot]){
                if(f.Factory)stock=f;
                else if(comp.NodeUnlocked(f.node))return f;
            }
            return stock;
        }
        internal Fitting Pending(CompUpgradeTree comp){
            var option=Find(comp.NodeUnlocking);
            if(option!=null&&comp.upgrade.Removal&&Fitting.Single(option.slot))
                foreach(var f in slots[option.slot])if(f.Factory)return f;
            return option;
        }
        internal bool Installed(CompUpgradeTree comp,Fitting f)=>
            f.Factory?Equipped(comp,f.slot)==f:comp.NodeUnlocked(f.node);

        internal UpgradeNode Bill(Fitting selected,Fitting current){
            if(selected.Factory)return current?.node;
            if(selected.node.key==PlateConversion.Welded&&current?.node?.key==PlateConversion.Bolted)
                return tree.GetNode(PlateConversion.Order);
            return selected.node;
        }

        internal static bool Eligible(VehiclePawn v)=>SealedTank.Orbital(v)&&v.Spawned&&
            v.Faction==Faction.OfPlayer&&v.CompFueledTravel is SealedTank&&v.CompUpgradeTree?.Props.def!=null;

        internal static UpgradeNode Missing(CompUpgradeTree comp,UpgradeNode n){
            if(n?.prerequisiteNodes!=null)foreach(string key in n.prerequisiteNodes){
                var prior=comp.Props.def.GetNode(key);
                if(prior!=null&&!comp.NodeUnlocked(prior))return prior;
            }
            return null;
        }
        internal static string Locked(CompUpgradeTree comp,UpgradeNode n){
            if(n==null||comp.NodeUnlocked(n))return null;
            if(comp.Disabled(n))return "Incompatible with a fitted upgrade.";
            if(comp.PrerequisitesMet(n))return null;
            if(Missing(comp,n) is {} prior)return "Requires "+prior.label+".";
            return "Complete the required research first.";
        }
        static string BlockedByChild(CompUpgradeTree comp,UpgradeNode n){
            if(comp.LastNodeUnlocked(n))return null;
            foreach(var child in comp.Props.def.nodes)
                if(child.prerequisiteNodes?.Contains(n.key)==true&&comp.NodeUnlocked(child))
                    return (child as ExoNode)?.slot switch{
                        ExoSlot.LeftArm=>"Restore the factory left arm first.",
                        ExoSlot.RightArm=>"Restore the factory right arm first.",
                        _=>"Remove "+child.label+" first."
                    };
            return "Remove dependent upgrades first.";
        }

        internal enum Job { None,Fit,Replace,Remove,Cancel }
        internal readonly struct Request {
            internal readonly Job job;
            internal readonly UpgradeNode node;
            internal readonly string reason;
            internal Request(Job job,UpgradeNode node,string reason=null){
                this.job=job;this.node=node;this.reason=reason;
            }
        }
        // StartUnlock and RemoveUnlock discard an existing order. Check ALL
        // preconditions again at dispatch, including after confirmation.
        internal Request Resolve(VehiclePawn v,Fitting selected){
            Request Stop(string why)=>new Request(Job.None,null,why);
            if(!Eligible(v)||selected==null||v.CompUpgradeTree.Props.def!=tree)return Stop("Unavailable.");
            var comp=v.CompUpgradeTree;
            if(comp.Upgrading){
                if(Pending(comp)==selected)return new Request(Job.Cancel,comp.NodeUnlocking);
                return Stop("Finish or cancel the current job first.");
            }
            bool exclusive=Fitting.Single(selected.slot);
            var current=exclusive?Equipped(comp,selected.slot):null;
            if(exclusive&&selected==current)return Stop("Currently equipped.");
            var n=Bill(selected,current);
            if(n==null)return Stop("Unavailable.");
            bool remove=comp.NodeUnlocked(n);
            string why=remove?BlockedByChild(comp,n):Locked(comp,n);
            if(why!=null)return Stop(why);
            bool swap=!remove&&current?.node!=null;
            if(swap){
                if(n.replaces?.Contains(current.node.key)!=true)return Stop("Remove "+current.caption+" first.");
                if(n.key==PlateConversion.Order&&Locked(comp,selected.node) is {} unavailable)return Stop(unavailable);
                why=BlockedByChild(comp,current.node);
                if(why!=null)return Stop(why);
            }
            if(MapComponent_Patriot.Armed(v))return Stop("Self-destruct is armed.");
            if(v.Drafted||VehicleInput.Walking(v))return Stop("Park and undraft the suit first.");
            if(v.AllPawnsAboard.Count!=0)return Stop("Have the pilot disembark first.");
            return new Request(remove?Job.Remove:swap?Job.Replace:Job.Fit,n);
        }
        internal bool Execute(VehiclePawn v,Fitting selected,Request action){
            var fresh=Resolve(v,selected);
            if(fresh.job!=action.job||fresh.node!=action.node)return false;
            var comp=v.CompUpgradeTree;
            switch(fresh.job){
                case Job.Fit:case Job.Replace:comp.StartUnlock(fresh.node);break;
                case Job.Remove:comp.RemoveUnlock(fresh.node);break;
                case Job.Cancel:comp.ClearUpgrade();break;
                default:return false;
            }
            return true;
        }
    }
}
