"""Rebuild or verify the EXO-51 service cues using separately supplied, decoded HD2 effects."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import wave

import numpy as np


RATE = 48_000
ROOT = Path(__file__).resolve().parents[1]
# Sample paths relative to each supplied sound bank. No event assignments are
# implied for the walker clips. Use the actual output hashes to check a mix.
BANKS = {
    "wep_combat_walker_lumberer_cannon": (257245447, 653106688),
    "wep_recoilless_ap": (711249715, 1018262330, 14917297, 719210906, 769016298),
    "wep_flamethrower_ripley": (970441888, 532333861, 591013850, 148325021),
    "wep_combat_walker_flamethrower": (
        166221724, 344088994, 199337969, 439632826, 228614540, 289897784, 266222081, 285794017
    ),
}
# Cue tick, suffix, action, intended contact in seconds. Layers list sample
# index, trim window, playback rate, weight and seconds of pre-roll.
CUES = [
    (23, 'Catch', 'hatch release', .54, [(2, 0, .288, .96, 1, 0), (1, .075, .286, .88, .40, .113)]),
    (69, 'Open', 'door on stops', 1.45, [(3, 0, .479, .78, .84, 0), (1, 0, .190, .91, .53, .295)]),
    (149, 'Tray', 'cassette touches rails', 2.84, [(0, 0, .622, .855, .93, 0), (6, 0, .175, .84, .45, .261)]),
    (218, 'Feed', 'cassette seated', 4.15, [(4, 0, .708, .84, 1, 0), (1, .06, .275, .88, .38, .453)]),
    (281, 'Shut', 'hatch returns', 5.12, [(3, .02, .47, .95, .61, 0), (5, 0, .496, .80, 1, .069)]),
    (327, 'Latch', 'hatch locked', 5.54, [(6, 0, .159, .90, .90, 0), (1, .001, .271, .87, .50, .077)]),
    (32, 'TurnA', 'outer collar turns', .77, [(7, 0, .61, .915, .98, 0), (17, .007, .515, .89, .61, .12)]),
    (81, 'VentA', 'outer coupling releases', 1.46, [(11, 0, .573, .91, 1, 0), (13, .074, .47, .96, .43, .01)]),
    (201, 'GuideA', 'outer can approaches', 3.405, [(18, 0, .67, .97, 1, 0), (7, .04, .411, .89, .61, .27)]),
    (264, 'SeatA', 'outer can seated', 4.64, [(9, 0, .794, .874, 1, 0), (14, .061, .455, .906, .56, 0)]),
    (315, 'LockA', 'outer collar locked', 5.45, [(15, .037, .53, .92, .81, .081), (6, 0, .17, .83, 1, .104)]),
    (332, 'TurnB', 'inner collar turns', 5.77, [(8, 0, .61, .95, 1, 0), (18, .01, .534, .89, .56, .12)]),
    (381, 'VentB', 'inner coupling releases', 6.46, [(12, 0, .617, .89, 1, .014), (14, .04, .47, 1.02, .43, 0)]),
    (501, 'GuideB', 'inner can approaches', 8.405, [(17, .005, .61, .945, 1, 0), (8, .04, .411, .872, .61, .27)]),
    (564, 'SeatB', 'inner can seated', 9.64, [(10, 0, .737, .888, 1, 0), (13, 0, .445, .88, .51, .031)]),
    (615, 'LockB', 'inner collar locked', 10.45, [(16, .044, .54, .93, .85, .06), (6, 0, .17, .89, 1, .109)])]

def read_clip(path):
    with wave.open(str(path)) as src:
        if (src.getframerate(), src.getsampwidth()) != (RATE, 2) or src.getnchannels() not in (1, 2):
            raise ValueError(f"Expected mono or stereo 48 kHz signed PCM16 in {path.name}")
        samples = np.frombuffer(src.readframes(src.getnframes()), "<i2").astype(float)
        return samples.reshape(-1, src.getnchannels()).mean(axis=1) / 32768


def mix(sources, key, layers):
    waveforms = []
    for index, start, stop, rate, weight, delay in layers:
        raw = read_clip(sources[index])[round(start * RATE):round(stop * RATE)]
        raw -= raw.mean()
        part = np.interp(np.arange(0, len(raw) - 1, rate), np.arange(len(raw)), raw)
        part[:120] *= np.linspace(0, 1, 120)
        part[-1200:] *= np.linspace(1, 0, 1200)
        waveforms.append((round(RATE * delay), part * weight / np.max(abs(part))))
    audio = np.zeros(max(time + len(y) for time, y in waveforms))
    for time, layer in waveforms:
        audio[time:time + len(layer)] += layer
    target = .036 if key.startswith("Guide") else .054
    audio *= min(target / np.sqrt(np.mean(audio * audio)), .525 / np.max(abs(audio)))
    buf = io.BytesIO()
    with wave.open(buf, "wb") as dst:
        dst.setnchannels(1)
        dst.setsampwidth(2)
        dst.setframerate(RATE)
        dst.writeframes(np.round(audio * 32767).astype("<i2").tobytes())
    return buf.getvalue(), np.argmax(np.abs(audio)) / RATE


def verify(data, digest, name):
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError(f"Checksum mismatch for {name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bank", type=Path, action="append", required=True,
                        help="One decoded wep_*.bnk.dir directory. Repeat for all four.")
    parser.add_argument("--out", type=Path, help="New directory. Omit to verify without writing.")
    args = parser.parse_args()
    folders = {p.name: p for p in args.bank}
    spec = json.loads((ROOT / "build-info.json").read_bytes())["armament"]["lumbererService"]
    inputs = []
    for bank, clips in BANKS.items():
        folder = folders.get(bank + ".bnk.dir")
        if not folder:
            parser.error("Missing " + bank + ".bnk.dir")
        for clip in clips:
            path = folder / f"{clip}.wav"
            inputs.append(path)
            verify(path.read_bytes(), spec["inputs"][f"{folder.name}/{path.name}"], path.name)
    outputs = {}
    for tick, key, event, contact, layers in CUES:
        name = f"P45_Rearm51{key}.wav"
        audio, peak = mix(inputs, key, layers)
        verify(audio, spec["clips"]["Common/Sounds/Patriot/" + name], name)
        outputs[name] = audio
        print(f"{tick:>3}  {event:<26}  peak offset {1000 * (tick / 60 + peak - contact):+4.0f} ms")
    if args.out:
        args.out.mkdir(parents=True, exist_ok=False)
        for name, data in outputs.items():
            (args.out / name).write_bytes(data)
    print(f"Verified {len(outputs)} EXO-51 sound effects")


if __name__ == "__main__":
    main()
