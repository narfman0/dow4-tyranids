#!/usr/bin/env python3
"""Fill the screenshot tables of README.md from docs/units/*.jpg and docs/buildings/*.jpg (two pictures per row).

usage: tools/docs_tables.py   (rewrites the blocks between <!-- units --> / <!-- /units --> and the buildings pair)
"""
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

UNITS = [  # picture, caption
    ("hive_tyrant", "Hive Tyrant (hero; the Swarmlord uses this model too)"),
    ("broodlord", "Broodlord (hero)"),
    ("zoanthrope", "Neurothrope (hero) / Zoanthrope"),
    ("termagant", "Termagants"),
    ("hormagaunt", "Hormagaunts"),
    ("ripper_swarm", "Rippers"),
    ("genestealer", "Genestealers"),
    ("tyranid_warrior", "Tyranid Warriors"),
    ("gargoyle_tm05", "Gargoyles"),
    ("ravener", "Raveners"),
    ("lictor", "Lictor (builder)"),
    ("spore_mines", "Spore Mines"),
    ("carnifex", "Carnifex"),
    ("biovore", "Biovore"),
    ("trygon", "Trygon"),
]
BUILDINGS = [
    ("bld_hq", "Hive Node (headquarters)"),
    ("bld_troophive", "Spawning Pool"),
    ("bld_stealerhive", "Brood Nest"),
    ("bld_heavyhive", "Hive Cyst"),
    ("bld_warriorhive", "Evolution Chamber"),
    ("bld_elitehive", "Ripper Burrow"),
    ("bld_capillary_vein", "Synapse Spire"),
    ("bld_capillarytower", "Capillary Tower"),
    ("bld_improved_nest", "Bio-Artillery Node"),
    ("bld_sporechimney", "Regeneration Sac"),
    ("trygon_tunnel", "Trygon Tunnel"),
]


def table(kind, items):
    have = [(p, c) for p, c in items if os.path.exists(os.path.join(ROOT, "docs", kind, p + ".jpg"))]
    rows = ["| | |", "|---|---|"]
    for i in range(0, len(have), 2):
        cells = []
        for p, c in have[i:i + 2]:
            cells.append(f"![{c}](docs/{kind}/{p}.jpg)<br>{c}")
        if len(cells) == 1:
            cells.append("")
        rows.append("| " + " | ".join(cells) + " |")
    return "\n".join(rows), [p for p, _ in items if (p, dict(items)[p]) not in have]


def main():
    path = os.path.join(ROOT, "README.md")
    text = open(path).read()
    for kind, items in (("units", UNITS), ("buildings", BUILDINGS)):
        t, missing = table(kind, items)
        text = re.sub(rf"<!-- {kind} -->.*?<!-- /{kind} -->", f"<!-- {kind} -->\n{t}\n<!-- /{kind} -->", text, flags=re.S)
        if missing:
            print(f"{kind}: no picture for {', '.join(missing)}")
    open(path, "w").write(text)


if __name__ == "__main__":
    main()
