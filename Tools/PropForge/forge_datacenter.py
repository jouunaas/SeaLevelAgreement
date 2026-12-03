"""Raft equipment and delivery drone, authored with the shared SLA prop tools."""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F


def dock_ladder():
    p = F.Part("ladder")
    for x in (-0.38, 0.38):
        arch = [(x, -0.02 + 0.36 * (1 - math.cos(a * math.pi / 12)),
                 0.62 + 0.36 * math.sin(a * math.pi / 12)) for a in range(13)]
        p.tube([(x, -0.02, -2.55), *arch, (x, 0.70, 0.06)], .034, "SLA_Galv", seg=12)
        p.box((.16, .20, .035), (x, .70, .024), "SLA_SteelDark", bevel=.012)
        for y in (.63, .77):
            p.cyl((x, y, .039), (x, y, .054), .017, .017, "SLA_Galv", seg=8)
    for k in range(9):
        z = -.08 - k * .295
        p.box((.76, .12, .036), (0, -.02, z), "SLA_Galv", bevel=.012)
        for y in (-.052, -.02, .012):
            p.box((.63, .011, .008), (0, y, z + .018), "SLA_SteelDark", bevel=.003)
    return p.to_object("DockLadder", (0, 0, 0))


def workbench():
    p = F.Part("bench")
    p.box((1.42, .76, .088), (0, 0, .816), "SLA_Timber", bevel=.025)
    p.box((1.29, .63, .06), (0, 0, .746), "SLA_SteelDark", bevel=.01)
    for x in (-.60, .60):
        for y in (-.28, .28):
            p.box((.07, .07, .72), (x, y, .38), "SLA_PaintTeal", bevel=.008)
            p.box((.115, .12, .046), (x, y, .024), "SLA_Rubber", bevel=.009)
        p.box((.062, .56, .075), (x, 0, .22), "SLA_PaintTeal", bevel=.008)
    p.box((1.19, .06, .07), (0, .28, .28), "SLA_PaintTeal", bevel=.008)
    p.box((.35, .29, .09), (.39, -.13, .695), "SLA_SteelDark", bevel=.012)
    p.box((.14, .035, .028), (.39, -.292, .697), "SLA_Interact", bevel=.008)
    root = p.to_object("Workbench", (0, 0, 0))
    F.socket("PC", (0, 0, .86), parent=root)
    F.collider("Box", "Bench", (1.42, .76, .86), (0, 0, .43), parent=root)
    return root


def workstation():
    p = F.Part("computer")
    p.box((.24, .38, .43), (-.34, .04, .215), "SLA_SteelDark", bevel=.025)
    p.box((.19, .025, .32), (-.34, -.15, .235), "SLA_PaintTeal", bevel=.017)
    for k in range(5):
        p.box((.13, .01, .012), (-.34, -.168, .17 + k * .029), "SLA_Rubber", bevel=.003)
    p.box((.14, .12, .024), (.10, .034, .012), "SLA_Galv", bevel=.015)
    p.box((.05, .06, .22), (.10, .064, .12), "SLA_SteelDark", bevel=.007)
    p.box((.49, .067, .293), (.10, .043, .313), "SLA_SteelDark", bevel=.024)
    p.box((.426, .01, .226), (.10, .006, .316), "SLA_ScreenDark", bevel=.014)
    p.box((.36, .12, .033), (.085, -.186, .018), "SLA_SteelDark", bevel=.014)
    for k in range(3):
        for j in range(10):
            p.box((.025, .022, .009), (-.067 + j * .032, -.22 + k * .029, .037), "SLA_Galv", bevel=.002)
    p.sphere((.32, -.18, .025), (.033, .05, .023), "SLA_SteelDark", u=12, v=6)
    root = p.to_object("Workstation", (0, 0, 0))
    F.socket("Network", (-.34, .235, .09), parent=root)
    F.socket("Prompt", (.10, -.03, .48), parent=root)
    F.collider("Box", "PC", (.83, .49, .47), (-.04, -.005, .235), parent=root)
    return root


def cabinet():
    p = F.Part("cabinet")
    for z in (.055, 1.565):
        p.box((.76, .86, .10), (0, 0, z), "SLA_SteelDark", bevel=.022)
    p.box((.71, .052, 1.42), (0, .40, .80), "SLA_PaintTeal", bevel=.012)
    for x in (-.342, .342):
        for y in (-.37, .36):
            p.box((.065, .065, 1.47), (x, y, .81), "SLA_Galv", bevel=.01)
        for z in (.34, .65, .96, 1.27):
            p.box((.12, .72, .033), (x * .88, 0, z), "SLA_SteelDark", bevel=.006)
        for j in range(16):
            p.box((.027, .007, .021), (x, -.406, .22 + j * .078), "SLA_Rubber", bevel=.003)
    for x, mat in ((-.19, "SLA_HoseBlue"), (.19, "SLA_PaintRed")):
        p.cyl((x, .41, .32), (x, .47, .32), .048, .038, mat, seg=12)
    root = p.to_object("ServerCabinet", (0, 0, 0))
    F.socket("Server", (0, -.077, .65), parent=root)
    F.socket("Coolant", (0, .47, .32), parent=root)
    F.socket("Network", (0, .43, .22), parent=root)
    F.collider("Box", "Cabinet", (.76, .91, 1.62), (0, .025, .81), parent=root)
    return root


def server():
    p = F.Part("server")
    p.box((.54, .60, .24), (0, 0, .12), "SLA_SteelDark", bevel=.018)
    p.box((.62, .036, .233), (0, -.314, .119), "SLA_PaintTeal", bevel=.013)
    for x in (-.273, .273):
        p.box((.033, .042, .145), (x, -.347, .119), "SLA_Interact", bevel=.009)
    for x in (-.134, .134):
        p.cyl((x, -.335, .118), (x, -.338, .118), .087, .087, "SLA_Rubber", seg=18)
        for k in range(5):
            p.box((.138, .008, .009), (x, -.341, .067 + .025 * k), "SLA_Galv", bevel=.002)
    p.box((.035, .012, .04), (0, -.336, .17), "SLA_Emit", bevel=.006)
    root = p.to_object("ServerModule", (0, 0, 0))
    F.collider("Box", "Server", (.62, .66, .24), (0, -.03, .12), parent=root)
    return root


def drone():
    p = F.Part("drone")
    p.box((.62, .71, .22), (0, 0, 0), "SLA_PaintCream", bevel=.067, seg=3)
    p.box((.39, .50, .064), (0, 0, .112), "SLA_Interact", bevel=.022)
    for x in (-.55, .55):
        for y in (-.49, .49):
            p.bar((x * .37, y * .44, -.045), (x, y, .022), .13, .091, "SLA_SteelDark", bevel=.015)
            p.cyl((x, y, -.035), (x, y, .134), .088, .088, "SLA_Galv", seg=16)
            p.torus((x, y, .137), .236, .022, "SLA_SteelDark", seg=24, tube_seg=6)
    p.box((.24, .11, .13), (0, -.37, -.014), "SLA_SteelDark", bevel=.025)
    root = p.to_object("DeliveryDrone", (0, 0, 0))
    for i, (x, y) in enumerate(((-.55, -.49), (.55, -.49), (-.55, .49), (.55, .49))):
        rot = F.Part("rotor")
        rot.box((.421, .05, .018), (x, y, .139), "SLA_Galv", bevel=.008)
        rot.box((.05, .421, .018), (x, y, .139), "SLA_Galv", bevel=.008)
        rot.to_object(f"Rotor_{i + 1}", (x, y, .139), parent=root)
    return root


if __name__ == "__main__":
    for name, make in (("DockLadder", dock_ladder), ("Workbench", workbench), ("Workstation", workstation),
                       ("ServerCabinet", cabinet), ("ServerModule", server), ("DeliveryDrone", drone)):
        def build():
            F.clear_scene()
            root = make()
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
            F.forge_main(name, build, lift=2.6 if name == "DockLadder" else 0)
