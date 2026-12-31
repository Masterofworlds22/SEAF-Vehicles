#if RIMWORLD_1_7
using Verse;
using Verse.AI;

namespace Patriot {
    static partial class Scene {
        internal static void ServiceSound(Vehicles.VehiclePawn hull,string key){
            if(hull.Spawned&&hull.Map==Map)Play(key,hull.Position);
        }
    }

    // Only the time already spent loading at the hull moves the equipment.
    // The job is authoritative. No persistent flags, map scans or extra toils.
    public sealed partial class JobDriver_RearmPatriot {
        Toil work;
        SealedTank owner;
        void BindService(){
            if(Suit?.CompFueledTravel is not SealedTank tank)return;
            owner=tank;
            tank.Service=this;
        }
        void BeginService(){
            BindService();
            Cue("RearmFeedOutMove","RearmRackOutMove");
        }
        // One game-tick callback. Do not dispatch from painting, which can
        // repeat while paused, happen off-thread or skip a distant vehicle.
        void ServiceTick(){
            const int length=Walker.Loader.Duration,travel=Walker.Loader.Travel,lead=3;
            switch(ticksLeftThisToil){
                case length-travel+lead:Cue("RearmFeedOutLatch","RearmRackOutLatch");break;
                case travel:Cue("RearmFeedInMove","RearmRackInMove");break;
                case lead:Cue("RearmFeedInLatch","RearmRackInLatch");break;
            }
        }
        void Cue(string feed,string rack){
            if(Serving(out _,out bool rockets))Scene.ServiceSound(Suit,rockets?rack:feed);
        }
        void EndService(){
            if(owner?.Service==this)owner.Service=null;
            owner=null;
        }
        public override void ExposeData(){
            base.ExposeData();
            if(Scribe.mode==LoadSaveMode.PostLoadInit&&!ended&&work!=null&&ReferenceEquals(CurToil,work))BindService();
        }
        bool Serving(out bool left,out bool rockets){
            left=rockets=false;
            if(ended||pawn?.jobs?.curDriver!=this||work==null||!ReferenceEquals(CurToil,work)||
               Suit is not { } v||owner!=v.CompFueledTravel||!Rearm.Parked(v))return false;
            var item=pawn.carryTracker?.CarriedThing;
            if(item==null||item!=job.GetTarget(Ammo).Thing)return false;
            if(!PortFor(item,out var slot)||slot.arm==null)return false;
            left=slot.tag==Rearm.Left;
            rockets=owner.Installed(left?1:0)==ArmWeapon.Rockets;
            return true;
        }
        internal sbyte Extension=>Serving(out bool left,out _)?Walker.Loader.Stroke(ticksLeftThisToil,left):(sbyte)0;
    }
}
#endif
