"""Verify the arm service cues from a separate, local Patriot sound bank."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import wave

import numpy as np


ROOT = Path(__file__).resolve().parents[1]
HASHES = json.loads((ROOT / "build-info.json").read_bytes())["rearmAudio"]
RATE = 48000
TICK = RATE // 60
# The ram takes 20 ticks. The catch starts three ticks before the end.
TRAVEL = 20 * TICK
LEAD = 3 * TICK
# Motion, lift sample, paired launcher and metal samples, playback rate.
CUES = (("RackOut", 1, 1, .88), ("FeedOut", 4, 2, .94),
        ("RackIn", 5, 3, .96), ("FeedIn", 2, 1, 1.00))


def verify(name, data, group):
    if hashlib.sha256(data).hexdigest() != HASHES[group][name]:
        raise SystemExit(f"Unexpected {group} checksum for {name}")


def read_bank(bank):
    clips = {}
    for name in HASHES["input"]:
        data = (bank / name).read_bytes()
        verify(name, data, "input")
        with wave.open(io.BytesIO(data), "rb") as src:
            if (src.getnchannels(), src.getframerate(), src.getsampwidth()) != (1, RATE, 2):
                raise SystemExit(f"Unsupported format for {name}")
            clips[name] = np.frombuffer(src.readframes(src.getnframes()), "<i2").astype(np.float64) / 32768
    return clips


def smooth(x):
    a = np.clip(x, 0, 1)
    return a * a * (3 - 2 * a)


def layer(raw, db, speed=1, length=None, tail=.022):
    if speed != 1:
        raw = np.interp(np.arange(0, len(raw) - 1, speed), np.arange(len(raw)), raw)
    raw = raw[:length]
    t = np.arange(len(raw)) / RATE
    return raw * 10 ** (db / 20.) * smooth(t / .004) * (1 - smooth((t - len(raw) / RATE + tail) / tail))


def encode(samples):
    if not np.isfinite(samples).all() or np.max(np.abs(samples)) >= .995:
        raise SystemExit("Invalid or clipped audio")
    data = io.BytesIO()
    with wave.open(data, "wb") as out:
        out.setparams((1, 2, RATE, len(samples), "NONE", "not compressed"))
        out.writeframes(np.rint(samples * 32768).astype("<i2").tobytes())
    return data.getvalue()


def render(bank):
    clips = read_bank(bank)
    cues = {}
    for name, lift, hit, speed in CUES:
        travel = layer(clips[f"P45_Lift{lift:02}.wav"], -10.75, speed, TRAVEL)
        catch = layer(clips[f"P45_Launcher{hit:02}.wav"], -8.5, speed)
        seat = layer(clips[f"P45_Metal{hit:02}.wav"], -14.2, 1, round(.31 * RATE), .12)
        a, b = LEAD - round(.029 * RATE), LEAD - round(.035 * RATE)
        latch = np.zeros(max(a + len(catch), b + len(seat)))
        latch[a:a + len(catch)] += catch
        latch[b:b + len(seat)] += seat
        cues[f"P45_Rearm{name}Move.wav"] = encode(travel)
        cues[f"P45_Rearm{name}Latch.wav"] = encode(latch)
    if set(cues) != set(HASHES["output"]):
        raise SystemExit("Unexpected set of rearm sounds")
    for name, data in cues.items():
        verify(name, data, "output")
    return cues


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bank", type=Path, help="Local Common/Sounds/Patriot directory")
    parser.add_argument("--write", action="store_true", help="Create a new Build/RearmAudio folder")
    args = parser.parse_args()
    cues = render(args.bank)
    print(f"Verified {len(HASHES['input'])} original sounds and {len(cues)} rearm cues.")
    if args.write:
        output = ROOT / "Build/RearmAudio"
        output.mkdir(parents=True, exist_ok=False)
        for name, data in cues.items():
            with (output / name).open("xb") as stream:
                stream.write(data)


if __name__ == "__main__":
    main()
