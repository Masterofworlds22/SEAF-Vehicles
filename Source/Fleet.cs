using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using UnityEngine;
using Vehicles;
using Patriot.Walker;

namespace Patriot {
    static partial class Scene {
        static readonly Dictionary<VehiclePawn,LiveDriver> fleet=new();
        static readonly List<VehiclePawn> retired=new();
        internal static bool InFleet(VehiclePawn v)=>v!=null&&fleet.ContainsKey(v);
        internal static bool Drawn(VehiclePawn v)=>v!=null&&fleet.TryGetValue(v,out var d)&&d.Visible;
        static void Register(LiveDriver d){
            d.Cab=CabinFor(d.Input.Vehicle);
            GaitSpeed.Attach(d.Input.Vehicle);
            ResetFiringOnLoad(d.Input.Vehicle);
            RestoreGunnery(d);CheckArms(d);
            fleet.Add(d.Input.Vehicle,d);
        }
        static LiveDriver RegisterParked(VehiclePawn v){
            if(fleet.TryGetValue(v,out var old))return old;
            var d=new LiveDriver(Root,new VehicleInput(v));
            Register(d);
            foreach(var mount in v.CompVehicleTurrets.Turrets){mount.AutoTarget=false;mount.targetPersists=true;}
            d.Advance();
            return d;
        }
        static bool LocalHull(VehiclePawn v)=>v?.Spawned==true&&v.Map==Map&&!v.Dead&&v.Faction==Faction.OfPlayer&&v.def.defName=="SEAF_EXO45_Patriot";
        static void Retire(VehiclePawn v){
            if(!fleet.Remove(v,out var d))return;
            d.Dispose();
            if(v.Destroyed||v.Dead)marker.cabins.Remove(d.Cab);
        }
        // A marker is a preferred focus, never a requirement for rendering
        // other survivors. The last suit can also die while a call is in flight.
        static bool RecoverHull(){
            if(vehicle!=null){
                LeavePilot();ResetInput();CancelBeacon();
                if(aimPicking&&Find.Targeter.IsTargeting)Find.Targeter.StopTargeting();
                aimPicking=false;heldControls=false;
                Launcher.Bind(null,null);
                Retire(vehicle);
                vehicle=null;unit=null;input=null;marker.hull=-1;
                if(fleet.Count==0)PaintedPose.Trim();
            }
            VehiclePawn pick=Find.Selector.SingleSelectedThing as VehiclePawn;
            if(!LocalHull(pick)||!InFleet(pick)){
                pick=null;
                foreach(var p in fleet.Keys){
                    if(!LocalHull(p))continue;
                    pick=p;
                    if(Occupant(p)!=null)break;
                }
            }
            if(pick==null)return false;
            ActivateSuit(pick);
            return Playing;
        }
        static void RegisterParked(){
            foreach(var p in Map.mapPawns.AllPawnsSpawned)
                if(p is VehiclePawn v&&v!=vehicle&&LocalHull(v))RegisterParked(v);
        }
        static void ReleaseFleet(){
            foreach(var d in fleet.Values)d.Dispose();
            fleet.Clear();retired.Clear();PaintedPose.Trim();
        }
        internal static IEnumerable<Gizmo> VehicleCommands(VehiclePawn v,IEnumerable<Gizmo> original){
            var commands=FrameworkCommands(v,original);
            return v==vehicle?Controls(commands):commands;
        }
        static IEnumerable<Gizmo> FrameworkCommands(VehiclePawn v,IEnumerable<Gizmo> original){
            string direct="VehiclePhysics_DirectDriving".TranslateSimple();
            string unload="VF_DisembarkAllPawns".TranslateSimple();
            bool seated=v==vehicle&&Playing&&Fit(Occupant(v));
            foreach(var g in original){
                // VF's two independent aim/reload widgets cannot authorize a
                // Patriot shot. Its arm orders share a lock and fixed magazines.
                if(g is Vehicles.Rendering.Command_Turret)continue;
                if(g is Command_Toggle toggle&&toggle.defaultLabel==direct)continue;
                // Keep VF's recovery actions if the pilot is incapacitated.
                if(seated&&(g is Command_ActionPawnDrawer||g is Command_Action action&&action.defaultLabel==unload))continue;
                yield return g;
            }
        }
        static void ActivateSuit(VehiclePawn v){
            if(v==vehicle||!LocalHull(v)||!fleet.TryGetValue(v,out var next))return;
            if(vehicle?.Spawned==true)ReleaseSystems(stopWalking:false);
            else {LeavePilot();ResetInput();CancelBeacon();}
            launchTick=-1;
            vehicle=v;unit=next;input=next.Input;marker.hull=v.thingIDNumber;
            unit.TakeControl();
            input.Sample();
            spent[0]=loaded[0]-input.Gun.shellCount;spent[1]=loaded[1]-input.Pod.shellCount;
            Launcher.Bind(unit,Occupant(v));
            DriveCockpit(unit);
            heldControls=Launcher.Seated;
            if(Entering!=null&&Launcher.Pilot==Entering){Entering=null;SelectSuit();}
            if(!heldControls&&input.Targeted)ClearAim();
        }
        static void FleetSelection(){
            if(Entering!=null&&!Entering.Spawned){
                foreach(var v in fleet.Keys)if(v!=vehicle&&Occupant(v)==Entering){ActivateSuit(v);return;}
            }
            if((!Busy||unit.Fire.Automatic)&&!Piloting&&!SupportBusy&&Find.Selector.SingleSelectedThing is VehiclePawn selected&&selected!=vehicle)
                ActivateSuit(selected);
        }
        static void AdvanceParked(){
            if(fleet.Count<=1)return;
            foreach(var pair in fleet){
                var v=pair.Key;
                if(v==vehicle)continue;
                if(!LocalHull(v)){retired.Add(v);continue;}
                var d=pair.Value;
                DriveCockpit(d);
                d.Input.Sample();
                WeaponTick(d);d.Advance();FootSounds(d);
                if(Entering!=null&&Occupant(v)==Entering)ActivateSuit(v);
            }
            foreach(var v in retired)Retire(v);
            retired.Clear();
        }
        static void DrawParked(float y){
            if(fleet.Count<=1)return;
            var visible=Find.CameraDriver.CurrentViewRect.ExpandedBy(5);
            if(fleet.Count>2){
                try{
                    foreach(var pair in fleet){
                        var v=pair.Key;
                        if(v!=vehicle&&v.Spawned&&v.Map==Map&&visible.Contains(v.Position))pair.Value.QueuePaint();
                    }
                    LiveDriver.Flush();
                }catch(Exception error){
                    LiveDriver.CancelBatch();
                    Log.WarningOnce("[SEAF Vehicles] Retrying individual draws after a fleet batch error. "+error,4505002);
                }
            }
            foreach(var pair in fleet){
                var v=pair.Key;
                if(v==vehicle||!v.Spawned||v.Map!=Map||!visible.Contains(v.Position))continue;
                var d=pair.Value;
                try{Shadows(d);d.Draw(y+.002f);}
                catch(Exception error){d.DrawError(error);}
            }
        }
    }
}
