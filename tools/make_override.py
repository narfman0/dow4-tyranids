"""Turn your own model into a local stand-in for one of the packaged models.

    make_override.py <model> <in.glb> [--out DIR] [--height M] [--yaw DEG] [--lift M] [--moveSpeed M/S]
                     [--idle a,b] [--move a] [--melee a,b] [--fire a] [--die a,b] [--fps 30] [--maxtex 2048]

<model> is a model name from data/mapping.json (termagant, carnifex, bld_hq ...). The GLB comes from any
converter (another game you own, your own sculpt): skinned or rigid, clips as glTF animations, any scale.
Writes DIR/<model>.tyrm and, when a setting differs from the packaged model, DIR/<model>.json. DIR defaults
to out/override/models; copy both files to BepInEx/plugins/DoW4Tyranids/models/override/ in the game folder.

Clip lists not given are taken from mapping.json, so a GLB whose animations carry the packaged clip names
needs no --idle/--move... at all. Run with a python that has numpy + Pillow.
"""
import argparse, json, os, re, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KINDS = ("idle", "move", "melee", "fire", "die")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("model"); ap.add_argument("glb")
    ap.add_argument("--out", default=os.path.join(ROOT, "out", "override", "models"))
    for k in ("height", "yaw", "lift", "moveSpeed"):
        ap.add_argument("--" + k, type=float)
    for k in KINDS:
        ap.add_argument("--" + k, help="comma-separated clip names")
    ap.add_argument("--fps", default="30"); ap.add_argument("--maxtex", default="2048")
    a = ap.parse_args()

    txt = re.sub(r"^\s*//.*$", "", open(os.path.join(ROOT, "data", "mapping.json")).read(), flags=re.M)
    models = json.loads(txt)["models"]
    if a.model not in models:
        sys.exit(f"no model '{a.model}' in data/mapping.json; names: {', '.join(sorted(models))}")
    stock = models[a.model]
    spec = {k: getattr(a, k) for k in ("height", "yaw", "lift", "moveSpeed") if getattr(a, k) is not None}
    for k in KINDS:
        if getattr(a, k) is not None:
            spec[k] = [c for c in getattr(a, k).split(",") if c]
    clips = []
    for k in KINDS:
        for c in spec.get(k, stock.get(k, [])):
            if c not in clips:
                clips.append(c)

    os.makedirs(a.out, exist_ok=True)
    dst = os.path.join(a.out, a.model + ".tyrm")
    r = subprocess.run([sys.executable, os.path.join(ROOT, "tools", "glb2tyrm.py"), a.glb, dst, "--clips", ",".join(clips),
                        "--fps", a.fps, "--maxtex", a.maxtex], capture_output=True, text=True)
    if r.returncode:
        sys.exit(r.stderr[-3000:])
    info = json.loads(r.stdout.strip().splitlines()[-1])
    have = {c[0] for c in info["clips"]}
    js = os.path.join(a.out, a.model + ".json")
    if spec:
        json.dump(spec, open(js, "w"), indent=1)
    elif os.path.exists(js):
        os.remove(js)
    print(f"{dst}: {info['joints']} joints, {info['tris']} tris, {os.path.getsize(dst) // 1024} KB" + (f" + {os.path.basename(js)}" if spec else ""))
    ok = True
    for k in KINDS:
        want = spec.get(k, stock.get(k, []))
        miss = [c for c in want if c not in have]
        print(f"  {k:5} {len(want) - len(miss)}/{len(want)} clips" + (f"  missing: {', '.join(miss)}" if miss else ""))
        if k in ("idle", "move") and want and len(miss) == len(want):
            ok = False
    if not ok:
        sys.exit("no idle or no move clip matched: the game would refuse this override. Name the GLB's clips with --idle/--move.")


if __name__ == "__main__":
    main()
