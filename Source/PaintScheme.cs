using System;
using System.Numerics;

namespace Patriot.Walker {
    internal enum PaintZone { Chassis,Panels,Accent,LeftArm,LeftAccent,RightArm,RightAccent }

    // A zero field follows its parent. The extra bit distinguishes a deliberate
    // black swatch from an absent value in an older save. Keep the links, not
    // just their current colors, so repainting a chassis respects pinned arms.
    internal readonly record struct PaintScheme(int Chassis,int Panels,int Accent,
        int LeftArm,int LeftAccent,int RightArm,int RightAccent) {
        internal const int Explicit=0x1000000;
        internal static int Store(int rgb)=>Explicit|(rgb&0xffffff);
        internal static int Valid(int value)=>value is >=Explicit and <2*Explicit?value:0;
        internal int Raw(PaintZone zone)=>zone switch {
            PaintZone.Chassis=>Chassis,PaintZone.Panels=>Panels,PaintZone.Accent=>Accent,
            PaintZone.LeftArm=>LeftArm,PaintZone.LeftAccent=>LeftAccent,
            PaintZone.RightArm=>RightArm,PaintZone.RightAccent=>RightAccent,
            _=>throw new ArgumentOutOfRangeException(nameof(zone))
        };
        internal PaintScheme With(PaintZone zone,int color)=>zone switch {
            PaintZone.Chassis=>this with {Chassis=color},PaintZone.Panels=>this with {Panels=color},
            PaintZone.Accent=>this with {Accent=color},PaintZone.LeftArm=>this with {LeftArm=color},
            PaintZone.LeftAccent=>this with {LeftAccent=color},PaintZone.RightArm=>this with {RightArm=color},
            PaintZone.RightAccent=>this with {RightAccent=color},
            _=>throw new ArgumentOutOfRangeException(nameof(zone))
        };
        internal int Resolve(PaintZone zone){
            int value=Raw(zone);
            if(value!=0)return value;
            if(Panels!=0&&zone is PaintZone.LeftArm or PaintZone.RightArm)return Panels;
            if(Accent!=0&&zone is PaintZone.LeftAccent or PaintZone.RightAccent)return Accent;
            return Chassis;
        }
    }

    // Resolve inheritance once for the draw. The immutable swatches contain
    // display RGB. Only the renderer converts to Unity's packed ABGR.
    internal readonly struct PaintMask {
        readonly int body,panels,trim,right,left,rightTrim,leftTrim;
        internal readonly bool active;
        internal PaintMask(in PaintScheme scheme){
            active=scheme!=default;
            body=scheme.Chassis;
            panels=scheme.Resolve(PaintZone.Panels);
            trim=scheme.Resolve(PaintZone.Accent);
            right=scheme.Resolve(PaintZone.RightArm);left=scheme.Resolve(PaintZone.LeftArm);
            rightTrim=scheme.Resolve(PaintZone.RightAccent);leftTrim=scheme.Resolve(PaintZone.LeftAccent);
        }
        int Shell(int side)=>side==0?right:side==1?left:body;
        int Stripe(int side)=>side==0?rightTrim:side==1?leftTrim:trim;
        // Preserve the original light and dark facets. The roof is the reference
        // brightness. Steel keeps its lower values and all bare weld beads.
        static uint Tint(int swatch,uint original,int level){
            if(swatch==0)return original;
            uint k=(uint)Math.Min(level,128),rgb=(uint)swatch;
            uint r=((rgb>>16)&255)*k+64,g=((rgb>>8)&255)*k+64,b=(rgb&255)*k+64;
            return 0xff000000u|(r>>7)|((g>>7)<<8)|((b>>7)<<16);
        }
        internal uint Stock(int side,int joint,byte detail,Vector3 p,byte tag,uint stock,uint finish){
            // The donor socket is already reflected by Section.Show. Never
            // infer which arm owns a pixel from screen position or donor X.
            // At half hull health the entire cab is replaced by detail 10.
            // Its intact faces use one darker shade. Leave exposed tears,
            // severed sockets, fuel hardware and all other damage pieces bare.
            if(detail==10&&joint==1)stock=Livery.Paint(1,p,0,out tag);
            else if(detail>=10)return finish;
            if(tag is 28 or 4 or 3){
                if(joint==3&&detail!=0)return finish; // rocket heads and sockets
                if(stock==0xff31c6f5u)return Tint(Stripe(side),finish,128);
            }else if(joint is 4 or 14){
                if(p.Y<=.5f)return finish;
                if(stock==0xff31c6f5u)return Tint(trim,finish,128);
                if(stock is not (0xff696867 or 0xff545251))return finish;
                return Tint(panels,finish,(int)(finish&255));
            }else if(tag==27){
                if(stock==0xff31c6f5u)return Tint(trim,finish,128);
                if(Livery.Hatch(p.X,p.Y)<0)return finish;
            }else if(tag==2){
                float x=MathF.Abs(p.X+.034f);
                if(p.Y>.82f&&p.Z>3.03f&&x<.36f||p.Y<-.91f&&x<.73f)return finish;
                if(stock==0xff41403eu&&p.Z<2.92f)return Tint(body,finish,(int)(finish&255));
            }else return finish;
            if(stock is not (0xff807e7c or 0xff696867 or 0xff545251))return finish;
            return Tint(Shell(side),finish,(int)(finish&255));
        }
        // An armor kit consists of hull panels, leg guards, stock pauldrons
        // and independent caps for the three modular weapons.
        internal uint Plate(int slot,byte tag,uint c){
            int side=slot!=0?(slot-1)/2:tag>=PlateLayout.LeftArm?1:tag>=PlateLayout.RightArm?0:-1;
            if(c is 0xff3bade9 or 0xff31c5f5 or 0xff29afe1 or 0xff59d7ff or 0xff2bb7ea)
                return Tint(Stripe(side),c,128);
            // Rivets, cut edges, grille recesses and the backing stay metal.
            if((c&255)<72||c is 0xffc4d0d5 or 0xff525253 or 0xff9fa6a8 or 0xffa5a8a8 or 0xff878281 or 0xff565251)
                return c;
            int swatch=side<0&&tag>=PlateLayout.LeftLeg?panels:Shell(side);
            return Tint(swatch,c,(int)(c&255));
        }
        internal uint FactoryBand(int side,uint c)=>Tint(Stripe(side),c,128);
        internal uint Housing(int side,uint c)=>Tint(Shell(side),c,(int)(c&255));
        internal uint ArmBand(int side,ArmWeapon kind,int part,int tag,uint c){
            // AT shells use some of the same pigments as the drum stripe.
            // Require both paint material and a matching external fitting.
            if(c is not (0xff31c6f5 or 0xff33bdf0 or 0xff39a6e1 or 0xff3bade9 or 0xff2a7eb6 or 0xff226192 or 0xff34bdf2 or 0xff188ec2))
                return c;
            bool band=kind switch {
                ArmWeapon.Autocannon=>part==1&&tag==1||part==2&&tag is 17 or 18,
                ArmWeapon.AntiTank=>(part,tag) is (0,0) or (7,5) or (13,10) or (16,9),
                ArmWeapon.GatlingLaser=>part==0&&tag==0||part==1&&tag is 2 or 11,
                _=>false
            };
            return band?Tint(Stripe(side),c,Math.Min(128,(int)(c&255)*128/235)):c;
        }
    }
}
