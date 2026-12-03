"""HoseReel: the starter intake's hose reel on the float (and, with the purchase, the floating intake's).

  blender --factory-startup -b -P Tools/PropForge/forge_hose_reel.py

Contract (layout.json models): Socket_Crank, Socket_HoseOut; child "Drum" (pivot on the axle) spins about its local X.
The crank arm and grip ride on the Drum (they turn with it); Socket_Crank stays on the root at the grip's rest position
so the interaction point does not wander while the drum turns.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "HoseReel"
AXLE = (0, 0, 0.55)


def build():
    F.clear_scene()
    s = F.Part("stand")
    for x in (-0.36, 0.36):
        s.box((0.09, 0.66, 0.06), (x, 0, 0.03), "SLA_SteelDark", bevel=0.012)                 # skids
        for y in (-0.27, 0.27):
            s.bar((x * 0.92, y, 0.05), (x * 0.92, 0, 0.58), 0.05, 0.04, "SLA_Galv", bevel=0.01)   # A-frame legs
        s.bar((x * 0.92, -0.2, 0.2), (x * 0.92, 0.2, 0.2), 0.035, 0.035, "SLA_Galv", bevel=0.008)  # cross brace
        s.cyl((x * 0.83, 0, 0.55), (x * 1.02, 0, 0.55), 0.055, 0.055, "SLA_SteelDark", seg=16, bevel=0.01)  # bearing
    s.bar((-0.36, 0.3, 0.06), (0.36, 0.3, 0.06), 0.06, 0.05, "SLA_SteelDark", bevel=0.01)   # back tie
    # fairlead: the hose leaves through a ring at the front top
    s.torus((0, -0.33, 0.80), 0.075, 0.016, "SLA_Galv", axis=(0, 1, 0), seg=20, tube_seg=6)
    for x in (-1, 1):
        s.bar((x * 0.33, -0.04, 0.58), (x * 0.07, -0.33, 0.80), 0.03, 0.025, "SLA_Galv", bevel=0.006)
    s.hose([(0, -0.06, 0.865), (0, -0.2, 0.86), (0, -0.33, 0.80)], 0.05, "SLA_Hose", seg=12, n=4)
    # lock pawl lever on the -X side
    s.bar((-0.395, -0.03, 0.47), (-0.395, -0.16, 0.66), 0.035, 0.025, "SLA_Interact", bevel=0.008, up=(1, 0, 0))
    s.sphere((-0.395, -0.165, 0.67), 0.03, "SLA_Interact", u=12, v=8)
    root = s.to_object(NAME, (0, 0, 0))

    d = F.Part("drum")
    d.cyl((-0.25, 0, 0.55), (0.25, 0, 0.55), 0.2, 0.2, "SLA_Galv", seg=24, up=(0, 1, 0))                 # core
    for x0, x1 in ((-0.275, -0.25), (0.25, 0.275)):
        d.cyl((x0, 0, 0.55), (x1, 0, 0.55), 0.33, 0.33, "SLA_PaintTeal", seg=32, bevel=0.008, up=(0, 1, 0))   # flanges
    for x in (-0.175, -0.058, 0.058, 0.175):
        d.torus((x, 0, 0.55), 0.255, 0.058, "SLA_Hose", axis=(1, 0, 0), seg=24, tube_seg=8)               # wound hose
    d.cyl((0.27, 0, 0.55), (0.40, 0, 0.55), 0.035, 0.035, "SLA_SteelDark", seg=12)                         # axle end
    d.bar((0.405, 0, 0.58), (0.405, 0, 0.30), 0.055, 0.03, "SLA_SteelDark", bevel=0.01, up=(1, 0, 0))     # crank arm
    d.cyl((0.42, 0, 0.32), (0.57, 0, 0.32), 0.03, 0.03, "SLA_Interact", seg=14, bevel=0.01)                # grip
    drum = d.to_object("Drum", AXLE, parent=root)

    F.socket("Crank", (0.495, 0, 0.32), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.socket("HoseOut", (0, -0.34, 0.80), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Reel", (0.8, 0.7, 0.9), (0, 0, 0.45), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build)
