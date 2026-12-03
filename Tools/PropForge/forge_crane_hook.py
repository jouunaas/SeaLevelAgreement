"""CraneHook: the hook block that hangs on the crane cable. Swivel eye at the top (the cable attach = origin), a dark
block with yellow cheek plates, a forged hook curling in the YZ plane, and an orange safety latch across its throat.

  blender --factory-startup -b -P Tools/PropForge/forge_crane_hook.py

Contract: origin at the cable attach (top). Socket_Eye at (0, 0, -0.45), forward down, up -Y: a load's lifting-eye
socket (ring centre, ring in the XZ plane) goes here; the ring then hangs on the hook's bowl.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "CraneHook"
BOWL_C, BOWL_R = -0.37, 0.075        # bowl arc centre z (on the axis) and radius
VIEWS = ((35, 18), (145, 22), (90, 10), (0, 8))


def build():
    F.clear_scene()
    b = F.Part("hook")
    # swivel eye + neck
    b.torus((0, 0, -0.05), 0.032, 0.02, "SLA_SteelDark", axis=(1, 0, 0), seg=10, tube_seg=5)
    b.cyl((0, 0, -0.09), (0, 0, -0.065), 0.04, 0.035, "SLA_SteelDark", seg=10)
    # block: dark body, yellow cheeks, axle bolts
    b.box((0.13, 0.2, 0.16), (0, 0, -0.155), "SLA_SteelDark", bevel=0.03, seg=1)
    for sx in (-1, 1):
        b.box((0.035, 0.25, 0.19), (sx * 0.08, 0, -0.155), "SLA_HazardYellow", bevel=0.014, seg=1)
        b.cyl((sx * 0.095, 0, -0.15), (sx * 0.11, 0, -0.15), 0.035, 0.035, "SLA_SteelDark", seg=8, up=(0, 0, 1))
    b.cyl((0, 0, -0.275), (0, 0, -0.245), 0.05, 0.05, "SLA_SteelDark", seg=10, bevel=0.006)   # swivel nut
    # the hook: shank offsets to +Y, bowl centred under the attach point, tip curls up at -Y
    pts = [(0, 0, -0.265), (0, 0.035, -0.29), (0, BOWL_R, -0.32), (0, BOWL_R, BOWL_C)]
    radii = [0.04, 0.04, 0.038, 0.037]
    for k in range(1, 9):
        a = math.pi * k / 8
        pts.append((0, BOWL_R * math.cos(a), BOWL_C - BOWL_R * math.sin(a)))
        radii.append(0.036 - 0.008 * k / 8)
    pts.append((0, -BOWL_R - 0.004, -0.325))
    radii.append(0.022)
    b.tube(pts, radii, "SLA_SteelDark", seg=8)
    # orange safety latch across the throat (hinged on the shank, resting on the tip)
    b.bar((0, BOWL_R - 0.02, -0.315), (0, -BOWL_R + 0.005, -0.33), 0.04, 0.024, "SLA_Interact", bevel=0.008, seg=1, up=(1, 0, 0))
    b.cyl((-0.025, BOWL_R - 0.02, -0.315), (0.025, BOWL_R - 0.02, -0.315), 0.018, 0.018, "SLA_Interact", seg=8, up=(0, 0, 1))
    root = b.to_object(NAME, (0, 0, 0))

    F.socket("Eye", (0, 0, -0.45), forward=(0, 0, -1), up=(0, -1, 0), parent=root)
    F.collider("Box", "Hook", (0.24, 0.3, 0.48), (0, 0, -0.24), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, lift=0.55, views=VIEWS, dist=2.2)
