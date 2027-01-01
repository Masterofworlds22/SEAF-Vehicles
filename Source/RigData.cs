using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Patriot.Walker
{
    [Flags]
    internal enum Loss:byte { None=0, Gun=1, Rockets=2, LeftLeg=4, RightLeg=8, Hull=16, Hips=32, Legs=LeftLeg|RightLeg }

    internal sealed partial class RigData
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Corner { public Vector3 P,N; public float U,V,Joint; }
        public readonly Vector3[] Bind,Sockets;
        public readonly Vector3 SpinAxis,GunExit,SpindleTip;
        public readonly Vector3[] Bores=new Vector3[Rotor.Count];
        public readonly Corner[] Vertices;
        public readonly int[] Indices;
        internal readonly byte[] CabJoint;
        internal readonly Vector3[] Hinges=new Vector3[2];
        public readonly uint[] Pixels;
        public readonly int Width,Height;
        readonly float[] curves;
        readonly Vector3[] brace;
        // In-place pelvis offsets interleaved with pitch, roll and yaw.
        // The same 59-tick reaction curves apply to both shoulders.
        internal void Brace(int right,int left,out Vector3 offset,out Vector3 angles){
            if(left==0||right==0||left==right){
                Reaction(Math.Max(right,left)-1,right==left?0:right>0?1:-1,out offset,out angles);
                return;
            }
            // A second cannon can fire while the first is still kicking.
            // Weight both poses by their remaining displacement so the new
            // recoil starts at zero without snapping the torso upright.
            Reaction(right-1,1,out offset,out angles);
            Reaction(left-1,-1,out var other,out var tilt);
            float a=offset.LengthSquared()+angles.LengthSquared();
            float b=other.LengthSquared()+tilt.LengthSquared();
            if(b<=0)return;
            float mix=b/(a+b);
            offset=Vector3.Lerp(offset,other,mix);
            angles=Vector3.Lerp(angles,tilt,mix);
        }
        void Reaction(int tick,float side,out Vector3 offset,out Vector3 angles){
            offset=angles=Vector3.Zero;
            if(brace==null||tick<=0||tick>=59)return;
            float f=tick*(23f/59f);
            int i=(int)f*2;
            offset=Vector3.Lerp(brace[i],brace[i+2],f-(int)f);
            angles=Vector3.Lerp(brace[i+1],brace[i+3],f-(int)f);
            offset.X*=side;angles.Y*=side;angles.Z*=side;
        }
        internal readonly struct Patch {
            internal readonly Loss region;
            internal readonly byte joint,detail;
            internal readonly Vector3[] points;
            internal readonly ushort[] indices;
            internal Patch(BinaryReader r){
                region=(Loss)r.ReadByte();joint=r.ReadByte();detail=r.ReadByte();r.ReadByte();
                int n=r.ReadInt32(),m=r.ReadInt32();
                Require(region is Loss.LeftLeg or Loss.RightLeg or Loss.Hull or Loss.Hips);
                Require(joint<28&&detail is 10 or 11&&n>0&&n<=65535&&m>0&&m<120000&&m%3==0);
                points=Read<Vector3>(r,n);indices=Read<ushort>(r,m);
                foreach(ushort id in indices)Require(id<n);
            }
        }
        internal readonly Patch[] damage;
        const int Cycle=8*32*9;
        readonly float[] limp;
        readonly Vector3[] tilts,steps;
        readonly Vector2[] timing;
        internal static T[] Read<T>(BinaryReader r,int n) where T:unmanaged {
            var items=new T[n];
            var bytes=MemoryMarshal.AsBytes(items.AsSpan());
            while(bytes.Length>0) {
                int done=r.Read(bytes);if(done<=0)throw new EndOfStreamException();
                bytes=bytes.Slice(done);
            }
            return items;
        }
        static void Require(bool condition){if(!condition)throw new InvalidDataException("EXO-45 runtime model layout");}
        public RigData(string path):this(path,true){}
        internal RigData(string path,bool loadAtlas){
            IndexWeapons(path);
            factory=new Lazy<FactoryRig>(()=>new FactoryRig(this,path));
            string stagger=Path.Combine(path,"brace.bin");
            if(File.Exists(stagger)){
                using var stream=new BinaryReader(File.OpenRead(stagger));
                Require(new string(stream.ReadChars(4))=="BRC1");
                brace=Read<Vector3>(stream,48);
                Require(stream.BaseStream.Position==stream.BaseStream.Length);
                foreach(var sample in brace)Require(sample.LengthSquared()<1);
            }
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"rig.bin")))){
                Require(BitConverter.IsLittleEndian&&new string(r.ReadChars(4))=="EXO2");
                Width=r.ReadInt32();Height=r.ReadInt32();
                int n=r.ReadInt32(),v=r.ReadInt32(),f=r.ReadInt32();
                Require(Width>0&&Width<=4096&&Height<=4096&&Height>0&&n==29&&v>0&&v<450000&&f>0&&f<1000000&&f%3==0);
                Bind=Read<Vector3>(r,n);Vertices=Read<Corner>(r,v);Indices=Read<int>(r,f);
                // The runtime display mesh uses solid panel colors. Export tools
                // still use the full atlas. Validate its extent in either mode.
                Require(r.BaseStream.Length-r.BaseStream.Position==Width*Height*sizeof(uint));
                Pixels=loadAtlas?Read<uint>(r,Width*Height):Array.Empty<uint>();
            }
            CabJoint=new byte[Vertices.Length];Array.Fill(CabJoint,(byte)1);
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"doors.bin")))){
                Require(new string(r.ReadChars(4))=="DR02");
                for(int j=0;j<2;j++){
                    Hinges[j]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    int n=r.ReadInt32();Require(n==(j==0?810:702));
                    foreach(int id in Read<int>(r,n)){
                        Require((uint)id<Vertices.Length&&Vertices[id].Joint==1&&CabJoint[id]==1);
                        CabJoint[id]=(byte)(26+j);
                    }
                }
                foreach(int id in Read<int>(r,300)){
                    Require((uint)id<Vertices.Length&&CabJoint[id] is 26 or 27);
                    CabJoint[id]=byte.MaxValue;
                }
                Require(r.BaseStream.Position==r.BaseStream.Length);
            }
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"attachments.bin")))){
                Require(new string(r.ReadChars(4))=="MNT1");
                // Elevation pivot, signal exit, barrel spindle, then 14 individual rocket tubes.
                Sockets=Read<Vector3>(r,17);
                // Export verifies that the muzzle and barrel_spin local Y axes
                // are parallel. The marker itself sits on a single offset bore.
                SpinAxis=Vector3.Normalize(Bind[26]);
                float lip=0;
                for(int joint=24;joint<=25;joint++){
                    int count=r.ReadInt32();
                    Require(count==(joint==24?615:1927));
                    foreach(int i in Read<int>(r,count)){
                        Require(i>=0&&i<Vertices.Length&&Vertices[i].Joint==(joint==24?1:2));
                        Vertices[i].Joint=joint;
                        if(joint==25)lip=MathF.Max(lip,Vector3.Dot(Vertices[i].P-Bind[24],SpinAxis));
                    }
                }
                Require(r.BaseStream.Position==r.BaseStream.Length);
                // Extend the authored firing point along its own bore to the
                // end of the model. The spindle never serves as a shot origin.
                Require(lip>0&&lip<.1f);
                GunExit=Bind[24]+lip*SpinAxis;
                SpindleTip=Sockets[2]+Vector3.Dot(GunExit-Sockets[2],SpinAxis)*SpinAxis;
                for(int i=0;i<Bores.Length;i++)
                    Bores[i]=SpindleTip+Vector3.Transform(GunExit-SpindleTip,
                        Quaternion.CreateFromAxisAngle(SpinAxis,2*MathF.PI*i/Bores.Length));
            }
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"gait.bin")))){
                Require(new string(r.ReadChars(4))=="GAT1"&&r.ReadInt32()==8&&r.ReadInt32()==32&&r.ReadInt32()==9);
                curves=Read<float>(r,Cycle);
                Require(r.BaseStream.Position==r.BaseStream.Length);
            }
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(path,"damage.bin")))){
                Require(new string(r.ReadChars(4))=="DMG2");
                int count=r.ReadInt32();Require(count>0&&count<=32);
                limp=Read<float>(r,2*Cycle);
                tilts=Read<Vector3>(r,16*32);
                timing=Read<Vector2>(r,16);
                steps=Read<Vector3>(r,16*17);
                foreach(var w in timing)Require(w.X>=0&&w.X<.5f&&w.Y>.75f&&w.Y<1.25f);
                damage=new Patch[count];
                for(int i=0;i<count;i++)damage[i]=new Patch(r);
                Require(r.BaseStream.Position==r.BaseStream.Length);
            }
        }
        static float Sector(float direction,out int a,out int b) {
            int i=(int)MathF.Floor(direction);
            a=i&7;b=(i+1)&7;
            float u=direction-i;
            return u*u*(3-2*u);
        }
        public Vector2 Window(int side,float direction) {
            float mix=Sector(direction,out int a,out int b);
            return Vector2.Lerp(timing[side*8+a],timing[side*8+b],mix);
        }
        public Vector3 Swing(int side,float direction,float progress) {
            float mix=Sector(direction,out int a,out int b);
            float u=Math.Clamp(progress,0,1)*16;
            int k=Math.Min(15,(int)u);
            Vector3 At(int i){
                int n=(8*side+i)*17+k;
                return Vector3.Lerp(steps[n],steps[n+1],u-k);
            }
            return Vector3.Lerp(At(a),At(b),mix);
        }
        // Blend adjacent headings in the same cycle. A direction change must
        // never resynchronize a delayed injured step to the intact walk.
        public Vector3 Sample(float direction,float phase,Span<float> channels,float left,float right) {
            float amount=Sector(direction,out int da,out int db);
            float u=32*phase;
            int k=(int)MathF.Floor(u);
            float t=u-k;
            int a=da*32*9,b=db*32*9;
            float At(float[] data,int i){
                float x=Hermite(data,a+i,k,t);
                return x+amount*(Hermite(data,b+i,k,t)-x);
            }
            if(left==0&&right==0){
                for(int i=0;i<9;i++)channels[i]=At(curves,i);
                return default;
            }
            // With both legs damaged, keep each leg's own bend. Transfer
            // the body weight to the active clip instead of averaging away
            // two opposite rolls and yaw impulses.
            float both=MathF.Min(left,right);
            float swingLeft=.5f-.5f*MathF.Cos(2*MathF.PI*(phase-MathF.Floor(phase)));
            float lw=left-both*(1-swingLeft),rw=right-both*swingLeft;
            for(int i=0;i<9;i++){
                float v=At(curves,i);
                float l=i<5?lw:i<7?left:left-both;
                float r=i<5?rw:i<7?right-both:right;
                if(l>0)channels[i]=v+l*(At(limp,i)-v);
                else channels[i]=v;
                if(r>0)channels[i]+=r*(At(limp,i+Cycle)-v);
            }
            Vector3 Pelvis(int index){
                int n=32*index;
                return Vector3.Lerp(tilts[n+(k&31)],tilts[n+((k+1)&31)],t);
            }
            return lw*Vector3.Lerp(Pelvis(da),Pelvis(db),amount)
                 +rw*Vector3.Lerp(Pelvis(8+da),Pelvis(8+db),amount);
        }
        static float Hermite(float[] curves,int offset,int k,float t){
            float a=curves[offset+9*((k-1)&31)],b=curves[offset+9*(k&31)];
            float c=curves[offset+9*((k+1)&31)],d=curves[offset+9*((k+2)&31)];
            return b+.5f*t*(c-a+t*(2*a-5*b+4*c-d+t*(-a+3*b-3*c+d)));
        }
    }
}
