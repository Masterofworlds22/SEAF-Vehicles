using System;
using HarmonyLib;
using Verse;
using Vehicles;
using UnityEngine;
using Patriot.Walker;
namespace Patriot
{
    // Bind the position API once. Never write the body, route, speed or heading.
    internal sealed class VehicleInput
    {
        const string Physics="CH4AcKO3.VehicleTurretStabilizer.";
        delegate bool Pose(VehiclePawn v,out Vector2 pos,out float heading,out Vector2 suspension);
        delegate bool IsMoving(VehiclePawn v);
        static readonly Type Engine=AccessTools.TypeByName(Physics+"VehiclePhysicsEngine");
        static readonly Pose ReadBody=AccessTools.Method(Engine,"TryGetContinuousPose").CreateDelegate<Pose>();
        static readonly IsMoving ReadMotion=AccessTools.Method(Engine,"IsPhysicsMoving").CreateDelegate<IsMoving>();
        internal static bool Walking(VehiclePawn v)=>v.vehiclePather.Moving||ReadMotion(v);
        public readonly VehiclePawn Vehicle;
        public readonly VehicleTurret Gun, Pod;
        readonly ArmorState armor;
        internal Loss Damage{get;private set;}
        internal Loss Failed=>armor.Failed;
        internal Loss Worn=>armor.Worn;
        internal void ReadDamage()=>Damage=armor.Read();
        internal bool Limping=>(Damage&Loss.Legs)!=0;
        // Gun and Pod are VF socket identities retained for save compatibility.
        internal VehicleTurret Socket(int i)=>i==0?Gun:Pod;
        internal ArmWeapon Kind(int i)=>((SealedTank)Vehicle.CompFueledTravel).Installed(i);
        internal bool Has(ArmWeapon w,bool workingOnly=false)=>
            Kind(0)==w&&(!workingOnly||Working(0))||Kind(1)==w&&(!workingOnly||Working(1));
        // An intact shield can still bash with the other arm blown off.
        // Never ask the inert mount for a firing solution.
        internal bool GunOK=>Working(0)&&Kind(0)!=ArmWeapon.Shield;
        internal bool PodOK=>Working(1)&&Kind(1)!=ArmWeapon.Shield;
        internal bool Working(int i)=>(Damage&(i==0?Loss.Gun:Loss.Rockets))==0&&Kind(i)!=ArmWeapon.Empty;
        internal bool Armed=>GunOK||PodOK;
        internal VehicleTurret Lead=>GunOK?Gun:Pod;
        internal bool Aligned=>(!GunOK||Gun.TargetLocked&&Gun.RotationAligned)&&
            (!PodOK||Pod.TargetLocked&&Pod.RotationAligned);
        internal bool Accepts(LocalTargetInfo target)=>Armed&&
            (!GunOK||TargetingHelper.TargetMeetsRequirements(Gun,target,out _))&&
            (!PodOK||TargetingHelper.TargetMeetsRequirements(Pod,target,out _));
        internal void Assign(LocalTargetInfo target){
            if(GunOK)Gun.SetTarget(target);
            if(PodOK)Pod.SetTarget(target);
            ReadTarget();
        }
        internal static bool ArmorPose(VehiclePawn v,out Vector2 pos,out float heading,out Vector2 suspension){
            bool found=ReadBody(v,out pos,out heading,out suspension);
            if(!Scene.ArmorHeading(v,out float angle))return found;
            if(!found){var p=v.TrueCenter();pos=new Vector2(p.x,p.z);suspension=Vector2.zero;}
            heading=angle;return true;
        }
        public Vector3 Center,Delta,Point;
        public bool Physical,Moving,Targeted;
        public float Heading,Angle;

        public VehicleInput(VehiclePawn vehicle) {
            Vehicle=vehicle;
            armor=new ArmorState(vehicle.statHandler);
            Gun=vehicle.CompVehicleTurrets.GetTurret("rotary");
            Pod=vehicle.CompVehicleTurrets.GetTurret("rockets");
            Center=vehicle.TrueCenter().WithY(0);
            Sample();
        }
        public void Sample() {
            ReadDamage();
            var previous=Center;
            Physical=ReadBody(Vehicle,out var pos,out var heading,out _);
            Center=Physical?new Vector3(pos.x,0,pos.y):Vehicle.TrueCenter().WithY(0);
            Heading=Physical?heading:Vehicle.FullRotation.AsAngle;
            Delta=Center-previous;
            Moving=ReadMotion(Vehicle);
            ReadTarget();
        }
        public void ReadTarget() {
            var a=Lead.targetInfo;
            Targeted=Armed&&a.IsValid&&(!GunOK||!PodOK||a==Pod.targetInfo);
            if(Targeted) {
#if SD_CE
                if(!Scene.ManualPoint(Lead,a,out Point))
#endif
                    Point=a.CenterVector3.WithY(0);
                var d=Point-Center;
                Angle=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
            }
        }
    }
}
