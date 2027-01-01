#if TANK || LASER
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
#if TANK
        const float CannonCrown=1.922f;
        // The original guard has an unbroken strip between the inboard
        // fasteners and the outboard rib. Widen just that strip. This moves
        // the side returns, bolts and brace as a unit on either socket.
        internal static V CannonGuard(V p){
            const float shift=CannonCrown-1.588f;
            if(p.X>1.4f)p.X+=shift;
            else if(p.X< -1.4f)p.X-=shift;
            return p;
        }
#endif
        sealed partial class Builder {
#if TANK
            // Butt the front and side plate rims together along the intersection
            // of their two planes. A separate folded tab left a hook here.
            void CannonPlates(Board seat,Board flank,float w,float b,float f){
                const float lean=.413f,flare=.375f,bevel=.031f,faceRise=.081f,sideRise=.086f;
                var fore=new Board(seat.P+(f-.003f)*Y+.074f*Z,seat.U,-Z+lean*Y,V.Normalize(Y+lean*Z));
                var nose=fore.Shift(faceRise-bevel*.73f);
                var side=flank.Shift(sideRise-bevel*.73f);
                // Work backwards from a common height to both plate coordinates.
                (float x,float y) Edge(float z){
                    float y=nose.P.Z-z;
                    return (V.Dot(side.P-seat.P,seat.U)+flare*(side.P.Z-z),y);
                }
                (float x,float y) End(float z)=>(nose.P.Y+lean*Edge(z).y-seat.P.Y,z-side.P.Z);
                float top=seat.P.Z+.060f,bottom=seat.P.Z-.420f;
                var front=Slab(fore,Shoulder(2),0x74716au,faceRise,bevel,
                    (-.251f,.066f),(-.183f,-.02f),(w-.056f,-.02f),Edge(top),Edge(bottom),
                    (-.14f,Edge(bottom).y),(-.251f,Edge(bottom).y-.109f));
                Bolts(front,.065f,(-.129f,.116f),(w-.092f,.116f),(-.100f,.408f),(w+.021f,.408f));
                Stencil(front,ochre,(-.207f,.208f),(w+.009f,.208f),(w+.047f,.309f),(-.207f,.309f));
                var skirt=Slab(flank,Shoulder(1),0x615f5a,sideRise,bevel,
                    (b+.055f,End(top).y),End(top),End(bottom),(b+.332f,End(bottom).y),(b+.055f,-.246f));
                Stencil(skirt,ochre,(f-.210f,.004f),(f-.104f,.004f),(f+.061f,-.397f),(f-.045f,-.397f));
                Bolts(skirt,.063f,(b+.181f,-.079f),(f-.326f,-.079f),(b+.352f,-.316f),(f-.221f,-.316f));
            }
#endif
            // Keep the cheek, pin and both pivots in their approved locations.
            // Positive Y faces the muzzle. The rear edge overhangs the
            // drum at the top. Carry the stripe parallel to the nose.
            void ShoulderHood(){
#if TANK
                const float nose=.485f,frontRun=.260f;
                // Flare toward the receiver. The roof ends at its outer edge
                // when level. The opposite face stays clear of the cab.
                const float taper=.375f;
                float Side(float z)=>CannonCrown+taper*(3.597f-z);
                float Fore(float z)=>nose-frontRun*(z-3.073f)/.524f;
                // Extrude a ledge above the drum. Connect horizontal sections
                // so the re-entrant corner underneath has no overlapping faces.
                const float stem=-.485f,ledge=-.793f;
                V[] Section(float z,float inner,float rear){
                    float fore=Fore(z);
                    float outer=z<3.166f?Side(3.166f)-.093f:Side(z);
                    return new[]{new V(inner,rear,z),new V(outer,rear,z),
                                 new V(outer,fore,z),new V(inner,fore,z)};
                }
                // Relieve only the rear of the bottom bevel. The drum
                // collar now swings under the wider end of this shelf.
                var a=Section(3.073f,1.168f,stem+.165f);
                Face(Housing.under,a);
                void RiseTo(V[] b,uint inner,uint outer,uint aft){
                    Face(aft,a[0],a[1],b[1],b[0]);
                    Face(outer,a[1],a[2],b[2],b[1]);
                    Face(Housing.slope,a[2],a[3],b[3],b[2]);
                    Face(inner,a[3],a[0],b[0],b[3]);
                    a=b;
                }
                RiseTo(Section(3.166f,1.075f,stem),Housing.low,Housing.low,Housing.low);
                RiseTo(Section(3.215f,1.075f,stem),Housing.side,Housing.side,Housing.low);
                RiseTo(Section(3.340f,1.075f,ledge),Housing.side,Housing.side,Housing.under);
                RiseTo(Section(3.504f,1.075f,ledge),Housing.side,Housing.side,Housing.low);
                RiseTo(Section(3.597f,1.168f,ledge),Housing.slope,Housing.side,Housing.low);
                Face(Housing.high,a);

                // The stripe and both dark vents wrap the new outer plane.
                V[] Band(float run){
                    V P(float x,float z)=>new V(x,Fore(z)-run,z);
                    float outboard=Side(3.166f);
                    return new[]{P(1.165f,3.069f),P(outboard-.090f,3.069f),
                        P(Side(3.163f)+.004f,3.163f),P(Side(3.601f)+.004f,3.601f),
                        P(1.165f,3.601f),P(1.071f,3.507f),P(1.071f,3.163f)};
                }
                Skin(Band(.215f),Band(.114f),Paint);
                for(int j=0;j<2;j++){
                    V Mark(float y,float z)=>new V(Side(z)+.004f,y+.175f*j,z);
                    Face(hard,Mark(-.408f,3.293f),Mark(-.330f,3.293f),
                              Mark(-.296f,3.455f),Mark(-.374f,3.455f));
                }
#else
                const float width=WidthGain,nose=.416f,frontRun=.137f,heel=-.518f,rearRun=.121f;
                V[] Ring(float start,float run,float extra=0){
                    var ring=Bevel(new V(1.378f+width*.5f,start,3.335f),X,Z,
                                   .303f+width*.5f+extra,.262f+extra,.093f+extra*.25f);
                    for(int i=0;i<ring.Length;i++)
                        ring[i].Y+=run*(ring[i].Z-3.073f)/.524f;
                    return ring;
                }
                var front=Ring(nose,-frontRun);
                var back=Ring(heel,-rearRun);
                Face(Housing.low,back);
                Skin(back,front,Housing);
                Face(Housing.slope,front);
                Shell(Ring(nose-.215f,-frontRun,.004f),Ring(nose-.114f,-frontRun,.004f),Paint);
#endif
            }
        }
    }
}
#endif
