using Patriot.Walker;

namespace Patriot {
    // The delivery, the workshop and the landing share one source of factory
    // fittings. Model numbers are independent of SD registration slots.
    internal static class Exosuits {
        internal static string Model(int id)=>id switch{
            49=>"Emancipator",51=>"Lumberer",55=>"Breakthrough",_=>"Patriot"
        };
        internal static string Name(int id)=>id switch{
            49=>"EXO-49 Emancipator",51=>"EXO-51 Lumberer",55=>"EXO-55 Breakthrough",_=>"EXO-45 Patriot"
        };
        internal static ArmWeapon Arm(int id,int side)=>id switch{
            49=>ArmWeapon.Autocannon,
            51=>side==0?ArmWeapon.Lumberer:ArmWeapon.Torch,
            55=>side==0?ArmWeapon.Flak:ArmWeapon.Shield,
            _=>side==0?ArmWeapon.Gun:ArmWeapon.Rockets
        };
        static PaintScheme Colors(int body,int stripe)=>new(PaintScheme.Store(body),0,PaintScheme.Store(stripe),0,0,0,0);
        internal static PaintScheme Finish(int id)=>id switch{
            49=>Colors(0xfad538,0x1e2022),51=>Colors(0xb7ac9e,0xf5a832),55=>Colors(0x687f90,0xf5c631),_=>default
        };
    }
}
