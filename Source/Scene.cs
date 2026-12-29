using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using SuperDestroyer;
using Vehicles;
using Verse;
using Patriot.Walker;

namespace Patriot {
    public sealed partial class PatriotMod:Mod {
        public PatriotMod(ModContentPack pack):base(pack){
            Options=GetSettings<PatriotSettings>();
            Scene.Root=pack.RootDir;
            new Harmony("seaf.vehicles.patriot").PatchAll(typeof(PatriotMod).Assembly);
            Scene.ListenForPlantContact();
        }
    }

    [HarmonyPatch(typeof(Root_Play),"Update")]
    static class FrameHook {
        static void Prefix()=>Scene.ReleaseRetiredFlights();
        static void Postfix()=>Scene.Frame();
    }
    [HarmonyPatch(typeof(TickManager),nameof(TickManager.DoSingleTick))]
    static class StepHook {
        static void Postfix(){if(Scene.Active)Scene.Step();}
    }
    [HarmonyPatch(typeof(VehiclePawn),nameof(VehiclePawn.SpawnSetup))]
    static class VehicleArrival {
        // Newly delivered vehicles bind immediately after landing. Caravans and
        // transferred vehicles may also arrive when the clock is paused.
        static void Postfix(VehiclePawn __instance){
            if(__instance.def.defName=="SEAF_EXO45_Patriot")
                __instance.Map?.GetComponent<MapComponent_Patriot>()?.InvalidateFleet();
        }
    }
    [HarmonyPatch(typeof(GameDataSaveLoader),nameof(GameDataSaveLoader.LoadGame),new Type[]{typeof(string)})]
    static class ReleaseControl {
        static void Prefix(){
            if(!Scene.Active||Current.ProgramState!=ProgramState.Playing)return;
            // VP asks a selected hull about exit cells during the last repaint.
            if(Find.Selector.SingleSelectedThing is VehiclePawn v&&Scene.InFleet(v))
                Find.Selector.Deselect(v);
            Scene.Detach();
        }
    }
    [HarmonyPatch(typeof(Root_Entry),"Update")]
    static class MenuHook {
        static void Prefix()=>Scene.ReleaseRetiredFlights();
        static void Postfix(){
            if(Scene.Active&&!LongEventHandler.AnyEventNowOrWaiting)Scene.Detach();
        }
    }

    public sealed partial class MapComponent_Patriot:MapComponent {
        internal int hull=-1;
        internal bool dirty=true;
        internal List<CabState> cabins=new();
        internal List<GroundImpact> impacts=new();
        public MapComponent_Patriot(Map map):base(map){}
        internal void InvalidateFleet()=>dirty=true;
        public override void ExposeData(){
            Scribe_Values.Look(ref hull,"patriotHull",-1);
            Scribe_Collections.Look(ref cabins,"patriotCabins",LookMode.Deep);
            Scribe_Collections.Look(ref impacts,"patriotImpacts",LookMode.Deep);
            cabins??=new();
            impacts??=new();
            ExposeFuses();
        }
        public override void MapComponentTick(){
            TickFuses();
            ExpirePartBreaks();
            if(impacts.Count==0)return;
            int cutoff=SDService.Tick-GroundLayers.LandingTicks;
            for(int i=impacts.Count-1;i>=0;i--)if(impacts[i].tick<=cutoff)impacts.RemoveAt(i);
        }
        public override void MapComponentDraw(){
            if(map!=Find.CurrentMap)return;
            foreach(var p in impacts)GroundLayers.Draw(map,p);
            DrawFuses();
            DrawPartBreaks();
            if(!Scene.Playing)return;
            try{Scene.Draw();}catch(Exception error){Scene.DrawError(error);}
        }
    }

    static partial class Scene {
        internal static string Root;
        internal static bool Active=>Map!=null;
        internal static bool Playing=>Active&&Current.ProgramState==ProgramState.Playing&&Map==Find.CurrentMap&&LocalHull(vehicle);
        static Map Map;
        static MapComponent_Patriot marker;
        static VehiclePawn vehicle;
        static VehicleInput input;
        static int Now=>Find.TickManager.TicksGame;
        static int lastTick=-1,launchTick=-1;
        static IntVec3 Drop;
        static ThingDef TD(string name)=>DefDatabase<ThingDef>.GetNamed(name);
        internal static void DrawError(Exception error)=>unit?.DrawError(error);

        static void SelectSuit(){
            Find.Selector.ClearSelection();
            Find.Selector.Select(vehicle,false,false);
        }
        internal static void Detach(){
            if(!Active)return;
            LeavePilot();ResetInput();
            if(Launcher.Armed&&Current.ProgramState==ProgramState.Playing)CancelBeacon();
            Launcher.Armed=false;Launcher.Bind(null,null);
            aimPicking=choosingBeacon=false;
            launchTick=-1;
            ReleaseFleet();ClearAirframes();
            Entering=null;heldControls=false;
            unit=null;input=null;vehicle=null;
            flights.Clear();spentFlights.Clear();ResetDust();
            Array.Clear(permits);Array.Clear(spent);
            lastTick=-1;Map=null;marker=null;
        }
        static void BindMap(Map map){
            Detach();
            if(map==null)return;
            Map=map;marker=map.GetComponent<MapComponent_Patriot>();
            marker.dirty=true;
            LoadView();
            AirEffects.Prepare();
        }
        static void BindFleet(){
            RegisterParked();
            marker.dirty=false;
            if(vehicle==null&&marker.hull>=0)
                ActivateSuit(fleet.Keys.FirstOrDefault(v=>v.thingIDNumber==marker.hull));
        }
        internal static void Step(){
            if(Map!=Find.CurrentMap||Now==lastTick||Current.ProgramState!=ProgramState.Playing)return;
            lastTick=Now;
            if(!Playing)return;
            try{
                input.Sample();
                CrewUpdate();UpdateFlights();TrackOrders();
                Launcher.Poll();
                if(Piloting)FreeLookTick();
                WeaponTick(unit);unit.Advance();
                FootSounds(unit);AdvanceParked();
                if(Piloting)PilotTick();
            }catch(Exception e){LeavePilot();Log.ErrorOnce("[SEAF Vehicles] Patriot update failed. "+e,4505051);}
        }
        internal static void Frame(){
            if(Current.ProgramState!=ProgramState.Playing||LongEventHandler.AnyEventNowOrWaiting)return;
            try{
                if(Map!=Find.CurrentMap)BindMap(Find.CurrentMap);
                if(Map==null)return;
                if(marker.dirty)BindFleet();
                if(vehicle==null&&fleet.Count==0)return;
                if(!Playing&&!RecoverHull())return;
                FleetSelection();CrewUpdate();PilotFrame();
            }catch(Exception e){LeavePilot();Log.ErrorOnce("[SEAF Vehicles] Patriot controls failed. "+e,4505052);}
        }
    }
}
