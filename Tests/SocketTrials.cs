using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Patriot;
using RimWorld;
using SuperDestroyer;
using Vehicles;
using Verse;

namespace RetrofitProof {
    internal static partial class Program {
        static readonly ArmWeapon[] socketOptions={ArmWeapon.Lumberer,ArmWeapon.Torch,ArmWeapon.Flak,ArmWeapon.Shield};

        // Exercise the armory pages and an actual order from each side of an EXO-45.
        // The independent socket trials exercise every combination on every chassis.
        static IEnumerable<int> InstallPair(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            foreach(var f in Step(20))yield return 0;
            v=Variant(45);
            bool unstable=System.Enum.IsDefined(typeof(StratagemKind),(StratagemKind)49);
            var pair=unstable?new[]{ArmWeapon.Shield,ArmWeapon.Flak}:new[]{ArmWeapon.Torch,ArmWeapon.Lumberer};
            FrameWorkshop(v);
            Shift(v);
            Unlock(v,2);
            foreach(var f in Step(8))yield return 0;
            for(int hand=0;hand<2;hand++){
                controls.Clear();
                foreach(var f in OpenHangar(v))yield return 0;
                foreach(var f in Tap("Model",hand==0?ExoSlot.RightArm:ExoSlot.LeftArm))yield return 0;
                foreach(var f in Tap("Next"))yield return 0;
                foreach(var kind in socketOptions){
                    if(kind==ArmWeapon.Flak)foreach(var f in Tap("Next"))yield return 0;
                    var node=WeaponNode(hand,kind);
                    foreach(var f in Tap(node.key))yield return 0;
                    Require(ReferenceEquals(Get(Get(screen,"chosen"),"node"),node)&&controls.ContainsKey("Action"),"selectable "+node.key);
                }
                Require((int)Get(screen,"page")==2,"missing final pair of fittings");
                if(!unstable)foreach(var f in Tap("Back"))yield return 0;
                foreach(var f in PaidArm(hand,pair[hand]))yield return 0;
                Find.Selector.ClearSelection();
                foreach(var f in Wait(6))yield return 0;
            }
            SocketCount(0,pair[0],0);SocketCount(1,pair[1],0);
            LogLine($"On-map installations complete, EXO-45 right {pair[0]}, left {pair[1]}.");
        }

        // The free restore option depends on the chassis. SetWeapon assumes EXO-45.
        static void ChooseSocket(int hand,ArmWeapon stock,ArmWeapon next){
            var tree=v.CompUpgradeTree;
            var old=Kit(v,hand);
            if(old==next)return;
            float basis=v.MarketValue;
            if(old!=stock){
                var prior=WeaponNode(hand,old);
                Require(tree.NodeUnlocked(prior),"expected installed "+prior.key);
                basis-=Bill(prior);
                tree.RemoveUnlock(prior);tree.FinishUnlock(prior);tree.ClearUpgrade();
                Require(!tree.NodeUnlocked(prior)&&Kit(v,hand)==stock,"restore "+prior.key);
                VerifyPrice(basis,"restore "+prior.key);
            }
            if(next==stock)return;
            var node=WeaponNode(hand,next);
            Require(!tree.NodeUnlocked(node)&&tree.PrerequisitesMet(node)&&!tree.Disabled(node),"blocked "+node.key);
            tree.StartUnlock(node);tree.FinishUnlock(node);tree.ClearUpgrade();
            Require(tree.NodeUnlocked(node)&&Kit(v,hand)==next&&!tree.LastNodeUnlocked(Node(v,2)),"fit "+node.key);
            VerifyPrice(basis+Bill(node),"fit "+node.key);
        }
        static void SocketCount(int hand,ArmWeapon kind,int count){
            var t=Socket(v,hand);
            Require(Kit(v,hand)==kind&&t.key==(hand==0?"rotary":"rockets")&&t.shellCount==count,
                $"{v.ThingID} {sides[hand]} expected {kind} x{count}, found {Kit(v,hand)} x{t.shellCount}");
            if(!socketOptions.Contains(kind))return;
            Require(t.def.defName=="SEAF_EXO45_"+kind,"wrong profile "+t.def);
            if(kind==ArmWeapon.Shield)Require(t.loadedAmmo==null&&count==0,"shield magazine");
        }
        static void SocketReserves(int right,int left){
            int r=Meter(v,"flakSpare"),l=Meter(v,"leftFlakSpare");
            Require(r==right&&l==left,$"{v.ThingID} expected flak {right}/{left}, found {r}/{l}");
        }
        static IEnumerable<int> SocketHaul(Pawn worker,int hand,ThingDef ammo,int n){
            foreach(var f in Step(8))yield return 0;
            int before=Total(ammo);
            Supply(worker,ammo,n);
            Start(worker,v,ammo,n);
            Require(worker.CurJob.dutyTag=="SEAF.Patriot."+sides[hand],"wrong service socket "+hand);
            foreach(var f in Step(3350,()=>worker.CurJobDef?.defName!=Reload))yield return 0;
            Require(worker.CurJobDef?.defName!=Reload&&Total(ammo)==before,"incomplete service "+ammo);
        }
        // The stock .12 fixture parks both partially spent factory magazines
        // and applies a linked color, a pinned black right arm and five refits.
        static IEnumerable<int> CustomLegacy(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            foreach(var f in Step(12))yield return 0;
            var hire=SDService.Registry.contracts.Single(x=>x.loadout.SequenceEqual(factoryKinds));
            FactoryStock(hire,4);
            Require(Fleet().Count==4&&FactoryRecords(hire).Length==4,"existing customized fleet");
            foreach(int id in factoryIds){
                v=Variant(id);
                int body=0x245600+id;
                Require(ExosuitAPI.TryGetConfiguration(v,out var c)&&c.FactoryId==id&&c.Steel&&c.Chemfuel&&c.Rearm&&
                    c.Seamless&&c.Roof=="Laser"&&c.RightArm==ArmWeapon.Empty&&c.LeftArm==ArmWeapon.Empty,"old refits "+id);
                Require(c.Chassis==body&&c.Panels==body&&c.Accent==0xffdca0&&c.LeftColor==body&&c.RightColor==0&&
                    c.LeftAccent==c.Accent&&c.RightAccent==c.Accent&&c.OverrideMask==37,"old paint "+id);
                Colors(Scheme(v),body,-1,0xffdca0,-1,-1,0,-1);
                var (r,l,rCount,lCount)=id switch{
                    45=>(ArmWeapon.Gun,ArmWeapon.Rockets,998,11),
                    49=>(ArmWeapon.Autocannon,ArmWeapon.Autocannon,98,97),
                    51=>(ArmWeapon.Lumberer,ArmWeapon.Torch,23,497),
                    _=>(ArmWeapon.Flak,ArmWeapon.Shield,4,0)
                };
                // These unrelated new arms must never inherit an old magazine.
                const ArmWeapon altR=ArmWeapon.Torch;
                const ArmWeapon altL=ArmWeapon.Lumberer;
                ChooseSocket(0,r,altR);ChooseSocket(1,l,altL);
                SocketCount(0,altR,0);SocketCount(1,altL,0);
                ChooseSocket(0,r,r);ChooseSocket(1,l,l);
                Require(Kit(v,0)==r&&Kit(v,1)==l&&Rounds(0)==rCount&&Rounds(1)==lCount,"stowed .12 rounds "+id);
                SocketReserves(id==55?27:0,0);
                Colors(Scheme(v),body,-1,0xffdca0,-1,-1,0,-1);
                ExosuitAPI.RefreshVisualState(Driver(v));
                var pose=Get(Driver(v),"Pose");
                Require(Get(pose,"Paint").Equals(Scheme(v))&&((ArmWeapon[])Get(pose,"Kits")).SequenceEqual(new[]{r,l}),"visual state "+id);
                LogLine($"Restored .12 EXO-{id}: {r} {rCount}, {l} {lCount}, reserve={Meter(v,"flakSpare")}, RGB={body:X6}, overrides={c.OverrideMask}.");
            }
            Find.Selector.ClearSelection();
            Focus(Variant(49).Position+new IntVec3(3,0,0),8.2f);
            foreach(var f in Shot("custom-restored"))yield return 0;
            FactoryStock(hire,4);
        }
        static IEnumerable<int> SocketTrial(){
            manual=true;CloseRangeLog();
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            foreach(var f in Step(32))yield return 0;
            bool load=mode=="factorysocketsload";
            Require(Fleet().Count==4,"expected all four delivered chassis");
            var worker=load?null:Workers(1)[0];
            foreach(int id in new[]{45,49,51,55}){
                v=Variant(id);
                var tree=v.CompUpgradeTree;
                var (stock,counts)=id switch{
                    45=>(new[]{ArmWeapon.Gun,ArmWeapon.Rockets},new[]{1000,14}),
                    49=>(new[]{ArmWeapon.Autocannon,ArmWeapon.Autocannon},new[]{100,100}),
                    51=>(new[]{ArmWeapon.Lumberer,ArmWeapon.Torch},new[]{25,500}),
                    _=>(new[]{ArmWeapon.Flak,ArmWeapon.Shield},new[]{6,0})
                };
                void Fit(int h,ArmWeapon kind)=>ChooseSocket(h,stock[h],kind);
                void Restore(){
                    for(int h=0;h<2;h++){
                        Fit(h,stock[h]);
                        SocketCount(h,stock[h],counts[h]);
                    }
                }
                void CheckSaved(){
                    Require(tree.NodeUnlocked(Node(v,2))&&(bool)Get(Tank(v),"rearm"),"missing Rearm "+id);
                    var (right,left,rightCount,leftCount,rightReserve,leftReserve)=id switch{
                        45=>(ArmWeapon.Shield,ArmWeapon.Flak,0,0,2,3),
                        49=>(ArmWeapon.Lumberer,ArmWeapon.Lumberer,2,3,0,0),
                        51=>(ArmWeapon.Torch,ArmWeapon.Torch,20,500,0,0),
                        _=>(ArmWeapon.Flak,ArmWeapon.Flak,6,0,64,4)
                    };
                    SocketCount(0,right,rightCount);SocketCount(1,left,leftCount);
                    SocketReserves(rightReserve,leftReserve);
                    for(int h=0;h<2;h++)if(Kit(v,h)!=stock[h])
                        Require(tree.NodeUnlocked(WeaponNode(h,Kit(v,h))),"lost upgrade "+id+" "+h);
                }
                if(load){
                    CheckSaved();
                    var saved=new[]{Kit(v,0),Kit(v,1)};
                    Restore();
                    for(int h=0;h<2;h++){
                        Fit(h,ArmWeapon.Flak);
                        SocketCount(h,ArmWeapon.Flak,id==55&&h==0?6:0);
                        Fit(h,saved[h]);
                    }
                    CheckSaved();Restore();
                    LogLine($"EXO-{id} restored both original magazines and refitted saved arms after reload.");
                    continue;
                }
                Require(!tree.NodeUnlocked(Node(v,2)),"unexpected Rearm "+id);
                for(int h=0;h<2;h++){
                    SocketCount(h,stock[h],counts[h]);
                    foreach(var kind in socketOptions){
                        var node=WeaponNode(h,kind);
                        if(id==45&&h==0)LogLine("Provisional "+kind+" material value="+Bill(node));
                        Require(node.prerequisiteNodes.Contains("SEAF_Rearm")&&!tree.PrerequisitesMet(node),"gate "+node.key);
                        ((ArmFit)node.upgrades.Single()).Unlock(v,false);
                        SocketCount(h,stock[h],counts[h]);
                    }
                }
                Unlock(v,2);
                FrameWorkshop(v);
                foreach(var f in OpenHangar(v))yield return 0;
                var menu=Get(screen,"menu");
                Require((int)Get(menu,"factoryId")==id,"wrong workshop chassis");
                var slots=(IDictionary)Get(menu,"slots");
                for(int h=0;h<2;h++){
                    var options=((IEnumerable)slots[h==0?ExoSlot.RightArm:ExoSlot.LeftArm]).Cast<object>().ToList();
                    var original=options.Single(o=>Get(o,"node")==null);
                    Require((ArmWeapon)Get(original,"stockWeapon")==stock[h],"incorrect factory choice");
                    foreach(var kind in socketOptions){
                        var node=WeaponNode(h,kind);
                        Require(options.Count(o=>ReferenceEquals(Get(o,"node"),node))==(kind==stock[h]?0:1),"workshop choice "+node.key);
                    }
                }
                Find.Selector.ClearSelection();
                foreach(var f in Wait(6))yield return 0;
                foreach(var kind in socketOptions){
                    Fit(0,kind);Fit(1,kind);
                    for(int h=0;h<2;h++)SocketCount(h,kind,stock[h]==kind?counts[h]:0);
                    SocketReserves(id==55?64:0,0);
                }
                Restore();
                var flak=Def("Ammo_SEAF_EXO45_Flak");
                if(id==45||id==49){
                    // Isolate each port while loading partial stacks of identical ammo.
                    var kind=id==45?ArmWeapon.Flak:ArmWeapon.Lumberer;
                    var ammo=id==45?flak:Def("Ammo_SEAF_EXO45_Lumberer");
                    for(int h=0;h<2;h++){
                        Fit(1-h,ArmWeapon.Shield);Fit(h,kind);
                        foreach(var f in SocketHaul(worker,h,ammo,2+h))yield return 0;
                        SocketCount(h,kind,id==45?0:2+h);
                        if(id==45)SocketReserves(2,h==0?0:3);
                    }
                    if(id==49)Fit(0,kind);
                }else if(id==51){
                    Fit(0,ArmWeapon.Torch);
                    foreach(var f in SocketHaul(worker,0,ThingDefOf.Chemfuel,2))yield return 0;
                }else{
                    Fit(1,ArmWeapon.Flak);
                    foreach(var f in SocketHaul(worker,1,flak,4))yield return 0;
                }
                CheckSaved();
                LogLine($"EXO-{id} verified all eight choices, dual fits, stock restoration and hauler service.");
            }
            if(!load)Save();
        }
    }
}
