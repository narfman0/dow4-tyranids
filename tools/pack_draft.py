#!/usr/bin/env python3
"""Regenerate the pack's model tables and check them against the standalone plugin's.

    tools/pack_draft.py [--check]

pack/mapping.json and pack/art.tsv are GENERATED from pack/sources.json by dow4-factions' tools/draft_art.py; this
wrapper runs it for the Tyranids and then compares the result with data/mapping.json (the standalone plugin's
table): every model's height, yaw, lift, moveSpeed and clip lists, every puppet key, every card word. --check only
compares what is there.

Why a wrapper: draft_art.py finds a source model through the survey (out/ua-survey/probe/<race>__<name>.json), and
the survey resolves a model name the way the game does (Ultimate Apocalypse first). Two of our models are not
reachable that way: the gargoyle is the Tyranid Mod's own file (UA ships a gargoyle.whm of the same name that the
converter cannot read) and Hive_nest_big was never surveyed. Such a model names its file in sources.json
("whm": path under the unpacked install), and this wrapper hands draft_art.py a copy of the survey (links, in the
scratch folder) with a probe entry for each. Nothing is converted and nothing under out/ is written.

Where things are looked up (no path is stored in the repository):
    DOW4_FACTIONS   the dow4-factions checkout (default: ../dow4-factions beside this repository)
    DOW4_TYR_ART    the checkout that holds out/ua-survey and src/ua/extracted (default: this repository, else
                    ../dow4-tyranids: a git worktree has neither folder)
"""
import glob
import json
import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLIPS = ("idle", "move", "melee", "fire", "die")


def load_jsonc(path):
    return json.loads(re.sub(r"^\s*//.*$", "", open(path, encoding="utf-8").read(), flags=re.M))


def art_root():
    for d in (os.environ.get("DOW4_TYR_ART"), ROOT, os.path.join(os.path.dirname(ROOT), "dow4-tyranids")):
        if d and os.path.isdir(os.path.join(d, "out", "ua-survey")):
            return os.path.abspath(d)
    sys.exit("no out/ua-survey found: set DOW4_TYR_ART to the checkout that holds out/ and src/")


def overlay(art, src):
    """A copy of the survey (links) plus a probe entry for every model that names its own file."""
    survey = os.path.join(art, "out", "ua-survey")
    tmp = tempfile.mkdtemp(prefix="tyr-survey-")
    for n in ("automap", "xrefs.json"):
        if os.path.exists(os.path.join(survey, n)):
            os.symlink(os.path.join(survey, n), os.path.join(tmp, n))
    os.mkdir(os.path.join(tmp, "probe"))
    for f in glob.glob(os.path.join(survey, "probe", src["race"] + "__*.json")):
        os.symlink(f, os.path.join(tmp, "probe", os.path.basename(f)))
    for name, spec in src["models"].items():
        rel = spec.get("whm")
        if not rel:
            continue
        hits = glob.glob(os.path.join(art, "src", "ua", "extracted", "*", rel))
        if not hits:
            print(f"  ! {name}: {rel} not found under src/ua/extracted/*/")
            continue
        p = os.path.join(tmp, "probe", f"{src['race']}__{spec['source']}.json")
        if os.path.lexists(p):
            os.remove(p)
        json.dump({"name": spec["source"], "ok": True, "whm": hits[0]}, open(p, "w"))
    return tmp


def compare():
    """Differences between pack/mapping.json and the standalone plugin's data/mapping.json, as lines."""
    old = load_jsonc(os.path.join(ROOT, "data", "mapping.json"))
    new = load_jsonc(os.path.join(ROOT, "pack", "mapping.json"))
    out = []
    for name, o in old["models"].items():
        n = new["models"].get(name)
        if n is None:
            out.append(f"model {name}: missing in the pack")
            continue
        for k, default in (("height", 1.5), ("yaw", 0), ("lift", 0), ("moveSpeed", 3)):
            if float(o.get(k, default)) != float(n.get(k, default if k != "height" else 0)):
                out.append(f"model {name}: {k} {o.get(k, default)} -> {n.get(k)}")
        if "fit" in n:
            out.append(f"model {name}: the pack gives \"fit\" {n['fit']} (the standalone plugin has heights only)")
        for k in CLIPS:
            if list(o.get(k, [])) != list(n.get(k, [])):
                out.append(f"model {name}: {k} {o.get(k, [])} -> {n.get(k, [])}")
    for name in new["models"]:
        if name not in old["models"]:
            out.append(f"model {name}: only in the pack")
    for key, model in old["units"].items():
        if new["units"].get(key) != model:
            out.append(f"key {key}: {model} -> {new['units'].get(key)}")
    extra = [k for k in new["units"] if k not in old["units"]]
    for word, model in old.get("cards", {}).items():
        if new.get("cards", {}).get(word) != model:
            out.append(f"card word {word}: {model} -> {new.get('cards', {}).get(word)}")
    more = [w for w in new.get("cards", {}) if w not in old.get("cards", {})]
    return out, extra, more


def main():
    if "--check" not in sys.argv[1:]:
        factions = os.environ.get("DOW4_FACTIONS") or os.path.join(os.path.dirname(ROOT), "dow4-factions")
        draft = os.path.join(factions, "tools", "draft_art.py")
        if not os.path.exists(draft):
            sys.exit(f"no {draft}: set DOW4_FACTIONS")
        tmp = overlay(art_root(), load_jsonc(os.path.join(ROOT, "pack", "sources.json")))
        py = "/usr/bin/python3" if os.path.exists("/usr/bin/python3") else sys.executable
        rc = subprocess.call([py, draft, tmp, ROOT, "--force"])
        if rc:
            sys.exit(rc)
    diff, extra, more = compare()
    print(f"against data/mapping.json: {len(diff)} differences; {len(extra)} puppet keys and {len(more)} card words "
          f"only the pack has")
    for d in diff:
        print("  !", d)
    if extra:
        print("  pack-only keys:", " ".join(extra))
    if more:
        print("  pack-only card words:", " ".join(more))
    sys.exit(1 if diff else 0)


if __name__ == "__main__":
    main()
