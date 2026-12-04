"""Forge a small pale fish for the cooling outflow."""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F


def build():
    F.clear_scene()
    fish = F.Part("fish")
    fish.sphere((.04, 0, .079), (.255, .062, .083), "SLA_Galv", u=22)
    fish.sphere((.044, 0, .114), (.206, .057, .055), "SLA_PaintCream", u=20)
    fish.tube([(-.16, 0, .073), (-.27, 0, .073)], [.046, .02], "SLA_Galv", scale_y=.62)
    for angle in (-.53, .53):
        half = math.sin(angle) * .065
        fish.sphere((-.317, half, .075), (.096, .036, .015), "SLA_PaintTeal", rot=(0, 0, -angle))
    for side in (-1, 1):
        fish.sphere((.006, side * .054, .081), (.104, .03, .014), "SLA_PaintTeal", rot=(0, 0, -.49 * side))
        fish.sphere((.191, side * .033, .126), (.027, .015, .023), "SLA_PaintCream")
        fish.sphere((.195, side * .042, .136), (.011, .009, .011), "SLA_SteelDark")
    root = fish.to_object("HotWaterFish", (0, 0, 0))
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main("HotWaterFish", build, human=False)
