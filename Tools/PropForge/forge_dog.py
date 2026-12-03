"""Dog: the harbour mutt, sitting, ~0.62 m, facing -Y, in chunky black sunglasses (the gag).

  blender --factory-startup -b -P Tools/PropForge/forge_dog.py

Hierarchy (root "Dog" is an empty at the floor centre):
  Body (pivot at the floor centre)  - torso, haunches, legs, paws, neck; Socket_Paw (front right paw = Blender -X)
    Bowtie                          - optional (AccentA)
  Head (pivot at the neck)          - skull, muzzle, nose, ears; Socket_Head (top), Socket_Face (between the lenses)
    Glasses                         - SteelDark frames + SLA_Lens lenses
    Hat_Beach, Hat_Formal           - optional
  Tail (pivot at the tail root)
  Prop_Skate, Prop_Ball             - optional floor props beside the dog
Optional children are exported visible; the game toggles them. Each is AO-baked on its own so a hidden hat never
darkens the head. Fur uses SLA_Fur / SLA_FurLight (the game may recolour per theme). No collider (by design).
Sheets: Captures/forge/Dog/sheet.png (plain), .../formal/sheet.png, .../beach/sheet.png.
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
from mathutils import Vector  # noqa: E402

NAME = "Dog"
NECK = (0.0, -0.07, 0.43)
TAIL = (0.0, 0.15, 0.08)
FACE = (0.0, -0.207, 0.552)
VIEWS = ((35, 15), (145, 18), (200, 22), (0, 6))
OPTIONAL = ("Bowtie", "Hat_Beach", "Hat_Formal", "Prop_Skate", "Prop_Ball")


def ball(p, c, r, mats, u=12, v=8):
    """A UV sphere whose longitude sectors cycle through `mats` (a beach ball)."""
    c = Vector(c)
    top = p.bm.verts.new(c + Vector((0, 0, r)))
    bot = p.bm.verts.new(c - Vector((0, 0, r)))
    rings = []
    for i in range(1, v):
        th = math.pi * i / v
        rings.append([p.bm.verts.new(c + Vector((r * math.sin(th) * math.cos(2 * math.pi * j / u),
                                                  r * math.sin(th) * math.sin(2 * math.pi * j / u), r * math.cos(th))))
                      for j in range(u)])
    per = u // (2 * len(mats))      # each colour twice round the ball
    for mi, m in enumerate(mats):
        before = p._snap()
        for j in range(u):
            if (j // per) % len(mats) != mi:
                continue
            j2 = (j + 1) % u
            p.bm.faces.new([top, rings[0][j], rings[0][j2]])
            for a, b in zip(rings[:-1], rings[1:]):
                p.bm.faces.new([a[j], b[j], b[j2], a[j2]])
            p.bm.faces.new([bot, rings[-1][j2], rings[-1][j]])
        p._tag(before, m)


def self_baked(part, name, origin, parent, parent_origin):
    o = part.to_object(name, origin, parent=parent, parent_origin=parent_origin)
    bpy.context.view_layer.update()
    F.world_uvs(o, 1.0)
    F.bake_ao([o])
    return o


def build():
    F.clear_scene()
    root = F.empty(NAME, (0, 0, 0), size=0.2)

    # ---- Body
    b = F.Part("body")
    b.sphere((0, 0.0, 0.25), (0.12, 0.12, 0.2), "SLA_Fur", u=16, v=10, rot=(0.35, 0, 0))            # torso
    b.sphere((0, -0.105, 0.3), (0.085, 0.055, 0.12), "SLA_FurLight", u=12, v=8, rot=(0.35, 0, 0))   # chest bib
    b.sphere((0, -0.07, 0.4), (0.075, 0.075, 0.085), "SLA_Fur", u=12, v=8)                          # neck
    for sx in (-1, 1):
        b.sphere((sx * 0.1, 0.04, 0.11), (0.07, 0.13, 0.1), "SLA_Fur", u=14, v=8, rot=(0.15, 0, 0))  # haunch
        b.sphere((sx * 0.1, -0.075, 0.026), (0.045, 0.08, 0.028), "SLA_FurLight", u=10, v=6)         # hind foot
        b.tube([(sx * 0.066, -0.1, 0.31), (sx * 0.07, -0.135, 0.15), (sx * 0.07, -0.145, 0.04)], [0.04, 0.036, 0.034],
               "SLA_Fur", seg=10)                                                                     # front leg
        b.sphere((sx * 0.07, -0.168, 0.027), (0.043, 0.06, 0.03), "SLA_FurLight", u=10, v=6)          # front paw
    body = b.to_object("Body", (0, 0, 0), parent=root)

    # ---- Head (pivot at the neck)
    h = F.Part("head")
    h.sphere((0, -0.11, 0.515), (0.1, 0.1, 0.09), "SLA_Fur", u=18, v=12)                            # skull
    h.sphere((0, -0.215, 0.475), (0.06, 0.08, 0.05), "SLA_FurLight", u=14, v=8)                     # muzzle
    h.sphere((0, -0.165, 0.585), (0.028, 0.05, 0.022), "SLA_FurLight", u=10, v=6, rot=(0.5, 0, 0))   # blaze
    h.sphere((0, -0.293, 0.5), (0.027, 0.02, 0.022), "SLA_Nose", u=10, v=6)                         # nose
    for sx in (-1, 1):
        h.sphere((sx * 0.097, -0.085, 0.5), (0.024, 0.055, 0.085), "SLA_Fur", u=10, v=8, rot=(0, -0.3 * sx, 0))  # ears
    head = h.to_object("Head", NECK, parent=root)

    g = F.Part("glasses")
    for sx in (-1, 1):
        c = (sx * 0.052, -0.2, 0.55)
        g.cyl((c[0], -0.194, c[2]), (c[0], -0.207, c[2]), 0.043, 0.043, "SLA_Lens", seg=16)
        g.torus(c, 0.047, 0.013, "SLA_SteelDark", axis=(0, 1, 0), seg=16, tube_seg=6)
        g.bar((sx * 0.097, -0.198, 0.565), (sx * 0.106, -0.095, 0.57), 0.02, 0.02, "SLA_SteelDark", seg=1, bevel=0.005)
    g.bar((-0.1, -0.205, 0.588), (0.1, -0.205, 0.588), 0.026, 0.022, "SLA_SteelDark", bevel=0.007, seg=1, up=(0, -1, 0))  # brow bar
    g.bar((-0.012, -0.207, 0.556), (0.012, -0.207, 0.556), 0.02, 0.02, "SLA_SteelDark")                                 # bridge
    g.to_object("Glasses", FACE, parent=head, parent_origin=NECK)

    # ---- Tail (pivot at the root, curls round to +X on the floor)
    t = F.Part("tail")
    t.tube([TAIL, (0, 0.24, 0.07), (0.03, 0.31, 0.1), (0.06, 0.35, 0.17)], [0.034, 0.03, 0.024, 0.016], "SLA_Fur", seg=8)
    t.sphere((0.062, 0.353, 0.18), 0.022, "SLA_FurLight", u=8, v=6)
    t.to_object("Tail", TAIL, parent=root)

    F.socket("Head", (0, -0.11, 0.605), forward=(0, -1, 0), up=(0, 0, 1), parent=head, parent_origin=NECK)
    F.socket("Face", FACE, forward=(0, -1, 0), up=(0, 0, 1), parent=head, parent_origin=NECK)
    F.socket("Paw", (-0.07, -0.175, 0.055), forward=(0, -1, 0), up=(0, 0, 1), parent=body)
    F.finish(root)

    # ---- optional children, each AO-baked alone
    bt = F.Part("bowtie")
    bt.sphere((0, -0.152, 0.385), 0.022, "SLA_AccentA", u=10, v=6)
    for sx in (-1, 1):
        bt.sphere((sx * 0.045, -0.147, 0.385), (0.04, 0.018, 0.03), "SLA_AccentA", u=10, v=6, rot=(0, 0.25 * sx, 0))
    self_baked(bt, "Bowtie", (0, -0.15, 0.385), body, (0, 0, 0))

    hb = F.Part("hat_beach")
    hb.cyl((0, -0.105, 0.596), (0, -0.105, 0.61), 0.165, 0.165, "SLA_Timber", seg=24, bevel=0.005)
    hb.cyl((0, -0.105, 0.605), (0, -0.105, 0.675), 0.085, 0.072, "SLA_Timber", seg=18, bevel=0.02)
    self_baked(hb, "Hat_Beach", (0, -0.105, 0.6), head, NECK)

    hf = F.Part("hat_formal")
    hf.cyl((0, -0.105, 0.598), (0, -0.105, 0.612), 0.1, 0.1, "SLA_SteelDark", seg=20, bevel=0.005)
    hf.cyl((0, -0.105, 0.605), (0, -0.105, 0.75), 0.062, 0.066, "SLA_SteelDark", seg=18, bevel=0.012)
    hf.cyl((0, -0.105, 0.612), (0, -0.105, 0.64), 0.069, 0.069, "SLA_AccentA", seg=18)
    self_baked(hf, "Hat_Formal", (0, -0.105, 0.6), head, NECK)

    sk = F.Part("skate")
    sx0 = 0.33
    sk.box((0.17, 0.46, 0.022), (sx0, 0.0, 0.075), "SLA_AccentB", bevel=0.008, seg=1)
    for sy in (-1, 1):
        sk.cyl((sx0, sy * 0.23, 0.064), (sx0, sy * 0.23, 0.086), 0.085, 0.085, "SLA_AccentB", seg=14)    # rounded ends
        sk.box((0.13, 0.04, 0.03), (sx0, sy * 0.19, 0.05), "SLA_SteelDark", bevel=0.008, seg=1)          # truck
        for wx in (-1, 1):
            sk.cyl((sx0 + wx * 0.05, sy * 0.19, 0.03), (sx0 + wx * 0.085, sy * 0.19, 0.03), 0.03, 0.03, "SLA_White", seg=10)
    self_baked(sk, "Prop_Skate", (sx0, 0.0, 0.0), root, (0, 0, 0))

    bl = F.Part("ball")
    ball(bl, (-0.2, -0.25, 0.075), 0.075, ("SLA_AccentA", "SLA_White", "SLA_AccentB"))
    self_baked(bl, "Prop_Ball", (-0.2, -0.25, 0.0), root, (0, 0, 0))
    return root


def clear_lights():
    for o in [o for o in bpy.context.scene.objects if o.type == "LIGHT"]:
        bpy.data.objects.remove(o)


def sheet(root, name, hidden):
    clear_lights()
    for o in F.all_descendants(root):
        if o.name in OPTIONAL:
            o.hide_render = o.name in hidden
    path = F.preview(root, name, views=VIEWS)
    for o in F.all_descendants(root):
        if o.name in OPTIONAL:
            o.hide_render = False
    return path


if __name__ == "__main__":
    root = build()
    tris, sockets = F.report(root, NAME)
    print("sheet", sheet(root, NAME, OPTIONAL))
    print("sheet", sheet(root, NAME + "/formal", ("Hat_Beach",)))
    print("sheet", sheet(root, NAME + "/beach", ("Hat_Formal", "Bowtie", "Prop_Skate")))
    print("source", F.save_source(NAME))
    F.export_fbx(root, os.path.join(F.MODELS, NAME + ".fbx"))
    F.flush_exports()
    F.write_forge_json(NAME, tris, sockets)
