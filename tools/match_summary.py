#!/usr/bin/env python3
"""Summary of one Tyranid match test run (tools/matchrun.sh): reads the run folder's logs and writes <run dir>/match.md.

  tools/match_summary.py <run dir> [--no-write]

Adapted from dow4-factions tools/match_summary.py (same tables and wording, so a Tyranid match reads like a pack's;
the Tyranid faction is "pack tyr" in the plugin's AI and whitelist log lines).
Reads (whatever is there; a missing file is said, not an error):
  autoplay.log, status.json, spawns.tsv, Player.log        from dow4-mods' AutoPlay
  tyranids/tyranids.log                                     from this plugin (testrun.sh sets Census=true)
What it reports: result and length of the match; what EVERY slot's AI built and produced, side by side (structures per
kind with upgrade stages, production buildings, generators, research centres, units), and the plugin's AI census lines
(phase per slot over time); units the Tyranid slot produced per unit id; Tyranid models loaded; buildings; voice
counters; every <Error> class and exception type with a count; 'Battle Disposed' before the end; 'failed to find its
SharedAimBoneWeapon'.
"""
import argparse
import collections
import json
import os
import re
import sys



def read(path):
    try:
        with open(path, encoding="utf-8", errors="replace") as f:
            return f.read().replace("\r", "")
    except OSError:
        return None


def clock(line):
    m = re.match(r"(\d\d):(\d\d):(\d\d)\.(\d+)", line)
    return None if not m else int(m.group(1)) * 3600 + int(m.group(2)) * 60 + int(m.group(3)) + float("0." + m.group(4))


def table(rows, head):
    out = ["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
    out += ["| " + " | ".join(str(c).replace("|", "/") for c in r) + " |" for r in rows]
    return out


def listing(items, limit=60):
    items = list(items)
    more = f" ... (+{len(items) - limit})" if len(items) > limit else ""
    return (" ".join(f"`{i}`" for i in items[:limit]) + more) if items else "(none)"



def kind_of(ident):
    """A structure or unit id without its family and faction word: bdg_adm_listeningpost_s2 -> listeningpost_s2."""
    m = re.match(r"(?:bdg|unit)_[a-z0-9]+_(.+)$", ident)
    return m.group(1) if m else ident


def ai_section(spawns, flines, plines, slots, diff, slot, pid):
    """What each slot's AI built and produced, side by side (spawns.tsv), and what the plugin's AI census says.

    spawns.tsv names the id the spawn action was created with, so a pack slot's rows carry the donor's ids: the
    table compares kinds (the id without `bdg_<faction>_`), which are the same for a pack and its donor."""
    md = ["", "## AI: what every slot built (side by side)"]
    add = md.append
    info = {int(s[0]): s for s in slots if int(s[0]) > 0}
    struct, unit = collections.defaultdict(collections.Counter), collections.defaultdict(collections.Counter)
    for l in (spawns or "").split("\n")[1:]:
        c = l.split("\t")
        if len(c) < 6 or not c[3].lstrip("-").isdigit() or int(c[3]) <= 0:
            continue
        (unit if c[1] == "unit" else struct)[int(c[3])][c[2]] += 1
    ids = sorted(set(struct) | set(unit) | set(info))
    if not ids or spawns is None:
        add("- no spawns.tsv rows of player slots: nothing to compare")
    else:
        def head(n):
            s = info.get(n)
            who = (s[1] + (" PACK " + s[4] if s[4] else "")) if s else "?"
            return f"slot {n} {who}" + (f" {diff[str(n)]}" if str(n) in diff else "")

        kinds = collections.Counter()
        for n in ids:
            for i, c in struct[n].items():
                kinds[kind_of(i)] += c

        def order(k):
            m = re.match(r"(.*?)(\d*)_s(\d+)$", k)
            return (m.group(1), m.group(2), int(m.group(3))) if m else (k, "", 0)

        rows = [[f"`{k}`"] + [sum(c for i, c in struct[n].items() if kind_of(i) == k) or "" for n in ids] for k in sorted(kinds, key=order)]
        add("Structures per slot from `spawns.tsv` (starting structures included; a kind is the id without `bdg_<faction>_`, `_s2`/`_s3` are upgrade stages):")
        add("")
        md.extend(table(rows, ["structure kind"] + [head(n) for n in ids]))
        add("")
        tot = []
        for n in ids:
            st = struct[n]
            k = collections.Counter()
            for i, c in st.items():
                k[kind_of(i)] += c
            up = sum(c for kk, c in k.items() if re.search(r"_s[2-9]$", kk))
            prod = sum(c for kk, c in k.items() if re.match(r"production\d+_s1$", kk))
            ptypes = len([kk for kk in k if re.match(r"production\d+_s1$", kk)])
            gen = sum(c for kk, c in k.items() if kk.startswith("powergenerator"))
            res = sum(c for kk, c in k.items() if kk.startswith("researchcenter"))
            lp = sum(c for kk, c in k.items() if kk == "listeningpost_s1")
            tot.append((head(n), sum(st.values()), lp, up, f"{prod} ({ptypes} kinds)", gen, res, sum(unit[n].values()), len(unit[n])))
        md.extend(table(tot, ("slot", "structures", "listening posts", "upgrade stages (_s2+)", "production buildings", "power generators", "research centres", "units", "unit kinds")))
        add("")
        for n in ids:
            if unit[n]:
                add(f"- {head(n)} units: " + ", ".join(f"`{kind_of(i)}` x{c}" for i, c in unit[n].most_common()))
        if slot is not None:
            same = [n for n in ids if n != slot and n in info and slot in info and info[n][1] == info[slot][1] and not info[n][4]]
            if same:
                add(f"- control for the pack (same donor faction, stock AI): slot {', '.join(str(n) for n in same)}")
            else:
                add("- no stock slot of the pack's donor faction in this match: compare with the stock allies of the same AI level")
    # the pack's own ids the game was asked to spawn (Player.log has no slot, but only the pack's slot uses its ids)
    own = collections.Counter()
    for l in plines:
        m = re.search(r"Trying to spawn Structure with Identifier: (\S+)", l)
        if m and f"_{pid}_" in m.group(1):
            own[kind_of(m.group(1))] += 1
    if own:
        rep = [f"`{k}` x{c}" for k, c in own.most_common() if c >= 6]
        add(f"- Player.log, structures spawned under `{pid}` ids: {sum(own.values())} of {len(own)} kinds" +
            (f"; **the same building many times: {', '.join(rep)}** (an AI that cannot see what it owns)" if rep else "; none more than 5 times"))
    own_units = collections.Counter()
    for l in plines:
        m = re.search(r"Trying to spawn Unit #\d+ with Identifier: (\S+)", l)
        if m and f"_{pid}_" in m.group(1):
            own_units[kind_of(m.group(1))] += 1
    if own_units:
        add(f"- Player.log, units spawned under `{pid}` ids: {sum(own_units.values())} of {len(own_units)} kinds (starting units and the commander included; "
            "spawns.tsv misses units whose id is translated after its hook): " + ", ".join(f"`{k}` x{c}" for k, c in own_units.most_common()))
    wl = [l for l in plines if "Could not find Whitelist entry for" in l]
    wl_own = [l for l in wl if f"_{pid}_" in l]
    add(f"- `Could not find Whitelist entry` warnings in Player.log: {len(wl)}, naming a `_{pid}_` id: **{len(wl_own)}**")

    # ---- the plugin's AI lines
    setup = [l for l in flines if re.search(r" (ai \w+: |ai: |whitelists: )", l) and " slot " not in l.split(": ", 1)[0]]
    setup += [l for l in flines if re.search(r" ai \w+ slot \d+: (\d+ phases|build spots|planning in|stratagem agents)", l)]
    census = collections.defaultdict(list)
    for l in flines:
        m = re.search(r" ai ((?:stock )?\w+) slot (\d+): phase (\S+) ?([^,]*),", l)
        if m:
            census[(int(m.group(2)), m.group(1))].append((clock(l), m.group(3), m.group(4).strip(), l))
    add("")
    add("### AI census (tyranids.log, `Census=true`)")
    if not setup and not census:
        add("- no `ai ...` lines in tyranids.log (a plugin before the AI port, or Census off)")
        return md
    for l in setup[:40]:
        add(f"- `{l.strip()[:420]}`")
    for (n, who), rows in sorted(census.items()):
        t0 = rows[0][0]
        steps, last = [], None
        for t, idx, name, _l in rows:
            if idx != last:
                steps.append(f"{idx} {name} at {((t - t0) if t is not None and t0 is not None else 0):.0f} s")
                last = idx
        add(f"- slot {n} ({who}): {len(rows)} census lines; phases: " + "; ".join(steps))
        line = rows[-1][3].strip()
        add(f"  - last: `{line[:1500]}`")
    return md


def summary(run, pid):
    md = []
    add = md.append
    infix = f"_{pid}_"
    auto = read(os.path.join(run, "autoplay.log"))
    player = read(os.path.join(run, "Player.log"))
    flog = read(os.path.join(run, "tyranids", "tyranids.log"))
    spawns = read(os.path.join(run, "spawns.tsv"))
    request = read(os.path.join(run, "request.taken.json"))
    status = read(os.path.join(run, "status.json"))
    missing = [n for n, t in (("autoplay.log", auto), ("Player.log", player), ("tyranids/tyranids.log", flog), ("spawns.tsv", spawns)) if t is None]
    alines = (auto or "").split("\n")
    plines = (player or "").split("\n")
    flines = (flog or "").split("\n")

    scen = "?"
    if request:
        try:
            scen = json.loads(request).get("scenario", "?")
        except ValueError:
            pass
    add(f"# Match test: Tyranids (`{pid}`) on `{scen}`")
    add("")
    add(f"Run folder `{os.path.basename(os.path.normpath(run))}`." + (f" Missing: {', '.join(missing)}." if missing else ""))
    if request:
        add(f"Request: `{request.strip()}`")

    # ---- slots
    slot = None
    slots = []
    for l in flines:
        m = re.search(r"battle slot (-?\d+): (\w+), heroes \[([^\]]*)\], AI (\w+)(, TYRANIDS)?", l)
        if m:
            slots.append(m.groups()[:4] + (pid if m.group(5) else None,))
            if m.group(5) and slot is None:
                slot = int(m.group(1))
    diff = {}
    for l in alines:
        m = re.search(r"slot (\d+): difficulty set to (\w+)", l)
        if m:
            diff[m.group(1)] = m.group(2)

    # ---- result
    add("")
    add("## Result")
    fin = [l for l in alines if " finished: " in l]
    res = [l for l in alines if re.search(r"-> (MatchResult|IngameSequence) at", l)]
    quit_ = [l for l in alines if "phase Quitting" in l]
    start = next((clock(l) for l in alines if "phase Running" in l), None)
    played = None
    for l in res[:1]:
        m = re.search(r"at (\d+) s of play", l)
        if m:
            played = float(m.group(1))
    if played is None and fin and start is not None and clock(fin[0]) is not None:
        played = clock(fin[0]) - start
    outcome = re.findall(r'player_match_outcome"\s*:\s*"(\w+)"', player or "")
    over = bool(fin or res)
    add(f"- match decided: **{'yes' if over else 'NO (the run ended first)'}**" + (f", after {played:.0f} s of play ({played / 60:.1f} min)" if played is not None else ""))
    add(f"- outcome for the local player (slot {slot if slot is not None else '?'}, the pack): **{outcome[0] if outcome else 'not in Player.log'}**" +
        ("" if over or not outcome else " (written when the run was closed, not a result)"))
    for l in fin[:1] + res[:2] + quit_[:1]:
        add(f"- AutoPlay: `{l.strip()[:200]}`")
    if status:
        add(f"- status.json: `{status.strip()[:200]}`")
    for l in alines:
        if " teams: team" in l:
            add(f"- {l.split(' teams: ')[1].strip()}")
    if slots:
        add("- slots: " + "; ".join(f"{s[0]} {s[1]}{' PACK ' + s[4] if s[4] else ''} AI {s[3]}{' ' + diff[s[0]] if s[0] in diff else ''}" for s in slots if int(s[0]) > 0))
    disposed = [i for i, l in enumerate(plines) if "-- Battle Disposed --" in l]
    end = next((i for i, l in enumerate(plines) if "player_match_outcome" in l), None)
    if disposed:
        early = end is None or disposed[0] < end
        add(f"- `Battle Disposed`: {len(disposed)} time(s), first at Player.log line {disposed[0] + 1}: **{'BEFORE the match result (the battle died)' if early else 'after the match result (normal)'}**")
    else:
        add("- `Battle Disposed`: not in Player.log")
    sim = [l for l in plines if "SimulationException" in l]
    if sim:
        add(f"- **SimulationException: {len(sim)} line(s)**, first: `{sim[0].strip()[:200]}`")

    # ---- every slot's AI side by side
    md.extend(ai_section(spawns, flines, plines, slots, diff, slot, pid))

    # ---- units
    add("")
    add("## Units the Tyranid slot produced")
    units = collections.Counter()
    for l in plines:
        m = re.search(r"Trying to spawn Unit #\d+ with Identifier: (\S+)", l)
        if m and infix in m.group(1):
            units[m.group(1)] += 1
    rows_u, rows_s = collections.Counter(), collections.Counter()
    first_s = {}
    for l in (spawns or "").split("\n")[1:]:
        c = l.split("\t")
        if len(c) < 6 or slot is None or c[3] != str(slot):
            continue
        (rows_u if c[1] == "unit" else rows_s)[c[2]] += 1
        first_s.setdefault(c[2], c[0])
    if units or rows_u:
        ids = sorted(set(units) | set(rows_u), key=lambda i: (-max(units[i], rows_u[i]), i))
        md.extend(table([(f"`{i}`", units[i], rows_u[i]) for i in ids], ("unit id", "Player.log 'Trying to spawn Unit'", f"spawns.tsv, slot {slot}")))
        add("")
        add(f"Total {sum(units.values())} spawn lines with `{infix}` ids, {len(units)} different units; spawns.tsv has {sum(rows_u.values())} unit rows for slot {slot}"
            " (starting units and the commander count too; spawns.tsv may carry the donor's id where the action was translated later).")
    else:
        add(f"No `Trying to spawn Unit` line with a `{infix}` id" + ("" if player else " (no Player.log)") + ".")

    # ---- models
    add("")
    add("## Tyranid models drawn")
    loaded = sorted({m.group(1) for l in flines for m in [re.search(r" loaded model (\S+?)(?: \(override\))?:", l)] if m})
    add(f"- drawn at least once (their files were loaded): {len(loaded)}: {listing(loaded)}")
    failed = [l for l in flines if re.search(r" model \S+ failed", l)]
    if failed:
        add(f"- **models that failed to load: {len(failed)}**: " + "; ".join(l.split(" model ", 1)[1][:120] for l in failed[:6]))

    # ---- buildings
    add("")
    add("## Buildings")
    structs = collections.Counter()
    for l in plines:
        m = re.search(r"Trying to spawn Structure with Identifier:? (\S+)", l)
        if m and infix in m.group(1):
            structs[m.group(1)] += 1
    if rows_s or structs:
        ids = sorted(set(rows_s) | set(structs), key=lambda i: (float(first_s.get(i, 1e9)), i))
        md.extend(table([(f"`{i}`", rows_s[i], structs[i], first_s.get(i, "")) for i in ids], (f"structure id", f"spawns.tsv, slot {slot}", "Player.log spawn lines", "first at (s of run)")))
    else:
        add("No structure rows for the pack's slot.")

    # ---- voices
    add("")
    add("## Voices")
    st = [l for l in flines if " status: " in l]
    m = re.search(r"voices (\d+) played/(\d+) silent/(\d+) clips", st[-1]) if st else None
    if m:
        add(f"- plugin counters at the end: {m.group(1)} played, {m.group(2)} silent, {m.group(3)} clips decoded")
    else:
        add("- no `status:` line with voice counters")

    # ---- errors
    add("")
    add("## Errors")
    if player is None:
        add("- no Player.log")
    else:
        errs = collections.Counter()
        sample = {}
        for l in plines:
            m = re.match(r"<Error>: \[([^\]]+)\] ?(.*)", l)
            if m:
                key = m.group(1)
                msg = re.sub(r"[0-9a-f]{16,}", "<hash>", m.group(2))
                msg = re.sub(r"#?\d+(\.\d+)?", "N", msg)[:90]
                errs[(key, msg)] += 1
                sample.setdefault((key, msg), l.strip()[:220])
        byclass = collections.Counter()
        for (k, _m), n in errs.items():
            byclass[k] += n
        add(f"- `<Error>` lines: {sum(errs.values())} in {len(byclass)} classes")
        add("")
        md.extend(table([(f"`{k}`", n, "; ".join(f"{c}x {msg}" for (kk, msg), c in errs.most_common() if kk == k)[:260]) for k, n in byclass.most_common()], ("class", "count", "messages (numbers replaced by N)")))
        add("")
        exc = collections.Counter(re.findall(r"\b([A-Z]\w*(?:\.\w+)*Exception)\b", player))
        add("- exception types named in Player.log: " + (", ".join(f"`{k}` {v}" for k, v in exc.most_common(15)) or "none"))
        aim = [l for l in plines if "failed to find its SharedAimBoneWeapon" in l]
        add(f"- `failed to find its SharedAimBoneWeapon`: **{len(aim)}**" + (f", first: `{aim[0].strip()[:200]}`" if aim else ""))
        ours = [l for l in plines if infix in l and l.startswith("<Error>")]
        add(f"- `<Error>` lines naming a `{infix}` id: **{len(ours)}**")
        for l in list(collections.OrderedDict.fromkeys(re.sub(r"#\d+", "#N", o.strip()[:200]) for o in ours))[:12]:
            add(f"  - `{l}`")
    pl = [l for l in flines if re.search(r"tick failed|overlay error|scan failed|photo failed|could not hook|not loaded:|hook failed", l)]
    add(f"- plugin faults in tyranids.log (tick failed, overlay error, could not hook, ...): **{len(pl)}**")
    for l in pl[:8]:
        add(f"  - `{l.strip()[:220]}`")
    return "\n".join(md) + "\n"



def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("run")
    ap.add_argument("pack", nargs="?", default="tyr", help="the id word of the twins (default tyr)")
    ap.add_argument("--no-write", action="store_true", help="print only, do not write match.md")
    a = ap.parse_args()
    if not os.path.isdir(a.run):
        sys.exit(f"no run folder {a.run}")
    text = summary(a.run, a.pack)
    if not a.no_write:
        with open(os.path.join(a.run, "match.md"), "w", encoding="utf-8") as f:
            f.write(text)
    sys.stdout.write(text)


if __name__ == "__main__":
    main()
