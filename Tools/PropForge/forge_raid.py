"""Forge the raiders' launch and the small props used during a raid."""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F
from forge_jet_ski import loft


def launch():
    p = F.Part("launch")
    loft(p, [(-3.13, .07, .28, .12), (-2.80, .43, .22, .29), (-2.1, .87, .15, .41),
             (-1.25, 1.11, .13, .44), (.40, 1.14, .12, .43), (2.76, 1.00, .14, .35)],
         "SLA_HullBlue")
    for side in (-1, 1):
        p.tube([(side * x, y, z) for x, y, z in
                [(.08, -3.09, .40), (.48, -2.80, .43), (.90, -2.1, .49),
                 (1.13, -1.25, .48), (1.16, .40, .49), (1.04, 2.76, .46)]],
               .115, "SLA_Rubber", seg=10)
        p.box((.10, 4.12, .09), (side * .89, .30, .404), "SLA_PaintRed", bevel=.041)
    p.box((1.66, 4.30, .11), (0, .30, .416), "SLA_SteelDark", bevel=.06)
    p.box((.54, .52, .47), (0, -.62, .68), "SLA_PaintCream", bevel=.10)
    p.box((.48, .26, .07), (0, -.71, .94), "SLA_ScreenDark", bevel=.04)
    p.box((.71, .46, .22), (0, 1.72, .59), "SLA_Interact", bevel=.075)
    p.box((.54, .49, .63), (0, 2.67, .48), "SLA_SteelDark", bevel=.14)
    p.cyl((-.73, 1.56, .48), (-.73, 1.56, 1.78), .033, .029, "SLA_Galv", seg=8)
    p.box((.033, .62, .36), (-.73, 1.81, 1.57), "SLA_PaintRed", bevel=.012)
    p.box((.036, .09, .36), (-.73, 1.78, 1.57), "SLA_PaintCream")
    return p.to_object("RaidLaunch", (0, 0, 0), recalc=True)


def rifle():
    p = F.Part("game rifle")
    p.box((.104, .40, .13), (0, 0, .025), "SLA_SteelDark", bevel=.023)
    p.box((.08, .27, .132), (0, -.235, .006), "SLA_Timber", bevel=.02)
    p.box((.060, .29, .062), (0, -.45, .05), "SLA_SteelDark", bevel=.012)
    p.box((.095, .25, .137), (0, .31, .024), "SLA_Timber", bevel=.024, rot=(.11, 0, 0))
    p.box((.071, .09, .15), (0, .105, -.092), "SLA_TimberDark", bevel=.015, rot=(-.16, 0, 0))
    p.tube([(0, -.097, -.019), (0, -.107, -.092), (0, -.150, -.16), (0, -.191, -.188)],
           .041, "SLA_SteelDark", seg=8, scale_y=1.5)
    return p.to_object("RaidRifle", (0, 0, 0))


def flare():
    p = F.Part("signal pistol")
    p.box((.095, .275, .108), (0, -.08, .045), "SLA_Interact", bevel=.026, seg=3)
    p.box((.075, .093, .163), (0, .028, -.036), "SLA_Rubber", bevel=.023, rot=(-.22, 0, 0))
    p.box((.053, .041, .093), (0, -.219, .052), "SLA_SteelDark", bevel=.013)
    return p.to_object("RaidFlare", (0, 0, 0))


def wrench():
    p = F.Part("repair wrench")
    p.box((.057, .33, .029), (0, 0, .018), "SLA_Galv", bevel=.010)
    p.torus((0, .178, .018), .045, .014, "SLA_Galv", seg=18, tube_seg=8)
    p.box((.124, .039, .030), (0, -.167, .018), "SLA_Galv", bevel=.009)
    for side in (-1, 1):
        p.box((.035, .063, .029), (side * .045, -.199, .018), "SLA_Galv", bevel=.009, rot=(0, 0, side * .17))
    return p.to_object("RaidWrench", (0, 0, 0))


def bandage():
    p = F.Part("bandage")
    for y in (-.063, .063):
        p.cyl((-.084, y, .056), (.084, y, .056), .057, .057, "SLA_PaintCream", seg=18, bevel=.006)
        p.cyl((.084, y, .056), (.086, y, .056), .025, .025, "SLA_Timber", seg=12)
    p.box((.063, .231, .014), (0, 0, .102), "SLA_PaintTeal", bevel=.004)
    return p.to_object("RaidBandage", (0, 0, 0))


if __name__ == "__main__":
    for name, make, lift in (("RaidLaunch", launch, .31), ("RaidRifle", rifle, .23),
                             ("RaidFlare", flare, .14), ("RaidWrench", wrench, 0), ("RaidBandage", bandage, 0)):
        def build():
            F.clear_scene()
            root = make()
            F.finish(root)
            return root
        F.forge_main(name, build, lift=lift, human=False)
