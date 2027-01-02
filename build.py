"""Compile SEAF Vehicles for RimWorld 1.7 using local game and mod references."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent
INFO = json.loads((ROOT / "build-info.json").read_bytes())


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def fingerprint(files):
    lines = (f"{sha(files[name])}  {name}\n" for name in sorted(files))
    return hashlib.sha256("".join(lines).encode("utf-8")).hexdigest()


def check(label, actual, expected):
    if actual != expected:
        raise SystemExit(f"{label} differs from {INFO['checkpoint']}.\nExpected {expected}\nFound    {actual}")


def required(variable, relative=""):
    setting = os.getenv(variable)
    if not setting:
        raise SystemExit(f"Set {variable} as described in README.md.")
    path = Path(setting).expanduser().resolve() / relative
    if not path.is_file():
        raise SystemExit(f"Missing input for {variable}: {path}")
    return path


def compiler():
    if not shutil.which("dotnet"):
        raise SystemExit("Install a .NET SDK with C# 10 support and put dotnet on PATH.")
    sdks = {}
    for line in subprocess.check_output(["dotnet", "--list-sdks"], text=True).splitlines():
        version, sep, folder = line.partition(" [")
        major = version.split(".")[0]
        if sep and major.isdigit() and int(major) >= 6:
            csc = Path(folder.rstrip("]")) / version / "Roslyn/bincore/csc.dll"
            if csc.is_file():
                sdks[version] = csc
    if not sdks:
        raise SystemExit("No usable C# compiler found. Install an SDK, including Roslyn.")
    return sdks.get(INFO["sdk"], next(reversed(sdks.values())))


def common_references(game):
    # Preserve the release compiler's reference order on case-sensitive hosts too.
    names = {"Assembly-CSharp", "mscorlib", "netstandard", "Microsoft.CSharp",
             "UnityStubs", "Waylith", "Waylith.UnityCompat"}
    libraries = sorted(
        (p for p in game.glob("*.dll") if not p.name.endswith(".Native.dll")
         and (p.stem in names or p.name.startswith(("System.", "Brutal.Core.")))),
        key=lambda p: p.name.casefold(),
    )
    libraries.append(required("HARMONY17"))
    for name in ("Vehicles", "SmashTools", "SmashTools.PathFinder", "AnimationKit"):
        libraries.append(required("VF17", f"1.7/Assemblies/{name}.dll"))
    libraries.append(required("VP17", "1.7/Assemblies/VehicleTurretStabilizer.dll"))
    return libraries


def references(common, backend):
    override = "SD17_" + backend.upper()
    ship = required(override if os.getenv(override) else "SD17",
                    f"{backend}/Assemblies/SuperDestroyer.dll")
    refs = [*common, ship, required("RIMWORLD17", "Brutal.Vulkan.dll"),
            required("RIMWORLD17", "Waylith.Windowing.dll")]
    if backend == "CE":
        refs.append(required("CE17", "Assemblies/CombatExtended.dll"))
    return refs


def source_files():
    # The trial appended the retrofit sources after the original compiler list.
    # Changing that order changes metadata tokens even if the C# is identical.
    sources = {p.name: p for p in (ROOT / "Source").glob("*.cs")}
    extra = INFO["appendSources"]
    if len(set(extra)) != len(extra) or set(extra) - sources.keys():
        raise SystemExit("Missing or duplicate checkpoint sources in appendSources.")
    tail = [sources.pop(name) for name in extra]
    return sorted(sources.values(), key=lambda p: p.name.casefold()) + tail


def probe_files():
    return [ROOT / "Tests" / name for name in ("Probe.cs", "PlateChecks.cs", "ArmorBattles.cs", "ArmTrials.cs", "ArmRange.cs", "PaintChecks.cs", "FactoryCalls.cs", "FactoryCombat.cs", "LumbererService.cs",
        "SocketTrials.cs", "NativeStratagems.cs", "RegistryChecks.cs", "ShipScenarios.cs")]


def compile_backend(csc, backend, sources, refs, verify, probe):
    info = INFO["backends"][backend]
    if verify:
        by_name = {p.name: p for p in refs}
        check(f"{backend} reference count", len(by_name), info["referenceCount"])
        check(f"{backend} Super Destroyer", sha(by_name["SuperDestroyer.dll"]),
              info["superDestroyerSha256"])
        if backend == "CE":
            check("Combat Extended", sha(by_name["CombatExtended.dll"]), info["combatExtendedSha256"])
        check(f"{backend} references", fingerprint(by_name), info["referencesSha256"])

    output = ROOT / "Build" / backend
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output) as folder:
        work = Path(folder)
        response = work / "compile.rsp"
        options = [
            "-nostdlib+", "-nologo", "-target:library", "-langversion:10", "-parallel-",
            "-optimize+", "-deterministic+",
            f"-define:RIMWORLD_1_7;SD_{backend.upper()}",
            f'-pathmap:"{ROOT}=/Vehicles"',
        ]

        def compile_dll(dll, inputs, libraries, hash_key):
            args = [*options, f'-out:"{dll}"', *(f'-r:"{p}"' for p in libraries),
                    *(f'"{p}"' for p in inputs)]
            response.write_text("\n".join(args), encoding="utf-8")
            print(f"Compiling {backend} {dll.name} with {len(inputs)} sources and "
                  f"{len(libraries)} references", flush=True)
            subprocess.run(["dotnet", str(csc), "-noconfig", f"@{response}"], cwd=ROOT, check=True)
            digest = sha(dll)
            if verify:
                check(f"{backend} {dll.name}", digest, info[hash_key])
            return digest

        mod = work / "SEAFVehicles.dll"
        built = {mod: compile_dll(mod, sources, refs, "dllSha256")}
        if probe:
            test = work / f"{backend}Proof.dll"
            built[test] = compile_dll(test, probe_files(), [*refs, mod], "probeDllSha256")
        for path, digest in built.items():
            destination = output if path == mod else ROOT / "Build" / "Tests"
            destination.mkdir(parents=True, exist_ok=True)
            path.replace(destination / path.name)
            print(f"{digest}  {(destination / path.name).relative_to(ROOT).as_posix()}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--backend", choices=("Vanilla", "CE", "both"), default="both")
    parser.add_argument("--verify", action="store_true",
                        help="Require the recorded source, XML, toolchain, references and output hashes.")
    parser.add_argument("--probe", action="store_true",
                        help="Also compile the separate range test assembly. Never starts the game.")
    args = parser.parse_args()
    backends = ("Vanilla", "CE") if args.backend == "both" else (args.backend,)
    game = required("RIMWORLD17", "Assembly-CSharp.dll").parent
    version = required("RIMWORLD17", "Version.txt").read_text(encoding="utf-8-sig").strip()
    if not version.startswith("1.7."):
        raise SystemExit("RIMWORLD17 must point to RimWorld 1.7.")
    csc = compiler()
    sources = source_files()
    if args.verify:
        check("RimWorld", version, INFO["rimworld"])
        check("Roslyn", sha(csc), INFO["compilerSha256"])
        check("Trial sources", fingerprint({p.name: p for p in sources}), INFO["trialSourceSha256"])
        if args.probe:
            check("Range probes", fingerprint({p.name: p for p in probe_files()}), INFO["probeSha256"])
        mod = ROOT / "Mod"
        texts = [*mod.rglob("*.xml"), mod / "README.txt"]
        for label, paths in (("source", sources), ("modText", texts)):
            files = {p.relative_to(ROOT).as_posix(): p for p in paths}
            check(label, fingerprint(files), INFO[label + "Sha256"])
    common = common_references(game)
    for backend in backends:
        compile_backend(csc, backend, sources, references(common, backend), args.verify, args.probe)
    if args.verify:
        print(f"Verified {', '.join(backends)} against the recorded hashes for {INFO['checkpoint']}.")


if __name__ == "__main__":
    main()
