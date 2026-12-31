using System;
using static System.MathF;

namespace Patriot.Walker {
    internal static class LimbEffects {
        // A three-second, seamless loop sampled in game time. All damaged
        // units share these lazily painted frames. No simulation RNG or motes.
        const int Frames=90;
        static readonly uint[][] flames=new uint[Frames][];
        static float Sat(float x)=>Math.Clamp(x,0,1);
        static float Ease(float x){x=Sat(x);return x*x*(3-2*x);}
        static float Cycle(float f)=>f-Floor(f);
        static uint Pixel(float r,float g,float b,float a)=>
            (uint)(r+.5f)|((uint)(g+.5f)<<8)|((uint)(b+.5f)<<16)|((uint)(255*Sat(a)+.5f)<<24);
        internal static int Phase(int tick,int seed,int slot)=>((tick/2)+(seed&255)*17+slot*23)%Frames;
        static uint Over(uint old,float r,float g,float b,float a){
            float rest=(1-a)*(old>>24)/255f,alpha=a+rest;
            return Pixel((r*a+(old&255)*rest)/alpha,(g*a+((old>>8)&255)*rest)/alpha,
                         (b*a+((old>>16)&255)*rest)/alpha,alpha);
        }
        static uint[] Flame(int phase){
            if(flames[phase]!=null)return flames[phase];
            var image=new uint[EffectMask.Area];
            float t=phase/(float)Frames,theta=t*Tau;
            // Four overlapping, rising curls of smoke. Vary the drift and
            // radius along the path, and fade at both ends before recycling.
            for(int j=0;j<4;j++){
                float f=Cycle(t*3+j*.25f);
                float y=15+50*f,dx=(4+5*Sin(theta*2+j*1.7f))*f;
                float radius=5+f*10,alpha=.70f*Ease(f*5)*(1-Ease(f));
                for(int row=0;row<EffectMask.Height;row++){
                    float v=(row-y)/(radius*1.25f);
                    if(Abs(v)>1)continue;
                    for(int x=0,i=row*EffectMask.Width;x<EffectMask.Width;x++,i++){
                        float u=(x-31.5f-dx)/radius;
                        float fog=alpha*Ease((1-u*u-v*v)*2.1f);
                        if(fog<.005f)continue;
                        float grey=39+15*f-5*v;
                        image[i]=Pixel(grey+5,grey,grey-2,1-(1-fog)*(1-(image[i]>>24)/255f));
                    }
                }
            }
            // Three tongues with independent roots, taper, curl and breakup.
            // The bright inner cone moves at a different rate from the rim.
            float h=24+4*Sin(5*theta)+2.4f*Sin(11*theta+.6f);
            float left=14+5*Sin(7*theta-1.6f),right=16+4*Sin(9*theta+.4f);
            for(int row=0;row<44;row++){
                float y=row-8.5f;
                float curl=Sin(.29f*y-6*theta)+.48f*Sin(.54f*y-10*theta);
                float mid=(.58f+.095f*y)*curl+1.45f*Sin(.14f*y-3*theta);
                float a=-4.4f+.5f*mid+1.6f*Sin(.4f*y-8*theta);
                float b=4.1f+.6f*mid+1.3f*Cos(.33f*y-5*theta);
                float lift=Cycle(t*7+.035f)*19;
                for(int col=13,i=row*EffectMask.Width+col;col<51;col++,i++){
                    float x=col-31.5f;
                    float core=1-Abs(x-mid)/6.2f-Max(0,y)/h;
                    float sides=Max(1-Abs(x-a)/3.9f-Max(0,y)/left,1-Abs(x-b)/3.7f-Max(0,y)/right);
                    float shape=Min(Max(core,sides*.72f),1+y/5f-.009f*x*x);
                    float lip=1-Abs(x-mid-1.4f*Sin(theta*4))/2.2f-Abs(y-11-lift)/4;
                    shape=Max(shape,lip*.39f-.52f*(1-Sin(lift*PI/19f))-.055f);
                    if(shape<=-.08f)continue;
                    float hot=Sat(Max(core,sides*.62f)+.12f*Sin(.58f*y-12*theta+x*.46f)-Max(0,-y)/6);
                    float amber=Ease((hot-.12f)*2.5f),white=Ease((hot-.49f)*2.5f);
                    float flame=.97f*Ease((shape+.08f)*7);
                    float smoke=(1-flame)*(image[i]>>24)/255f;
                    float mix=flame/(flame+smoke+1e-6f);
                    image[i]=Pixel(48+207*mix,43+(30+116*amber+56*white)*mix,
                        41+(-30+21*amber+155*white)*mix,flame+smoke);
                }
            }
            for(int j=0;j<5;j++){
                float f=Cycle(t*(4+j%3)+j*.214f);
                float a=Ease(6*f)*(1-Ease(f));
                int x=(int)Round(31.5f+Sin(j*2.4f+2*theta+5*f)*(4+8*f)+4*f);
                int y=(int)Round(19+33*f);
                for(int k=0;k<3;k++){
                    int i=(y+k)*EffectMask.Width+x;
                    if((image[i]>>24)<125)image[i]=Pixel(255,195-57*f,37,a*(1-k*.26f));
                }
            }
            return flames[phase]=image;
        }
        // A brief white arc at the torn joint. Keep it in the same depth
        // mask as the flame, including the ink on foreground geometry.
        internal static bool Flash(EffectMask mask,int age,int duration,uint[] image){
            if(age<0||age>=duration||!mask.visible)return false;
            float u=(age+.5f)/duration;
            float radius=7+12*Ease(u*2.8f),power=1-Ease((u-.2f)/.8f);
            bool any=false;
            for(int row=0;row<44;row++){
                float dy=row-9-8*u;
                for(int x=4,i=row*EffectMask.Width+x;x<60;x++,i++){
                    if(mask.coverage[i]==0)continue;
                    float dx=x-31.5f;
                    float d=Sqrt(dx*dx+dy*dy*(dy<0?2.7f:.91f))/radius;
                    if(d>=1.3f)continue;
                    float rim=1-d+.14f*Cos(dx*.64f+dy*.45f+u*6)+.11f*Sin(dy*.61f-dx*.21f);
                    float strength=power*Ease(rim*2.6f)*Ease(row*.36f);
                    if(strength<=.006f)continue;
                    float core=Ease((rim-.22f)*1.98f)*power;
                    image[i]=Over(image[i],255,101+152*core,16+198*core,strength);
                    any=true;
                }
            }
            return any;
        }
        // One short shower per damaged component, independent of its fire.
        // A tick and a vehicle ID reproduce it across pause, reload and zoom.
        internal const int SparkRows=40;
        static uint Mix(uint n){
            unchecked{n^=n>>16;n*=0x7feb352d;n^=n>>15;n*=0x846ca68b;return n^(n>>16);}
        }
        internal static int SparkFrame(int tick,int seed,int slot,bool failed){
            // The ankles share their knee's damage. A hot barrel isn't a fault.
            if(slot is EffectMask.Barrel or EffectMask.PortBarrel or EffectMask.LeftAnkle or EffectMask.RightAnkle)return -1;
            uint salt=Mix(unchecked((uint)seed*17+(uint)slot));
            uint period=failed?103u:181u;
            uint time=(uint)tick+salt%period,burst=Mix(unchecked(salt+time/period));
            int age=(int)(time%period)-(int)(burst%(period/2));
            // Pack the burst seed and its age into one cache key.
            return (uint)age<21?(int)(burst&0x7fffffe0)|age:-1;
        }
        internal static bool Sparks(EffectMask mask,int frame,bool failed,uint[] image){
            if(frame<0||!mask.visible)return false;
            bool any=false;
            int age=frame&31;
            uint seed=(uint)frame>>5;
            for(int n=0;n<(failed?7:4);n++){
                uint key=Mix(seed+(uint)n);
                float t=(age+.5f-n%4)/(12+(key&7));
                if(t<=0||t>=1)continue;
                // Wide fan, staggered launch times and a short tail aligned
                // to the velocity as gravity pulls each spark back down.
                float side=((n+(int)(seed&1))%2==0?1:-1);
                float dx=side*(12+((key>>3)&15)),dy=12+((key>>7)&31);
                float fall=19+((key>>12)&15);
                float x=31.5f+dx*t,y=8.5f+t*(dy-t*fall);
                // Keep the head bright at normal zoom. The trail grows out
                // of the joint and shortens as the particle loses energy.
                float trail=Min(t,.34f-.13f*t);
                float vx=dx*trail,vy=(dy-2*fall*t)*trail;
                float fade=Ease(t*7)*(1-Ease((t-.48f)/.52f))*Ease(y*.24f);
                if(fade<.01f)continue;
                float inv=1/(vx*vx+vy*vy);
                int top=Math.Min(SparkRows-1,(int)Ceiling(Max(y,y-vy)+2));
                int right=(int)Ceiling(Max(x,x-vx)+2);
                for(int row=Math.Max(0,(int)Floor(Min(y,y-vy)-2));row<=top;row++)
                    for(int col=(int)Floor(Min(x,x-vx)-2);col<=right;col++){
                        int i=row*EffectMask.Width+col;
                        if(mask.coverage[i]==0)continue;
                        float a=x-col,b=y-row,u=Sat((a*vx+b*vy)*inv);
                        a-=vx*u;b-=vy*u;
                        float r=Sqrt(a*a+b*b),core=Ease(1.36f-r)*(1-u*.80f);
                        float alpha=fade*(1-u*.62f)*Ease((1.84f-r-.45f*u)*.94f);
                        if(alpha<=.006f)continue;
                        image[i]=Over(image[i],255,116+139*core,13+191*core,alpha);
                        any=true;
                    }
            }
            return any;
        }
        // Subpixel horizontal interpolation on two channel pairs. Bending
        // the flame before masking keeps the foreground silhouette intact.
        static uint Blend(uint a,uint b,uint fraction){
            if(a==b||fraction==0)return a;
            const uint pair=0xff00ff;
            uint left=256-fraction;
            uint rb=(a&pair)*left+(b&pair)*fraction;
            uint ga=((a>>8)&pair)*left+((b>>8)&pair)*fraction;
            return ((rb>>8)&pair)|(ga&(pair<<8));
        }
        static bool Vent(EffectMask mask,uint[] src,uint[] image){
            const int width=EffectMask.Width;
            bool any=false;
            for(int y=0,row=0;y<EffectMask.Height;y++,row+=width){
                // Keep the root fixed, turn out at the fracture and rise.
                float t=Sat((y-8.5f)/20),offset=-mask.vent*t*(2-t);
                int shift=(int)Floor(offset);
                uint weight=(uint)Round((offset-shift)*256);
                for(int x=0;x<width;x++){
                    int i=row+x,s=x+shift;
                    image[i]=mask.coverage[i]==0||(uint)s>=width-1?0:
                        Blend(src[row+s],src[row+s+1],weight);
                    any|=image[i]>=0x01000000;
                }
            }
            return any;
        }
        internal static bool Paint(EffectMask mask,int slot,int phase,float heat,uint[] image){
            if(mask==null||!mask.visible)return false;
            var m=mask.coverage;
            bool any=false;
            if(slot is EffectMask.Barrel or EffectMask.PortBarrel){
                if(heat<=BarrelHeat.Visible)return false;
                float power=Ease((heat-BarrelHeat.Visible)/(1-BarrelHeat.Visible));
                for(int i=0;i<m.Length;i++){
                    float metal=m[i]/255f;
                    if(metal<=0){image[i]=0;continue;}
                    // The sentry heats from red to orange. Keep the steel
                    // underneath visible and reserve white for muzzle flash.
                    float tip=Ease((metal-.64f)/.36f)*power*power;
                    image[i]=Pixel(255,10+64*power+62*tip,2+6*power+12*tip,.73f*power*metal);
                    any|=image[i]>=0x01000000;
                }
            }else{
                var src=Flame(phase);
                if(mask.vent!=0)return Vent(mask,src,image);
                for(int i=0;i<m.Length;i++){
                    image[i]=m[i]==0?0:src[i];
                    any|=image[i]>=0x01000000;
                }
            }
            return any;
        }
    }
}
