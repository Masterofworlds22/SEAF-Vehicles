using System;

namespace Patriot.Walker {
    // Three bores pass the fixed firing position in sequence. VF actually
    // releases the configured burst every 4 game ticks, including its queue tick.
    // Use projectile timestamps so camera draws never advance the mechanism.
    internal sealed class Rotor {
        public const int Count=3, Period=4;
        public const float Pitch=360f/Count, Rate=Pitch/Period;
        int last=-1;
        float angle;
        public float At(int tick){
            if(last<0)return 0;
            int elapsed=tick-last;
            if(elapsed<0)throw new InvalidOperationException("Rotor clock moved backwards");
            // Maintain speed through the next expected discharge. If the burst
            // ends, coast over exactly one further slot and park in battery.
            float coast=Math.Clamp(elapsed-Period,0,2*Period);
            float advance=Rate*(Math.Min(elapsed,Period)+coast-coast*coast/(4f*Period));
            return (angle+advance)%360f;
        }
        public int Release(int tick){
            angle=At(tick);
            last=tick;
            return (Count-(int)MathF.Round(angle/Pitch)%Count)%Count;
        }
    }
}
