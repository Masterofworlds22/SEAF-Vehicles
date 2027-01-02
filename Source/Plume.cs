using UnityEngine;
using Verse;
using Patriot.Walker;

namespace Patriot {
    // Retain only the last few simulation samples of each fuel packet. The
    // valve follows the nozzle. Old samples remain in world space as it slews.
    internal sealed class JetTrail {
        internal sealed class Pulse {
            internal readonly Vector3[] path=new Vector3[12];
            internal readonly int[] tick=new int[12];
            internal readonly float[] travel=new float[12];
            internal int id,birth=-1000,head,count,done=-1000,burst;
            internal Vector3 offset;
            internal float limit;
            internal void Begin(int key,Vector3 nozzle,Vector3 from,float length,int now){
                id=key;birth=now;done=-1000;count=1;head=0;limit=length;
                offset=(nozzle-from).Yto0();
                path[0]=nozzle.Yto0();tick[0]=now;travel[0]=0;
            }
            internal void Sample(int key,Vector3 pos,float moved){
                if(id!=key||done>=birth)return;
                int t=Find.TickManager.TicksGame;
                if(tick[head]!=t){
                    head=(head+1)%path.Length;
                    count=Mathf.Min(count+1,path.Length);
                }
                float u=Mathf.Clamp01(moved/limit);
                path[head]=pos+Vector3.Lerp(offset,Vector3.forward*Stride.PlateRise,u);
                tick[head]=t;travel[head]=moved;
            }
            internal void Finish(int key,Thing hit){
                if(id!=key||done>=birth)return;
                done=Find.TickManager.TicksGame;
                if(hit is Pawn p&&p.Spawned)path[head]=p.DrawPos.Yto0()+Vector3.forward*Stride.PlateRise;
            }
        }
        internal readonly Pulse[] shots=new Pulse[9];
        internal int latest=-1,last=-1000;
        int valve=-1000,burst;
        internal void Close()=>valve=-1000;
        internal bool Open(int t)=>t>=valve&&t-valve<SealedTank.JetPeriod;
        internal Pulse Start(int id,Vector3 nozzle,Vector3 from,float range,int now){
            if(valve<0||now-valve!=SealedTank.JetPeriod)burst++;
            last=valve=now;
            latest=(latest+1)%shots.Length;
            var p=shots[latest]??=new Pulse();
            p.burst=burst;p.Begin(id,nozzle,from,range,now);
            return p;
        }
    }

    static partial class Scene {
        static Material[] lobes,tongues,cinders;
        static Material jetHalo,jetSmoke,jetWhite;
        // A shared set of soft-edged, wind-torn shapes. Irregular sides and
        // a bright off-center core keep each lobe readable at map scale.
        static Texture2D JetTexture(int phase,bool hot){
            const int w=64,h=128;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
            var pix=new Color[w*h];
            float k=phase*2.177f;
            for(int j=0;j<h;j++){
                float t=(j+.5f)/h;
                float bell=Mathf.Sin(t*Mathf.PI);
                float width=Mathf.Pow(bell,hot?.72f:.47f);
                float wave=.18f*Mathf.Sin(8*t+k)+.102f*Mathf.Sin(18*t-2*k);
                for(int i=0;i<w;i++){
                    float x=(2*i+1f)/w-1;
                    float edge=.76f+.16f*Mathf.Sin(t*26+6*x+k)+.145f*Mathf.Sin(t*12-8*x+k)
                        +.117f*Mathf.Sin(t*44+7*x-3*k);
                    float r=Mathf.Abs(x-wave)/(edge*width+.0001f);
                    float a=Mathf.Clamp01((1.02f-r)*6.8f)*Mathf.Clamp01(bell*8);
                    float turbulence=.21f*Mathf.Sin(t*27f+7*x+k)+.17f*Mathf.Sin(13*t-13*x+3*k);
                    float power=Mathf.Clamp01(1.03f-r+turbulence-.23f*t);
                    Color c=hot?Color.Lerp(new Color(1,.52f,.018f),new Color(1,1,.72f),power)
                        :Color.Lerp(new Color(.89f,.14f,.025f),new Color(1,.68f,.035f),power);
                    c.a=a*(hot?.91f:.88f);
                    pix[j*w+i]=c;
                }
            }
            tex.SetPixels(pix);tex.Apply(true,true);return tex;
        }
        static void JetMaterials(){
            Material Post(Texture2D tex,Color c,int layer)=>new Material(ShaderDatabase.TransparentPostLight){
                mainTexture=tex,color=c,renderQueue=layer};
            var glow=Glow();lobes=new Material[6];tongues=new Material[6];cinders=new Material[6];
            for(int i=0;i<6;i++){
                lobes[i]=Post(JetTexture(i,false),Color.white,3105);
                tongues[i]=Post(JetTexture(i,true),Color.white,3106);
                cinders[i]=Post(glow,new Color(1,.20f+.07f*i,.03f,.64f),3108);
            }
            jetHalo=Post(glow,new Color(1,.30f,.035f,.38f),3104);
            jetWhite=Post(glow,new Color(1,.92f,.45f,1),3107);
            jetSmoke=Post(glow,new Color(.18f,.155f,.14f,.45f),3103);
        }
        static void DrawJets(float y,CellRect view){
            int now=Now;
            foreach(var d in fleet.Values){
                var v=d.Input.Vehicle;
                if(d.Roof.jet==null&&d.armJets[0]==null&&d.armJets[1]==null)continue;
                if(!v.Spawned||v.Map!=Map||v.Position.Fogged(Map)||!view.ExpandedBy(11).Contains(v.Position))continue;
                DrawStream(d.Roof.jet,d.Pose.Roof==RoofKit.Flamer,d.Project(d.Pose.RoofTip));
                for(int i=0;i<2;i++)DrawStream(d.armJets[i],d.Input.Kind(i)==ArmWeapon.Torch&&d.Input.Working(i),d.Project(d.Pose.Muzzles[i]));
            }
            void DrawStream(JetTrail stream,bool fitted,Vector3 nozzle){
                if(stream==null||now-stream.last>48)return;
                if(lobes==null)JetMaterials();
                bool open=stream.Open(now)&&fitted;
                var origin=nozzle.WithY(y);
                for(int n=0;n<stream.shots.Length;n++){
                    var p=stream.shots[n];
                    if(p==null||now-p.tick[p.head]>14)continue;
                    if(p.count<2){
                        if(n==stream.latest&&open){
                            Quad(jetHalo,origin,.49f,.49f);
                            Quad(jetWhite,origin,.18f,.18f);
                        }
                        continue;
                    }
                    int age=now-p.tick[p.head],life=now-p.birth;
                    var end=p.path[p.head].WithY(y);
                    if(!view.Contains(end.ToIntVec3()))continue;
                    var index=(p.head+p.path.Length-1)%p.path.Length;
                    Vector3 delta=end-p.path[index].WithY(y);
                    if(delta.sqrMagnitude<.0001f)delta=end-p.path[(p.head+p.path.Length-Mathf.Min(3,p.count-1))%p.path.Length].WithY(y);
                    Vector3 axis=delta.normalized;
                    if(axis.sqrMagnitude<.1f)axis=Vector3.forward;
                    var side=new Vector3(axis.z,0,-axis.x);
                    float seed=(p.id%839)*1.819f;
                    float distal=Mathf.Clamp01(p.travel[p.head]/6.5f);
                    if(age>=1){
                        var puff=end+Vector3.forward*(.078f*age)+side*((.16f+.026f*age)*Mathf.Sin(seed));
                        float size=.70f+.077f*age;
                        Quad(jetSmoke,puff,size,size);
                        if(age<10)for(int i=0;i<2;i++){
                            float w=.10f+.11f*(1-age/10f);
                            var spark=end+side*((.11f+.03f*age)*Mathf.Sin(seed+4*i))
                                +axis*(age*.033f)+Vector3.forward*(age*.046f);
                            Quad(cinders[(p.id+i)%6],spark,w,w);
                        }
                    }
                    if(age>7)continue;
                    float fade=1f-age/8f;
                    int frame=(p.id+life/3)%6;
                    // The newest packet has no travel samples on its launch
                    // tick. Join its predecessor to the live nozzle for that
                    // one tick. From then on connect adjacent moving fronts.
                    // No old packet can leave a second nozzle in mid-air.
                    int j=(n+1)%stream.shots.Length;
                    var next=stream.shots[j];
                    bool joined=next!=null&&next.burst==p.burst&&next.birth-p.birth==SealedTank.JetPeriod;
                    bool feed=open&&(n==stream.latest||joined&&j==stream.latest&&next.count<2);
                    int depth=Mathf.Min(p.count-1,Mathf.Min(4,7-age));
                    int tail=(p.head+p.path.Length-depth)%p.path.Length;
                    var start=feed?origin:joined?next.path[next.head].WithY(y):p.path[tail].WithY(y);
                    // Once the following packet arrives, let the original
                    // impact rise and fade without drawing a backwards jet.
                    if(!feed&&joined&&Vector3.Dot(end-start,axis)<.12f)start=end-axis*.12f;
                    var direction=(end-start).normalized;
                    if(direction.sqrMagnitude<.1f)direction=axis;
                    float sizeJet=(.20f+1.03f*distal)*fade;
                    float flutter=Mathf.Sin(seed+.31f*life);
                    float flicker=1+.084f*flutter;
                    var lift=Vector3.forward*distal*(.12f+.063f*age);
                    var tip=end+axis*(sizeJet*.29f)+side*(sizeJet*.14f*flutter)+lift;
                    var coreEnd=end+direction*(sizeJet*.14f)+lift*.6f;
                    var back=start-(feed?Vector3.zero:direction*.155f);
                    if(feed){
                        Segment(origin,Vector3.Lerp(origin,end,.72f),tongues[frame],.132f);
                        Quad(jetHalo,origin,.49f,.49f);
                        Quad(jetWhite,origin,.19f,.19f);
                    }
                    Quad(jetHalo,end,1.74f*sizeJet,1.74f*sizeJet);
                    Segment(back,tip,lobes[frame],sizeJet*flicker);
                    Segment(back,coreEnd,tongues[(frame+2)%6],sizeJet*(.45f+.16f*flutter));
                    // A rolling front breaks up the jet toward the far end.
                    // Each flare keeps its own phase as its packet advances.
                    if(distal>.29f){
                        float swell=distal*fade;
                        var curlUp=Vector3.forward*(.19f+.12f*flutter);
                        var ball=end+lift+side*(.095f*flutter);
                        var basePoint=ball-direction*(.83f*swell);
                        Segment(basePoint,ball+axis*(.52f*swell)+curlUp,lobes[(frame+5)%6],1.44f*swell);
                        Segment(basePoint,ball+curlUp*.7f,tongues[(frame+4)%6],.78f*swell);
                        Quad(jetSmoke,ball+Vector3.forward*.55f,swell*.98f,swell*.99f);
                    }
                    for(int i=-1;i<=1;i+=2){
                        float curl=Mathf.Sin(seed+i*2+.31f*life);
                        var offset=side*(sizeJet*i*(.37f+.19f*curl));
                        var point=end+offset+axis*(sizeJet*(.42f+.29f*curl))+lift+Vector3.forward*sizeJet*(.18f+.18f*curl);
                        var bend=Vector3.Lerp(back,end,.65f)+offset*.24f;
                        Segment(bend,point,lobes[(frame+i+3)%6],sizeJet*(.54f+.19f*curl));
                        Segment(bend,Vector3.Lerp(bend,point,.82f),tongues[(frame+i+4)%6],sizeJet*.31f);
                        if(distal>.33f){
                            var spark=point+offset*.52f-axis*(.31f+.35f*curl);
                            Segment(spark-axis*.10f,spark,cinders[(p.id+i+1)%6],.073f);
                        }
                    }
                }
            }
        }
    }
}
