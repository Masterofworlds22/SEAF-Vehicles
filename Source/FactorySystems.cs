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
    // These three systems have fixed factory sockets. Installing a retrofit
    // parks the carried ammunition, never the trigger, feed or bash action.
    public sealed partial class SealedTank {
        internal const int FlakReserve=64, FeedTicks=60, BashTicks=124, ContactTick=67;
        internal int flakFired=-100,flakIndex,feedStart=-1,torchReady;
        internal int bashStart=-1,shieldHit=-100;
        internal bool contacted;
        void ExposeFactory(){
            Scribe_Values.Look(ref flakFired,"seafFlakFired",-100);
            Scribe_Values.Look(ref flakIndex,"seafFlakIndex");
            Scribe_Values.Look(ref feedStart,"seafFlakFeed",-1);
            Scribe_Values.Look(ref torchReady,"seafTorchNext");
            Scribe_Values.Look(ref bashStart,"seafBashStart",-1);
            Scribe_Values.Look(ref contacted,"seafBashContact");
            Scribe_Values.Look(ref shieldHit,"seafShieldHit",-100);
            if(Scribe.mode==LoadSaveMode.LoadingVars){
                flakSpare=Math.Clamp(flakSpare,0,FlakReserve);
                flakIndex=Math.Clamp(flakIndex,0,5);
            }
        }
        internal bool FactoryReady(ArmWeapon kind,int now)=>kind switch{
            ArmWeapon.Flak=>feedStart<0&&now-flakFired>=44,
            ArmWeapon.Torch=>now>=torchReady,
            _=>true
        };
        static int Frame(int age,int duration)=>age>=0&&age<duration?age+1:0;
        internal FactoryFrame FactoryAt(ArmWeapon kind,int side,int tick,CabState cab){
            if(kind==ArmWeapon.Lumberer)return new FactoryFrame(Shot:Frame(Cannons[side].HeavyAge(tick),96));
            if(kind==ArmWeapon.Flak)return new FactoryFrame(Shot:Frame(tick-flakFired,25),
                Index:(flakIndex+(feedStart>=0?1:0))%6,Reload:feedStart<0?0:Frame(tick-feedStart,FeedTicks));
            if(kind!=ArmWeapon.Shield)return default;
            var motion=cab?.motion??CabMotion.Park;
            int age=motion switch{CabMotion.Stand=>tick%180,CabMotion.Rise or CabMotion.Lower=>cab.Age,_=>0};
            return new FactoryFrame(Bash:bashStart<0?0:Frame(tick-bashStart,BashTicks),
                Hit:Frame(tick-shieldHit,37),Motion:motion,Age:age);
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
            if(__0.Amount<=0||__instance.vehicle?.CompFueledTravel is not SealedTank {factoryId:55})return;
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
                v?.CompFueledTravel is not SealedTank {factoryId:55} tank||tank.Installed(1)!=ArmWeapon.Shield||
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
            var shield=v.statHandler.GetComponent("ArmLeft");
            if(shield==null||shield.Health<=0)return amount;
            float bearing;
            if(hit.Angle>=0)bearing=hit.Angle+180f;
            else if(hit.Instigator?.Spawned==true&&hit.Instigator.Map==v.Map)
                bearing=(hit.Instigator.TrueCenter()-v.TrueCenter()).AngleFlat();
            else return amount;
            if(Math.Abs(Mathf.DeltaAngle(bearing,facing))>60f)return amount;
            tank.shieldHit=Now;
            if(part==shield)return amount;
            float caught=Math.Min(shield.Health,amount*.8f);
            shield.SetHealth(shield.Health-caught);
            return amount-caught;
        }

        static bool BashReady(LiveDriver d)=>d==unit&&Playing&&Launcher.Seated&&!SupportBusy&&
            d.Input.Kind(1)==ArmWeapon.Shield&&d.Input.Working(1)&&d.Fire.orders.bashStart<0;
        static bool BeginBash(LiveDriver d){
            if(!BashReady(d))return false;
            d.Fire.orders.bashStart=Now;
            d.Fire.orders.contacted=false;
            Play("Lift",d.Input.Vehicle.Position);
            return true;
        }
        static Command_Action ShieldCommand(LiveDriver d){
            var cmd=new Command_Action{defaultLabel="L  Bash",icon=WeaponIcon(ArmWeapon.Shield),
                defaultDesc="Drive the shield forward to strike nearby enemies. While piloted, the shield takes 80% of incoming frontal damage until its arm breaks.",
                Order=-78,groupable=false,action=()=>Pull(1)};
            if(!BashReady(d))cmd.Disable(!d.Input.Working(1)?"Shield destroyed.":"Shield busy.");
            return cmd;
        }
        static bool CanFeed(LiveDriver d){
            var tank=d.Fire.orders;
            return d.Input.Kind(0)==ArmWeapon.Flak&&d.Input.Working(0)&&d.Cab.Online&&
                tank.flakSpare>0&&tank.feedStart<0&&Now-tank.flakFired>=25&&
                d.Input.Gun.shellCount<d.Input.Gun.def.magazineCapacity;
        }
        static Command_Action FlakCommand(LiveDriver d){
            var tank=d.Fire.orders;
            var cmd=new Command_Action{defaultLabel="Reload  "+tank.flakSpare,icon=WeaponIcon(ArmWeapon.Flak),
                defaultDesc="Feed one shell per second from reserve until the cylinder is full. An empty cylinder reloads automatically.",
                Order=-77,groupable=false,action=()=>{if(CanFeed(d))tank.feedStart=Now;}};
            if(!CanFeed(d))cmd.Disable(!d.Input.Working(0)?"Flak arm destroyed.":tank.feedStart>=0?"Reloading.":
                tank.flakSpare==0?"No shells in reserve.":d.Input.Gun.shellCount>=6?"Cylinder full.":"Weapon cycling.");
            return cmd;
        }

        static void CycleFactory(LiveDriver d){
            var tank=d.Fire.orders;
            if(tank.factoryId!=55)return;
            var a=d.Input;
            if(!d.Cab.Online||!a.Vehicle.Drafted||Occupant(a.Vehicle)==null){
                tank.feedStart=tank.bashStart=-1;return;
            }
            if(!a.Working(0)||a.Kind(0)!=ArmWeapon.Flak||tank.flakSpare<=0||a.Gun.shellCount>=a.Gun.def.magazineCapacity)
                tank.feedStart=-1;
            else if(tank.feedStart>=0){
                if(Now-tank.feedStart>=SealedTank.FeedTicks){
                    tank.flakSpare--;
                    a.Gun.shellCount++;
                    tank.flakIndex=(tank.flakIndex+1)%6;
                    tank.feedStart=-1;
                    if(CanFeed(d))tank.feedStart=Now;
                    Play("GLLatch",a.Vehicle.Position,.65f);
                }
            }else if(a.Gun.shellCount==0&&CanFeed(d))tank.feedStart=Now;
            if(tank.bashStart<0)return;
            int age=Now-tank.bashStart;
            if(a.Kind(1)!=ArmWeapon.Shield||!a.Working(1)||age>=SealedTank.BashTicks){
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
                if(t is >=17 and <67&&input.Working(1)&&input.Kind(1)==ArmWeapon.Shield){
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
                !mount.IsManned||mount.TurretDisabled||!tank.FactoryReady(a.Kind(side),Now))return false;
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
                if(!LaunchStream(d,ground,dest,mark,true))return false;
                tank.torchReady=Now+SealedTank.JetPeriod;
            }else if(a.Kind(side)==ArmWeapon.Flak){
                if(!FlakVolley(d,ground,dest,mount.targetInfo))return false;
                tank.flakFired=Now;
                tank.flakIndex=(tank.flakIndex+1)%6;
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
        static bool ClearFlak(Gunnery fire,Vector3 origin,Vector3 target){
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
                var cell=FlakAim(origin,target,i,fire.orders.flakIndex).ToIntVec3();
                if(!cell.InBounds(fire.hull.Map))continue;
                bool visible=GenSight.LineOfSight(start,cell,fire.hull.Map,false,safe);
                if(ally||(!visible&&i==0)||(visible&&!fire.Clear(cell)))return false;
            }
            return true;
        }
        // One physical shell, twelve independent collision-tested fragments.
        static bool FlakVolley(LiveDriver d,Vector3 ground,Vector3 target,LocalTargetInfo mark){
            var v=d.Input.Vehicle;
            var def=TD("SEAF_EXO45_FlakShard");
            var exit=d.Project(d.Pose.Muzzles[0]);
            if(d.Fire.Automatic&&!ClearFlak(d.Fire,ground,target))return false;
            int fired=0;
#if SD_CE
            var prop=(ProjectilePropertiesCE)def.projectile;
            var worker=prop.TrajectoryWorker;
            var from=ground.WithY(d.Pose.Muzzles[0].Z*Stride.Unit);
            float height=mark.Thing is Pawn pawn?CE_Utility.GetBoundsFor(pawn).center.y:.42f;
#endif
            for(int i=0;i<ShardCount;i++){
                var aim=FlakAim(ground,target,i,d.Fire.orders.flakIndex);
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
                if(shard.Spawned)flights[shard.thingIDNumber]=new Shot{actor=shard,source=d,arm=0,serial=shard.thingIDNumber,
                    heavy=fired>0,ground=ground,screen=exit,point=exit,tail=exit,dest=aim.Yto0(),tick=Now};
                fired++;
            }
            return fired>0;
        }
    }
}
