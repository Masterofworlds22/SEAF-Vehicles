"""Build the separate Patriot / IsoRim Waylith bridge from local references."""
import argparse
import json
from pathlib import Path
import runpy
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZIP_STORED, ZipFile, ZipInfo

HERE = Path(__file__).resolve().parent
base = runpy.run_path(str(HERE.parent / "build.py"))
required, sha = base["required"], base["sha"]
META = ET.parse(HERE / "About/About.xml").getroot()
VERSION, ID = META.findtext("modVersion"), META.findtext("packageId")
ARCHIVE = f"{ID}-{VERSION}-experimental-RW1.7.zip"
FOLDER = "SEAFVehiclesPatriotIsoRim"
DLL = "1.7/Assemblies/SEAFVehiclesPatriotIsoRim.dll"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", action="store_true", help="Include the installable zip.")
    parser.add_argument("--verify", action="store_true", help="Check the published build receipt.")
    args = parser.parse_args()
    game = required("RIMWORLD17", "Assembly-CSharp.dll").parent
    version = required("RIMWORLD17", "Version.txt").read_text(encoding="utf-8-sig").strip()
    if not version.startswith("1.7."):
        raise SystemExit("RIMWORLD17 must point to RimWorld 1.7")
    csc = base["compiler"]()
    names = {"Assembly-CSharp", "mscorlib", "netstandard", "UnityStubs", "Waylith",
             "Waylith.UnityCompat", "Brutal.Vulkan", "Waylith.Windowing"}
    refs = sorted(
        (p for p in game.glob("*.dll") if not p.name.endswith(".Native.dll")
         and (p.stem in names or p.name.startswith(("System.", "Brutal.Core.")))),
        key=lambda p: p.name.casefold())
    refs += [required("HARMONY17"), required("ISORIM17", "1.7/Assemblies/IsoRim.dll")]
    # Only the public signal-ball and common call types are used. Compile
    # against each backend separately to catch accidental backend coupling.
    ships = {kind: required("SD17", f"{kind}/Assemblies/SuperDestroyer.dll")
             for kind in ("Vanilla", "CE")}
    sources = sorted((HERE / "Source").glob("*.cs"), key=lambda p: p.name.casefold())
    files = {name: (HERE / name).read_bytes() for name in ["About/About.xml", "LoadFolders.xml"]}
    for content in files.values():
        ET.fromstring(content)
    for name in ["LICENSE", "THIRD_PARTY_NOTICES.md"]:
        files[name] = (HERE.parent / name).read_bytes()
    dest = HERE / "Build"
    dest.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dest) as folder:
        temp = Path(folder)
        dll = temp / Path(DLL).name
        rsp = temp / "compile.rsp"
        options = [
            "-nostdlib+", "-nologo", "-target:library", "-langversion:10", "-parallel-",
            "-optimize+", "-deterministic+", "-debug-", "-warnaserror+",
            f'-pathmap:"{temp}=/Bridge/Build,{HERE}=/Bridge"', f'-out:"{dll}"',
            *(f'-r:"{p}"' for p in refs), *(f'"{p}"' for p in sources)
        ]
        for backend, ship in ships.items():
            rsp.write_text("\n".join(options + [f'-r:"{ship}"']), encoding="utf-8")
            result = subprocess.run(["dotnet", str(csc), "-noconfig", f"@{rsp}"], cwd=HERE)
            if result.returncode:
                raise SystemExit(result.returncode)
            content = dll.read_bytes()
            if DLL in files and files[DLL] != content:
                raise SystemExit("The two backends produced different add-on DLLs")
            files[DLL] = content
            print(f"Built against {backend} Super Destroyer")
        archive = temp / ARCHIVE
        if args.package or args.verify:
            files["README.md"] = (HERE / "README.md").read_bytes()
            with ZipFile(archive, "w", compression=ZIP_STORED) as z:
                for name, content in sorted(files.items()):
                    info = ZipInfo(f"{FOLDER}/{name}")
                    info.create_system, info.external_attr = 3, 0o100644 << 16
                    z.writestr(info, content)
        receipt = {
            "packageId": ID, "version": VERSION, "channel": "experimental", "rimworld": version,
            "patriot": base["INFO"]["version"], "patriotArchiveSha256": base["INFO"]["archiveSha256"],
            "sdk": csc.parents[2].name, "compilerSha256": sha(csc),
            "referencesSha256": base["fingerprint"]({p.name: p for p in refs}),
            "isoRimSha256": sha(refs[-1]), "harmonySha256": sha(refs[-2]),
            "superDestroyerSha256": {k: sha(p) for k, p in ships.items()},
            "sourceSha256": base["fingerprint"]({p.name: p for p in sources}),
            "dllSha256": sha(dll),
        }
        if archive.exists():
            receipt.update(archive=ARCHIVE, archiveSha256=sha(archive))
        if args.verify:
            expected = json.loads((HERE / "build-info.json").read_bytes())
            differences = [k for k in sorted(receipt.keys() | expected.keys())
                           if receipt.get(k) != expected.get(k)]
            if differences:
                raise SystemExit("Receipt mismatch: " + ", ".join(differences))
        for rel, data in files.items():
            path = dest / FOLDER / rel
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        if archive.exists():
            archive.replace(dest / ARCHIVE)
        (dest / "receipt.json").write_text(json.dumps(receipt, indent=2) + "\n",
                                           encoding="utf-8", newline="\n")
        print(f"{receipt['dllSha256']}  {DLL}")
        if "archive" in receipt:
            print(f"{receipt['archiveSha256']}  {ARCHIVE}")


if __name__ == "__main__":
    main()
