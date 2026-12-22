"""Heuristic: find methods in the Cpp2IL ISIL dump that branch on a Faction value.

A method is listed when (a) its signature takes or returns KingArt.BattleLib.Config.Faction, or it calls a
get_Faction / GetFaction / get_ChosenFaction / get_DefaultFaction accessor, and (b) its ISIL compares a register
with a small constant 1..6 or uses a jump table near such a call. Prints per-assembly counts and the list.
"""
import os, re, sys, collections, json

ROOT = sys.argv[1]
FACTION_SIG = re.compile(r'KingArt\.BattleLib\.Config\.Faction(?![A-Za-z])')
GETTER = re.compile(r'Call [\w.`<>\[\]]*\.(get_Faction|GetFaction|get_ChosenFaction|get_DefaultFaction|get_OwnFaction|GetBattleSlotFaction)\b')
CMP_SMALL = re.compile(r'Compare \w+, ([1-6])$')
JUMPTABLE = re.compile(r'\[rdx\+0x[0-9A-F]+\+rax\*4\]')

hits = []
for dp, dn, fn in os.walk(ROOT):
    for f in fn:
        if not f.endswith('.txt'):
            continue
        path = os.path.join(dp, f)
        rel = os.path.relpath(path, ROOT)
        asm = rel.split(os.sep)[0]
        try:
            text = open(path, errors='replace').read()
        except Exception:
            continue
        if 'Faction' not in text:
            continue
        for block in text.split('\nMethod: ')[1:]:
            sig, _, body = block.partition('\n')
            isil = body.split('ISIL:', 1)[1] if 'ISIL:' in body else ''
            sig_has = bool(FACTION_SIG.search(sig))
            getter = bool(GETTER.search(isil))
            if not (sig_has or getter):
                continue
            lines = [l.strip()[4:] for l in isil.splitlines() if l.strip()]
            smalls = sum(1 for l in lines if CMP_SMALL.search(l))
            jt = sum(1 for l in lines if JUMPTABLE.search(l))
            if smalls >= 2 or jt:
                cls = rel[:-4].replace(os.sep, '.')
                hits.append((asm, cls, sig.strip(), smalls, jt, sig_has, getter))

by_asm = collections.Counter(h[0] for h in hits)
print(f"{len(hits)} candidate methods")
for a, n in by_asm.most_common():
    print(f"{n:5d} {a}")
with open(sys.argv[2], 'w') as fo:
    for h in sorted(hits):
        fo.write(f"{h[0]}\t{h[1]}\t{h[2]}\tcmp={h[3]} jt={h[4]} sig={int(h[5])} getter={int(h[6])}\n")
