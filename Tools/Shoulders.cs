#if TANK || LASER
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    internal sealed partial class PlateLayout {
        sealed partial class Builder {
            // Keep the cheek, pin and both pivots in their approved locations.
            // Positive Y faces the muzzle. The return ramp at the rear leans
            // the opposite way. Carry the stripe parallel to the front ramp.
            void ShoulderHood(){
#if TANK
                const float width=0f,nose=.485f,frontRun=.260f,heel=-.704f,rearRun=.238f;
#else
                const float width=WidthGain,nose=.416f,frontRun=.137f,heel=-.645f,rearRun=.121f;
#endif
                V[] Ring(float start,float run,float extra=0){
                    var ring=Bevel(new V(1.378f+width*.5f,start,3.335f),X,Z,
                                   .303f+width*.5f+extra,.262f+extra,.093f+extra*.25f);
                    for(int i=0;i<ring.Length;i++)
                        ring[i].Y+=run*(ring[i].Z-3.073f)/.524f;
                    return ring;
                }
                var back=Ring(heel,rearRun);
                var front=Ring(nose,-frontRun);
                Face(Housing.slope,back);
                Skin(back,front,Housing);
                Face(Housing.slope,front);
                Shell(Ring(nose-.215f,-frontRun,.004f),Ring(nose-.114f,-frontRun,.004f),Paint);
            }
        }
    }
}
#endif
