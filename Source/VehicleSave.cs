using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using HarmonyLib;
using SuperDestroyer;
using Verse;
using K=SuperDestroyer.StratagemKind;
using Entry=Patriot.VehicleStratagems.Entry;

namespace Patriot {
    // SD serializes named enum members as names, but undefined extensions as
    // decimal tokens. Once Scribe parses "49" and "OrbitalGas" on an unstable
    // ship, both are the same enum value. Inspect the in-memory document once,
    // before any components, maps, or jobs load. Never write to the source file.
    [HarmonyPatch(typeof(Game),nameof(Game.LoadGame))]
    internal static class VehicleSave {
        internal const string Marker="seafVehicleRegistry";
        internal const int Version=1;
        static void Prefix(){
            if(Scribe.mode!=LoadSaveMode.LoadingVars)return;
            var root=Scribe.loader.curXmlParent?.OwnerDocument?.DocumentElement;
            // A restored effect may run before the War Table is ever opened.
            VehicleStratagems.Verify();
            int changed=Upgrade(root);
            if(changed!=0)Log.Message($"[SEAF Vehicles] Migrated {changed} legacy exosuit references in memory. Save to a new slot to retain them.");
        }
        static bool Experimental(XmlElement root){
            var ids=root.SelectNodes("meta/modIds/li");
            var names=root.SelectNodes("meta/modNames/li");
            if(ids.Count!=names.Count)return false;
            for(int i=0;i<ids.Count;i++){
                string id=ids[i].InnerText;
                if((id.Equals("mow.seafvehicles.patriot",StringComparison.OrdinalIgnoreCase)||
                    id.Equals("mow.seafvehicles.patriot_steam",StringComparison.OrdinalIgnoreCase))&&
                    names[i].InnerText=="SEAF Vehicles: Patriot (Retrofit experiment)")return true;
            }
            return false;
        }
        static InvalidDataException Unsafe(string reason)=>new(
            "[SEAF Vehicles] Load stopped before reading ship contracts. "+reason+
            " The save was not changed. Use the matching ship and vehicle build or restore the original pre-upgrade save.");

        internal static int Upgrade(XmlElement root){
            const string path="game/components/li[@Class='SuperDestroyer.GameComponent_SD']";
            if(root?.Name!="savegame"||root.SelectSingleNode(path) is not XmlElement sd)return 0;
            string version=sd[Marker]?.InnerText;
            if(version!=null&&version!=Version.ToString(CultureInfo.InvariantCulture))
                throw Unsafe("Unsupported vehicle registry version "+version+".");

            var entries=VehicleStratagems.Entries.Where(x=>x.Legacy!=null).ToArray();
            var owned=new Dictionary<(string id,string raw),Entry>();
            var changes=new List<(XmlNode field,string value)>();
            bool prior=version==null&&Experimental(root);
            bool named=false;
            var contractIds=new HashSet<string>();
            string Slot(Entry e)=>((int)e.Slot).ToString(CultureInfo.InvariantCulture);
            foreach(XmlElement contract in sd.SelectNodes("contracts/li")){
                string id=contract["id"]?.InnerText;
                if(id!=null&&!contractIds.Add(id))throw Unsafe("Duplicate ship contract "+id+".");
                var slots=contract.SelectNodes("loadout/li").Cast<XmlNode>().Select(x=>x.InnerText).ToArray();
                foreach(var e in entries){
                    if(slots.Contains(e.NativeName)){
                        if(!Enum.IsDefined(typeof(K),e.NativeName))throw Unsafe(e.NativeName+" requires a newer Super Destroyer.");
                        named=true;
                    }
                    if(!slots.Contains(e.Legacy))continue;
                    if(!prior||string.IsNullOrEmpty(id)||slots.Contains(e.NativeName)||slots.Contains(Slot(e))||
                       slots.Count(x=>x==e.Legacy)!=1||!owned.TryAdd((id,e.Legacy),e))
                        throw Unsafe($"Cannot establish ownership of slot {e.Legacy} on contract {id}.");
                }
            }
            if(prior&&named)Log.Warning("[SEAF Vehicles] An unversioned retrofit save includes named ship stratagems. "+
                "Their native names are preserved. If the old conflicting build already rewrote a vehicle call, restore a save from before that session.");

            void Plan(XmlNode field,string id){
                string raw=field.InnerText;
                foreach(var e in entries){
                    bool vehicle=owned.ContainsKey((id,e.Legacy));
                    if(vehicle&&(raw==e.NativeName||raw==Slot(e)))
                        throw Unsafe($"Conflicting references to {e.Legacy} and {raw} on contract {id}.");
                    if(raw!=e.Legacy)continue;
                    if(!vehicle)throw Unsafe($"Orphaned slot {raw} on contract {id}.");
                    changes.Add((field,Slot(e)));
                }
            }
            foreach(XmlElement contract in sd.SelectNodes("contracts/li")){
                string id=contract["id"]?.InnerText;
                var keys=new HashSet<string>();
                foreach(XmlNode key in contract.SelectNodes("sentryReadyTicks/keys/li"))
                    if(owned.ContainsKey((id,key.InnerText))&&!keys.Add(key.InnerText))
                        throw Unsafe($"Duplicate cooldown key {key.InnerText} on contract {id}.");
                foreach(XmlNode field in contract.SelectNodes("loadout/li|preparedKind|sentryReadyTicks/keys/li"))
                    Plan(field,id);
            }
            foreach(XmlElement item in sd.SelectNodes("calls/li|preparationQueues/li/orders/li"))
                if(item["kind"]!=null)Plan(item["kind"],item["contractId"]?.InnerText);
            if(changes.Count==0)return 0;

            // Only jobs encode the kind as a cell, even for named SD entries.
            // The same contract must actually own that exact old vehicle slot.
            foreach(XmlNode def in root.SelectNodes("game//def[.='SD_EnterCode']")){
                var job=def.ParentNode;
                string id=job["count"]?.InnerText;
                var target=job["targetB"];
                if(target==null)continue;
                foreach(var e in entries)
                    if(owned.ContainsKey((id,e.Legacy))&&target.InnerText=="("+e.Legacy+", 0, 0)")
                        changes.Add((target,"("+Slot(e)+", 0, 0)"));
            }
            foreach(var change in changes)change.field.InnerText=change.value;
            return changes.Count;
        }
    }

    [HarmonyPatch(typeof(GameComponent_SD),nameof(GameComponent_SD.ExposeData))]
    static class RegistryStamp {
        static void Prefix(){
            if(Scribe.mode!=LoadSaveMode.Saving)return;
            int version=VehicleSave.Version;
            Scribe_Values.Look(ref version,VehicleSave.Marker);
        }
    }
}
