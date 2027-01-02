using Patriot.Walker;
using SuperDestroyer;
using Vehicles;

namespace Patriot {
    // Optional renderers use this on the game thread. No game state, raster
    // resources or mutable paint objects are handed to the caller.
    public static class ExosuitAPI {
        public static bool TryGetFactoryId(StratagemKind kind,out int factoryId)=>
            VehicleStratagems.TryModel(kind,out factoryId);

        public static void RefreshVisualState(object driver){
            if(driver is LiveDriver live)live.RefreshVisualState();
        }

        public static bool TryGetConfiguration(VehiclePawn vehicle,out ExosuitConfiguration configuration){
            if(vehicle?.CompFueledTravel is SealedTank tank){
                configuration=new ExosuitConfiguration(tank);
                return true;
            }
            configuration=default;
            return false;
        }
    }

    public readonly struct ExosuitConfiguration {
        public readonly int FactoryId;
        public readonly ArmWeapon RightArm,LeftArm;
        public readonly string Roof,Armor;
        public readonly bool Steel,Seamless,Chemfuel,Rearm;
        // Resolved 0xRRGGBB, or -1 to retain the model's own material.
        // Mask bits 0..6 follow the fields below, one for each explicit override.
        public readonly int Chassis,Panels,Accent,LeftColor,LeftAccent,RightColor,RightAccent;
        public readonly int OverrideMask;
        internal ExosuitConfiguration(SealedTank t){
            FactoryId=t.factoryId;
            RightArm=t.Installed(0);LeftArm=t.Installed(1);
            Roof=t.Station.ToString();Armor=t.plates.ToString();
            Steel=t.steel;Seamless=t.seamless;Chemfuel=t.Chemfuel;Rearm=t.rearm;
            var p=t.Paint;
            int mask=0;
            int Color(PaintZone z){
                if(p.Raw(z)!=0)mask|=1<<(int)z;
                int value=p.Resolve(z);
                return value==0?-1:value&0xffffff;
            }
            Chassis=Color(PaintZone.Chassis);Panels=Color(PaintZone.Panels);Accent=Color(PaintZone.Accent);
            LeftColor=Color(PaintZone.LeftArm);LeftAccent=Color(PaintZone.LeftAccent);
            RightColor=Color(PaintZone.RightArm);RightAccent=Color(PaintZone.RightAccent);
            OverrideMask=mask;
        }
    }
}
