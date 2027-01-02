#if RIMWORLD_1_7
using Verse;
using Verse.AI;
using Verse.Sound;

namespace Patriot {
    static partial class Scene {
        internal static void ServiceSound(Vehicles.VehiclePawn hull,string key){
            // An active job can tick once during load before Scene.Frame
            // binds the fleet. The hull already owns its position and map.
            if(hull.Spawned&&hull.Map==Find.CurrentMap)
                DefDatabase<SoundDef>.GetNamed(SoundPrefix+key).PlayOneShot(SoundInfo.InMap(hull));
        }
    }

    // Only the time already spent loading at the hull moves the equipment.
    // The job is authoritative. No persistent flags, map scans or extra toils.
    public sealed partial class JobDriver_RearmPatriot {
        const int AutoLength=672,TankLength=704;
        // 0.1.21.14 and earlier had no factory presentation. Preserve the
        // original remaining ticks on an already-running wait after load.
        enum Sequence:byte { Legacy,Original,Cassette,Can,BothCans }
        Sequence sequence=Sequence.Original;
        bool Animated=>sequence is Sequence.Cassette or Sequence.Can or Sequence.BothCans;
        int ServiceLength=>sequence switch{
            Sequence.Cassette or Sequence.Can=>Walker.LumbererLoad.SingleTicks,
            Sequence.BothCans=>Walker.LumbererLoad.DoubleTicks,
            _=>OriginalLength
        };
        int OriginalLength=>job.GetTarget(Ammo).Thing?.def.defName switch{
            "Ammo_SEAF_EXO45_AC"=>job.count==1?AutoLength-260:AutoLength,
            "Ammo_SEAF_EXO45_AT"=>TankLength-(6-System.Math.Clamp(job.count,1,6))*54,
            _=>Walker.Loader.Duration
        };
        internal void Progress(int hand,out int tick,out int amount){
            tick=amount=0;
            if(!Serving(out bool left,out _)||hand!=(left?1:0))return;
            int length=ServiceLength;
            if(length==Walker.Loader.Duration)return;
            tick=System.Math.Clamp(length-ticksLeftThisToil+(Animated?1:0),1,length);
            amount=System.Math.Min(job.count,pawn.carryTracker.CarriedThing.stackCount);
            if(Animated)
                amount=System.Math.Min(amount,Rearm.Socket(Suit,job.dutyTag).need);
        }
        Toil work;
        SealedTank owner;
        void BindService(){
            if(Suit?.CompFueledTravel is not SealedTank tank)return;
            owner=tank;
            tank.Service=this;
        }
        void BeginService(){
            BindService();
            var item=pawn.carryTracker.CarriedThing;
            if(owner!=null&&PortFor(item,out var slot)&&slot.arm!=null){
                // Wait starts after pickup, when the delivered stack is known.
                // The flamethrower and roof gun both use chemfuel.
                int n=System.Math.Min(slot.need,System.Math.Min(job.count,item.stackCount));
                sequence=owner.Installed(slot.tag==Rearm.Left?1:0) switch{
                    ArmWeapon.Lumberer=>Sequence.Cassette,
                    ArmWeapon.Torch=>n>Walker.LumbererLoad.CanUnits?Sequence.BothCans:Sequence.Can,
                    _=>Sequence.Original
                };
                if(Animated)work.defaultDuration=ticksLeftThisToil=ServiceLength;
            }
            if(ServiceLength==Walker.Loader.Duration)Cue("RearmFeedOutMove","RearmRackOutMove");
        }
        // One game-tick callback. Do not dispatch from painting, which can
        // repeat while paused, happen off-thread or skip a distant vehicle.
        void ServiceTick(){
            int duration=ServiceLength;
            if(Animated){
                var cue=Walker.LumbererLoad.Cue(duration-ticksLeftThisToil,sequence==Sequence.Cassette,sequence==Sequence.BothCans);
                if(cue!=null&&Serving(out _,out _))Scene.ServiceSound(Suit,cue);
                return;
            }
            if(duration!=Walker.Loader.Duration){
                int elapsed=duration-ticksLeftThisToil;
                // Partial jobs only index chambers or replace cylinders that
                // received stock. Do not play the unused cartridge strikes.
                if(duration==AutoLength||duration==AutoLength-260)
                    Chunks(elapsed-56,"ACR",duration==AutoLength?24:11);
                else if(duration==TankLength)Chunks(elapsed-59,"ATR",25);
                else{
                    Chunks(elapsed-59,"ATR",4);
                    Chunks(elapsed-155,"ATI",3);
                    int seats=6-(TankLength-duration)/54;
                    for(int k=0;k<seats;k++)Chunks(elapsed-175-54*k,"ATS",3);
                    Chunks(elapsed-(515-(TankLength-duration)),"ATR",6,19);
                }
                return;
            }
            const int length=Walker.Loader.Duration,travel=Walker.Loader.Travel,lead=3;
            switch(ticksLeftThisToil){
                case length-travel+lead:Cue("RearmFeedOutLatch","RearmRackOutLatch");break;
                case travel:Cue("RearmFeedInMove","RearmRackInMove");break;
                case lead:Cue("RearmFeedInLatch","RearmRackInLatch");break;
            }
        }
        void Chunks(int offset,string name,int count,int start=0){
            if(offset>=0&&offset%24==0&&offset/24<count&&Serving(out _,out _))
                Scene.ServiceSound(Suit,name+(start+offset/24).ToString("00"));
        }
        void Cue(string feed,string rack){
            if(Serving(out _,out bool rockets))Scene.ServiceSound(Suit,rockets?rack:feed);
        }
        void EndService(){
            if(owner?.Service==this)owner.Service=null;
            owner=null;
        }
        public override void ExposeData(){
            Scribe_Values.Look(ref sequence,"seafLumbererService",Sequence.Legacy);
            base.ExposeData();
            if(Scribe.mode!=LoadSaveMode.PostLoadInit)return;
            if(!ended&&work!=null&&ReferenceEquals(CurToil,work)){
                BindService();
                if(Animated)work.defaultDuration=ServiceLength;
            }else if(sequence==Sequence.Legacy)sequence=Sequence.Original;
        }
        bool Serving(out bool left,out bool rockets){
            left=rockets=false;
            if(ended||pawn?.jobs?.curDriver!=this||work==null||!ReferenceEquals(CurToil,work)||
               Suit is not { } v||owner!=v.CompFueledTravel||!Rearm.Parked(v))return false;
            var item=pawn.carryTracker?.CarriedThing;
            if(item==null||item!=job.GetTarget(Ammo).Thing)return false;
            if(!PortFor(item,out var slot)||slot.arm==null)return false;
            left=slot.tag==Rearm.Left;
            var weapon=owner.Installed(left?1:0);
            rockets=weapon==ArmWeapon.Rockets;
            return sequence switch{
                Sequence.Cassette=>weapon==ArmWeapon.Lumberer,
                Sequence.Can or Sequence.BothCans=>weapon==ArmWeapon.Torch,
                _=>weapon<ArmWeapon.Lumberer
            };
        }
        internal sbyte Extension=>ServiceLength==Walker.Loader.Duration&&Serving(out bool left,out _)?Walker.Loader.Stroke(ticksLeftThisToil,left):(sbyte)0;
    }
}
#endif
