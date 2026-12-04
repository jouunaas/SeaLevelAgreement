"""Forge the starter laptop and the salvage that drifts past the raft."""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F


def laptop():
    p = F.Part("laptop")
    p.box((.40, .27, .034), (0, 0, .019), "SLA_SteelDark", bevel=.013)
    p.box((.36, .053, .002), (0, -.09, .037), "SLA_PaintTeal", bevel=.004)
    for row in range(4):
        for col in range(11):
            p.box((.023, .017, .006), (-.148 + .029 * col, -.044 + .025 * row, .039), "SLA_Galv", bevel=.002)
    p.box((.38, .025, .25), (0, .139, .154), "SLA_SteelDark", bevel=.012, rot=(-.18, 0, 0))
    p.box((.348, .003, .216), (0, .125, .154), "SLA_ScreenDark", bevel=.008, rot=(-.18, 0, 0))
    for col in range(3):
        p.box((.077 - .012 * col, .004, .009), (-.108 - .006 * col, .111 - .004 * col, .215 - .020 * col),
              "SLA_PaintTeal", bevel=.002, rot=(-.18, 0, 0))
    root = p.to_object("StarterLaptop", (0, 0, 0))
    F.socket("Screen", (0, .122, .172), parent=root)
    F.collider("Box", "Laptop", (.40, .29, .29), (0, .013, .145), parent=root)
    return root


def salvage(name, kind):
    p = F.Part("salvage")
    p.box((.68, .47, .12), (0, 0, .05), "SLA_Interact", bevel=.049)
    p.box((.59, .40, .027), (0, 0, .115), "SLA_SteelDark", bevel=.014)
    if kind == "planks":
        for i in range(3):
            p.box((.81 - .065 * i, .105, .055), (0, -.112 + i * .112, .155), "SLA_Timber", bevel=.012)
        p.box((.060, .35, .02), (-.155, 0, .189), "SLA_Galv", bevel=.006)
        p.box((.060, .35, .02), (.155, 0, .189), "SLA_Galv", bevel=.006)
    elif kind == "tape":
        for x in (-.13, .13):
            p.torus((x, 0, .169), .077, .034, "SLA_Galv", seg=20, tube_seg=10)
            p.torus((x, 0, .188), .053, .013, "SLA_Timber", seg=20, tube_seg=8)
    else:
        p.box((.45, .22, .074), (0, 0, .165), "SLA_PaintTeal", bevel=.013)
        for x in (-.106, .106):
            p.torus((x, 0, .211), .072, .011, "SLA_Galv", seg=20, tube_seg=8)
            for i in range(5):
                a = i * math.tau / 5
                p.box((.044, .014, .012), (x + .031 * math.cos(a), .031 * math.sin(a), .21),
                      "SLA_SteelDark", bevel=.003, rot=(0, 0, a))
        p.box((.24, .023, .02), (0, -.113, .154), "SLA_HazardYellow", bevel=.005)
    root = p.to_object(name, (0, 0, 0))
    F.socket("Pickup", (0, 0, .19), parent=root)
    F.collider("Box", "Salvage", (.82, .47, .25), (0, 0, .11), parent=root)
    return root


if __name__ == "__main__":
    for name, kind in (("StarterLaptop", None), ("DriftGpu", "gpu"), ("DriftPlanks", "planks"), ("DriftTape", "tape")):
        def build():
            F.clear_scene()
            root = laptop() if kind is None else salvage(name, kind)
            F.finish(root)
            return root
        if "--no-preview" in sys.argv:
            root = build()
            tris, sockets = F.report(root, name)
            F.save_source(name)
            F.export_fbx(root, os.path.join(F.MODELS, name + ".fbx"))
            F.flush_exports()
            F.write_forge_json(name, tris, sockets)
        else:
            F.forge_main(name, build)
