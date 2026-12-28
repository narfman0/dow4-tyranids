#!/usr/bin/env python3
"""Regenerate the pack's model tables.

    tools/pack_draft.py

pack/mapping.json and pack/art.tsv are GENERATED from pack/sources.json by dow4-factions' tools/draft_art.py; this
wrapper runs it for the Tyranids.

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


def main():
    factions = os.environ.get("DOW4_FACTIONS") or os.path.join(os.path.dirname(ROOT), "dow4-factions")
    draft = os.path.join(factions, "tools", "draft_art.py")
    if not os.path.exists(draft):
        sys.exit(f"no {draft}: set DOW4_FACTIONS")
    tmp = overlay(art_root(), load_jsonc(os.path.join(ROOT, "pack", "sources.json")))
    py = "/usr/bin/python3" if os.path.exists("/usr/bin/python3") else sys.executable
    sys.exit(subprocess.call([py, draft, tmp, ROOT, "--force"]))


if __name__ == "__main__":
    main()
