"""Retarget the locally supplied backward reaction to the walker's planted leg solver.

Only the in-place pelvis channels are needed. The original root moves three metres
and would teleport a map vehicle without physics, path or collision checks.
"""
import argparse
import json
import math
import struct
from pathlib import Path


def motion(source):
    with source.open('rb') as f:
        magic, version, length, meta, chunk = struct.unpack('<4sIII4s', f.read(20))
        if (magic, version, length, chunk) != (b'glTF', 2, source.stat().st_size, b'JSON'):
            raise ValueError('Expected the GLB 2.0 walker rig')
        doc = json.loads(f.read(meta))
        size, block = struct.unpack('<I4s', f.read(8))
        base = f.tell()
        if block != b'BIN\0' or base + size != length:
            raise ValueError('Check the embedded animation buffer')

        def samples(index, fmt, dim):
            acc = doc['accessors'][index]
            view = doc['bufferViews'][acc['bufferView']]
            if view.get('buffer', 0) or acc['componentType'] != 5126 or acc['type'] != fmt or acc['count'] != 25:
                raise ValueError('Unexpected stagger channel layout')
            width = view.get('byteStride', dim * 4)
            start = view.get('byteOffset', 0) + acc.get('byteOffset', 0)
            if start < 0 or start + 24 * width + dim * 4 > size:
                raise ValueError('Channel outside buffer')
            for i in range(25):
                f.seek(base + start + i * width)
                yield struct.unpack('<' + 'f' * dim, f.read(dim * 4))

        clip, = (a for a in doc['animations'] if a['name'].endswith('/stagger_bck_3m'))
        def track(part, channel, fmt, dim):
            ch, = (c for c in clip['channels'] if c['target']['path'] == channel
                   and doc['nodes'][c['target']['node']]['name'] == part)
            data = clip['samplers'][ch['sampler']]
            times = list(samples(data['input'], 'SCALAR', 1))
            if any(abs(t[0] - max(i - 1, 0) / 24) > 1e-5 for i, t in enumerate(times)):
                raise ValueError('Check sample rate and duplicated first key')
            return list(samples(data['output'], fmt, dim))[1:]

        root = track('StingrayEntityRoot', 'translation', 'VEC3', 3)
        if abs(root[-1][2] - root[0][2] - 3) > .01:
            raise ValueError('Expected the active backwards reaction')
        pos = track('boss', 'translation', 'VEC3', 3)
        turns = track('boss', 'rotation', 'VEC4', 4)
        for i, ((x, y, z), (a, b, c, d)) in enumerate(zip(pos, turns)):
            def smooth(lo, hi):
                u = min(1, max(0, (i - lo) / (hi - lo)))
                return u * u * (3 - 2 * u)
            # Remove the clip's difference between walking and resting poses.
            # The native gait solver supplies these endpoints and plants each foot.
            mix = smooth(0, 1) * (1 - smooth(20, 23))
            y -= pos[0][1] + (pos[-1][1] - pos[0][1]) * smooth(5, 18)
            z -= pos[0][2] + (pos[-1][2] - pos[0][2]) * smooth(0, 5)
            pitch = math.atan2(2*(b*c+d*a), 1-2*(a*a+b*b))
            roll = math.asin(2*(d*b-a*c))
            yaw = math.atan2(2*(a*b+d*c), 1-2*(b*b+c*c))
            yield tuple(mix * q for q in (x, .64*y, z, pitch, roll, yaw))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rig', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    frames = list(motion(args.rig))
    if len(frames) != 24 or any(abs(q) > .55 or not math.isfinite(q) for row in frames for q in row):
        raise ValueError('Unsafe displacement')
    payload = b'BRC1' + b''.join(struct.pack('<6f', *row) for row in frames)
    if args.output.exists() and args.output.read_bytes() != payload:
        raise FileExistsError(args.output)
    if not args.output.exists():
        args.output.write_bytes(payload)
    print('24 in-place reaction keys. Peak offset / tilt', [round(max(map(abs, col)), 4) for col in zip(*frames)])
