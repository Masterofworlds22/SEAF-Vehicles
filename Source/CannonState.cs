using System;
using Verse;
using Vehicles;
using Patriot.Walker;

namespace Patriot {
    // One ledger per socket. VF owns the fitted ammunition. The two integer
    // reserves exist only while their respective physical guns are parked.
    internal sealed class CannonState {
        internal int Autocannon,AntiTank,NextBore;
        internal const int Limit=75,LockLength=240,HeavyInterval=150,Recovery=59;
        // Both heavy guns share a socket cooldown. Only the gun that fired
        // owns the recoil, including after a refit during that cooldown.
        ArmWeapon heavySource=ArmWeapon.Empty;
        internal int HeavyAge(ArmWeapon kind,int tick)=>
            atReady>0&&kind==heavySource?tick-(atReady-HeavyInterval):-1;
        internal bool Braced(ArmWeapon fitted,int tick)=>
            fitted==ArmWeapon.AntiTank&&HeavyAge(fitted,tick) is >=0 and <=Recovery;
        internal int Shots,LockUntil;
        internal int acReady,atReady,laserReady;
        int lastCannon=-100,lastPulse=-100,coolAt,opened=-1,station,period;
        internal int Drive=-1,Sequence;
        internal static int Gap(int index)=>index switch{
            0=>36,1=>35,2=>33,3=>30,4=>26,5=>23,6=>20,7=>17,8=>14,9=>12,
            10=>10,11=>9,12=>8,13=>7,14=>6,15=>5,_=>4
        };
        internal void Expose(string key,ArmWeapon fitted){
            Scribe_Values.Look(ref Autocannon,key+"ReserveAC");
            Scribe_Values.Look(ref AntiTank,key+"ReserveAT");
            Scribe_Values.Look(ref NextBore,key+"NextBore");
            Scribe_Values.Look(ref acReady,key+"ACReady");
            Scribe_Values.Look(ref atReady,key+"ATReady");
            Scribe_Values.Look(ref heavySource,key+"HeavySource",ArmWeapon.Empty);
            Scribe_Values.Look(ref Shots,key+"Heat");
            Scribe_Values.Look(ref LockUntil,key+"ThermalLock");
            Scribe_Values.Look(ref laserReady,key+"LaserReady");
            Scribe_Values.Look(ref coolAt,key+"CoolAt");
            Scribe_Values.Look(ref opened,key+"Vent",-1);
            Scribe_Values.Look(ref station,key+"Lens");
            Scribe_Values.Look(ref lastPulse,key+"RotorStart",-100);
            Scribe_Values.Look(ref period,key+"RotorPeriod");
            if(Scribe.mode==LoadSaveMode.LoadingVars){
                // Older saves only stored the deadline. Use the saved arm
                // before VF reapplies upgrades, never the chassis model.
                if(heavySource==ArmWeapon.Empty&&atReady>0&&fitted is (ArmWeapon.AntiTank or ArmWeapon.Lumberer))
                    heavySource=fitted;
                NextBore&=1;
                station=Math.Clamp(station,0,5);
                period=Math.Clamp(period,0,36);
                Shots=Math.Clamp(Shots,0,Limit);
            }
        }
        internal void ResetMotion(){
            lastCannon=lastPulse=-100;
            Drive=-1;Sequence=0;period=0;
        }
        // A new VF trigger has two stages. It can start ticking before the
        // next eligible launch, but it must still pass the actual firing gate.
        internal bool Ready(ArmWeapon weapon,int tick,int lead=0)=>weapon switch{
            ArmWeapon.Autocannon=>tick+lead>=acReady,
            ArmWeapon.AntiTank or ArmWeapon.Lumberer=>tick+lead>=atReady,
            ArmWeapon.GatlingLaser=>tick>=laserReady&&tick>=LockUntil&&Shots<Limit,
            _=>true
        };
        internal void Launch(ArmWeapon weapon,int tick){
            lastCannon=tick;
            if(weapon==ArmWeapon.Autocannon){
                NextBore^=1;
                acReady=tick+30;
            }else{
                heavySource=weapon;
                atReady=tick+HeavyInterval;
            }
        }
        // Gameplay stays locked for the entire purge. Show the heat dropping
        // all the way through the last flap closure.
        internal int DisplayHeat(int tick)=>LockUntil>0?
            Math.Clamp(((LockUntil-tick)*Limit+LockLength-1)/LockLength,0,Limit):Shots;
        internal void Cool(int tick){
            if(LockUntil>0){
                if(tick<LockUntil)return;
                LockUntil=Shots=period=0;
                opened=-1;
                return;
            }
            if(Shots==0||tick<coolAt)return;
            // Brief pauses retain heat. Longer pauses recover ten pulses/s.
            int loss=Math.Min(Shots,1+(tick-coolAt)/6);
            Shots-=loss;coolAt+=loss*6;
            if(Shots<4)opened=-1;
        }
        internal int Pulse(int tick){
            if(Drive<0){Drive=tick;Sequence=0;}
            period=Gap(Sequence++);
            lastPulse=tick;laserReady=tick+period;
            // station is the destination of the interval. The last pulse
            // coasts one complete turn from the previous destination.
            if(Shots+1<Limit)station=(station+1)%6;
            coolAt=tick+45;
            if(++Shots==4)opened=tick;
            if(Shots==Limit){
                LockUntil=tick+LockLength;
                Drive=-1;Sequence=0;
            }
            return period;
        }
        internal ArmFrame Frame(ArmWeapon kind,int hand,int tick,VehicleTurret mount,JobDriver_RearmPatriot service){
            if(kind==ArmWeapon.GatlingLaser){
                int purge=LockUntil<=tick?0:Math.Clamp(tick-LockUntil+LockLength+1,1,LockLength);
                int heat=DisplayHeat(tick);
                int open=opened<0?0:Math.Clamp(tick-opened+1,0,25);
                int advance=period==0?0:Math.Clamp(tick-lastPulse+1,1,period+1);
                int lens=period>0&&purge==0?(station+5)%6:station;
                return new ArmFrame(0,0,0,0,0,heat,open,purge,lens,advance,period);
            }
            if(kind<ArmWeapon.Autocannon||kind>=ArmWeapon.Lumberer)return default;
            bool ac=kind==ArmWeapon.Autocannon;
            int age=ac?tick-lastCannon:HeavyAge(kind,tick);
            int recoil=age<0||age>=(ac?28:64)?0:age+1;
            int bore=ac&&recoil!=0?1-NextBore:ac?NextBore:0;
            int job=0,incoming=0;
            service?.Progress(hand,out job,out incoming);
            return new ArmFrame(bore,recoil,job,mount.shellCount,incoming,0,0,0,0,0,0);
        }
    }
    internal sealed partial class LiveDriver {
        void SampleArms(int tick){
            var fuel=(SealedTank)Input.Vehicle.CompFueledTravel;
            for(int i=0;i<2;i++){
                var kind=Input.Kind(i);
                Pose.Arms[i].frame=fuel.Cannons[i].Frame(kind,i,tick,Input.Socket(i),fuel.Service);
                Pose.Arms[i].Factory=fuel.FactoryAt(kind,i,tick,Cab,Input.Socket(i));
            }
        }
    }
}
