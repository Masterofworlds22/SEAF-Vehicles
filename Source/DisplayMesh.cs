using System;
using System.Collections.Generic;
using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector3;

namespace Patriot.Walker {
    // A display-only level of detail. Fit broad, closed panels to the stock
    // bind pose once. Never change the source mesh, bones or firing markers.
    sealed partial class DisplayMesh {
        internal const float RocketBack=1.567f;
        internal struct Vertex {
            internal V P;
            internal int Joint;
            internal byte Detail;
            internal bool Aft;
        }
        // A flat bottom on the shin guard provides a clean opening for the
        // sliding rods. The sloping ankle plate lies forward of both strokes.
        internal const float GuardHalf=.304f,GuardLip=1.085f,GuardBack=-.470f;
        internal const float AnkleSlope=.30f,AnkleLimit=.267f;
        internal readonly Vertex[] Vertices;
        internal readonly int[] Indices;
        internal readonly struct Section {
            internal readonly int first,until,index,end;
            readonly Loss region;
            readonly bool shoulder;
            readonly bool damaged;
            internal readonly Access.Kind equipment;
            internal Section(int first,int until,int index,int end,Loss region,bool damaged,Access.Kind equipment,bool shoulder=false){
                this.shoulder=shoulder;
                this.equipment=equipment;
                this.first=first;this.until=until;this.index=index;this.end=end;this.region=region;this.damaged=damaged;
            }
            // Only intact arm hardware has a second instance. Damage and
            // shoulder caps belong to the physical socket, even on a refit.
            internal int Donor=>damaged?-1:region==Loss.Gun?0:region==Loss.Rockets?1:-1;
            internal bool Show(Stride pose,int mirror,out int side){
                int donor=Donor;
                side=donor<0?-1:donor^mirror;
                if(side<0)return mirror==0&&Visible(pose.Damage,pose.Chemfuel,pose.Supply.installed,pose.Roof);
                return pose.Kits[side]==(ArmWeapon)donor&&((int)pose.Damage&(1<<side))==0
                    &&(equipment!=Access.Kind.Supply||pose.Supply.installed);
            }
            internal bool Cap(Stride pose,int mirror){
                if(mirror!=0||!shoulder)return false;
                int side=region==Loss.Gun?0:region==Loss.Rockets?1:-1;
                return side>=0&&pose.Kits[side]==ArmWeapon.Empty;
            }
            internal bool Visible(Loss state,bool fuel=false,bool rearm=false,RoofKit roof=RoofKit.Empty)=>
                (equipment==Access.Kind.Auxiliary?roof!=RoofKit.Empty:equipment==Access.Kind.MGHead?roof==RoofKit.MachineGun:equipment==Access.Kind.LaserHead?roof==RoofKit.Laser:equipment==Access.Kind.FlamerHead?roof==RoofKit.Flamer:equipment==Access.Kind.Supply?rearm:equipment==Access.Kind.Shared||fuel==(equipment==Access.Kind.Tank))&&((state&region)!=0)==damaged;
        }
        internal readonly Section[] Sections;
        public DisplayMesh(RigData data){
            var mesh=new Builder();
            var groups=new List<V>[26];
            for(int k=0;k<groups.Length;k++)groups[k]=new List<V>();
            foreach(ref readonly var v in data.Vertices.AsSpan())groups[(int)v.Joint].Add(v.P);
            void Shell(int joint,Predicate<V> include,float tolerance=.026f){
                mesh.Hull(joint,groups[joint].FindAll(include),tolerance);
            }
            // Immutable ranges allow workers to skip hidden geometry and
            // exclude it from the framing pass. No per-vehicle mesh copies.
            var sections=new List<Section>();
            int first=0,index=0;
            void Finish(Loss part=Loss.None,bool damaged=false,Access.Kind equipment=Access.Kind.Shared,bool shoulder=false){
                sections.Add(new Section(first,mesh.Vertices.Count,index,mesh.Indices.Count,part,damaged,equipment,shoulder));
                first=mesh.Vertices.Count;index=mesh.Indices.Count;
            }
            Shell(0,p=>p.Y<.44f);
            Finish(Loss.Hips);
            mesh.Cabin(data);
            Finish(Loss.Hull);
            Shell(24,p=>true,.015f);
            Finish();
            mesh.Pod(data);
            mesh.MarkRear(data,first);
            Finish(Loss.Rockets);
            mesh.Cabin(data,housingOnly:true);
            Shell(2,p=>p.X<1.53f&&p.Z>=2.45f&&p.Z<2.96f);
            Shell(2,p=>p.Z>2.77f&&p.X<1.50f);
            mesh.Tube(2,new V(1.536f,-.42f,2.471f),new V(1.536f,.34f,2.471f),.32f);
            mesh.Barrels(data);
            Finish(Loss.Gun);
            for(int i=4;i<=14;i+=10){
                mesh.Thigh(data,i);
                Finish(i==4?Loss.LeftLeg:Loss.RightLeg);
                mesh.Legs(data,i);
                Finish();
                Shell(i+1,p=>true);
                var knee=data.Bind[i+1];
                var outer=V.UnitX*Sign(knee.X);
                mesh.Tube(i+1,knee+.265f*outer,knee+.382f*outer,.176f,1);
                Finish(i==4?Loss.LeftLeg:Loss.RightLeg);
            }
            foreach(var patch in data.damage){
                int start=mesh.Vertices.Count;
                foreach(var p in patch.points)mesh.Point(patch.joint,p,patch.detail);
                foreach(ushort ix in patch.indices)mesh.Indices.Add(start+ix);
                if(patch.region==Loss.Hull&&patch.detail==10)mesh.DamagedLid(patch,start);
                Finish(patch.region,true);
            }
            mesh.Cabin(data,true);
            Finish(Loss.Hull,true,Access.Kind.Doors);
            mesh.Cabin(data,accessOnly:true);
            Finish(Loss.Hull,false,Access.Kind.Doors);
            mesh.FuelPack();
            Finish(equipment:Access.Kind.Tank);
            mesh.Cockpit();
            Finish(equipment:Access.Kind.Tank);
            foreach(int side in new[]{-1,1}){
                V At(float x)=>new V(x*side,-.10f,3.276f);
                mesh.Tube(1,At(.86f),At(1.09f),.30f,12);
                mesh.Tube(1,At(1.08f),At(1.14f),.204f,13);
                mesh.Tube(1,At(1.13f),At(1.158f),.105f,14);
                Finish(side<0?Loss.Rockets:Loss.Gun,true,shoulder:true);
            }
            mesh.FeedPort();
            Finish(Loss.Gun,false,Access.Kind.Supply);
            mesh.MissileTray(data);
            Finish(Loss.Rockets,false,Access.Kind.Supply);
            mesh.Station(RoofKit.Empty);
            Finish(equipment:Access.Kind.Auxiliary);
            mesh.Station(RoofKit.MachineGun);
            Finish(equipment:Access.Kind.MGHead);
            mesh.Station(RoofKit.Laser);
            Finish(equipment:Access.Kind.LaserHead);
            mesh.Station(RoofKit.Flamer);
            Finish(equipment:Access.Kind.FlamerHead);
            // The aerial is a single depth-tested stroke, included in framing.
            mesh.Point(1,new V(-.863f,-.91f,3.79f));
            mesh.Point(1,new V(-.863f,-.91f,4.84f));
            Finish();
            Sections=sections.ToArray();
            Vertices=mesh.Vertices.ToArray();
            Indices=mesh.Indices.ToArray();
        }

        sealed partial class Builder {
            internal readonly List<Vertex> Vertices=new List<Vertex>();
            internal readonly List<int> Indices=new List<int>();
            internal int Point(int joint,V p,byte detail=0){
                Vertices.Add(new Vertex{P=p,Joint=joint,Detail=detail});
                return Vertices.Count-1;
            }
            void Triangle(int a,int b,int c){Indices.Add(a);Indices.Add(b);Indices.Add(c);}
            // Extrude a convex plate along X or Z. The profile is traced in
            // the bind pose, keeping long straight edges and a flat nose.
            void Plate(int joint,byte detail,V delta,V[] loop){
                if(V.Dot(V.Cross(loop[1]-loop[0],loop[2]-loop[0]),delta)<0)Array.Reverse(loop);
                int first=Vertices.Count;
                foreach(var p in loop){Point(joint,p,detail);Point(joint,p+delta,detail);}
                for(int k=0;k<loop.Length;k++){
                    int a=first+2*k,b=first+2*((k+1)%loop.Length);
                    Triangle(a,b,b+1);Triangle(a,b+1,a+1);
                    if(k>0&&k<loop.Length-1){
                        Triangle(first,b,a);Triangle(first+1,a+1,b+1);
                    }
                }
            }
            void Side(int joint,float x,float width,byte detail,params (float y,float z)[] section){
                Plate(joint,detail,V.UnitX*width,Array.ConvertAll(section,p=>new V(x-width*.5f,p.y,p.z)));
            }
            void Deck(int joint,float x,float z,float height,byte detail,params (float x,float y)[] section){
                Plate(joint,detail,V.UnitZ*height,Array.ConvertAll(section,p=>new V(x+p.x,p.y,z)));
            }
            // Preserve the original cab, recessed viewport, cheeks, shoulder
            // and hatch. Omit the low loop, paired roof handles and aerial wires.
            internal void Cabin(RigData data,bool doorsOnly=false,bool housingOnly=false,bool accessOnly=false){
                // The two aerial sockets poke through the single ink stroke
                // as the roof turns. Drop the sockets together with the wires.
                static bool Wire(V p)=>p.X>-.91f&&p.X<-.825f&&p.Y>-.965f&&p.Y<-.78f&&p.Z>3.76f;
                // Paired wire brackets hang below the chin. Select whole
                // hardware islands, leaving the lower armor and grille intact.
                static bool Bracket(V p){
                    float x=Abs(p.X+.034f);
                    return x>.21f&&x<.372f&&p.Y>1f&&p.Y<1.193f&&p.Z>1.99f&&p.Z<2.28f;
                }
                static bool Loop(V p)=>p.X>-.192f&&p.X<.124f&&p.Y>.944f&&p.Z<2.008f;
                // Both grab bars and their four pads are separate islands
                // on either side of the hatch. Match whole faces in the bind
                // pose so adjacent roof panels and launcher stay untouched.
                static bool Handle(V p){
                    float x=Abs(p.X+.035f);
                    return x>.475f&&x<.545f&&p.Y>-.19f&&p.Y<.254f&&p.Z>3.69f;
                }
                // Each light has three uprights and two crossbars. All three
                // vertices must belong to the SAME bar. A box around the
                // whole grille would also cut the bezel and reflector.
                static int Grille(V p){
                    if(p.Y<.9314f||p.Y>.9432f)return 0;
                    float x=Abs(p.X+.0343f)-.58f,z=p.Z-3.34864f;
                    if(Abs(x)>.0593f||Abs(z)>.0294f)return 0;
                    int vertical=Abs(x)<.003f?1:Abs(x) is >.031f and <.041f?(x<0?2:4):0;
                    int horizontal=Abs(z) is >.010f and <.016f?(z<0?8:16):0;
                    return vertical|horizontal;
                }
                var original=data.Vertices;
                var remap=new int[original.Length];Array.Fill(remap,-1);
                // Both ends of each short bevel are split between the trim
                // and the front plate by up to 3 mm. Weld just those corners
                // in the display mesh so grazing rays cannot enter the cab.
                static V Bevel(V p){
                    if(Abs(Abs(p.X+.035f)-.696f)>.002f||Abs(p.Y-.622f)>.003f)return p;
                    float z=p.Z>3.587f&&p.Z<3.594f?3.592f:
                        p.Z>3.526f&&p.Z<3.529f?3.5276f:0f;
                    if(z==0)return p;
                    return p.X>0?new V(.6611f,.6201f,z):new V(-.7307f,.6222f,z);
                }
                // Each fuel can and its steel rack are isolated islands. Use
                // the original atlas split so the strap never takes the red
                // finish, including when seen from above or from the side.
                static bool Tank(V p)=>Abs(p.X+.03735f) is >.417f and <.675f&&
                    p.Y is >-1.145f and <-.99f&&p.Z is >2.75f and <3.07f;
                int Copy(int id,byte detail){
                    if(remap[id]<0)remap[id]=Point(data.CabJoint[id],Bevel(original[id].P),detail);
                    return remap[id];
                }
                var ix=data.Indices;
                for(int i=0;i<ix.Length;i+=3){
                    int a=ix[i],b=ix[i+1],c=ix[i+2];
                    // Only separate lock and catch islands can be marked. Neither door
                    // panel, the surrounding shell nor the hinges are cut.
                    if(original[a].Joint!=1||data.CabJoint[a]==byte.MaxValue)continue;
                    if(doorsOnly&&data.CabJoint[a] is not (26 or 27))continue;
                    V p=original[a].P,q=original[b].P,r=original[c].P;
                    // The gun's stationary shoulder is skinned to the cab.
                    // Split across the gap before its first vertex at X=1.0253.
                    if((Min(p.X,Min(q.X,r.X))>1.022f)!=housingOnly)continue;
                    if(Wire(p)&&Wire(q)&&Wire(r))continue;
                    if(Bracket(p)&&Bracket(q)&&Bracket(r))continue;
                    if(Loop(p)&&Loop(q)&&Loop(r)&&Max(p.Y,Max(q.Y,r.Y))>.96f)continue;
                    if(Handle(p)&&Handle(q)&&Handle(r))continue;
                    if((Grille(p)&Grille(q)&Grille(r))!=0)continue;
                    byte detail=Tank(p)&&Tank(q)&&Tank(r)?
                        (original[a].V<.13f?Livery.Rack:Livery.Can):(byte)8;
                    bool stock=data.CabJoint[a] is 26 or 27||detail is Livery.Can or Livery.Rack;
                    if(!doorsOnly&&!housingOnly&&stock!=accessOnly)continue;
                    int va=Copy(a,detail),vb=Copy(b,detail),vc=Copy(c,detail);
                    if(Access.IsLid(i)){Lid(va);Lid(vb);Lid(vc);}
                    Triangle(va,vb,vc);
                }
                if(doorsOnly||housingOnly)return;
                if(accessOnly){
                // Keep the lining immediately below the roof, so looking
                // through a fastener slot cannot expose an offset copy of
                // the black line around the hatch. Stop behind the glass.
                Plate(1,9,new V(0,0,.01f),new[]{new V(-.702f,-.65f,3.768f),
                    new V(.632f,-.65f,3.768f),new V(.632f,.665f,3.603f),new V(-.702f,.665f,3.603f)});
                // Continue just under the raised hatch rim and fasteners.
                Plate(1,9,new V(0,0,.050f),new[]{new V(-.551f,-.548f,3.767f),
                    new V(.483f,-.548f,3.767f),new V(.483f,.548f,3.627f),new V(-.551f,.548f,3.627f)});
                    return;
                }
                // A hairline seam between the lower cheek and its insert
                // exposed the waist while turning. Back both seams from the
                // inside, stopping short of the front grille and visor.
                for(int sign=-1;sign<=1;sign+=2)
                    Side(1,-.035f+sign*.450f,.112f,9,
                         (.618f,2.063f),(.638f,2.063f),(.638f,2.57f),(.618f,2.57f));
                // The two bevels just ahead of the yellow hatch stripe end
                // at Y .695–.699 and resume at .703–.705. From a crouch the
                // subpixel slot exposes an interior panel. Back it from below
                // along the slope, keeping all authored exterior faces intact.
                Plate(1,9,new V(0,0,.008f),new[]{new V(-.544f,.657f,3.600f),
                    new V(.478f,.657f,3.600f),new V(.478f,.745f,3.550f),new V(-.544f,.745f,3.550f)});
                // Continue the slope over the recessed channels either side
                // of the glass. The strip stops short of the visor itself.
                for(int sign=-1;sign<=1;sign+=2){
                    V Strip(float x,float y)=>new(-.034f+sign*x,y,3.981f-.562f*y);
                    Plate(1,9,new V(0,0,.006f),new[]{Strip(.452f,.70f),Strip(.529f,.70f),
                        Strip(.348f,1.103f),Strip(.273f,1.103f)});
                    // Back the pair of rear vents below their raised ribs.
                    Side(1,-.037f+sign*.612f,.354f,9,(-1.150f,3.185f),(-1.131f,3.185f),
                        (-1.131f,3.740f),(-1.195f,3.740f));
                }
                // A shallow return inside the lintel keeps the gap above
                // the two moving rear doors from exposing the cabin interior.
                Side(1,-.037f,.836f,9,(-1.100f,3.630f),(-1.079f,3.630f),
                    (-1.079f,3.745f),(-1.100f,3.745f));
            }
            internal void Thigh(RigData rig,int i){
                float x=rig.Bind[i+3].X;
                Side(i,x,.565f,0,(-.73f,2.024f),(.834f,1.224f),(1.094f,1.71f),(-.439f,2.556f));
                Side(i,x,.641f,1,(.52f,1.47f),(.838f,1.277f),(1.098f,1.71f),(.887f,1.998f),(.50f,2.19f));
            }
            internal void Legs(RigData rig,int i){
                float x=rig.Bind[i+3].X;
                float back(float z)=>AnkleLimit-AnkleSlope*z;
                Side(i+2,x,.398f,0,(back(.165f),.165f),(.341f,.165f),(.207f,1.21f),(back(1.21f),1.21f));
                Side(i+2,x,GuardHalf*2,0,(GuardBack,GuardLip),(.156f,GuardLip),(.255f,GuardLip+.08f),
                     (.205f,1.369f),(.115f,1.474f),(GuardBack,1.443f));
                Deck(i+3,x,-.014f,.164f,0,(-.43f,-.315f),(-.348f,-.699f),(.348f,-.699f),(.43f,-.315f),
                    (.43f,.221f),(.344f,.466f),(-.344f,.466f),(-.43f,.221f));
                Side(i+3,x,.608f,1,(-.506f,.138f),(.323f,.138f),(.196f,.30f),(-.397f,.30f),(-.506f,.226f));
                Side(i+3,x,.56f,2,(-.302f,.29f),(-.097f,.29f),(-.097f,.376f),(-.302f,.376f));
                // Pairs 10/11, 12/13 and their mirror are the two halves of
                // each ankle ram. Each sleeve follows the shin while the rod
                // stays on its foot pin. Overlap is hidden inside the sleeve.
                for(int r=i+6;r<=i+8;r+=2){
                    V top=rig.Bind[r],foot=rig.Bind[r+1],axis=V.Normalize(foot-top);
                    Tube(r,top,top+.712f*axis,.078f,5);
                    Tube(r,top+.635f*axis,top+.732f*axis,.086f,7);
                    Tube(r+1,foot,foot-.79f*axis,.064f,6);
                    Tube(r+1,foot-.256f*axis,foot,.081f,7);
                }
            }
            internal void Barrels(RigData rig){
                var exit=rig.SpindleTip;var dir=rig.SpinAxis;var start=rig.Sockets[2];
                // A solid carrier keeps ink out of the narrow barrel gaps.
                // The three raised rails end at the real rotating apertures.
                Tube(25,start-.07f*dir,exit-.085f*dir,.105f,1);
                foreach(var p in rig.Bores){
                    var offset=p-exit;
                    Tube(25,start+offset,p,.054f,2);
                    Disk(25,p+.001f*dir,dir,.035f,3);
                }
                Tube(25,start-.012f*dir,start+.105f*dir,.143f,4);
                Tube(25,start+.24f*dir,start+.34f*dir,.143f,4);
                Tube(25,exit-.18f*dir,exit-.076f*dir,.143f,4);
            }
            void Disk(int joint,V center,V normal,float radius,byte detail){
                const int n=16;
                V u=radius*V.Normalize(V.Cross(normal,V.UnitZ)),v=V.Cross(normal,u);
                int c=Point(joint,center,detail);
                for(int i=0;i<n;i++){
                    float angle=2*PI*i/n;
                    Point(joint,center+u*Cos(angle)+v*Sin(angle),detail);
                    Triangle(c,c+1+i,c+1+(i+1)%n);
                }
            }
            internal void Pod(RigData rig){
                // A flat chamfered face. Each aperture lies on the line of
                // its own rocket marker, including the staggered middle four.
                var f=V.Normalize(rig.Bind[27]);
                var right=V.Normalize(V.Cross(f,V.UnitZ));
                var up=V.Cross(right,f);
                V center=default;
                for(int i=3;i<rig.Sockets.Length;i++)center+=rig.Sockets[i];
                center/=rig.Sockets.Length-3;
                const float lip=.265f,back=RocketBack;
                int front=Point(3,center-lip*f,1),rear=Point(3,center-back*f,1);
                var corners=new(float x,float z)[]{(.206f,.49f),(.292f,.404f),(.292f,-.404f),(.206f,-.49f),
                    (-.206f,-.49f),(-.292f,-.404f),(-.292f,.404f),(-.206f,.49f)};
                int start=Vertices.Count;
                for(int j=0;j<corners.Length;j++){
                    V point=center+corners[j].x*right+corners[j].z*up;
                    Point(3,point-lip*f);Point(3,point-back*f);
                    int a=start+2*j,b=start+2*((j+1)%corners.Length);
                    Triangle(front,a,b);Triangle(rear,b+1,a+1);
                    Triangle(a,a+1,b+1);Triangle(a,b+1,b);
                }
                for(int i=3;i<rig.Sockets.Length;i++){
                    V p=rig.Sockets[i];p+=V.Dot(f,center-p)*f;
                    Disk(3,p-(lip-.001f)*f,f,.053f,2);
                    Disk(3,p-(back+.001f)*f,-f,.053f,3);
                }
            }
            internal void Tube(int joint,V a,V b,float radius,byte detail=0){
                const int n=16;
                V dir=V.Normalize(b-a);
                V u=radius*V.Normalize(V.Cross(dir,V.UnitZ)),v=V.Cross(dir,u);
                int ca=Point(joint,a,detail),cb=Point(joint,b,detail),first=Vertices.Count;
                for(int j=0;j<n;j++){
                    float angle=2*PI*j/n;
                    V r=u*Cos(angle)+v*Sin(angle);
                    Point(joint,a+r,detail);Point(joint,b+r,detail);
                    int l=first+2*j,r1=first+2*((j+1)%n);
                    Triangle(ca,r1,l);Triangle(cb,l+1,r1+1);
                    Triangle(l,r1,r1+1);Triangle(l,r1+1,l+1);
                }
            }

            // Start with a tetrahedron and expand a face only if a real
            // vertex lies more than the modelling tolerance outside it.
            struct Face {
                internal int A,B,C;
                internal V Normal;
                internal bool Done;
            }
            internal void Hull(int joint,List<V> src,float epsilon){
                if(src.Count<4)throw new InvalidOperationException("Missing armor panel");
                V Farthest(Func<V,float> distance){
                    V best=src[0];float score=float.NegativeInfinity;
                    foreach(V p in src){float d=distance(p);if(d>score){best=p;score=d;}}
                    return best;
                }
                V a=Farthest(p=>-p.X),b=Farthest(p=>V.DistanceSquared(p,a));
                V c=Farthest(p=>V.Cross(p-a,b-a).LengthSquared());
                V n=V.Cross(c-a,b-a),d=Farthest(p=>Abs(V.Dot(n,p-a)));
                V inner=(a+b+c+d)*.25f;
                int ia=Point(joint,a),ib=Point(joint,b),ic=Point(joint,c),id=Point(joint,d);
                var faces=new List<Face>();
                // Distinguish genuinely coplanar sole faces from facets
                // separated by less than a float ULP on the longest axis.
                // Tolerance belongs only in the decision to add a point.
                bool Outside(Face face,V p){
                    V o=Vertices[face.A].P,b1=Vertices[face.B].P,c1=Vertices[face.C].P;
                    double ux=(double)b1.X-o.X,uy=(double)b1.Y-o.Y,uz=(double)b1.Z-o.Z;
                    double vx=(double)c1.X-o.X,vy=(double)c1.Y-o.Y,vz=(double)c1.Z-o.Z;
                    return (uy*vz-uz*vy)*((double)p.X-o.X)+(uz*vx-ux*vz)*((double)p.Y-o.Y)
                         +(ux*vy-uy*vx)*((double)p.Z-o.Z)>0;
                }
                void Add(int x,int y,int z){
                    V origin=Vertices[x].P;
                    V normal=V.Normalize(V.Cross(Vertices[y].P-origin,Vertices[z].P-origin));
                    if(V.Dot(inner-origin,normal)>0){(z,y)=(y,z);normal=-normal;}
                    faces.Add(new Face{A=x,B=y,C=z,Normal=normal});
                }
                Add(ia,ib,ic);Add(ia,ib,id);Add(ia,ic,id);Add(ib,ic,id);
                var edges=new HashSet<(int,int)>();
                void Edge(int x,int y){if(!edges.Remove((y,x)))edges.Add((x,y));}
                for(int i=0;i<faces.Count;){
                    Face f=faces[i];
                    if(f.Done){i++;continue;}
                    V origin=Vertices[f.A].P,next=default;
                    float reach=epsilon;
                    foreach(V p in src){
                        float dist=V.Dot(f.Normal,p-origin);
                        if(dist>reach){next=p;reach=dist;}
                    }
                    if(reach<=epsilon){f.Done=true;faces[i++]=f;continue;}
                    edges.Clear();
                    for(int k=faces.Count-1;k>=0;k--){
                        Face old=faces[k];
                        if(!Outside(old,next))continue;
                        Edge(old.A,old.B);Edge(old.B,old.C);Edge(old.C,old.A);
                        faces.RemoveAt(k);
                    }
                    if(edges.Count<3||Vertices.Count-ia>256)throw new InvalidOperationException("Invalid armor shell");
                    int pivot=Point(joint,next);
                    foreach(var e in edges)Add(e.Item1,e.Item2,pivot);
                    i=0;
                }
                foreach(var f in faces)Triangle(f.A,f.B,f.C);
            }
        }
    }
}
