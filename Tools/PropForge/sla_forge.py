"""Sea Level Agreement prop library. Run only inside headless Blender (5.1).

Adapted 2026-12-02 from BeforeItComesBack Tools/Forge/forge_b_lib.py (Part, empties, Y-up export by hand), with
Thalassophobia PropForge's Catmull-Rom spline / hose and box UVs (forge_tools.spline, forge_cellar.world_uvs) and
MoneyBin's per-vertex ray-cast AO (CharacterWork/kit/props_build.bake_ao). Additions for this project:
  * socket(): an EMPTY that carries a position AND a direction. Convention: the socket's Unity transform.forward is the
    Blender direction given as `forward`, its Unity up is `up` (Blender front is -Y; Unity sees Blender (x,y,z) as
    (-x, z, -y)). flush_exports() converts empties with a similarity transform, so rotations survive the Y-up export.
  * collider(): a COL_<Box|Capsule|Sphere>_<name> proxy; the Unity importer (Assets/SLA/Scripts/Editor/PropImport.cs)
    turns it into a primitive collider and removes its renderer.
  * bake_ao(): ambient occlusion over the whole prop (every part occludes every other) into a CORNER colour attribute
    "Col" (white = open); the SLA/Stylized shader multiplies by it. world_uvs(): box UVs in metres on every part.
  * save_source(): the editable .blend (Z-up, before export) in ArtSource/Blender, reopened by forge_roundtrip.py.

Geometry is built in WORLD coordinates (metres, Z up, front = -Y). Each Part becomes an object whose origin is its
pivot; parts are parented with pure translations (parent-inverse identity) so FBX local transforms are joint offsets.
"""
import json
import math
import os

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "SLA", "Art", "Models")
SOURCES = os.path.join(ROOT, "ArtSource", "Blender")
CAPTURES = os.path.join(ROOT, "Captures", "forge")


# ---- materials: the SLA palette (Docs/ART_UI_TOOLING.md "Palette"). Colours are sRGB. ---------------------------
def M(color, metallic=0.0, smooth=0.3, emission=None, grime=0.5):
    return dict(color=list(color), metallic=metallic, smoothness=smooth, emission=list(emission) if emission else None, grime=grime)


PALETTE = {
    # the one saturated equipment colour: everything you can grab, turn, latch or pull
    "SLA_Interact": M((0.98, 0.42, 0.10), 0.0, 0.45, grime=0.35),
    "SLA_InteractDark": M((0.62, 0.22, 0.05), 0.0, 0.40, grime=0.35),
    # warm painted steel (cream) and faded teal paint: the plant's body colours
    "SLA_PaintCream": M((0.86, 0.80, 0.67), 0.0, 0.38),
    "SLA_PaintTeal": M((0.27, 0.50, 0.48), 0.0, 0.36),
    "SLA_PaintRed": M((0.62, 0.20, 0.14), 0.0, 0.35),
    "SLA_HazardYellow": M((0.95, 0.74, 0.16), 0.0, 0.4),
    "SLA_Galv": M((0.60, 0.62, 0.61), 0.7, 0.42),
    "SLA_SteelDark": M((0.20, 0.21, 0.22), 0.6, 0.35),
    "SLA_Rust": M((0.45, 0.22, 0.12), 0.2, 0.15),
    "SLA_Timber": M((0.64, 0.56, 0.45), 0.0, 0.18, grime=0.7),
    "SLA_TimberDark": M((0.40, 0.33, 0.26), 0.0, 0.15, grime=0.7),
    "SLA_Rubber": M((0.07, 0.07, 0.075), 0.0, 0.28),
    "SLA_Concrete": M((0.60, 0.58, 0.54), 0.0, 0.1),
    "SLA_Glass": M((0.30, 0.42, 0.46), 0.0, 0.92),
    "SLA_ScreenDark": M((0.03, 0.06, 0.05), 0.0, 0.85),
    "SLA_Fabric": M((0.34, 0.40, 0.33), 0.0, 0.1),
    "SLA_HullBlue": M((0.17, 0.30, 0.42), 0.0, 0.35),
    "SLA_White": M((0.90, 0.89, 0.85), 0.0, 0.4),
    "SLA_Emit": M((1.0, 0.95, 0.85), 0.0, 0.5, (1.0, 0.95, 0.85)),
    "SLA_Lamp": M((0.95, 0.92, 0.85), 0.0, 0.7, (0.6, 0.6, 0.6)),          # status lamps: the game tints the emission
    "SLA_Lens": M((0.05, 0.06, 0.07), 0.3, 0.92, grime=0.1),              # sunglasses, gauge glass
    "SLA_Hose": M((0.62, 0.22, 0.05), 0.0, 0.35, grime=0.4),              # the starter hose (interact, dark)
    "SLA_HoseBlue": M((0.16, 0.36, 0.62), 0.0, 0.35, grime=0.4),          # the floating intake's hose
    "SLA_Weed": M((0.26, 0.36, 0.18), 0.0, 0.25, grime=0.6),
    "SLA_Fur": M((0.80, 0.58, 0.32), 0.0, 0.15, grime=0.0),               # dog: the game recolours per theme
    "SLA_FurLight": M((0.95, 0.90, 0.82), 0.0, 0.15, grime=0.0),
    "SLA_Nose": M((0.08, 0.06, 0.06), 0.0, 0.6, grime=0.0),
    "SLA_Skin": M((0.80, 0.62, 0.50), 0.0, 0.3, grime=0.0),
    "SLA_CrewVest": M((0.98, 0.42, 0.10), 0.0, 0.25, grime=0.2),          # crew: the game tints per player
    "SLA_CrewHat": M((0.98, 0.42, 0.10), 0.0, 0.55, grime=0.1),
    "SLA_Cloth": M((0.20, 0.24, 0.30), 0.0, 0.15, grime=0.4),
    "SLA_DialFace": M((0.93, 0.91, 0.84), 0.0, 0.5, grime=0.1),
    "SLA_AccentA": M((0.85, 0.20, 0.30), 0.0, 0.4, grime=0.0),             # dog-sample props (hats, boards, balls)
    "SLA_AccentB": M((0.20, 0.55, 0.85), 0.0, 0.4, grime=0.0),
    # founder hats (forge_hat_*.py; never tinted, the player picks the hat)
    "SLA_Knit": M((0.66, 0.19, 0.15), 0.0, 0.06, grime=0.15),             # harbour-red fisherman beanie
    "SLA_CapNavy": M((0.11, 0.15, 0.27), 0.0, 0.22, grime=0.15),          # company cap crown and brim
    "SLA_CapCream": M((0.93, 0.90, 0.82), 0.0, 0.25, grime=0.1),          # cap patch, beanie label
    "SLA_Logo": M((0.98, 0.47, 0.12), 0.0, 0.35, grime=0.0),              # the company orange (the badge band)
    # collider proxies (never rendered)
    "COLLIDER": M((1.0, 0.0, 1.0), 0.0, 0.0),
}
_MATCACHE = {}


def srgb_to_lin(c):
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]


def get_mat(name):
    if name in _MATCACHE:
        return _MATCACHE[name]
    d = PALETTE[name]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = srgb_to_lin(d["color"]) + [1.0]
    bsdf.inputs["Metallic"].default_value = d["metallic"]
    bsdf.inputs["Roughness"].default_value = 1.0 - d["smoothness"]
    if d["emission"]:
        bsdf.inputs["Emission Color"].default_value = srgb_to_lin(d["emission"]) + [1.0]
        bsdf.inputs["Emission Strength"].default_value = 3.0
    mat.diffuse_color = srgb_to_lin(d["color"]) + [1.0]
    mat.use_backface_culling = True
    _MATCACHE[name] = mat
    return mat


def atomic_write_text(path, text):
    """Write next to the target, then os.replace: a Unity import never sees a half-written file."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".tmp"
    with open(tmp, "w") as f:
        f.write(text)
    os.replace(tmp, path)


def write_forge_json(name, tris, sockets, **extra):
    """<Name>.forge.json beside the FBX: the expected sockets (Unity space) for Tools/sla.sh check-props."""
    d = {"name": name, "tris": tris, "sockets": sockets, "source": "ArtSource/Blender/" + name + ".blend"}
    d.update(extra)
    atomic_write_text(os.path.join(MODELS, name + ".forge.json"), json.dumps(d, indent=2))


def write_materials_json(path, slots):
    out = {s: {"color": [round(v, 3) for v in PALETTE[s]["color"]], "metallic": PALETTE[s]["metallic"],
               "smoothness": PALETTE[s]["smoothness"], "grime": PALETTE[s]["grime"],
               "emission": ([round(v, 3) for v in PALETTE[s]["emission"]] if PALETTE[s]["emission"] else None)}
           for s in sorted(slots)}
    atomic_write_text(path, json.dumps(out, indent=2))


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _MATCACHE.clear()
    DEFERRED.clear()


# ---- splines (Thalassophobia forge_tools.spline) -----------------------------------------------------------------
def spline(points, n=6, closed=False):
    """Catmull-Rom through the points, n samples per segment."""
    pts = [Vector(p) for p in points]
    m = len(pts)
    out = []
    segs = m if closed else m - 1
    for i in range(segs):
        if closed:
            p0, p1, p2, p3 = pts[(i - 1) % m], pts[i], pts[(i + 1) % m], pts[(i + 2) % m]
        else:
            p0, p1, p2, p3 = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, m - 1)]
        for k in range(n):
            t = k / n
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    if not closed:
        out.append(pts[-1])
    return [tuple(v) for v in out]


# ---- Part (BIC forge_b_lib.Part, unchanged primitives + hose/ring helpers) -------------------------------------------
def _basis(p0, p1, up=Vector((0, 0, 1))):
    z = (Vector(p1) - Vector(p0)).normalized()
    x = Vector(up).cross(z)
    if x.length < 1e-4:
        x = Vector((1, 0, 0)).cross(z)
    x.normalize()
    y = z.cross(x)
    return Matrix([[x[0], y[0], z[0], 0], [x[1], y[1], z[1], 0], [x[2], y[2], z[2], 0], [0, 0, 0, 1]])


def round_path(pts, rad, steps=5):
    pts = [Vector(p) for p in pts]
    if len(pts) < 3 or rad <= 0:
        return pts
    out = [pts[0]]
    for i in range(1, len(pts) - 1):
        a, p, b = pts[i - 1], pts[i], pts[i + 1]
        d = min(rad, (a - p).length * 0.5, (b - p).length * 0.5)
        s = p + (a - p).normalized() * d
        e = p + (b - p).normalized() * d
        for k in range(steps + 1):
            t = k / steps
            out.append((1 - t) ** 2 * s + 2 * (1 - t) * t * p + t * t * e)
    out.append(pts[-1])
    return out


class Part:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.slots = []

    def mi(self, m):
        if m not in self.slots:
            self.slots.append(m)
        return self.slots.index(m)

    def _tag(self, before, m):
        i = self.mi(m)
        for f in self.bm.faces:
            if f not in before:
                f.material_index = i

    def _snap(self):
        return set(self.bm.faces)

    def box(self, size, loc, m, bevel=0.0, seg=2, rot=None):
        before = self._snap()
        R = Euler(rot).to_matrix().to_4x4() if rot else Matrix.Identity(4)
        Mx = Matrix.Translation(loc) @ R @ Matrix.Diagonal((size[0], size[1], size[2], 1))
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=Mx)
        if bevel > 0:
            edges = list({e for v in r["verts"] for e in v.link_edges})
            bmesh.ops.bevel(self.bm, geom=edges, offset=min(bevel, min(size) * 0.49), segments=seg, affect="EDGES", clamp_overlap=True)
        self._tag(before, m)
        return r

    def bar(self, p0, p1, w, t, m, bevel=0.0, seg=2, up=(0, 0, 1)):
        p0, p1 = Vector(p0), Vector(p1)
        B = _basis(p0, p1, Vector(up))
        before = self._snap()
        Mx = Matrix.Translation((p0 + p1) / 2) @ B @ Matrix.Diagonal((w, t, (p1 - p0).length, 1))
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=Mx)
        if bevel > 0:
            edges = list({e for v in r["verts"] for e in v.link_edges})
            bmesh.ops.bevel(self.bm, geom=edges, offset=min(bevel, min(w, t) * 0.49), segments=seg, affect="EDGES", clamp_overlap=True)
        self._tag(before, m)

    def sphere(self, c, radii, m, u=16, v=10, rot=None):
        before = self._snap()
        if isinstance(radii, (int, float)):
            radii = (radii,) * 3
        R = Euler(rot).to_matrix().to_4x4() if rot else Matrix.Identity(4)
        Mx = Matrix.Translation(c) @ R @ Matrix.Diagonal((radii[0], radii[1], radii[2], 1))
        bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=1.0, matrix=Mx)
        self._tag(before, m)

    def cyl(self, p0, p1, r0, r1, m, seg=16, bevel=0.0, bseg=2, up=(0, 0, 1), caps=True):
        p0, p1 = Vector(p0), Vector(p1)
        B = _basis(p0, p1, Vector(up))
        L = (p1 - p0).length
        before = self._snap()
        Mx = Matrix.Translation((p0 + p1) / 2) @ B
        r = bmesh.ops.create_cone(self.bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r0, radius2=r1, depth=L, matrix=Mx)
        if bevel > 0:
            inv = Mx.inverted()
            edges = []
            for v in r["verts"]:
                for e in v.link_edges:
                    a, b = inv @ e.verts[0].co, inv @ e.verts[1].co
                    if abs(a.z - b.z) < 1e-5 and e not in edges:
                        edges.append(e)
            bmesh.ops.bevel(self.bm, geom=edges, offset=min(bevel, min(r0, r1, L / 2) * 0.9), segments=bseg, affect="EDGES", clamp_overlap=True)
        self._tag(before, m)

    def lathe(self, profile, m, seg=24, matrix=None, close_axis=True):
        """profile: [(radius, z)] revolved about local Z. radius 0 collapses to a pole."""
        before = self._snap()
        Mx = matrix if matrix is not None else Matrix.Identity(4)
        rings = []
        for (r, z) in profile:
            if r < 1e-7:
                rings.append([self.bm.verts.new(Mx @ Vector((0, 0, z)))])
            else:
                rings.append([self.bm.verts.new(Mx @ Vector((r * math.cos(2 * math.pi * k / seg), r * math.sin(2 * math.pi * k / seg), z))) for k in range(seg)])
        for a, b in zip(rings[:-1], rings[1:]):
            for k in range(seg):
                k2 = (k + 1) % seg
                if len(a) > 1 and len(b) > 1:
                    self.bm.faces.new([a[k], a[k2], b[k2], b[k]])
                elif len(a) == 1 and len(b) > 1:
                    self.bm.faces.new([a[0], b[k2], b[k]])
                elif len(b) == 1 and len(a) > 1:
                    self.bm.faces.new([a[k], a[k2], b[0]])
        if close_axis:
            for ring in (rings[0], rings[-1]):
                if len(ring) > 2:
                    self.bm.faces.new(ring)
        self._tag(before, m)

    def lathe_on(self, profile, origin, axis, m, seg=24, close_axis=True):
        """A lathe whose local Z runs along `axis` from `origin`."""
        o = Vector(origin)
        B = _basis(o, o + Vector(axis))
        self.lathe(profile, m, seg, Matrix.Translation(o) @ B, close_axis)

    def tube(self, pts, r, m, seg=10, fillet=0.0, caps=True, steps=5, scale_y=1.0):
        before = self._snap()
        path = round_path(pts, fillet, steps) if fillet > 0 else [Vector(p) for p in pts]
        n = len(path)
        tans = []
        for i in range(n):
            t = path[1] - path[0] if i == 0 else path[-1] - path[-2] if i == n - 1 else path[i + 1] - path[i - 1]
            tans.append(t.normalized())
        nrm = tans[0].cross(Vector((0, 0, 1)))
        if nrm.length < 1e-3:
            nrm = tans[0].cross(Vector((1, 0, 0)))
        nrm.normalize()
        rings = []
        for i in range(n):
            t = tans[i]
            nrm = (nrm - t * nrm.dot(t)).normalized()
            bn = t.cross(nrm)
            rr = r[i] if isinstance(r, (list, tuple)) else r
            rings.append([self.bm.verts.new(path[i] + nrm * (rr * math.cos(2 * math.pi * k / seg)) + bn * (rr * scale_y * math.sin(2 * math.pi * k / seg))) for k in range(seg)])
        for a, b in zip(rings[:-1], rings[1:]):
            for k in range(seg):
                k2 = (k + 1) % seg
                self.bm.faces.new([a[k], a[k2], b[k2], b[k]])
        if caps:
            self.bm.faces.new(rings[0][::-1])
            self.bm.faces.new(rings[-1])
        self._tag(before, m)

    def hose(self, points, r, m, seg=12, n=6):
        """A round hose through the points (Catmull-Rom smoothed, Thalassophobia forge_tools.hose)."""
        self.tube(spline(points, n), r, m, seg=seg)

    def torus(self, c, R, r, m, axis=(0, 0, 1), seg=32, tube_seg=10):
        """A torus around `axis` through c."""
        before = self._snap()
        a = Vector(axis).normalized()
        B = _basis(Vector(c), Vector(c) + a)
        rings = []
        for i in range(seg):
            t = 2 * math.pi * i / seg
            radial = B.to_3x3() @ Vector((math.cos(t), math.sin(t), 0))
            ctr = Vector(c) + radial * R
            rings.append([self.bm.verts.new(ctr + (radial * math.cos(2 * math.pi * k / tube_seg) + a * math.sin(2 * math.pi * k / tube_seg)) * r) for k in range(tube_seg)])
        for i in range(seg):
            ra, rb = rings[i], rings[(i + 1) % seg]
            for k in range(tube_seg):
                k2 = (k + 1) % tube_seg
                self.bm.faces.new([ra[k], rb[k], rb[k2], ra[k2]])
        self._tag(before, m)

    def to_object(self, name, origin, parent=None, parent_origin=(0, 0, 0), smooth_deg=40, collection=None, recalc=False):
        bm = self.bm
        # Every primitive here is wound outward by construction (bmesh ops; lathe bottom-to-top; tube/torus CCW about the
        # path). bmesh's recalc_face_normals heuristic turned a grooved lathe drum inside out (1024 of 1056 faces,
        # 2026-12-02), so it only runs when asked.
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        o = Vector(origin)
        bmesh.ops.translate(bm, vec=-o, verts=bm.verts[:])
        for f in bm.faces:
            f.smooth = True
        lim = math.radians(smooth_deg)
        for e in bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > lim:
                e.smooth = False
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        for s in self.slots:
            mesh.materials.append(get_mat(s))
        obj = bpy.data.objects.new(name, mesh)
        (collection or bpy.context.scene.collection).objects.link(obj)
        obj.location = o - Vector(parent_origin)
        obj.parent = parent
        bpy.context.view_layer.objects.active = obj
        for ob in bpy.context.scene.objects:
            ob.select_set(ob == obj)
        try:
            md = obj.modifiers.new("wn", "WEIGHTED_NORMAL")
            md.keep_sharp = True
            md.weight = 50
            bpy.ops.object.modifier_apply(modifier=md.name)
        except Exception as ex:  # noqa: BLE001
            print("weighted normal skipped:", ex)
        return obj


def empty(name, pos, parent=None, parent_origin=(0, 0, 0), size=0.06, kind="PLAIN_AXES"):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = kind
    e.empty_display_size = size
    bpy.context.scene.collection.objects.link(e)
    e.location = Vector(pos) - Vector(parent_origin)
    e.parent = parent
    return e


def socket(name, pos, forward=(0, -1, 0), up=(0, 0, 1), parent=None, parent_origin=(0, 0, 0)):
    """A named attachment point with a direction. In Unity, transform.forward = `forward` and transform.up = `up`
    (both given in Blender world axes). Stored as the empty's local -Y = forward, +Z = up."""
    f = Vector(forward).normalized()
    u = Vector(up)
    u = (u - f * u.dot(f)).normalized()
    y = -f
    z = u
    x = y.cross(z)
    R = Matrix([[x[0], y[0], z[0]], [x[1], y[1], z[1]], [x[2], y[2], z[2]]]).to_4x4()
    e = empty("Socket_" + name, pos, parent, parent_origin, size=0.08, kind="ARROWS")
    e.matrix_basis = Matrix.Translation(Vector(pos) - Vector(parent_origin)) @ R
    return e


def collider(kind, name, size, center, parent=None, parent_origin=(0, 0, 0), rot=None):
    """COL_<Box|Capsule|Sphere>_<name>: a box proxy whose local bounds define the collider (capsule along its longest
    axis, sphere = max half-extent). The Unity importer replaces it by a primitive collider."""
    p = Part("COL")
    p.box(size, center, "COLLIDER", rot=rot)
    o = p.to_object(f"COL_{kind}_{name}", center, parent, parent_origin)
    o.hide_render = True          # never in previews; the importer strips its renderer in Unity
    o.display_type = "WIRE"
    return o


# ---- UVs and AO ------------------------------------------------------------------------------------------------------
def world_uvs(obj, scale=1.0):
    """Box-mapped UVs in metres (object space), Thalassophobia forge_cellar.world_uvs."""
    if obj.type != "MESH":
        return
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        axis = max(range(3), key=lambda i: abs(n[i]))
        for loop in face.loops:
            co = loop.vert.co * scale
            loop[layer].uv = (co.y, co.z) if axis == 0 else (co.x, co.z) if axis == 1 else (co.x, co.y)
    bm.to_mesh(mesh)
    bm.free()


def bake_ao(objs, rays=28, dist=None, strength=0.85, seed=3):
    """Per-vertex ambient occlusion over all `objs` together (world space), written to a CORNER byte colour attribute
    'Col' on each mesh (rgb = AO, a = 1). MoneyBin props_build.bake_ao, made whole-prop with one BVH."""
    import numpy as np
    meshes = [o for o in objs if o.type == "MESH" and not o.name.startswith("COL_")]
    verts, polys, off = [], [], 0
    for o in meshes:
        mw = o.matrix_world
        verts += [mw @ v.co for v in o.data.vertices]
        polys += [[i + off for i in p.vertices] for p in o.data.polygons]
        off += len(o.data.vertices)
    if not verts:
        return
    tree = BVHTree.FromPolygons(verts, polys)
    lo = Vector((min(v.x for v in verts), min(v.y for v in verts), min(v.z for v in verts)))
    hi = Vector((max(v.x for v in verts), max(v.y for v in verts), max(v.z for v in verts)))
    size = (hi - lo).length
    dist = dist or max(0.08, size * 0.22)
    eps = max(1e-4, size * 0.002)
    rng = np.random.default_rng(seed)
    D = rng.normal(size=(rays, 3))
    D /= np.linalg.norm(D, axis=1)[:, None]
    D = [Vector(d) for d in D]
    for o in meshes:
        me = o.data
        mw = o.matrix_world
        nm = mw.to_3x3().inverted().transposed()
        ao = []
        for v in me.vertices:
            p = mw @ v.co
            n = (nm @ v.normal).normalized()
            org = p + n * eps
            hit = tot = 0.0
            cast = inside = 0
            for d in D:
                c = d.dot(n)
                if c <= 0.05:
                    continue
                tot += c
                cast += 1
                h = tree.ray_cast(org, d, dist)
                if h[0] is None:
                    continue
                hit += c
                if h[1].dot(d) > 0:
                    inside += 1
            a = 1.0 if cast and inside == cast else 1.0 - hit / max(tot, 1e-6)
            ao.append(1.0 - (1.0 - max(0.0, min(1.0, a))) * strength)
        col = me.color_attributes.get("Col") or me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        data = []
        for loop in me.loops:
            a = ao[loop.vertex_index]
            data += [a, a, a, 1.0]
        col.data.foreach_set("color", data)
        me.color_attributes.active_color = col
        try:
            me.color_attributes.render_color_index = me.color_attributes.find("Col")
        except Exception:  # noqa: BLE001
            pass


def all_descendants(root):
    return [root] + list(root.children_recursive)


def finish(root, ao=True, uvs=True, uv_scale=1.0):
    """UVs on every mesh part, whole-prop AO. Call after the hierarchy is complete, before save_source / export."""
    bpy.context.view_layer.update()
    objs = all_descendants(root)
    if uvs:
        for o in objs:
            if o.type == "MESH" and not o.name.startswith("COL_"):
                world_uvs(o, uv_scale)
    if ao:
        bake_ao(objs)


# ---- sources, export ---------------------------------------------------------------------------------------------------
def save_source(name):
    """The editable Blender source (Z-up, before any export conversion): ArtSource/Blender/<name>.blend."""
    os.makedirs(SOURCES, exist_ok=True)
    path = os.path.join(SOURCES, name + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=path, check_existing=False, compress=True)
    return path


DEFERRED = []
G_YUP = Matrix([[1, 0, 0, 0], [0, 0, 1, 0], [0, -1, 0, 0], [0, 0, 0, 1]])   # Blender (x,y,z) -> Y-up (x, z, -y)


def export_fbx(root, path):
    """Deferred: call flush_exports() as the LAST step (it converts the scene to Y-up in place)."""
    DEFERRED.append((root, path))


def flush_exports():
    """BIC's hand conversion to Y-up (bake_space_transform breaks hierarchies), extended: meshes must stay unrotated
    (their vertices are converted), empties may be rotated (sockets): their basis is conjugated by G_YUP."""
    for root, path in DEFERRED:
        objs = all_descendants(root)
        for o in objs:
            if o.type == "MESH":
                assert tuple(o.rotation_euler) == (0.0, 0.0, 0.0) and tuple(o.scale) == (1.0, 1.0, 1.0), o.name
        Gi = G_YUP.inverted()
        for o in objs:
            if o.type == "MESH":
                o.data.transform(G_YUP)
                o.location = (G_YUP @ Vector(o.location)).to_tuple()
            else:
                o.matrix_basis = G_YUP @ o.matrix_basis @ Gi
        bpy.context.view_layer.update()
        for o in bpy.context.scene.objects:
            o.select_set(False)
        for o in objs:
            o.select_set(True)
        bpy.context.view_layer.objects.active = root
        os.makedirs(os.path.dirname(path), exist_ok=True)
        tmp = os.path.splitext(path)[0] + ".tmp.fbx.part"      # not *.fbx: Unity must not import it
        bpy.ops.export_scene.fbx(filepath=tmp, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                                 use_space_transform=False, axis_forward="-Z", axis_up="Y",
                                 mesh_smooth_type="FACE", use_mesh_modifiers=True, add_leaf_bones=False,
                                 bake_anim=False, object_types={"EMPTY", "MESH"}, colors_type="LINEAR")   # the AO number itself
        os.replace(tmp, path)
        slots = set()
        for o in objs:
            if o.type == "MESH":
                slots |= {m.name for m in o.data.materials if m and m.name != "COLLIDER"}
        write_materials_json(os.path.splitext(path)[0] + ".materials.json", slots)
        print(f"exported {path}")
    DEFERRED.clear()


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def world_bbox(objs):
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o.type != "MESH" or o.name.startswith("COL_"):
            continue
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            for i in range(3):
                lo[i] = min(lo[i], w[i])
                hi[i] = max(hi[i], w[i])
    return lo, hi


def report(root, label):
    """Tris, dimensions, and every socket's world position and Unity-space forward (for the import check)."""
    bpy.context.view_layer.update()
    objs = all_descendants(root)
    print(f"== {label}")
    total = 0
    for o in objs:
        if o.type == "MESH" and not o.name.startswith("COL_"):
            t = tri_count(o)
            total += t
            print(f"  {o.name:22s} tris {t:5d}  dim {o.dimensions.x:.3f} x {o.dimensions.y:.3f} x {o.dimensions.z:.3f}")
    lo, hi = world_bbox(objs)
    print(f"  TOTAL tris {total}   bbox {hi.x - lo.x:.3f} x {hi.y - lo.y:.3f} x {hi.z - lo.z:.3f}")
    sockets = {}
    for o in objs:
        if o.type == "EMPTY" and o.name.startswith("Socket_"):
            w = o.matrix_world
            p = w.translation
            fwd = (w.to_3x3() @ Vector((0, -1, 0))).normalized()
            up = (w.to_3x3() @ Vector((0, 0, 1))).normalized()
            u = lambda v: (round(-v.x, 4), round(v.z, 4), round(-v.y, 4))   # Blender -> Unity
            sockets[o.name] = dict(pos=u(p), fwd=u(fwd), up=u(up))
            print(f"  {o.name:22s} unity pos {u(p)} fwd {u(fwd)} up {u(up)}")
    return total, sockets


# ---- previews (BIC forge_b_lib, rendered BEFORE flush_exports) ---------------------------------------------------------
def human_figure(x=0.0, y=0.0, h=1.75):
    p = Part("human")
    PALETTE.setdefault("PREVIEW_Human", M((0.12, 0.22, 0.45), 0, 0.2))
    p.box((0.18, 0.14, 0.82), (-0.1, 0, 0.41), "PREVIEW_Human", bevel=0.02)
    p.box((0.18, 0.14, 0.82), (0.1, 0, 0.41), "PREVIEW_Human", bevel=0.02)
    p.box((0.46, 0.24, 0.6), (0, 0, 1.12), "PREVIEW_Human", bevel=0.04)
    p.box((0.1, 0.12, 0.55), (-0.3, 0, 1.15), "PREVIEW_Human", bevel=0.02)
    p.box((0.1, 0.12, 0.55), (0.3, 0, 1.15), "PREVIEW_Human", bevel=0.02)
    p.sphere((0, 0, 1.64), (0.1, 0.11, 0.11), "PREVIEW_Human")
    obj = p.to_object("PREVIEW_Human_box", (0, 0, 0.0))
    obj.location = (x, y, 0)
    return obj


def setup_render(res=(900, 900)):
    sc = bpy.context.scene
    try:
        sc.render.engine = "BLENDER_EEVEE"
    except TypeError:
        sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = "Standard"
    sc.render.image_settings.file_format = "PNG"
    world = bpy.data.worlds.new("w")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.48, 0.58, 0.62, 1)
    bg.inputs[1].default_value = 0.9
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3.4
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
    sc.collection.objects.link(sun)
    fill = bpy.data.objects.new("fill", bpy.data.lights.new("fill", "SUN"))
    fill.data.energy = 1.0
    fill.rotation_euler = (math.radians(70), 0, math.radians(150))
    sc.collection.objects.link(fill)
    fl = Part("floor")
    PALETTE.setdefault("PREVIEW_Floor", M((0.34, 0.35, 0.33), 0, 0.1))
    fl.box((300, 300, 0.1), (0, 0, -0.05), "PREVIEW_Floor")
    return fl.to_object("PREVIEW_floor", (0, 0, 0))


def render_view(path, target, dist, az_deg, el_deg, ortho_scale=None, lens=50, res=(900, 900)):
    """Camera looks at `target` from azimuth az (0 = from -Y front, 90 = from +X), elevation el."""
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = res
    cd = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cd)
    sc.collection.objects.link(cam)
    if ortho_scale:
        cd.type = "ORTHO"
        cd.ortho_scale = ortho_scale
    else:
        cd.lens = lens
    az, el = math.radians(az_deg), math.radians(el_deg)
    t = Vector(target)
    cam.location = t + Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el))) * dist
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    cd.clip_end = 500
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
    bpy.data.cameras.remove(cd)


def make_sheet(files, out, cols):
    import numpy as np
    imgs = []
    for f in files:
        im = bpy.data.images.load(f)
        w, h = im.size
        a = np.empty(w * h * 4, dtype=np.float32)
        im.pixels.foreach_get(a)
        imgs.append(a.reshape(h, w, 4))
    H, W = imgs[0].shape[:2]
    rows = (len(imgs) + cols - 1) // cols
    canvas = np.ones((H * rows, W * cols, 4), dtype=np.float32)
    for i, a in enumerate(imgs):
        r, c = i // cols, i % cols
        y0 = (rows - 1 - r) * H
        canvas[y0:y0 + H, c * W:(c + 1) * W] = a
    im = bpy.data.images.new("sheet", W * cols, H * rows, alpha=False)
    im.pixels.foreach_set(canvas.ravel())
    im.filepath_raw = out
    im.file_format = "PNG"
    im.save()


def preview(root, name, views=((35, 22), (145, 22), (250, 30), (0, 8)), human=True, dist=None):
    """Four EEVEE views beside a 1.75 m figure + a sheet: Captures/forge/<name>/sheet.png. Render before export."""
    out = os.path.join(CAPTURES, name)
    os.makedirs(out, exist_ok=True)
    floor = setup_render()
    lo, hi = world_bbox(all_descendants(root))
    size = (hi - lo).length
    hum = human_figure(lo.x - 0.6, (lo.y + hi.y) / 2) if human else None
    centre = (lo + hi) / 2
    files = []
    for i, (az, el) in enumerate(views):
        f = os.path.join(out, f"view_{i}.png")
        render_view(f, centre, dist or size * 1.9 + 0.8, az, el)
        files.append(f)
    make_sheet(files, os.path.join(out, "sheet.png"), 2)
    for o in (floor, hum):
        if o:
            bpy.data.objects.remove(o)
    return os.path.join(out, "sheet.png")


# ---- added 2026-12-02 (hero set): the standard tail of every forge script -----------------------------------------------
def forge_main(name, build, lift=0.0, **preview_kw):
    """build() -> root (finished: F.finish already called). Then: report, preview sheet, editable source, FBX + JSON.
    lift: raise the root this much only while the preview renders (a prop whose origin is not on the floor, such as a
    bracket hanging below the deck or a hull below the waterline, would otherwise sink under the preview floor)."""
    root = build()
    tris, sockets = report(root, name)
    root.location.z += lift
    bpy.context.view_layer.update()
    sheet = preview(root, name, **preview_kw)
    root.location.z -= lift
    bpy.context.view_layer.update()
    print("sheet", sheet)
    print("source", save_source(name))
    export_fbx(root, os.path.join(MODELS, name + ".fbx"))
    flush_exports()
    write_forge_json(name, tris, sockets)
    return tris, sockets


def disc_dial(p, centre, radius, face_mat="SLA_DialFace", red_low=True, normal=(0, -1, 0), depth=0.03):
    """A gauge: bezel ring + face disc facing `normal` (+ tick boxes and a red zone). No needle (the game draws it).
    Ticks run over a 270-degree arc; the red zone covers the low (red_low) or high end."""
    import math as _m
    c = Vector(centre)
    n = Vector(normal).normalized()
    p.cyl(c - n * depth, c, radius * 1.12, radius * 1.12, "SLA_SteelDark", seg=24, bevel=0.006)
    p.cyl(c - n * 0.004, c + n * 0.004, radius, radius, face_mat, seg=24)
    # in-plane axes: u (right), v (up) for a dial facing -Y
    up = Vector((0, 0, 1)) if abs(n.z) < 0.9 else Vector((0, 1, 0))
    u = up.cross(n).normalized()          # viewer's right (for n = -Y: +X)
    v = n.cross(u).normalized()           # viewer's up (for n = -Y: +Z)
    for k in range(9):
        a = _m.radians(225 - k * 270 / 8)
        d = u * _m.cos(a) + v * _m.sin(a)
        q0 = c + n * 0.006 + d * radius * 0.72
        q1 = c + n * 0.006 + d * radius * 0.9
        red = (k <= 1) if red_low else (k >= 7)
        p.bar(q0, q1, radius * 0.09, 0.006, "SLA_PaintRed" if red else "SLA_SteelDark", up=tuple(n))
