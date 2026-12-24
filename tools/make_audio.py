#!/usr/bin/env python3
"""Tyranid voices and sounds from Ultimate Apocalypse / Tyranid Mod (DoW1 .fda) -> OGG for the plugin.

Output (git-ignored, third-party audio): out/audio/<kind>/<unit>/<event>/<name>.ogg + out/audio/index.json
  kind = speech (unit voice lines) | sfx (weapon/body/structure sounds)
The plugin (plugin/Voices.cs) loads them with UnityWebRequestMultimedia (OGG) from BepInEx/plugins/DoW4Tyranids/audio.
Decoding: vgmstream-cli (Relic codec) -> ffmpeg (mono, 24 kHz, Vorbis q3, peak-normalised a little).
usage: tools/make_audio.py [-j N]
"""
import argparse
import concurrent.futures as cf
import json
import os
import subprocess
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UA = os.path.expanduser("~/.hermes/cache/scratch/ua/dowroot")
VGM = os.path.expanduser("~/.hermes/cache/scratch/vgmstream/build/cli/vgmstream-cli")
OUT = os.path.join(ROOT, "out/audio")
# later sources win (UA THB overrides the Tyranid Mod)
SOURCES = [
    ("speech", "Tyranids_Art/Data/sound/speech/races/tyranids"),
    ("speech", "UltimateApocalypse_THB/data/sound/speech/races/tyranids"),
    ("sfx", "Tyranids_Art/Data/sound/races/tyranids"),
    ("sfx", "UltimateApocalypse_THB/data/sound/races/tyranids"),
]


def jobs():
    found = {}
    for kind, rel in SOURCES:
        base = os.path.join(UA, rel)
        if not os.path.isdir(base):
            continue
        for d, _, files in os.walk(base, followlinks=True):
            for f in files:
                if not f.lower().endswith(".fda"):
                    continue
                parts = os.path.relpath(os.path.join(d, f), base).lower().split(os.sep)
                if len(parts) < 2:
                    continue
                unit = parts[0]
                event = parts[1] if len(parts) >= 3 else os.path.splitext(parts[1])[0]
                name = os.path.splitext(parts[-1])[0].replace(" ", "_")
                found[(kind, unit, event, name)] = os.path.join(d, f)
    return found


def convert(key, src):
    kind, unit, event, name = key
    dst = os.path.join(OUT, kind, unit, event, name + ".ogg")
    if os.path.exists(dst) and os.path.getmtime(dst) >= os.path.getmtime(src):
        return key, dst, None
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with tempfile.NamedTemporaryFile(suffix=".wav", dir=os.environ.get("TMPDIR")) as t:
        r = subprocess.run([VGM, "-o", t.name, src], capture_output=True)
        if r.returncode != 0:
            return key, None, r.stderr.decode(errors="replace")[-200:]
        r = subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", t.name, "-ac", "1", "-ar", "24000",
                            "-af", "alimiter=limit=0.95", "-c:a", "libvorbis", "-q:a", "3", dst], capture_output=True)
        if r.returncode != 0:
            return key, None, r.stderr.decode(errors="replace")[-200:]
    return key, dst, None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("-j", type=int, default=12)
    a = ap.parse_args()
    todo = jobs()
    index, bad = {}, 0
    with cf.ThreadPoolExecutor(a.j) as ex:
        for key, dst, err in ex.map(lambda kv: convert(*kv), todo.items()):
            if dst is None:
                bad += 1
                print("fail", key, err)
                continue
            kind, unit, event, _ = key
            index.setdefault(kind, {}).setdefault(unit, {}).setdefault(event, []).append(os.path.relpath(dst, OUT))
    for kind in index.values():
        for unit in kind.values():
            for ev in unit:
                unit[ev].sort()
    with open(os.path.join(OUT, "index.json"), "w") as f:
        json.dump(index, f, indent=1, sort_keys=True)
    size = sum(os.path.getsize(os.path.join(d, x)) for d, _, fs in os.walk(OUT) for x in fs)
    print(f"{len(todo) - bad} clips ({bad} failed), {size / 1e6:.1f} MB in {OUT}")


if __name__ == "__main__":
    main()
