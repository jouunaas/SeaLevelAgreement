"""Labelled contact sheet of square review renders: py -3.11 founder_sheet.py <dir> <prefix> <out.png> [cols] [tile]"""
import os
import sys

from PIL import Image, ImageDraw

d, prefix, out = sys.argv[1], sys.argv[2], sys.argv[3]
cols = int(sys.argv[4]) if len(sys.argv) > 4 else 6
tile = int(sys.argv[5]) if len(sys.argv) > 5 else 260
names = sorted(f for f in os.listdir(d) if f.startswith(prefix) and f.endswith(".png"))
ims = [Image.open(os.path.join(d, f)).convert("RGB") for f in names]
w = tile
h = int(tile * ims[0].size[1] / ims[0].size[0])
rows = (len(ims) + cols - 1) // cols
sheet = Image.new("RGB", (cols * w, rows * (h + 16)), (20, 20, 20))
dr = ImageDraw.Draw(sheet)
for i, (n, im) in enumerate(zip(names, ims)):
    x, y = (i % cols) * w, (i // cols) * (h + 16)
    sheet.paste(im.resize((w, h)), (x, y + 16))
    dr.text((x + 3, y + 2), n[len(prefix):-4], fill=(235, 235, 235))
sheet.save(out)
print(out, len(ims))
