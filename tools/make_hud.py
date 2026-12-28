#!/usr/bin/env python3
"""Tyranid in-game HUD from the Ork one.

Input: out/hud/ork/*.png  (Ork HUD sprites, extracted from the game's IngameHUDAtlas with
       ~/.hermes/cache/scratch/hud_extract.py; game data, git-ignored)
Output: out/hud/tyr/<same name>.png, loaded by dow4-factions plugin/Hud.cs for a Tyranid local player.

- frames: Ork hazard yellow/orange -> hive purple, rust -> bone; greys kept
- Ork glyph emblems (resource header, stratagem head icon) -> the faction badge (out/cards/faction.png)
- the WAAAGH! letter meter (7 letters, each a fill / silhouette / overlay / VFX sprite) -> BIOMASS
usage: tools/make_hud.py
"""
import glob
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "out/hud/ork")
DST = os.path.join(ROOT, "out/hud/tyr")
BADGE = os.path.join(ROOT, "out/cards/faction.png")
FONT = "/usr/share/fonts/google-noto/NotoSans-CondensedBlack.ttf"
LETTERS = {"W": "B", "A1": "I", "A2": "O", "A3": "M", "G": "A", "H": "S", "Exclamation": "S"}
EMBLEMS = {"ORK_HUD_RESOURCE_HEADER": 0.62, "ORK_HUD_STRATAGEMS_HEADICON": 0.8, "ORK_HUD_TLS_LOGO": 0.8}
PURPLE_H = 285 / 360.0


def recolor(im):
    a = np.asarray(im.convert("RGBA")).astype(np.float32) / 255.0
    rgb, al = a[..., :3], a[..., 3:]
    mx, mn = rgb.max(-1), rgb.min(-1)
    sat = np.where(mx > 0, (mx - mn) / np.maximum(mx, 1e-6), 0)
    # hue in degrees
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    d = np.maximum(mx - mn, 1e-6)
    h = np.where(mx == r, ((g - b) / d) % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4)) * 60
    warm = (sat > 0.25) & (h > 10) & (h < 70)
    out = rgb.copy()
    # hsv -> rgb at hue 285 deg (sector 4, f = 0.75): r = v(1 - s/4), g = v(1 - s), b = v
    s2, v2 = np.minimum(1, sat * 0.85), mx * 0.8
    purple = np.stack([v2 * (1 - 0.25 * s2), v2 * (1 - s2), v2], -1)
    out[warm] = purple[warm]
    return Image.fromarray((np.concatenate([out, al], -1) * 255).astype(np.uint8), "RGBA")


def emblem(im, scale):
    im = recolor(im)
    badge = Image.open(BADGE).convert("RGBA")
    s = int(min(im.size) * scale)
    badge = badge.resize((s, s), Image.LANCZOS)
    # wipe the Ork glyph area under the badge a little, then put the badge in the middle
    x, y = (im.width - s) // 2, (im.height - s) // 2
    im.alpha_composite(badge, (x, y))
    return im


def glyph_mask(ch, size, box):
    """White glyph filling the original letter's alpha bounding box."""
    w, h = box[2] - box[0], box[3] - box[1]
    big = Image.new("L", (w * 4, h * 4), 0)
    f = ImageFont.truetype(FONT, h * 4)
    d = ImageDraw.Draw(big)
    bb = d.textbbox((0, 0), ch, font=f)
    tmp = Image.new("L", (bb[2] - bb[0] + 8, bb[3] - bb[1] + 8), 0)
    ImageDraw.Draw(tmp).text((4 - bb[0], 4 - bb[1]), ch, font=f, fill=255)
    tmp = tmp.crop(tmp.getbbox()).resize((w, h), Image.LANCZOS)
    # chip the edges a bit so it reads as carved chitin rather than a clean font
    tmp = tmp.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(5))
    m = Image.new("L", size, 0)
    m.paste(tmp, box[:2])
    return m


def letter(src, ch):
    im = src.convert("RGBA")
    a = np.asarray(im).astype(np.float32)
    box = im.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()
    if box is None:
        return im
    mask = glyph_mask(ch, im.size, box)
    # vertical colour gradient taken from the original letter's rows
    rows = np.zeros((im.height, 3), np.float32)
    last = np.array([200, 200, 200], np.float32)
    for y in range(im.height):
        sel = a[y, :, 3] > 128
        if sel.any():
            last = a[y, sel, :3].mean(0)
        rows[y] = last
    rgb = np.repeat(rows[:, None, :], im.width, 1)
    # Ork paint tones on the letters -> faint purple tint
    lum = rgb.mean(-1, keepdims=True)
    rgb = lum * np.array([1.0, 0.92, 1.08]) * 0.6 + rgb * 0.4
    noise = np.random.default_rng(len(ch) + im.width).normal(0, 9, (im.height, im.width, 1))
    rgb = np.clip(rgb + noise, 0, 255)
    out = np.concatenate([rgb, np.asarray(mask, np.float32)[..., None]], -1).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def word(src, text):
    im = src.convert("RGBA")
    box = im.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()
    if box is None:
        return im
    w, h = box[2] - box[0], box[3] - box[1]
    out = Image.new("RGBA", im.size, (0, 0, 0, 0))
    n = len(text)
    step = w / n
    for i, ch in enumerate(text):
        x0 = int(box[0] + i * step + step * 0.04)
        sub = (x0, box[1], int(x0 + step * 0.92), box[3])
        m = glyph_mask(ch, im.size, sub)
        a = np.asarray(im).astype(np.float32)
        sel = a[..., 3] > 128
        col = a[sel, :3].mean(0) if sel.any() else np.array([220, 220, 220])
        layer = Image.new("RGBA", im.size, tuple(int(c) for c in col) + (0,))
        layer.putalpha(m)
        out.alpha_composite(layer)
    return out


def main():
    os.makedirs(DST, exist_ok=True)
    n = 0
    for f in sorted(glob.glob(os.path.join(SRC, "*.png"))):
        name = os.path.basename(f)[:-4]
        im = Image.open(f)
        if name in EMBLEMS:
            out = emblem(im, EMBLEMS[name])
        elif name.startswith("ORK_"):
            out = recolor(im)
        elif "_LetterFill_" in name or "_VFXLetterSprite_" in name:
            key = name.split("_LetterFill_")[-1] if "_LetterFill_" in name else name.split("_VFXLetterSprite_")[-1]
            for suffix in ("_BG", "_Overlay", "_Flat"):
                if key.endswith(suffix):
                    key = key[: -len(suffix)]
            ch = LETTERS.get(key)
            if ch is None:
                continue
            out = letter(im, ch)
        elif name in ("WAAAGH_BG", "WAAAGH_Overlay", "WAAAGH_AlphaMask", "WAAAGH_AlphaMask_BW", "WAAAGH_Glow_0", "WAAAGH_EdgeGlowMask_0"):
            out = word(im, "BIOMASS")
        else:
            continue
        out.save(os.path.join(DST, name + ".png"))
        n += 1
    print(f"{n} Tyranid HUD sprites in {DST}")


if __name__ == "__main__":
    main()
