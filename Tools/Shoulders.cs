#if TANK || LASER
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            // Keep the cheek, pin and both pivots in their approved locations.
            // Positive Y faces the muzzle. The rear edge overhangs the
            // drum at the top. Carry the stripe parallel to the nose.
            void ShoulderHood(){
#if TANK
                const float width=0f,nose=.485f,frontRun=.260f;
#else
                const float width=WidthGain,nose=.416f,frontRun=.137f,heel=-.518f,rearRun=.121f;
#endif
                V[] Ring(float start,float run,float extra=0){
                    var ring=Bevel(new V(1.378f+width*.5f,start,3.335f),X,Z,
                                   .303f+width*.5f+extra,.262f+extra,.093f+extra*.25f);
                    for(int i=0;i<ring.Length;i++)
                        ring[i].Y+=run*(ring[i].Z-3.073f)/.524f;
                    return ring;
                }
#if TANK
                // Extrude a ledge above the drum. Connect horizontal sections
                // so the re-entrant corner underneath has no overlapping faces.
                const float stem=-.485f,ledge=-.793f;
                V[] Section(float z,float half,float rear){
                    float fore=nose-frontRun*(z-3.073f)/.524f;
                    return new[]{new V(1.378f-half,rear,z),new V(1.378f+half,rear,z),
                                 new V(1.378f+half,fore,z),new V(1.378f-half,fore,z)};
                }
                var a=Section(3.073f,.210f,stem);
                Face(Housing.under,a);
                void RiseTo(V[] b,uint side,uint aft){
                    Face(aft,a[0],a[1],b[1],b[0]);
                    Face(side,a[1],a[2],b[2],b[1]);
                    Face(Housing.slope,a[2],a[3],b[3],b[2]);
                    Face(side,a[3],a[0],b[0],b[3]);
                    a=b;
                }
                RiseTo(Section(3.166f,.303f,stem),Housing.low,Housing.low);
                RiseTo(Section(3.215f,.303f,stem),Housing.side,Housing.low);
                RiseTo(Section(3.340f,.303f,ledge),Housing.side,Housing.under);
                RiseTo(Section(3.504f,.303f,ledge),Housing.side,Housing.low);
                RiseTo(Section(3.597f,.210f,ledge),Housing.slope,Housing.low);
                Face(Housing.high,a);
#else
                var front=Ring(nose,-frontRun);
                var back=Ring(heel,-rearRun);
                Face(Housing.low,back);
                Skin(back,front,Housing);
                Face(Housing.slope,front);
#endif
                Shell(Ring(nose-.215f,-frontRun,.004f),Ring(nose-.114f,-frontRun,.004f),Paint);
            }
        }
    }
}
#endif
