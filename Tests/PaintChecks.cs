using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Patriot;
using RimWorld;
using UnityEngine;
using Vehicles;
using Verse;

namespace RetrofitProof {
    internal static partial class Program {
        static object Scheme(VehiclePawn suit)=>Get(Tank(suit),"Paint");
        static void Colors(object p,params int[] values){
            string[] names={"Chassis","Panels","Accent","LeftArm","LeftAccent","RightArm","RightAccent"};
            Require(values.Length==names.Length,"seven paint controls");
            var method=AccessTools.Method(p.GetType(),"Resolve");
            for(int i=0;i<values.Length;i++){
                int raw=(int)AccessTools.Property(p.GetType(),names[i]).GetValue(p);
                int encoded=values[i]<0?0:0x1000000|values[i];
                Require(raw==encoded,$"{names[i]} was {raw:X} expected {encoded:X}");
                int parent=i switch {3 or 5=>1,4 or 6=>2,_=>0};
                int rgb=values[i]>=0?values[i]:values[parent]>=0?values[parent]:values[0];
                var zone=Enum.Parse(method.GetParameters()[0].ParameterType,names[i]);
                int actual=(int)method.Invoke(p,new[]{zone});
                Require(actual==(rgb<0?0:0x1000000|rgb),$"{names[i]} link resolved to {actual:X}");
            }
        }
        static object PaintFrame(VehiclePawn v){
            var driver=Driver(v);
            var pose=Get(driver,"Pose");var frame=Get(driver,"frame");
            Require(Get(pose,"Paint").Equals(Scheme(v)),"map color stale "+v);
            Require(frame!=null&&(int)Get(driver,"Rejected")==0,"valid sprite "+v);
            Require((bool)AccessTools.Method(frame.GetType(),"Same").Invoke(frame,new[]{pose}),"stale pose "+v);
            return frame;
        }
        static IEnumerable<int> PaintTaps(params string[] ids){
            foreach(var id in ids)foreach(var f in Tap("Paint."+id))yield return 0;
        }
        // Exercise a real slider in the private input dispatcher. Its green
        // track lies midway between the second swatch row and the link button.
        static IEnumerable<int> PaintInput(){
            var initial=Get(screen,"draft");
            var swatch=controls["Paint.Color.14"];
            var follow=controls["Paint.Link"];
            cursor14=new Vector2(follow.x,swatch.y+(follow.y-swatch.y)*.52f);
            yield return 0;yield return 0;
            press14=1;yield return 0;
            // Verse updates a Windows slider on MouseDrag, not MouseDown.
            press14=3;cursor14.x=swatch.x;yield return 0;
            press14=2;yield return 0;press14=0;
            yield return 0;
            Require(!initial.Equals(Get(screen,"draft")),"real RGB slider did not change the draft");
            var parse=AccessTools.Method(typeof(PatriotUpgrades),"ReadHex");
            foreach(var input in new[]{"#000000","G12345","FF","1234567","#7F0a0A"}){
                parse.Invoke(screen,new object[]{input});
                bool valid=input.StartsWith("#");
                Require(valid==(bool)Get(screen,"validHex"),"hex validation "+input);
                Colors(Get(screen,"draft"),input=="#7F0a0A"?0x7f0a0a:0,-1,-1,-1,-1,-1,-1);
            }
        }
        static IEnumerable<int> PaintLegacy(){
            var suit=Fleet().Single();
            int[] stock={-1,-1,-1,-1,-1,-1,-1};
            Colors(Scheme(suit),stock);
            FrameWorkshop(suit);
            foreach(var f in Wait(10))yield return 0;
            foreach(var f in OpenHangar(suit))yield return 0;
            foreach(var f in PaintTaps("Open"))yield return 0;
            Colors(Get(screen,"draft"),stock);
            LogLine($"Paint area {UI.screenWidth} x {UI.screenHeight}, tab {Get(screen,"size")}");
            foreach(var f in PaintTaps("Preset.1","Next","Zone.RightAccent"))yield return 0;
            foreach(var f in Shot("paint-legacy"))yield return 0;
            foreach(var f in PaintTaps("Apply"))yield return 0;
            Colors(Scheme(suit),0xfad538,-1,0x1e2022,-1,-1,-1,-1);
            PaintFrame(suit);
            LogLine("Pre-paint save kept original finish until explicit apply.");
        }
        static IEnumerable<int> PaintChecks(){
            manual=true;
            if(mode=="hangarpaintlegacy"){
                foreach(var f in PaintLegacy())yield return 0;
                yield break;
            }
            bool load=mode.StartsWith("hangarpaintload");
            VehiclePawn suit,peer;
            if(load){
                var group=Fleet();
                Require(group.Count==2,"two saved vehicles");
                suit=group[0];peer=group[1];
            }else{
                var flat=PavedSite(map.Center+new IntVec3(0,0,-23));
                VehiclePawn Place(int x)=>(VehiclePawn)Call("NewPatriot",flat+new IntVec3(x,0,0),map,Rot4.South,false);
                suit=Place(3);peer=Place(-3);
            }
            FrameWorkshop(suit);
            foreach(var f in Step(156))yield return 0;
            foreach(var f in OpenHangar(suit))yield return 0;
            int start=Tick;
            const int blue=0x357ba5,orange=0xf99334,white=0xd0d9df,red=0x7f0a0a,green=0x448070,yellow=0xfad538;
            int[] stock={-1,-1,-1,-1,-1,-1,-1};
            int[] custom={blue,-1,orange,white,-1,red,yellow};
            if(load){
                Colors(Scheme(suit),custom);Colors(Scheme(peer),green,-1,-1,-1,-1,-1,-1);
                Require(suit.CompUpgradeTree.NodeUnlocked(Node(suit,7)),"saved arm fit");
                PaintFrame(suit);
                foreach(var f in PaintTaps("Open","Next"))yield return 0;
                Colors(Get(screen,"draft"),custom);
                foreach(var f in Shot("paint-loaded"))yield return 0;
                foreach(var f in PaintTaps("Zone.LeftArm","Link","Zone.RightAccent","Link","Zone.Panels","Color.12","Apply"))yield return 0;
                Colors(Scheme(suit),blue,green,orange,-1,-1,red,-1);
                foreach(var f in PaintTaps("Open","Preset.0","Apply"))yield return 0;
                Colors(Scheme(suit),stock);PaintFrame(suit);
                Colors(Scheme(peer),green,-1,-1,-1,-1,-1,-1);
                Require(start==Tick,"paused restore");
                LogLine("Reload preserved independent links, socket equipment and factory reset.");
                // The palette belongs to the socket, including across real
                // new-arm installs, extra armor and the damaged cab swap.
                v=peer;Unlock(peer,2);SetWeapon(0,ArmWeapon.Autocannon);SetWeapon(1,ArmWeapon.Autocannon);
                Unlock(suit,0);Unlock(suit,11);
                foreach(var f in Step(12))yield return 0;
                FrameWorkshop(peer);
                foreach(var f in OpenHangar(peer))yield return 0;
                foreach(var f in PaintTaps("Open","Preset.1","Prev"))yield return 0;
                foreach(var f in Shot("paint-autocannons"))yield return 0;
                foreach(var f in PaintTaps("Apply"))yield return 0;
                foreach(var f in OpenHangar(suit))yield return 0;
                foreach(var f in PaintTaps("Open","Preset.3","Zone.LeftArm","Color.1","Zone.RightArm","Color.6","Next"))yield return 0;
                foreach(var f in Shot("paint-plates"))yield return 0;
                foreach(var f in PaintTaps("Apply"))yield return 0;
                Find.Selector.ClearSelection();cursor14=new Vector2(98,90);Focus(peer.Position+IntVec3.East*3,4.3f);
                foreach(var f in Shot("paint-refits"))yield return 0;
                PaintFrame(peer);PaintFrame(suit);
                suit.statHandler.GetComponent("Hull").SetHealth(350);
                foreach(var f in Step(12))yield return 0;
                foreach(var f in Shot("paint-damage"))yield return 0;
                Require(Get(Get(Driver(suit),"Pose"),"Damage").ToString().Contains("Hull"),"cab did not enter damaged pose");
                PaintFrame(suit);Colors(Scheme(suit),0x687f90,-1,0xf5c631,white,-1,red,-1);
                yield break;
            }
            Colors(Scheme(suit),stock);Colors(Scheme(peer),stock);
            var original=PaintFrame(suit);
            float mass=Mass(suit),fuel=Tank(suit).Fuel,value=suit.MarketValue;
            int ammo=Gun(suit).shellCount;
            foreach(var f in Shot("paint-entry"))yield return 0;
            foreach(var f in PaintTaps("Open"))yield return 0;
            foreach(var f in PaintInput())yield return 0;
            foreach(var f in PaintTaps("Preset.1"))yield return 0;
            Colors(Get(screen,"draft"),yellow,-1,0x1e2022,-1,-1,-1,-1);
            foreach(var f in Shot("paint-preset"))yield return 0;
            foreach(var f in PaintTaps("Preset.2","Preset.3","Cancel"))yield return 0;
            Colors(Scheme(suit),stock);Require(ReferenceEquals(PaintFrame(suit),original),"preview changed map");
            foreach(var f in PaintTaps("Open","Color.13"))yield return 0;
            Colors(Get(screen,"draft"),blue,-1,-1,-1,-1,-1,-1);
            foreach(var f in PaintTaps("Zone.LeftAccent","Link","Zone.Chassis","Color.12"))yield return 0;
            Colors(Get(screen,"draft"),green,-1,-1,-1,blue,-1,-1);
            foreach(var f in PaintTaps("Zone.LeftAccent","Link","Zone.Chassis","Color.13"))yield return 0;
            Colors(Get(screen,"draft"),blue,-1,-1,-1,-1,-1,-1);
            foreach(var f in PaintTaps("Zone.Accent","Color.8","Zone.RightArm","Color.6",
                "Zone.LeftArm","Color.1","Zone.RightAccent","Color.9","Prev"))yield return 0;
            foreach(var f in Shot("paint-quarter"))yield return 0;
            foreach(var f in PaintTaps("Next","Zone.LeftArm"))yield return 0;
            Colors(Get(screen,"draft"),custom);Colors(Scheme(suit),stock);
            foreach(var f in Shot("paint-editor"))yield return 0;
            foreach(var f in PaintTaps("Apply"))yield return 0;
            Colors(Scheme(suit),custom);
            PaintFrame(suit);
            Equal(mass,Mass(suit),"paint mass");Equal(fuel,Tank(suit).Fuel,"paint fuel");
            Equal(value,suit.MarketValue,"paint market value");
            Require(ammo==Gun(suit).shellCount&&start==Tick,"paused apply and untouched ammo");
            foreach(var f in PaintTaps("Open","Zone.Chassis","Color.12"))yield return 0;
            foreach(var f in OpenHangar(peer))yield return 0;
            foreach(var f in PaintTaps("Open"))yield return 0;
            Colors(Get(screen,"draft"),stock);
            foreach(var f in PaintTaps("Color.12","Apply"))yield return 0;
            Colors(Scheme(peer),green,-1,-1,-1,-1,-1,-1);Colors(Scheme(suit),custom);
            Find.Selector.ClearSelection();cursor14=new Vector2(98,90);Focus(peer.Position+IntVec3.East*3,4.3f);
            foreach(var f in Shot("paint-pair"))yield return 0;
            Require(!ReferenceEquals(PaintFrame(suit),PaintFrame(peer)),"two liveries share a cached frame");
            Unlock(suit,2);Unlock(suit,7);
            foreach(var f in Step(4))yield return 0;
            foreach(var f in Shot("paint-swapped"))yield return 0;
            Colors(Scheme(suit),custom);PaintFrame(suit);
            LogLine("Verified paused paint, draft isolation, two visible hulls and mirrored Gatlings.");
            Save();
        }
    }
}
