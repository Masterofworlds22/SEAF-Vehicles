using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Patriot.Walker;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
#if SD_CE
using CombatExtended;
#endif

namespace Patriot {
    // Old saves have right flak and left torch/shield fields. Keep their
    // keys and defaults even when a retrofit parks the original weapon.
    public sealed partial class SealedTank {
        internal const int FlakReserve=64, FeedTicks=60, BashTicks=124, ContactTick=67;
        internal int flakSpare,flakFired=-100,flakIndex,feedStart=-1,torchReady,shieldHit=-100;
        int leftFlakSpare,leftFlakFired=-100,leftFlakIndex,leftFeedStart=-1,rightTorchReady,rightShieldHit=-100;
        internal int bashStart=-1,bashHand=1;
        internal bool contacted;
        internal ref int FlakSpare(int hand)=>ref (hand==0?ref flakSpare:ref leftFlakSpare);
        internal ref int FlakFired(int hand)=>ref (hand==0?ref flakFired:ref leftFlakFired);
        internal ref int FlakIndex(int hand)=>ref (hand==0?ref flakIndex:ref leftFlakIndex);
        internal ref int FeedStart(int hand)=>ref (hand==0?ref feedStart:ref leftFeedStart);
        internal ref int TorchReady(int hand)=>ref (hand==0?ref rightTorchReady:ref torchReady);
        internal ref int ShieldHit(int hand)=>ref (hand==0?ref rightShieldHit:ref shieldHit);

        void ExposeFactory(){
            for(int i=0;i<2;i++){
                string flak=i==0?"seafFlak":"seafLeftFlak";
                Scribe_Values.Look(ref FlakSpare(i),flak+"Spare");
                Scribe_Values.Look(ref FlakFired(i),flak+"Fired",-100);
                Scribe_Values.Look(ref FlakIndex(i),flak+"Index");
                Scribe_Values.Look(ref FeedStart(i),flak+"Feed",-1);
                Scribe_Values.Look(ref TorchReady(i),i==0?"seafRightTorchNext":"seafTorchNext");
                Scribe_Values.Look(ref ShieldHit(i),i==0?"seafRightShieldHit":"seafShieldHit",-100);
                if(Scribe.mode==LoadSaveMode.LoadingVars){
                    FlakSpare(i)=Math.Clamp(FlakSpare(i),0,FlakReserve);
                    FlakIndex(i)=Math.Clamp(FlakIndex(i),0,5);
                }
            }
            Scribe_Values.Look(ref bashStart,"seafBashStart",-1);
            Scribe_Values.Look(ref bashHand,"seafBashHand",1);
            Scribe_Values.Look(ref contacted,"seafBashContact");
            if(Scribe.mode==LoadSaveMode.LoadingVars)bashHand&=1;
        }
        internal void ResetFactoryMotion(int side){
            FeedStart(side)=-1;
            FlakFired(side)=ShieldHit(side)=-100;
            TorchReady(side)=0;
            if(bashHand==side){bashStart=-1;contacted=false;}
        }
        internal bool FactoryReady(ArmWeapon kind,int side,int now)=>kind switch{
            ArmWeapon.Flak=>FeedStart(side)<0&&now-FlakFired(side)>=44,
            ArmWeapon.Torch=>now>=TorchReady(side),
            _=>true
        };
        static int Frame(int age,int duration)=>age>=0&&age<duration?age+1:0;
        internal FactoryFrame FactoryAt(ArmWeapon kind,int side,int tick,CabState cab,VehicleTurret mount){
            if(kind is ArmWeapon.Lumberer or ArmWeapon.Torch){
                int progress=0,incoming=0;
                Service?.Progress(side,out progress,out incoming);
                bool gun=kind==ArmWeapon.Lumberer;
                int shot=gun?Frame(Cannons[side].HeavyAge(kind,tick),96):0;
                // Only the last three shells change the visible feed.
                int gaps=gun&&mount!=null?Math.Clamp(3-mount.shellCount,0,3):0;
                return new FactoryFrame(Shot:shot,Reload:progress,EmptyCases:gaps,Incoming:incoming);
            }
            if(kind==ArmWeapon.Flak){
                int start=FeedStart(side);
                return new FactoryFrame(Shot:Frame(tick-FlakFired(side),25),
                    Index:(FlakIndex(side)+(start>=0?1:0))%6,Reload:start<0?0:Frame(tick-start,FeedTicks));
            }
            if(kind!=ArmWeapon.Shield)return default;
            var motion=cab?.motion??CabMotion.Park;
            int age=motion switch{CabMotion.Stand=>tick%180,CabMotion.Rise or CabMotion.Lower=>cab.Age,_=>0};
            return new FactoryFrame(Bash:bashStart<0||bashHand!=side?0:Frame(tick-bashStart,BashTicks),
                Hit:Frame(tick-ShieldHit(side),37),Motion:motion,Age:age);
        }
    }

#if !SD_CE
    // With CE installed, intercept the resolved component loss in
    // PatriotPlateWear instead. Never apply both damage paths to one hit.
    [HarmonyPatch]
    static class ShieldCover {
        static MethodBase TargetMethod()=>AccessTools.Method(typeof(VehicleComponent),"ReduceDamageFromArmor",
            new[]{typeof(DamageInfo).MakeByRefType(),typeof(VehicleComponent.Penetration).MakeByRefType()});
        static void Postfix(VehicleComponent __instance,ref DamageInfo __0){
            if(__0.Amount<=0||__instance.vehicle?.CompFueledTravel is not SealedTank)return;
            float amount=Scene.Guard(__instance,__0,__0.Amount);
            if(amount<__0.Amount)__0.SetAmount(amount);
        }
    }
#endif
    static partial class Scene {
        internal static float Guard(VehicleComponent part,DamageInfo hit,float amount){
            var v=part.vehicle;
            // RimWorld assigns a random angle to directionless damage.
            // An internal failure has neither an attacker nor a weapon.
            if(amount<=0||hit.IgnoreArmor||hit.Instigator==v||(hit.Instigator==null&&hit.Weapon==null)||
                (hit.Def?.armorCategory!=DamageArmorCategoryDefOf.Sharp&&hit.Def?.armorCategory!=DamageDefOf.Blunt.armorCategory)||
                v?.CompFueledTravel is not SealedTank tank||
                (tank.Installed(0)!=ArmWeapon.Shield&&tank.Installed(1)!=ArmWeapon.Shield)||
                !v.Spawned||!LampsPowered(v))return amount;
            float facing;
            if(fleet.TryGetValue(v,out var d)){
                if(d.Cab?.Online!=true)return amount;
                facing=d.Pose.ModelHeading;
            }else{
                // Only the visible map owns render drivers. Keep a piloted
                // shield live on other maps using its last simulated bearing.
                var cab=v.Map.GetComponent<MapComponent_Patriot>()?.cabins?.Find(c=>c.id==v.thingIDNumber);
                if(cab?.Online!=true||cab.operatorId!=Occupant(v).thingIDNumber)return amount;
                facing=cab.shieldFacing>=0?cab.shieldFacing:v.FullRotation.AsAngle;
            }
            float bearing;
            if(hit.Angle>=0)bearing=hit.Angle+180f;
            else if(hit.Instigator?.Spawned==true&&hit.Instigator.Map==v.Map)
                bearing=(hit.Instigator.TrueCenter()-v.TrueCenter()).AngleFlat();
            else return amount;
            float offset=Mathf.DeltaAngle(facing,bearing);
            if(Math.Abs(offset)>60f)return amount;
            // One plate intercepts a frontal hit. A direct plate hit already
            // charges that component, even if the other plate is closer.
            VehicleComponent Plate(int i)=>tank.Installed(i)==ArmWeapon.Shield?
                v.statHandler.GetComponent(i==0?"ArmRight":"ArmLeft"):null;
            var right=Plate(0);var left=Plate(1);
            int side=part==right?0:part==left?1:offset>=0?0:1;
            var shield=side==0?right:left;
            if(shield==null||shield.Health<=0){
                side=1-side;
                shield=side==0?right:left;
                if(shield==null||shield.Health<=0)return amount;
            }
            tank.ShieldHit(side)=Now;
            if(part==shield)return amount;
            float caught=Math.Min(shield.Health,amount*.8f);
            shield.SetHealth(shield.Health-caught);
            return amount-caught;
        }

        static bool BashReady(LiveDriver d,int side)=>d==unit&&Playing&&Launcher.Seated&&!SupportBusy&&
            d.Input.Kind(side)==ArmWeapon.Shield&&d.Input.Working(side)&&d.Fire.orders.bashStart<0;
        static bool BeginBash(LiveDriver d,int side){
            if(!BashReady(d,side))return false;
            d.Fire.orders.bashHand=side;
            d.Fire.orders.bashStart=Now;
            d.Fire.orders.contacted=false;
            Play("Lift",d.Input.Vehicle.Position);
            return true;
        }
        static Command_Action ShieldCommand(LiveDriver d,int side){
            var cmd=new Command_Action{defaultLabel=side==0?"R  Bash":"L  Bash",icon=WeaponIcon(ArmWeapon.Shield),
                defaultDesc="Strike nearby enemies with this shield. One intact shield absorbs up to 80% of frontal damage while piloted. Both shields share bash recovery.",
                Order=-79+side,groupable=false,action=()=>Pull(side)};
            if(!BashReady(d,side))cmd.Disable(!d.Input.Working(side)?"Shield destroyed.":"Shield busy.");
            return cmd;
        }
        static bool CanFeed(LiveDriver d,int side){
            var tank=d.Fire.orders;
            var mount=d.Input.Socket(side);
            return d.Input.Kind(side)==ArmWeapon.Flak&&d.Input.Working(side)&&d.Cab.Online&&
                tank.FlakSpare(side)>0&&tank.FeedStart(side)<0&&Now-tank.FlakFired(side)>=25&&
                mount.shellCount<mount.def.magazineCapacity;
        }
        static Command_Action FlakCommand(LiveDriver d,int side){
            var tank=d.Fire.orders;
            var cmd=new Command_Action{defaultLabel=(side==0?"R":"L")+" Reload "+tank.FlakSpare(side),icon=WeaponIcon(ArmWeapon.Flak),
                defaultDesc="Feed one shell per second from reserve until the cylinder is full. An empty cylinder reloads automatically.",
                Order=-77+side,groupable=false,action=()=>{if(CanFeed(d,side))tank.FeedStart(side)=Now;}};
            if(!CanFeed(d,side))cmd.Disable(!d.Input.Working(side)?"Flak arm destroyed.":tank.FeedStart(side)>=0?"Reloading.":
                tank.FlakSpare(side)==0?"No shells in reserve.":d.Input.Socket(side).shellCount>=6?"Cylinder full.":"Weapon cycling.");
            return cmd;
        }

        static void CycleFactory(LiveDriver d){
            var tank=d.Fire.orders;
            var a=d.Input;
            if(!a.Has(ArmWeapon.Flak)&&!a.Has(ArmWeapon.Shield))return;
            if(!d.Cab.Online||!a.Vehicle.Drafted||Occupant(a.Vehicle)==null){
                tank.FeedStart(0)=tank.FeedStart(1)=tank.bashStart=-1;return;
            }
            for(int i=0;i<2;i++){
                if(a.Kind(i)!=ArmWeapon.Flak)continue;
                var mount=a.Socket(i);
                ref int start=ref tank.FeedStart(i);
                if(!a.Working(i)||tank.FlakSpare(i)<=0||mount.shellCount>=mount.def.magazineCapacity)
                    start=-1;
                else if(start>=0){
                    if(Now-start<SealedTank.FeedTicks)continue;
                    tank.FlakSpare(i)--;
                    mount.shellCount++;
                    tank.FlakIndex(i)=(tank.FlakIndex(i)+1)%6;
                    start=-1;
                    if(CanFeed(d,i))start=Now;
                    Play("GLLatch",a.Vehicle.Position,.65f);
                }else if(mount.shellCount==0&&CanFeed(d,i))start=Now;
            }
            if(tank.bashStart<0)return;
            int age=Now-tank.bashStart;
            if(a.Kind(tank.bashHand)!=ArmWeapon.Shield||!a.Working(tank.bashHand)||age>=SealedTank.BashTicks){
                tank.bashStart=-1;return;
            }
            if(!tank.contacted&&age+1>=SealedTank.ContactTick){
                tank.contacted=true;
                ShieldStrike(d);
            }
        }
        // Keep VP responsible for acceleration, obstacles and displacement.
        // Outside pilot mode the vehicle follows its existing route.
        internal static Vector2 PilotDirection(){
            if(unit!=null&&unit.Fire.orders.bashStart>=0){
                int t=Now-unit.Fire.orders.bashStart;
                int side=unit.Fire.orders.bashHand;
                if(t is >=17 and <67&&input.Working(side)&&input.Kind(side)==ArmWeapon.Shield){
                    float rad=unit.Pose.ModelHeading*Mathf.Deg2Rad;
                    return new Vector2(Mathf.Sin(rad),Mathf.Cos(rad));
                }
            }
            return WalkerPhysics.Wish;
        }
        static void ShieldStrike(LiveDriver d){
            var v=d.Input.Vehicle;
            float heading=d.Pose.ModelHeading,rad=heading*Mathf.Deg2Rad;
            var axis=new Vector3(Mathf.Sin(rad),0,Mathf.Cos(rad));
            var hit=new HashSet<Thing>();
            foreach(var cell in GenRadial.RadialCellsAround(v.Position,4.6f,false)){
                if(!cell.InBounds(v.Map))continue;
                var delta=cell.ToVector3Shifted()-d.Input.Center;
                float distance=Vector3.Dot(axis,delta);
                if(distance<.45f||distance>3.55f||Mathf.Abs(delta.x*axis.z-delta.z*axis.x)>1.72f||
                    !GenSight.LineOfSight(v.Position,cell,v.Map,true))continue;
                foreach(var target in cell.GetThingList(v.Map))
                    if(target!=v&&target is Pawn or Building&&target.HostileTo(v))hit.Add(target);
            }
            Play("Plant",v.Position);
            foreach(var target in hit){
                if(!target.Spawned)continue;
                target.TakeDamage(new DamageInfo(DamageDefOf.Blunt,65f,1.2f,heading,v));
                if(target is Pawn p&&p.Spawned&&!p.Dead)p.stances?.stunner?.StunFor(60,v);
            }
        }

        static bool FireFactory(LiveDriver d,int side){
            var a=d.Input;var v=a.Vehicle;var mount=a.Socket(side);
            var tank=d.Fire.orders;
            if(!a.Working(side)||!d.Cab.Online||!a.Targeted||!mount.HasAmmo||mount.shellCount<=0||
                !mount.IsManned||mount.TurretDisabled||!tank.FactoryReady(a.Kind(side),side,Now))return false;
            var ground=ExitFor(v,side,v.DrawPos).Yto0();
            if(!ground.ToIntVec3().InBounds(Map))return false;
            var dest=a.Point.Yto0();
            var delta=dest-ground;
            if(delta.sqrMagnitude<.36f)return false;
            if(a.Kind(side)==ArmWeapon.Torch){
                var mark=mount.targetInfo;
                if(delta.sqrMagnitude>RoofJet.Reach*RoofJet.Reach){
                    dest=ground+delta.normalized*(RoofJet.Reach-.01f);
                    mark=dest.ToIntVec3();
                }
                if(!LaunchStream(d,ground,dest,mark,side))return false;
                tank.TorchReady(side)=Now+SealedTank.JetPeriod;
            }else if(a.Kind(side)==ArmWeapon.Flak){
                if(!FlakVolley(d,ground,dest,mount.targetInfo,side))return false;
                tank.FlakFired(side)=Now;
                tank.FlakIndex(side)=(tank.FlakIndex(side)+1)%6;
                d.Kick(side,Now);
                Play("ACFire",v.Position);
            }else return false;
            mount.shellCount--;
            if(d==unit)spent[side]++;
            return true;
        }

        const int ShardCount=12;
        static Vector3 FlakAim(Vector3 origin,Vector3 target,int i,int index){
            if(i==0)return target;
            var delta=target-origin;
            float offset=i==11?((index&1)==0?.08f:-.08f):((i&1)==0?1:-1)*((i+1)/2)*.2f;
            return target+new Vector3(delta.z,0,-delta.x)*(.135f*offset);
        }
        // Test every lane before releasing the first shard. Manual fire
        // remains under the player's control even when an ally is in the fan.
        static bool ClearFlak(Gunnery fire,Vector3 origin,Vector3 target,int side){
            var start=origin.ToIntVec3();
            if(!start.InBounds(fire.hull.Map)||!fire.Clear(start))return false;
            // A wall can stop an outer lane. Only veto the volley if a pawn
            // is actually in the exposed portion of that lane.
            bool ally=false;
            Func<IntVec3,bool> safe=c=>{
                if(fire.Clear(c))return true;
                ally=true;
                return false;
            };
            for(int i=0;i<ShardCount;i++){
                var cell=FlakAim(origin,target,i,fire.orders.FlakIndex(side)).ToIntVec3();
                if(!cell.InBounds(fire.hull.Map))continue;
                bool visible=GenSight.LineOfSight(start,cell,fire.hull.Map,false,safe);
                if(ally||(!visible&&i==0)||(visible&&!fire.Clear(cell)))return false;
            }
            return true;
        }
        // One physical shell, twelve independent collision-tested fragments.
        static bool FlakVolley(LiveDriver d,Vector3 ground,Vector3 target,LocalTargetInfo mark,int side){
            var v=d.Input.Vehicle;
            var def=TD("SEAF_EXO45_FlakShard");
            var exit=d.Project(d.Pose.Muzzles[side]);
            if(d.Fire.Automatic&&!ClearFlak(d.Fire,ground,target,side))return false;
            int fired=0;
#if SD_CE
            var prop=(ProjectilePropertiesCE)def.projectile;
            var worker=prop.TrajectoryWorker;
            var from=ground.WithY(d.Pose.Muzzles[side].Z*Stride.Unit);
            float height=mark.Thing is Pawn pawn?CE_Utility.GetBoundsFor(pawn).center.y:.42f;
#endif
            for(int i=0;i<ShardCount;i++){
                var aim=FlakAim(ground,target,i,d.Fire.orders.FlakIndex(side));
                var cell=aim.ToIntVec3();
                if(!cell.InBounds(Map)||v.OccupiedRect().Contains(cell))continue;
#if SD_CE
                aim.y=height+(i==0?0:((i*7)%5-2)*.13f);
                float angle=worker.ShotAngle(prop,from,aim,prop.speed);
                float rotation=worker.ShotRotation(prop,from,aim);
                if(!float.IsFinite(angle)||!float.IsFinite(rotation))continue;
                var shard=(RoofBullet)GenSpawn.Spawn(def,ground.ToIntVec3(),Map);
                shard.intendedTarget=mark;shard.canTargetSelf=false;
                shard.Launch(v,new Vector2(from.x,from.z),angle,rotation,from.y,prop.speed,null,(aim-ground).MagnitudeHorizontal());
#else
                var shard=(RoofBullet)GenSpawn.Spawn(def,ground.ToIntVec3(),Map);
                LocalTargetInfo used=i==0?mark:new LocalTargetInfo(cell);
                shard.Launch(v,ground,used,mark,ProjectileHitFlags.All,true);
                aim=shard.Aim;
#endif
                shard.Identify(def);
                if(shard.Spawned)flights[shard.thingIDNumber]=new Shot{actor=shard,source=d,arm=side,serial=shard.thingIDNumber,
                    heavy=fired>0,ground=ground,screen=exit,point=exit,tail=exit,dest=aim.Yto0(),tick=Now};
                fired++;
            }
            return fired>0;
        }
    }
}
