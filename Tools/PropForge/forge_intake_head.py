"""The pump intake head (strainer + foot valve + camlock elbow), the first hero prop and the round-trip probe.

  "E:/SteamLibrary/steamapps/common/Blender/blender.exe" --factory-startup -b -P Tools/PropForge/forge_intake_head.py

Writes Assets/SLA/Art/Models/IntakeHead.fbx (+ .materials.json, .forge.json with the expected sockets in Unity space),
ArtSource/Blender/IntakeHead.blend (the editable source) and Captures/forge/IntakeHead/sheet.png.
Sockets are deliberately asymmetric so a mirrored or rotated import cannot pass Tools/sla.sh check-props:
  Socket_Grip     on the bail's orange grip, forward = Blender +Y (the prop's back), up = +Z
  Socket_HoseOut  the camlock face, off to Blender +X, forward = +X (where the hose leaves), up = +Z
  Socket_WaterIn  the strainer's foot, forward = down, up = Blender +X
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "IntakeHead"


def build():
    F.clear_scene()
    # ---- body (root, origin at the foot: the water inlet)
    b = F.Part("body")
    b.cyl((0, 0, 0.0), (0, 0, 0.045), 0.135, 0.14, "SLA_SteelDark", seg=24, bevel=0.01)
    b.torus((0, 0, 0.035), 0.148, 0.026, "SLA_Rubber", seg=28, tube_seg=8)   # skid ring
    # strainer: a grooved drum (the slots read as perforation without a texture)
    prof = [(0.0, 0.045), (0.150, 0.045)]
    z = 0.06
    while z < 0.32:
        prof += [(0.150, z), (0.138, z + 0.006), (0.138, z + 0.022), (0.150, z + 0.028)]
        z += 0.036
    prof += [(0.150, 0.335), (0.0, 0.335)]
    b.lathe(prof, "SLA_Galv", seg=32)
    for k in range(8):                                                         # painted ribs
        import math
        a = 2 * math.pi * k / 8 + math.pi / 8
        x, y = math.cos(a) * 0.158, math.sin(a) * 0.158
        b.bar((x, y, 0.05), (x, y, 0.335), 0.022, 0.016, "SLA_PaintTeal", bevel=0.004, up=(x, y, 0))
    b.lathe([(0.0, 0.335), (0.168, 0.335), (0.168, 0.36), (0.13, 0.395), (0.07, 0.415), (0.0, 0.42)], "SLA_PaintTeal", seg=32)
    b.box((0.11, 0.008, 0.065), (0.0, -0.168, 0.19), "SLA_PaintCream", bevel=0.002)      # blank nameplate, front
    b.box((0.04, 0.035, 0.065), (0.0, -0.172, 0.335), "SLA_SteelDark", bevel=0.006)      # bail lug, front
    b.box((0.04, 0.035, 0.065), (0.0, 0.172, 0.335), "SLA_SteelDark", bevel=0.006)       # bail lug, back
    # the elbow: up out of the cap, round to +X
    b.tube([(0, 0, 0.40), (0, 0, 0.53), (0.20, 0, 0.53)], 0.045, "SLA_Galv", seg=16, fillet=0.08, steps=6)
    b.cyl((0, 0, 0.40), (0, 0, 0.43), 0.058, 0.058, "SLA_SteelDark", seg=16, bevel=0.006)   # flange
    root = b.to_object(NAME, (0, 0, 0))

    # ---- camlock coupling (child, pivot at the elbow's end)
    cp = (0.20, 0, 0.53)
    c = F.Part("coupling")
    c.cyl((0.195, 0, 0.53), (0.275, 0, 0.53), 0.058, 0.058, "SLA_Interact", seg=20, bevel=0.008)
    c.torus((0.262, 0, 0.53), 0.058, 0.007, "SLA_InteractDark", axis=(1, 0, 0), seg=20, tube_seg=6)
    for s in (-1, 1):                                                          # the two cam arms, folded back
        c.bar((0.24, s * 0.066, 0.53), (0.165, s * 0.07, 0.6), 0.02, 0.012, "SLA_Interact", bevel=0.004, up=(0, s, 0))
        c.torus((0.162, s * 0.072, 0.606), 0.016, 0.0045, "SLA_SteelDark", axis=(0, 1, 0), seg=12, tube_seg=5)
    coupling = c.to_object("Coupling", cp, parent=root)

    # ---- bail (child, pivot at the lugs: it can swing)
    bp = (0, 0, 0.335)
    h = F.Part("bail")
    h.tube([(0, -0.18, 0.335), (0, -0.18, 0.69), (0, 0.18, 0.69), (0, 0.18, 0.335)], 0.012, "SLA_SteelDark", seg=10, fillet=0.09, steps=6)
    h.cyl((0, -0.095, 0.69), (0, 0.095, 0.69), 0.024, 0.024, "SLA_Interact", seg=16, bevel=0.008)   # the grip
    bail = h.to_object("Bail", bp, parent=root)

    # ---- sockets and colliders
    F.socket("Grip", (0, 0, 0.69), forward=(0, 1, 0), up=(0, 0, 1), parent=bail, parent_origin=bp)
    F.socket("HoseOut", (0.275, 0, 0.53), forward=(1, 0, 0), up=(0, 0, 1), parent=coupling, parent_origin=cp)
    F.socket("WaterIn", (0, 0, 0.0), forward=(0, 0, -1), up=(1, 0, 0), parent=root)
    F.collider("Capsule", "Body", (0.34, 0.34, 0.44), (0, 0, 0.22), parent=root)
    F.collider("Box", "Elbow", (0.30, 0.13, 0.13), (0.13, 0, 0.53), parent=root)
    F.collider("Box", "Bail", (0.05, 0.40, 0.06), (0, 0, 0.69), parent=bail, parent_origin=bp)
    F.finish(root)
    return root


def main():
    root = build()
    tris, sockets = F.report(root, NAME)
    sheet = F.preview(root, NAME)
    print("sheet", sheet)
    src = F.save_source(NAME)
    print("source", src)
    path = os.path.join(F.MODELS, NAME + ".fbx")
    F.export_fbx(root, path)
    F.flush_exports()
    F.write_forge_json(NAME, tris, sockets)


if __name__ == "__main__":
    main()
