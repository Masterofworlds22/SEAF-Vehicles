#requires -Version 7.6
# Run in a new pwsh process for each set of trusted local assemblies. No game
# processes, patch installation, GPU objects or changes to the checked mods.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Vanilla','CE')][string]$Backend,
    [Parameter(Mandatory)][string]$Patriot,
    [Parameter(Mandatory)][string]$Framework,
    [Parameter(Mandatory)][string]$Physics,
    [string]$CombatExtended
)
$ErrorActionPreference='Stop'
$iso=Split-Path $PSScriptRoot
foreach($key in 'RIMWORLD17','ISORIM17','HARMONY17','SD17'){
    if(![Environment]::GetEnvironmentVariable($key)){throw "Set $key as described in README.md"}
}
if($Backend -eq 'CE' -and !$CombatExtended){throw 'Supply the Combat Extended directory for CE'}
function Read-ModVersion([string]$Folder,[string]$Id) {
    $meta=([xml](Get-Content -LiteralPath (Join-Path $Folder 'About/About.xml') -Raw)).ModMetaData
    if($meta.packageId -ine $Id){throw "Expected $Id at $Folder"}
    $meta.modVersion
}
$ship=Read-ModVersion $env:SD17 'mow.superdestroyer'
$vehicle=Read-ModVersion $Patriot 'mow.seafvehicles.patriot'
if($ship -in '0.4.119','0.4.120' -and $vehicle -eq '0.1.21.12'){
    throw 'Known conflicting exosuit and Super Destroyer registrations'
}
$dirs=@("$iso/Build/SEAFVehiclesPatriotIsoRim/1.7/Assemblies","$Patriot/$Backend/Assemblies",
    "$env:SD17/$Backend/Assemblies",(Split-Path $env:HARMONY17),"$Framework/1.7/Assemblies",
    "$env:ISORIM17/1.7/Assemblies","$Physics/1.7/Assemblies",$env:RIMWORLD17)
if($Backend -eq 'CE'){$dirs+="$CombatExtended/Assemblies"}
$paths=foreach($p in $dirs){(Get-Item -LiteralPath $p).FullName}
$vehicleDll=Join-Path $paths[1] 'SEAFVehicles.dll'
$shipDll=Join-Path $paths[2] 'SuperDestroyer.dll'
$targets=Get-Content -LiteralPath "$iso/targets.json" -Raw|ConvertFrom-Json -AsHashtable
$known=$targets.patriot.ContainsKey($vehicle) -and $targets.superDestroyer.ContainsKey($ship) -and
       $targets.isoRim.assemblySha256 -eq (Get-FileHash -LiteralPath "$env:ISORIM17/1.7/Assemblies/IsoRim.dll").Hash -and
       $targets.patriot[$vehicle].assemblies[$Backend] -eq (Get-FileHash -LiteralPath $vehicleDll).Hash -and
       $targets.superDestroyer[$ship].assemblies[$Backend] -eq (Get-FileHash -LiteralPath $shipDll).Hash
Write-Output "Patriot $vehicle, Super Destroyer $ship, $Backend"
if(!$known){Write-Warning 'Input hashes differ from the qualified pair. Checking contracts only.'}

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

public static class IsoContractCheck
{
    const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance |
                             BindingFlags.Public | BindingFlags.NonPublic;
    public static void Check(string[] paths, string root)
    {
        var alc = AssemblyLoadContext.Default;
        alc.Resolving += (context, id) =>
        {
            foreach (var dir in paths)
            {
                string dll = Path.Combine(dir, id.Name + ".dll");
                if (File.Exists(dll)) return context.LoadFromAssemblyPath(dll);
            }
            return null;
        };
        Assembly Load(string name) => alc.LoadFromAssemblyName(new AssemblyName(name));
        var vehicle = Load("SEAFVehicles");
        var bridge = Load("SEAFVehiclesPatriotIsoRim");
        var sd = Load("SuperDestroyer");
        var api = Load("IsoRim").GetType("IsoRim.Api", true);
        Type Mod(string id) => vehicle.GetType("Patriot." + id, true);
        Type Addon(string id) => bridge.GetType("SEAF.PatriotIsoRim." + id, true);
        bool factory = vehicle.GetType("Patriot.Walker.ArmRig") != null;
        void Methods(Type type, string names)
        {
            foreach (string name in names.Split(' '))
                if (type.GetMethod(name, Any) == null)
                    throw new MissingMethodException(type.FullName, name);
        }
        // Check each positional Harmony argument against the selected backend.
        // Prefixes can receive a base class, but by-ref arguments must match.
        void Hook(Type type, string name, string handler, string group = "Bridge")
        {
            var original = type.GetMethod(name, Any) ?? throw new MissingMethodException(type.FullName, name);
            var patch = Addon(group).GetMethod(handler, Any) ?? throw new MissingMethodException(group, handler);
            var args = original.GetParameters();
            foreach (var p in patch.GetParameters())
            {
                Type supplied = p.Name switch
                {
                    "__instance" when !original.IsStatic => original.DeclaringType,
                    "__result" when original.ReturnType != typeof(void) => original.ReturnType,
                    _ when p.Name.StartsWith("__") && int.TryParse(p.Name.Substring(2), out int n)
                        && n >= 0 && n < args.Length => args[n].ParameterType,
                    _ => throw new InvalidDataException(name + " cannot supply " + p.Name)
                };
                if (supplied.IsByRef) supplied = supplied.GetElementType();
                var wanted = p.ParameterType;
                if (wanted.IsByRef ? wanted.GetElementType() != supplied : !wanted.IsAssignableFrom(supplied))
                    throw new InvalidDataException($"{type.Name}.{name} {p.Name} supplies {supplied}, {group}.{handler} needs {wanted}");
            }
        }
        var scene = Mod("Scene");
        Hook(Mod("LiveDriver"), "Draw", "Draw");
        Hook(Mod("LiveDriver"), "QueuePaint", "StockOnly");
        Hook(scene, "Shadows", "Shadow");
        Hook(scene, "PilotFrame", "Steer", "Pilot");
        Hook(scene, "get_MouseTile", "Resolve", "Pilot");
        Hook(scene, "LeavePilot", "Clear", "Pilot");
        Hook(scene, "HoveredPawn", "Hover", "Pilot");
        Hook(scene, "OnCursor", "UnderPointer", "Pilot");
        Hook(Mod("MapComponent_Patriot").BaseType.Assembly.GetType("Verse.GenUI", true), "ThingsUnderMouse", "Pick", "Selection");
        Hook(scene, "DropDraw", "Draw", "Delivery");
        Hook(scene, "FireView", "FireView");
        Hook(scene, "WeaponTick", "CaptureVent");
        Hook(scene, "Fired", "CaptureRocket");
        Hook(scene, "BeaconLaunched", "Mounted", "Signals");
        Methods(scene, "FlightAt PathFor HullFor Occupant LampsPowered");
        if (factory)
        {
            Hook(Mod("LiveDriver"), "Blast", "CaptureHeavy");
            Hook(scene, "ShieldStrike", "ShieldStrike");
            Hook(scene, "ReleaseFleet", "Release");
            Methods(Mod("ExosuitAPI"), "RefreshVisualState TryGetFactoryId TryGetConfiguration");
            Methods(Mod("Walker.Stride"), "get_ModelHeading Vent");
            Methods(scene, "DrawLasers DrawJets");
        }
        else Methods(Mod("Walker.Stride"), "get_Vent");
        foreach (string field in "fire glow smoke ash coal shock slab tracer chip wake bow gas light".Split(' '))
        {
            var material = Mod("AirEffects").GetField(field, Any);
            if (material == null || !material.IsStatic || material.FieldType.FullName != "UnityEngine.Material")
                throw new MissingFieldException("Patriot.AirEffects", field);
        }
        Hook(Mod("AirEffects"), "Wake", "Wake");
        Hook(Mod("AirEffects"), "ShatterPart", "Shatter");
        Hook(Mod("GroundLayers"), "Draw", "Touchdown");
        Methods(Mod("MapComponent_Patriot"), "DrawFuses MapComponentOnGUI");
        Methods(Mod("HellbombEffects+Renderer"), "Invoke");
        Hook(sd.GetType("SuperDestroyer.Thing_SDSignalBall", true), "DrawAt", "Flight", "Signals");
        Hook(sd.GetType("SuperDestroyer.Effects", true), "DrawCall", "Column", "Signals");
        Hook(sd.GetType("SuperDestroyer.Effects", true), "BeaconLabelRects", "Label", "Signals");
        Methods(api, "ModelParts SubmitFigureMesh GetOption ConfigureFigureMaterial ReleaseFigureMaterial");

        // Read unmodified IL, without installing patches. A valid method name
        // alone does not guarantee that our projection call still occurs once.
        var harmony = Load("0Harmony");
        var processor = harmony.GetType("HarmonyLib.PatchProcessor", true);
        var read = processor.GetMethod("GetOriginalInstructions", new[]
            { typeof(MethodBase), typeof(System.Reflection.Emit.ILGenerator) });
        var operand = harmony.GetType("HarmonyLib.CodeInstruction", true).GetField("operand");
        var map = Mod("MapComponent_Patriot");
        void Projection(string owner, MethodInfo call)
        {
            var body = (System.Collections.IEnumerable)read.Invoke(null, new object[] { map.GetMethod(owner, Any), null });
            int n = body.Cast<object>().Count(i => call != null && call.Equals(operand.GetValue(i)));
            if (n != 1) throw new InvalidDataException(owner + " expected one projection, found " + n);
        }
        Projection("DrawFuses", Mod("HellbombEffects+Renderer").GetMethod("Invoke", Any));
        var ui = map.BaseType.Assembly.GetType("Verse.UI", true);
        var vec = api.GetMethod("WorldToScreen", Any).GetParameters()[0].ParameterType;
        Projection("MapComponentOnGUI", ui.GetMethod("MapToUIPosition", new[] { vec }));
        foreach (string group in new[] { "Stock", "Stock+Owner", "Stock+Tips", "Stock+Axes", "ExoCalls",
            "Pilot", "Selection", "Signals", "Signals+Seats", "Detonation", "Delivery", "Walker", "Brush",
            "Effects+Projection", "Effects+Landing", "Effects+Breakage" })
            RuntimeHelpers.RunClassConstructor(Addon(group).TypeHandle);
        if (factory) RuntimeHelpers.RunClassConstructor(Addon("Fittings").TypeHandle);
        foreach (string group in new[] { "DamageArt", "Rotary", "Projectiles", "LauncherData" })
            Activator.CreateInstance(Addon("Effects+" + group), true);
        if (factory)
            foreach (string group in new[] { "SteamData", "Roof", "Beams", "Jets" })
                Activator.CreateInstance(Addon("Effects+" + group), true);
        Addon("Effects").GetMethod("LampReader", Any).Invoke(null, null);

        // Decode the installed rig and instantiate the normal flight pose. No
        // model data is saved or included with the add-on.
        object New(Type t, params object[] args) => Activator.CreateInstance(t, Any, null, args, null);
        var rig = New(Mod("Walker.RigData"), Path.Combine(root, "Model"), false);
        Mod("LiveDriver").GetField("sharedRig", Any).SetValue(null, rig);
        var mesh = New(Mod("Walker.DisplayMesh"), rig);
        var sections = (Array)mesh.GetType().GetField("Sections", Any).GetValue(mesh);
        if (sections.Length == 0) throw new InvalidDataException("Empty display mesh");
        New(Addon("Brush"), mesh);
        foreach (int chassis in factory ? new[] { 45, 49, 51, 55 } : new[] { 45 })
        {
            var flight = New(Addon("Delivery+Flight"), chassis);
            var body = flight.GetType().GetField("rig", Any).GetValue(flight);
            var pose = body.GetType().GetField("Pose", Any).GetValue(body);
            var joints = (Array)pose.GetType().GetField("Joints", Any).GetValue(pose);
            if (joints.Length == 0) throw new InvalidDataException("Empty joints");
            Console.WriteLine($"EXO-{chassis}: {sections.Length} base ranges, {joints.Length} joints");
        }
        Console.WriteLine("Offline binding and rig checks passed.");
    }
}
'@
[IsoContractCheck]::Check($paths,(Get-Item -LiteralPath $Patriot).FullName)
