"""Contact sheet of a capture folder (adapted from Thalassophobia): every PNG, labelled, in a grid -> <dir>/sheet.png.

    py -3 Tools/contact_sheet.py Captures/latest [columns] [prefixes] [output-name]

Look at the sheet (and at single frames full size when something looks off) after any change
to the look of the world. Needs Pillow (py -3 -m pip install --user pillow).
"""
import os
import sys

from PIL import Image, ImageDraw

folder = sys.argv[1] if len(sys.argv) > 1 else "Captures/latest"
columns = int(sys.argv[2]) if len(sys.argv) > 2 else 3
prefixes = tuple(sys.argv[3].split(",")) if len(sys.argv) > 3 else None
names = sorted(f for f in os.listdir(folder) if f.endswith(".png")
               and not f.startswith(("sheet", "review-"))
               and (prefixes is None or f.startswith(prefixes)))
if not names:
    sys.exit(f"No PNGs in {folder}")
w, h, label = 560, 315, 18
rows = (len(names) + columns - 1) // columns
sheet = Image.new("RGB", (columns * w, rows * (h + label)), (18, 18, 18))
draw = ImageDraw.Draw(sheet)
for i, name in enumerate(names):
    x, y = (i % columns) * w, (i // columns) * (h + label)
    draw.text((x + 4, y + 3), name[:-4], fill=(240, 240, 240))
    sheet.paste(Image.open(os.path.join(folder, name)).convert("RGB").resize((w, h)), (x, y + label))
output_name = sys.argv[4] if len(sys.argv) > 4 else "sheet.png"
if os.path.basename(output_name) != output_name or not output_name.endswith(".png"):
    sys.exit("Output name must be a PNG filename inside the capture folder")
out = os.path.join(folder, output_name)
sheet.save(out)
print(out)
