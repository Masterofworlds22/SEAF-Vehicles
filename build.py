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
        raise SystemExit(f"{label} differs from {INFO['archive']}.\nExpected {expected}\nFound    {actual}")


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


def compile_backend(csc, backend, sources, refs, verify):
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
    # The two historical release layouts embed different logical PDB paths.
    symbols = INFO["symbolDirectory"].format(backend=backend)
    with tempfile.TemporaryDirectory(dir=output) as folder:
        work = Path(folder)
        dll = work / "SEAFVehicles.dll"
        response = work / "compile.rsp"
        options = [
            "-nostdlib+", "-nologo", "-target:library", "-langversion:10", "-parallel-",
            "-optimize+", "-deterministic+", "-debug:portable",
            f"-define:RIMWORLD_1_7;SD_{backend.upper()}",
            f'-pathmap:"{work}=/SuperDestroyer/{symbols},{ROOT}=/SuperDestroyer"',
            f'-out:"{dll}"',
            *(f'-r:"{path}"' for path in refs),
            *(f'"{path}"' for path in sources),
        ]
        response.write_text("\n".join(options), encoding="utf-8")
        print(f"Compiling {backend} with {len(sources)} sources and {len(refs)} references", flush=True)
        result = subprocess.run(["dotnet", str(csc), "-noconfig", f"@{response}"], cwd=ROOT)
        if result.returncode:
            raise SystemExit(result.returncode)
        actual = sha(dll)
        if verify:
            check(f"{backend} DLL", actual, info["dllSha256"])
        for path in (dll.with_suffix(".pdb"), dll):
            path.replace(output / path.name)
        print(f"{actual}  Build/{backend}/{dll.name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--backend", choices=("Vanilla", "CE", "both"), default="both")
    parser.add_argument("--verify", action="store_true",
                        help="Require the recorded source, XML, toolchain, references and output hashes.")
    args = parser.parse_args()
    backends = ("Vanilla", "CE") if args.backend == "both" else (args.backend,)
    game = required("RIMWORLD17", "Assembly-CSharp.dll").parent
    version = required("RIMWORLD17", "Version.txt").read_text(encoding="utf-8-sig").strip()
    if not version.startswith("1.7."):
        raise SystemExit("RIMWORLD17 must point to RimWorld 1.7.")
    csc = compiler()
    sources = sorted((ROOT / "Source").glob("*.cs"), key=lambda p: p.name.casefold())
    if not sources:
        raise SystemExit("No C# sources found in Source.")
    if args.verify:
        check("RimWorld", version, INFO["rimworld"])
        check("Roslyn", sha(csc), INFO["compilerSha256"])
        mod = ROOT / "Mod"
        texts = [*mod.rglob("*.xml"), mod / "README.txt"]
        for label, paths in (("source", sources), ("modText", texts)):
            files = {p.relative_to(ROOT).as_posix(): p for p in paths}
            check(label, fingerprint(files), INFO[label + "Sha256"])
    common = common_references(game)
    for backend in backends:
        compile_backend(csc, backend, sources, references(common, backend), args.verify)
    if args.verify:
        print(f"Verified {', '.join(backends)} against the recorded hashes for {INFO['archive']}.")


if __name__ == "__main__":
    main()
