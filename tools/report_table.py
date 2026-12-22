#!/usr/bin/env python3
"""Markdown tables for notes/ua-tyranids.md from out/ua/*.json sidecars + the GLBs themselves.

usage: report_table.py OUT_DIR > table.md
"""
import json
import pathlib
import subprocess
import sys

out = pathlib.Path(sys.argv[1])
check = pathlib.Path(__file__).with_name('glb_check.py')
rows, anim_lines = [], []
for js in sorted(out.glob('*.json')):
    r = json.loads(js.read_text())
    glb = pathlib.Path(r['glb'])
    if not glb.exists():
        continue
    g = json.loads(subprocess.run([sys.executable, str(check), str(glb)], capture_output=True, text=True).stdout)
    src = r['whm'].split('/dowroot/')[-1]
    shown = [k for k, v in r['meshes'].items() if not v['hidden_in_idle']]
    rows.append(
        f"| {glb.stem} | `{src}` | {r['bones']} | {g['joints']} | {r['tris_visible']} / {r['tris_total']} | "
        f"{r['anim_count']} | {g['animation_count']} | {g['textured_materials']}/{g['materials']} | "
        f"{glb.stat().st_size / 1e6:.1f} MB | {r.get('default_vis_anim') or '-'} |")
    anims = ', '.join(f"{a['name']} ({a['frames']}f)" for a in r['animations'])
    anim_lines.append(f"- **{glb.stem}** ({r['anim_count']}): {anims}")
    motions = (r.get('whe_data') or {}).get('motion_anims') or {}
    if motions:
        anim_lines.append(f"  - .whe motions ({len(motions)}): " + ', '.join(
            f"{m}->{'+'.join(a) if a else '?'}" for m, a in motions.items()))
    anim_lines.append(f"  - meshes shown by default: {', '.join(shown)}; hidden (in _allparts only): "
                      f"{', '.join(k for k in r['meshes'] if k not in shown) or '-'}")
print('| GLB | source .whm | bones | glTF joints | tris shown / all | anims (whm) | anims (glb) '
      '| textured mats | size | default loadout (vis anims) |')
print('|---|---|---|---|---|---|---|---|---|---|')
print('\n'.join(rows))
print()
print('\n'.join(anim_lines))
