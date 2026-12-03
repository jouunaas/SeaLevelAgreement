"""A/B sheet: the same frames from two capture folders side by side, one row per frame name.

    py -3.11 Tools/ab_sheet.py <dirA> <dirB> <out.png> name1 [name2 ...] [--labels "A label" "B label"]

Used for the water comparison (Captures/probe-ocean vs Captures/probe-ocean-thal, the latter run with -slaThalSea) and
for any before/after look change. Needs Pillow.
"""
import os
import sys

from PIL import Image, ImageDraw

args = sys.argv[1:]
labels = ("A", "B")
if "--labels" in args:
    i = args.index("--labels")
    labels = (args[i + 1], args[i + 2])
    args = args[:i] + args[i + 3:]
if len(args) < 4:
    sys.exit(__doc__)
a, b, out, names = args[0], args[1], args[2], args[3:]
w, h, head = 800, 450, 22
sheet = Image.new("RGB", (2 * w, len(names) * (h + head)), (18, 18, 18))
draw = ImageDraw.Draw(sheet)
for r, n in enumerate(names):
    y = r * (h + head)
    for c, (folder, label) in enumerate(((a, labels[0]), (b, labels[1]))):
        p = os.path.join(folder, n if n.endswith(".png") else n + ".png")
        draw.text((c * w + 6, y + 5), f"{label}: {n}", fill=(240, 240, 240))
        if os.path.exists(p):
            sheet.paste(Image.open(p).convert("RGB").resize((w, h)), (c * w, y + head))
        else:
            draw.text((c * w + 6, y + head + 6), "missing", fill=(255, 90, 90))
sheet.save(out)
print(out)
