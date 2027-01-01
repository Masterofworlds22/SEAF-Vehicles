using System;
using System.Runtime.CompilerServices;
using Vehicles;
using Patriot.Walker;

namespace Patriot {
    // VF caches stats by pawn. A strafe belongs to the hull, regardless of
    // which one the player currently has selected. Worker reads stay safe.
    public sealed class GaitSpeed:VehicleStatPart {
        sealed class Factor { internal volatile float value=1,power=1; }
        static readonly ConditionalWeakTable<VehiclePawn,Factor> factors=new();
        internal static void Attach(VehiclePawn v){
            factors.GetOrCreateValue(v);
            // VF also caches the overall condition separately from component
            // health. Recompute both once on registration without repairing parts.
            v.statHandler.MarkAllDirty();
        }
        internal const float ChemfuelPower=.8f;
        internal static void SetPower(VehiclePawn v,bool converted){
            factors.GetOrCreateValue(v).power=converted ? ChemfuelPower : 1f;
            v.statHandler.MarkStatDirty(VehicleStatDefOf.MoveSpeed);
        }
        internal const float LimpRate=.65f;
        internal static float Rate(float side,Loss damage)=>
            (1-.25f*side*side)*((damage&Loss.Legs)!=0?LimpRate:1f);
        internal static void Update(VehiclePawn vehicle,Stride p){
            float side=p.Moving?MathF.Sin((p.Course-p.Hips)*(MathF.PI/180)):0;
            float next=Rate(side,p.Damage);
            var factor=factors.GetOrCreateValue(vehicle);
            if(Math.Abs(next-factor.value)<.0025f)return;
            factor.value=next;
            vehicle.statHandler.MarkStatDirty(VehicleStatDefOf.MoveSpeed);
        }
        public override float TransformValue(VehiclePawn v,float value)=>
            v!=null&&factors.TryGetValue(v,out var f)?value*f.value*f.power:value;
        public override string ExplanationPart(VehiclePawn v)=>
            v!=null&&factors.TryGetValue(v,out var f)?"Exosuit gait × "+f.value.ToString("0.000")+
                (f.power<1?"\nChemfuel engine × "+f.power.ToString("0.00"):""):null;
    }
}
