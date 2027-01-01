using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using SuperDestroyer;
using Vehicles;
using Verse;

namespace Patriot {
    // A committed Super Destroyer activation or loading an existing contract
    // gives us time to prepare the first suit. No pawn is created here. VF
    // retains control of grid lifetime and still performs its normal spawn.
    internal static partial class ArrivalWarmup {
        internal static bool Equipped(ContractRecord contract) =>
            contract?.loadout?.Any(k=>PatriotCall.Is(k)&&!PatriotCharge.Spent(contract,k))==true;

        internal static void ReadyOn(Map map,bool inbound,bool loading=false){
            if(map==null||map.Disposed)return;
            LiveDriver.PrepareDrop(Scene.Root);
            // A paid release may hit a pawn. Prepare this extra path only
            // after a real commitment, behind any outstanding spawn work.
            if(inbound&&impact==null)
                impact=(arrival??Task.CompletedTask).ContinueWith(_=>Prime(true),
                    CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default);
            RequestGrid(map,loading);
        }

        static void RequestGrid(Map map,bool loading){
            // Deferred becomes synchronous when VF has no worker. VF can also
            // initialize later than us on a save. Retry once at the load boundary.
            try{
                var paths=map.GetComponent<VehiclePathingSystem>();
                if(paths?.ThreadAvailable!=true){
                    if(loading&&LongEventHandler.AnyEventNowOrWaiting)
                        LongEventHandler.ExecuteWhenFinished(()=>{
                            if(!map.Disposed)RequestGrid(map,false);
                        });
                    return;
                }
                var def=DefDatabase<VehicleDef>.GetNamedSilentFail("SEAF_EXO45_Patriot");
                if(def==null)return;
                var data=paths[def];
                if(data!=null&&data.VehiclePathGrid.Enabled&&!data.Suspended)return;
                paths.RequestGridsFor(def,DeferredGridGeneration.Urgency.Deferred);
            }catch(Exception e){
                // A prefetch failure must not invalidate a paid call or prevent map load.
                Log.WarningOnce("[SEAF Vehicles] Leaving the grid request to vehicle spawn. "+e,4505102);
            }
        }

        // Schedule on the main thread. Workers only touch CPU data and code.
        // Keep the two jobs serial, and never wait on either job at touchdown.
        static Task<int> arrival,impact;
        static Exception warning;
        internal static void AfterModel(Task model){
            arrival??=model.ContinueWith(_=>Prime(false),CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,TaskScheduler.Default);
        }
        internal static void ReportFailure(){
            var e=Interlocked.Exchange(ref warning,null);
            if(e!=null)Log.WarningOnce("[SEAF Vehicles] Using normal first-use compilation. "+e,4505103);
        }
        static int Prime(bool collision){
            try{
                if(!RuntimeFeature.IsDynamicCodeSupported)return 0;
                if(!collision)Scene.PrepareLandingCode();
                return collision ? CompileProfile(ImpactMethods,700) : CompileProfile(ArrivalMethods,1200);
            }catch(Exception e){
                Interlocked.CompareExchange(ref warning,e,null);
                return -1;
            }
        }

        // Only search known loaded libraries. Prepare code without invoking
        // gameplay methods or static constructors. Unknown names are optional.
        static int CompileProfile(string profile,int limit){
            const BindingFlags local=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly|
                BindingFlags.Static|BindingFlags.Instance;
            var clock=Stopwatch.StartNew();
            var libraries=new List<Assembly>();
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
                if(assembly.IsDynamic)continue;
                switch(assembly.GetName().Name){
                    case "SEAFVehicles":case "Assembly-CSharp":case "SuperDestroyer":
                    case "Vehicles":case "CoreLib":case "SmashTools":case "VehicleTurretStabilizer":
                    case "System.Collections":case "System.Collections.Concurrent":case "System.Private.CoreLib":
                        libraries.Add(assembly);break;
                }
            }
            Type FindType(Assembly _,string name,bool ignoreCase){
                foreach(var assembly in libraries){
                    var result=assembly.GetType(name,false,false);
                    if(result!=null)return result;
                }
                return null;
            }
            int count=0;
            void Compile(MethodBase method){
                if(count>=limit||clock.ElapsedMilliseconds>=500||method==null||
                    method.IsAbstract||method.ContainsGenericParameters||method.Name==".cctor")return;
                try{
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                    count++;
                }catch(NotSupportedException){}
                catch(InvalidOperationException){}
                catch(ArgumentException){}
            }
            Type last=null;
            foreach(var row in profile.Split('\n')){
                // Do not let a future dependency with many new overloads turn
                // this one-time optimization into a long-running task.
                if(count>=limit||clock.ElapsedMilliseconds>=500)break;
                var names=row.Trim().Split(' ');
                if(names.Length<2)continue;
                try{
                    if(last==null||last.FullName!=names[0])
                        last=Type.GetType(names[0],null,FindType,false);
                    if(last==null||last.ContainsGenericParameters)continue;
                    if(Array.IndexOf(names,".ctor")>0)
                        foreach(var c in last.GetConstructors(local & ~BindingFlags.Static))Compile(c);
                    foreach(var m in last.GetMethods(local)){
                        if(count>=limit||clock.ElapsedMilliseconds>=500)break;
                        if(Array.IndexOf(names,m.Name,1)>0)Compile(m);
                    }
                }catch(TypeLoadException){}
                catch(ArgumentException){}
                catch(NotSupportedException){}
                catch(ReflectionTypeLoadException){}
                catch(System.IO.FileNotFoundException){}
            }
            return count;
        }
    }

    public sealed partial class MapComponent_Patriot {
        public override void FinalizeInit(){
            base.FinalizeInit();
            var registry=SDService.Registry;
            // Release has already consumed the charge on a mid-air save.
            // An Effect resumes without another pending beacon callback.
            if(registry?.calls!=null)foreach(var c in registry.calls){
                if(c?.map!=map||!PatriotCall.Is(c.kind)||
                    c.phase is not (CallPhase.Flight or CallPhase.Beacon or CallPhase.Effect))continue;
                ArrivalWarmup.ReadyOn(map,inbound:true,loading:true);
                return;
            }
            var hires=registry?.contracts;
            if(hires==null)return;
            foreach(var c in hires){
                if(c?.owner==null||c.owner.Dead||!ArrivalWarmup.Equipped(c))continue;
                bool here=c.state==ContractState.Queued ? c.owner.MapHeld==map : c.HoldsCapacity&&c.map==map;
                if(!here)continue;
                ArrivalWarmup.ReadyOn(map,inbound:false,loading:true);
                break;
            }
        }
    }
}
