using System;
using System.Linq;
using SuperDestroyer;
using Verse;
using K=SuperDestroyer.StratagemKind;

namespace Patriot {
    // This is a persistent allocation table, never a search for a free number.
    // Model is the physical vehicle saved by VF. Slot is SD's wire value (also
    // in PatriotDrop.xml). Legacy is a *numeric token* from the .12 serializer.
    // Keep old allocations even when a variant is retired.
    internal static class VehicleStratagems {
        internal readonly record struct Entry(int Model,K Slot,string DefName,string Legacy,string NativeName);
        internal static readonly Entry[] Entries={
            new(45,(K)45,   "SEAF_EXO45_Deployment",null,null),
            new(49,(K)20001,"SEAF_EXO49_Deployment","49","OrbitalGas"),
            new(51,(K)20002,"SEAF_EXO51_Deployment","51","EagleNapalm"),
            new(55,(K)20003,"SEAF_EXO55_Deployment","55","SentryMortarGas")
        };
        internal static bool TryModel(K slot,out int model){
            foreach(var e in Entries)
                if(e.Slot==slot){model=e.Model;return true;}
            model=0;
            return false;
        }
        internal static int Model(K slot)=>TryModel(slot,out int id)?id:
            throw new ArgumentOutOfRangeException(nameof(slot),slot,"Unknown SEAF vehicle stratagem.");

        internal static void Verify(){
            var defs=DefDatabase<StratagemDef>.AllDefsListForReading;
            foreach(var e in Entries){
                var matches=defs.Where(d=>d.kind==e.Slot).ToArray();
                if(Enum.IsDefined(typeof(K),e.Slot)||SDService.SupportedKinds.Contains(e.Slot)||
                   Entries.Count(x=>x.Model==e.Model||x.Slot==e.Slot)!=1||
                   matches.Length!=1||matches[0].defName!=e.DefName){
                    var owners=string.Join(", ",matches.Select(d=>d.defName+" ("+d.modContentPack?.PackageId+")"));
                    throw new InvalidOperationException($"[SEAF Vehicles] Registration conflict for {e.DefName} at SD slot {(int)e.Slot} ({e.Slot}). "+
                        $"Expected one matching vehicle definition and no built-in entry. Found [{owners}]. Check the ship and vehicle versions. No fallback ID was assigned.");
                }
            }
        }
    }
}
