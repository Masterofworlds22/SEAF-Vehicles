using System;
using Patriot.Walker;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;

namespace Patriot {
    internal sealed partial class LiveDriver {
        internal readonly Gunnery Fire=new();
    }

    // VF owns both magazines, motion, cooldowns and the actual burst queue.
    // One pilot gives both arms the same target but grants fire separately.
    internal sealed class ArmAction {
        internal readonly Rotor rotor=new();
        internal int brakeTick=-1,smokeUntil=-1;
        internal int ventTick=-1;
        internal float ventHeat;
        internal Vector3 ventOrigin;
        internal bool firstInBurst;
        internal LaserTrace beam;
        internal VentCloud steam;
#if SD_CE
        internal int winding=-1;
#endif
    }
    internal sealed class Gunnery {
        internal readonly ArmAction[] arms={new(),new()};
        internal int nextScan;
        internal IAttackTarget target;
        internal bool Automatic=>target!=null;
        internal SealedTank orders;
        internal VehiclePawn hull;
        internal Func<IntVec3,bool> safeLane;
        internal bool Clear(IntVec3 c){
            var things=hull.Map.thingGrid.ThingsListAtFast(c);
            for(int i=0;i<things.Count;i++)
                if(things[i] is Pawn p&&p!=hull&&!p.HostileTo(hull))return false;
            return true;
        }
    }

    static partial class Scene {
        static void RestoreGunnery(LiveDriver d){
            var fire=d.Fire;
            var v=fire.hull=d.Input.Vehicle;
            fire.safeLane=fire.Clear;
            fire.orders=(SealedTank)v.CompFueledTravel;
            fire.nextScan=Now+v.thingIDNumber%18;
            // Never resume a stale AI burst before rechecking the pilot, line
            // of fire and hostility. Preserve unrelated explicit aim orders.
            int old=fire.orders.automaticOrder;
            if(old<0)return;
            CancelVolley(d);
            foreach(var mount in v.CompVehicleTurrets.Turrets)
                if(mount.targetInfo.Thing?.thingIDNumber==old)mount.SetTarget(LocalTargetInfo.Invalid);
            fire.orders.automaticOrder=-1;
            d.Input.ReadTarget();
        }
        static void CancelVolley(LiveDriver d){
            var comp=d.Input.Vehicle.CompVehicleTurrets;
            var queue=NativeQueue(comp);
            if(queue==null||queue.Count==0)return;
            foreach(var entry in queue.ToArray())
                if(entry.turret==d.Input.Gun||entry.turret==d.Input.Pod)comp.DequeueTurret(entry);
        }
        static void RelinquishAuto(LiveDriver d,bool keepAim=false){
            var f=d.Fire;
            if(!f.Automatic)return;
            var mark=f.target.Thing;
            f.target=null;f.orders.automaticOrder=-1;
            f.nextScan=Now+7;
            foreach(var arm in f.arms){
                arm.firstInBurst=false;
#if SD_CE
                if(arm.winding>=0&&Now-arm.winding>=4)Play("SpinDown",f.hull.Position,.55f);
                arm.winding=-1;
#endif
            }
            if(!f.hull.Spawned)return;
            CancelVolley(d);
            if(keepAim)return;
            foreach(var mount in f.hull.CompVehicleTurrets.Turrets)
                if(mount.targetInfo.Thing==mark)mount.SetTarget(LocalTargetInfo.Invalid);
            d.Input.ReadTarget();
        }
        static bool Explosive(ArmWeapon kind)=>kind is ArmWeapon.Rockets or ArmWeapon.Autocannon or ArmWeapon.AntiTank or ArmWeapon.Lumberer or ArmWeapon.Flak;
        static string ShortName(ArmWeapon kind)=>kind switch{
            ArmWeapon.Gun=>"minigun",ArmWeapon.Rockets=>"rockets",ArmWeapon.Autocannon=>"twin AC",
            ArmWeapon.AntiTank=>"AT gun",ArmWeapon.Lumberer=>"Lumberer",ArmWeapon.Flak=>"flak",_=>"laser"
        };
        static Texture2D SuitIcon(VehiclePawn v)=>v.CompFueledTravel is SealedTank tank&&tank.factoryId!=45
            ?ContentFinder<Texture2D>.Get("UI/Patriot/Factory/EXO"+tank.factoryId):v.def.uiIcon;
        internal static Texture2D WeaponIcon(ArmWeapon kind)=>kind>=ArmWeapon.Lumberer
            ?ContentFinder<Texture2D>.Get("UI/Patriot/Factory/"+kind):TD(kind switch{
            ArmWeapon.Gun=>"Gun_Minigun",ArmWeapon.Rockets=>"SEAF_EXO45_Rocket",
            ArmWeapon.Autocannon=>"Ammo_SEAF_EXO45_AC",ArmWeapon.AntiTank=>"Ammo_SEAF_EXO45_AT",
            _=>"Gun_ChargeRifle"
        }).uiIcon;
        static Command_Toggle AutoCommand(LiveDriver d,ArmWeapon kind){
            bool rocket=Explosive(kind);
            var options=d.Fire.orders;
            var command=new Command_Toggle{
                Order=rocket?-80.5f:-80.75f,groupable=false,
                defaultLabel="Auto "+ShortName(kind),
                icon=WeaponIcon(kind),
                defaultDesc="Allow the pilot to fire the "+WeaponName(kind)+" at visible hostiles."+
                    (kind==ArmWeapon.Flak?" Holds fire near friendlies. Fragments can hit beyond the target.":
                     rocket?" Holds fire near friendlies. Explosive rounds can still miss.":"")+
                    "\n\nRequires a drafted suit. Pilot mode and manual aim take priority. Cancel aim to resume automatic fire.",
                isActive=()=>options.Automatic(kind),
                toggleAction=()=>{
                    ref bool enabled=ref options.Automatic(kind);
                    enabled=!enabled;
                    RelinquishAuto(d);
                    d.Fire.nextScan=Now+1;
                }
            };
            if(!d.Input.Has(kind,true))command.Disable("Weapon arm destroyed.");
            return command;
        }
        static bool AutomaticSocket(LiveDriver d,int i){
            var a=d.Input;
            return a.Kind(i) is not (ArmWeapon.Shield or ArmWeapon.Torch)&&a.Working(i)&&a.Socket(i).HasAmmo&&
                d.Fire.orders.Automatic(a.Kind(i));
        }
        static bool CanEngage(LiveDriver d){
            var a=d.Input;var v=a.Vehicle;var orders=d.Fire.orders;
            if(Map!=Find.CurrentMap||!LocalHull(v)||!v.Drafted||!d.Cab.Online||orders.EmptyTank||
                !AutomaticSocket(d,0)&&!AutomaticSocket(d,1))return false;
            if(d==unit&&(Piloting||SupportBusy||aimPicking||Spooling||permits[0]>0||permits[1]>0))return false;
            return Fit(Occupant(v))&&a.Lead.IsManned;
        }
        static bool Eligible(LiveDriver d,IAttackTarget candidate){
            var t=candidate?.Thing;
            var v=d.Input.Vehicle;
            if(t==null||!t.Spawned||t.Map!=Map||t==v||t is Pawn p&&(p.Dead||p.Downed||p.IsPrisoner)||
               !t.HostileTo(v)||t.Position.Fogged(Map)||candidate.ThreatDisabled(v))return false;
            var delta=(t.TrueCenter()-d.Input.Center).Yto0();
            if(delta.sqrMagnitude<3.3f*3.3f||delta.sqrMagnitude>48*48)return false;
            // VF already repeats both target requirements while tracking.
            if(!d.Fire.Automatic&&!d.Input.Accepts(t))return false;
            return GenSight.LineOfSight(v.Position,t.Position,Map,true,d.Fire.safeLane);
        }
        static bool ClearShot(LiveDriver d,int side){
            bool rocket=Explosive(d.Input.Kind(side));
            var f=d.Fire;
            var to=f.target.Thing.Position;
            var muzzle=ExitFor(f.hull,side,f.hull.DrawPos).ToIntVec3();
            if(!muzzle.InBounds(Map)||!f.Clear(muzzle)||!f.Clear(to)||
                !GenSight.LineOfSight(muzzle,to,Map,false,f.safeLane))return false;
            if(!rocket)return true;
            // Give friendly pawns a buffer around both profiles' impact area.
            int n=GenRadial.NumCellsInRadius(2.6f);
            for(int i=0;i<n;i++){
                var c=to+GenRadial.RadialPattern[i];
                if(c.InBounds(Map)&&!f.Clear(c))return false;
            }
            return true;
        }
        static void Acquire(LiveDriver d){
            var a=d.Input;var f=d.Fire;
            f.nextScan=Now+18;
            int nearest=int.MaxValue;
            IAttackTarget chosen=null;
            foreach(var candidate in Map.attackTargetsCache.TargetsHostileToColony){
                var t=candidate.Thing;
                int dist=t.Position.DistanceToSquared(f.hull.Position);
                if(dist>=nearest||dist>49*49||!Eligible(d,candidate))continue;
                nearest=dist;
                chosen=candidate;
            }
            f.target=chosen;
            if(!f.Automatic)return;
            var mark=f.target.Thing;
            f.orders.automaticOrder=mark.thingIDNumber;
            var old=a.Center+Quaternion.Euler(0,a.Lead.TurretRotation,0)*Vector3.forward*12;
            a.Assign(mark);d.Retarget(old);
        }
        static void AutoTick(LiveDriver d){
            var f=d.Fire;var a=d.Input;
            if(!f.Automatic){
                if(Now<f.nextScan||a.Gun.targetInfo.IsValid||a.Pod.targetInfo.IsValid||a.Gun.queuedToFire||a.Pod.queuedToFire)return;
                if(!CanEngage(d)){f.nextScan=Now+18;return;}
                Acquire(d);
                return;
            }
            if(!CanEngage(d)||!Eligible(d,f.target)||!a.Targeted||a.Lead.targetInfo.Thing!=f.target.Thing||
               a.Gun.queuedToFire&&!ClearShot(d,0)||
               a.Pod.queuedToFire&&!ClearShot(d,1)){
                RelinquishAuto(d);return;
            }
            for(int i=0;i<2;i++){
                if(!Locked(d,i))continue;
                var mount=a.Socket(i);
                if(!AutomaticSocket(d,i)||mount.queuedToFire||!mount.ReadyToFire||mount.OnCooldown||
                   !f.orders.Cannons[i].Ready(a.Kind(i),Now,2))continue;
                if(a.Kind(i)==ArmWeapon.Flak){
                    if(f.orders.FactoryReady(a.Kind(i),i,Now)&&ClearShot(d,i))FireFactory(d,i);
                    continue;
                }
                if(a.Kind(i)==ArmWeapon.GatlingLaser){
                    // A pulse applies damage immediately. A second automatic
                    // socket must not spend a shot on a newly downed pawn.
                    if(ClearShot(d,i)&&PulseArm(d,i)&&!Eligible(d,f.target)){
                        RelinquishAuto(d);return;
                    }
                    continue;
                }
#if SD_CE
                if(a.Kind(i)==ArmWeapon.Gun){
                    var arm=f.arms[i];
                    if(arm.winding<0){
                        arm.winding=Now;
                        Play("SpinUp",f.hull.Position);
                    }
                    d.Pose.Spin[i]+=WindDegrees(Now-arm.winding);
                    if(Now-arm.winding<SpinTime-2)continue;
                }
#endif
                mount.StartTicking();
            }
        }
        static bool AdmitAuto(LiveDriver d,VehicleTurret mount){
            var f=d.Fire;int i=mount==d.Input.Gun?0:1;
            if(d.Input.Socket(i)!=mount||!AutomaticSocket(d,i)||!CanEngage(d)||!Locked(d,i)||
               !mount.IsManned||mount.TurretDisabled||mount.queuedToFire||
               mount.targetInfo.Thing!=f.target.Thing||!Eligible(d,f.target)||!ClearShot(d,i))return false;
            if(Explosive(d.Input.Kind(i)))return true;
            if(d.Input.Kind(i)!=ArmWeapon.Gun)return false;
            var arm=f.arms[i];
#if SD_CE
            if(arm.winding<0||Now-arm.winding<SpinTime-1)return false;
            arm.winding=-1;
#endif
            arm.firstInBurst=true;
            return true;
        }
    }
}
