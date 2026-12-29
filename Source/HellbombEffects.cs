using System;
using System.Reflection;
using SuperDestroyer;
using Verse;

namespace Patriot {
    // An older SD core draws its own cloud. Require the split renderer
    // before calling either mod, so a mixed install never draws both.
    static class HellbombEffects {
        internal delegate void Renderer(Map map,IntVec3 cell,int ageTicks,int seed,float radius);
        internal static readonly Renderer Draw=Bind();
        internal static bool Enabled=>Draw!=null;

        static Renderer Bind(){
            const BindingFlags flags=BindingFlags.Public|BindingFlags.Static;
            try{
                var capability=typeof(SentryPresentation).GetProperty("EagleCloudsEnabled",flags);
                if(capability?.PropertyType!=typeof(bool)||!(bool)capability.GetValue(null))return null;
                foreach(var pack in LoadedModManager.RunningModsListForReading){
                    if(!string.Equals(pack.PackageIdPlayerFacing,"mow.fieldeffects",StringComparison.OrdinalIgnoreCase))continue;
                    foreach(var assembly in pack.assemblies.loadedAssemblies){
                        var api=assembly.GetType("FieldEffects.MushroomCloudsV1");
                        if(api==null)continue;
                        var draw=api.GetMethod("DrawHellbomb",flags,null,
                            new[]{typeof(Map),typeof(IntVec3),typeof(int),typeof(int),typeof(float)},null);
                        if(draw?.ReturnType==typeof(void))return draw.CreateDelegate<Renderer>();
                    }
                }
            }catch(Exception error){
                Log.Warning("[SEAF Vehicles] Using the stock Hellbomb flash. "+error.Message);
            }
            return null;
        }
    }
}
