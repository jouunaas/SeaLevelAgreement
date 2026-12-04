"""Forge a cream and amber personal watercraft with a stepped saddle."""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F


def loft(part, rows, material, segments=14):
    rings = []
    for y, width, height, depth in rows:
        rings.append([part.bm.verts.new((width * math.cos(angle), y, height + depth * math.sin(angle)))
                      for angle in (math.tau * i / segments for i in range(segments))])
    index = part.mi(material)
    for front, back in zip(rings, rings[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            part.bm.faces.new((front[i], back[i], back[j], front[j])).material_index = index
    part.bm.faces.new(rings[0]).material_index = index
    part.bm.faces.new(rings[-1][::-1]).material_index = index


def build():
    F.clear_scene()
    hull = F.Part("hull")
    # Each row is a cross section from the bow toward the transom. Waterline is local Z=0.
    stations = [(-1.43, .035, .12, .035), (-1.35, .162, .075, .13),
                (-1.16, .329, .025, .242), (-.80, .465, -.02, .285),
                (-.36, .525, -.025, .295), (.24, .544, -.02, .285),
                (.75, .513, -.002, .245), (1.12, .466, .015, .18), (1.34, .395, .028, .115)]
    loft(hull, stations, "SLA_PaintCream")
    loft(hull, [(y, w * .97, z - d * .42, d * .67) for y, w, z, d in stations], "SLA_SteelDark")
    rim = [(w, y, z + .022) for y, w, z, depth in stations]
    hull.tube(rim + [(-x, y, z) for x, y, z in reversed(rim)] + [rim[0]], .023, "SLA_Rubber", seg=8)
    loft(hull, [(-1.29, .095, .211, .035), (-1.12, .238, .279, .071), (-.84, .331, .366, .106),
                (-.56, .318, .457, .138), (-.32, .254, .535, .155), (-.10, .183, .513, .119),
                (.11, .131, .394, .052)], "SLA_Interact")
    loft(hull, [(-.29, .119, .270, .085), (-.12, .205, .296, .125), (.20, .232, .312, .135),
                (.52, .254, .324, .156), (.85, .238, .344, .173), (1.09, .166, .255, .129)],
         "SLA_PaintCream")
    loft(hull, [(-.30, .11, .418, .032), (-.13, .20, .425, .098), (.21, .235, .419, .116),
                (.51, .251, .476, .129), (.84, .226, .538, .125),
                (1.04, .172, .503, .085), (1.13, .079, .40, .045)], "SLA_Rubber")
    for side in (-1, 1):
        hull.box((.145, .99, .024), (side * .342, .422, .232), "SLA_Rubber", bevel=.01, rot=(0, 0, side * .06))
        for i in range(8):
            hull.box((.12, .018, .011), (side * (.32 + .006 * i), .035 + i * .106, .247), "SLA_SteelDark", bevel=.003)
        hull.sphere((side * .242, -.592, .501), (.046, .072, .029), "SLA_PaintTeal", u=12, v=8)
    hull.cyl((0, 1.21, -.065), (0, 1.36, -.065), .114, .086, "SLA_Galv", seg=16, bevel=.006)
    hull.cyl((0, 1.355, -.065), (0, 1.366, -.065), .062, .061, "SLA_SteelDark", seg=14)
    root = hull.to_object("JetSki", (0, 0, 0), recalc=True)

    bars = F.Part("steering")
    bars.cyl((0, -.435, .487), (0, -.50, .835), .052, .044, "SLA_SteelDark", seg=12)
    bars.tube([(-.39, -.36, .806), (-.31, -.40, .813), (-.14, -.506, .85),
               (.14, -.506, .85), (.31, -.40, .813), (.39, -.36, .806)], .024, "SLA_SteelDark", seg=10)
    bars.box((.263, .17, .097), (0, -.49, .823), "SLA_SteelDark", bevel=.036, seg=3)
    bars.box((.157, .092, .009), (0, -.511, .873), "SLA_ScreenDark", bevel=.004)
    for side in (-1, 1):
        bars.cyl((side * .272, -.425, .817), (side * .425, -.344, .798), .037, .033, "SLA_Rubber", seg=12, bevel=.005)
        bars.box((.07, .018, .013), (side * .366, -.412, .81), "SLA_Galv", bevel=.004)
    bars.to_object("Steering", (0, -.455, .585), parent=root)
    F.socket("Seat", (0, .35, .545), parent=root)
    F.socket("Jet", (0, 1.36, .014), parent=root, forward=(0, 1, 0))
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main("JetSki", build, lift=.34, human=False, views=((35, 25), (135, 23), (230, 32), (0, 72)))
