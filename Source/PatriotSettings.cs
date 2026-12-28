using System;
using HarmonyLib;
using SuperDestroyer;
using UnityEngine;
using Vehicles;
using Verse;

namespace Patriot {
    public sealed class PatriotSettings:ModSettings {
        public bool enabled;
        public int maximum=8;
        public override void ExposeData(){
            Scribe_Values.Look(ref enabled,"limitPatriots",false);
            Scribe_Values.Look(ref maximum,"patriotsPerMap",8);
            maximum=Math.Max(1,maximum);
        }
    }

    public sealed partial class PatriotMod {
        internal static PatriotSettings Options;
        string buffer;
        public override string SettingsCategory()=>Options==null?null:"SEAF Vehicles • Patriot";
        public override void DoSettingsWindowContents(Rect inRect){
            var listing=new Listing_Standard();
            listing.Begin(new Rect(inRect.x,inRect.y,Mathf.Min(560,inRect.width),inRect.height));
            listing.CheckboxLabeled("Limit Patriots per map",ref Options.enabled);
            listing.GapLine();
            listing.Label("If movement slows the game, try 8 Patriots per map. For heavier colonies, try 4.");
            listing.Gap();
            if(Options.enabled){
                var entry=listing.GetRect(28);
                Widgets.Label(new Rect(entry.x,entry.y,entry.width-88,entry.height),"Maximum per map");
                Widgets.TextFieldNumeric(new Rect(entry.xMax-80,entry.y,80,entry.height),ref Options.maximum,ref buffer,1);
                listing.Gap(6);
                var row=listing.GetRect(32);
                float width=(row.width-8)/2;
                if(Widgets.ButtonText(new Rect(row.x,row.y,width,32),"Use 4")){Options.maximum=4;buffer="4";}
                if(Widgets.ButtonText(new Rect(row.x+width+8,row.y,width,32),"Use 8")){Options.maximum=8;buffer="8";}
            }else listing.Label("Unlimited. New drops have no population restriction.");
            listing.Gap();
            listing.Label("Piloted, parked and incoming Patriots all count. Lowering the limit can cancel incoming drops without refunding their charges. Existing suits stay on the map.");
            listing.End();
        }
    }

    [HarmonyPatch(typeof(GameComponent_SD),"AvailableCore")]
    static class PatriotSlots {
        // AvailableCore covers foot calls and the mounted command. ValidateTarget
        // repeats the check at release, before SD issues an ID or charges a call.
        static void Postfix(Pawn __0,ContractRecord __1,StratagemKind __2,ref string __4,ref bool __result){
            if(!__result||__2!=PatriotCall.Kind)return;
            if(PatriotCharge.Spent(__1)){
                __result=false;__4=PatriotCharge.SpentReason;return;
            }
            __result=Available(Launcher.MapOf(__0),-1,out __4);
        }

        internal static bool Available(Map map,int ownId,out string reason){
            reason=null;
            var settings=PatriotMod.Options;
            if(map==null||settings?.enabled!=true)return true;
            int limit=Math.Max(1,settings.maximum);
            int live=0,inbound=0;
            // The render fleet only tracks the current view. Count the actual
            // map, including empty suits and those managed by other factions.
            foreach(var p in map.mapPawns.AllPawnsSpawned)
                if(p is VehiclePawn v&&v.Spawned&&!v.Dead&&v.def.defName=="SEAF_EXO45_Patriot")live++;
            var calls=SDService.Registry?.calls;
            if(calls!=null)foreach(var c in calls){
                if(c.map!=map||c.kind!=PatriotCall.Kind||c.phase==CallPhase.Complete||c.phase==CallPhase.Cancelled)continue;
                // Monotonic SD ids reserve in release order. A call never
                // takes its own last spot or loses it to a later request.
                if(ownId<0||c.id<ownId)inbound++;
            }
            if(live+inbound<limit)return true;
            reason=$"Patriot limit reached on this map ({live} deployed, {inbound} inbound, limit {limit}).";
            return false;
        }
    }
}
