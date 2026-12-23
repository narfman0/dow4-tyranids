"""Faction emblem for the lobby dropdown: hive tyrant portrait in a round, purple-rimmed badge (out/cards/faction.png)."""
from PIL import Image, ImageDraw
src = Image.open("out/cards/hive_tyrant.png").convert("RGBA")
S = 256
im = src.resize((S, S))
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).ellipse((8, 8, S - 8, S - 8), fill=255)
out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
out.paste(im, (0, 0), mask)
d = ImageDraw.Draw(out)
d.ellipse((6, 6, S - 6, S - 6), outline=(150, 60, 170, 255), width=10)
out.save("out/cards/faction.png")
print("out/cards/faction.png")
