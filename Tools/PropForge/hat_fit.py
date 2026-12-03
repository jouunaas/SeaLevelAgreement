"""Hats for the founder: a crown fitted to the real head (ArtSource/Blender/Founder.blend, made by
Tools/CharacterForge/forge_founder.py), built in HAT SPACE: origin = the rig's Hat bone head, Blender axes (front -Y).
The game seats a hat on the Hat socket at the wardrobe entry's pos/euler/scale (Resources/SLA/Characters/wardrobe.json);
pos 0 / euler 0 / scale 1 = exactly as forged here. Run inside headless Blender only (sla_forge's rules).

    Head()            the founder's skin as a BVH in hat space (+ eye, iris and headset points for clearance checks)
    Head.dome(...)    surface points on meridians from a tilted cut line up to the crown, smoothed, never inside the skin
    shell_rows(...)   offset rows along the dome's own normals (ribs, steps)
    strip(...)        quads between consecutive rows, wound so the outside faces out
    Head.review/icon  renders on the founder's head: Captures/forge/<name>/sheet.png and Resources/.../Icons/<id>.png
    Head.remove()     drop the founder before save_source/export (neither may carry it)

How the fit works: rays from a point inside the dome (CENTRE) hit the skin from outside; each meridian starts where the
skin crosses the hat's cut line (a plane tilted front-high, back-low, so a brim or cuff clears the eyes and the ear cups)
and runs to the crown. The skin's bumps are smoothed out of the grid, then any point the smoothing pulled inside the skin
goes back out to it, and the shell is offset along the grid's own normals.
"""
import math
import os

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import sla_forge as F

FOUNDER = os.path.join(F.SOURCES, "Founder.blend")
ICONS = os.path.join(F.ROOT, "Assets", "SLA", "Resources", "SLA", "Characters", "Icons")
CENTRE = Vector((0.0, 0.05, -0.20))      # inside the dome (founder space ~ (0, 0.02, 1.64))
TOP = math.radians(89.0)


def smoothstep(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


class Head:
    def __init__(self):
        with bpy.data.libraries.load(FOUNDER, link=False) as (src, dst):
            dst.objects = [n for n in src.objects if n in ("FounderBody", "Founder")]
        objs = [o for o in dst.objects if o]
        self.body = next(o for o in objs if o.type == "MESH")
        self.arm = next(o for o in objs if o.type == "ARMATURE")
        self.hat = self.arm.matrix_world @ self.arm.data.bones["Hat"].head_local
        me, mw = self.body.data, self.body.matrix_world
        mats = [m.name if m else "" for m in me.materials]
        self.pts = [mw @ v.co - self.hat for v in me.vertices]
        skin = [list(p.vertices) for p in me.polygons if mats[p.material_index] == "FND_Skin"]
        self.bvh = BVHTree.FromPolygons(self.pts, skin)
        self.by_mat = {}
        for p in me.polygons:
            self.by_mat.setdefault(mats[p.material_index], set()).update(p.vertices)
        cups = [self.pts[i] for i in self.by_mat.get("FND_Headset", ()) if abs(self.pts[i].x) > 0.22]
        eyes = [self.pts[i] for n in ("FND_EyeWhite", "FND_Iris") for i in self.by_mat.get(n, ())]
        # (2026-12-03) the brows, at rest and raised as far as a face takes them (browInnerUp + browOuterUp at 0.8:
        # 20 degrees up about the eye): a hat's hem must clear them, or the brows vanish under it
        self.brows = []
        kb = me.shape_keys.key_blocks if me.shape_keys else None
        for i in self.by_mat.get("FND_Brow", ()):
            self.brows.append(self.pts[i])
            if kb is None:
                continue
            for sd in ("Left", "Right"):
                a, b = kb.get("browInnerUp" + sd), kb.get("browOuterUp" + sd)
                if a is None or b is None:
                    continue
                base = me.vertices[i].co
                d = (a.data[i].co - base) * 0.8 + (b.data[i].co - base) * 0.8
                if d.length > 1e-6:
                    self.brows.append(mw @ (base + d) - self.hat)
        print("HEAD hat bone at founder (%.4f, %.4f, %.4f); ear cups top z %.3f (hat space); eyes top z %.3f, front y %.3f"
              % (self.hat.x, self.hat.y, self.hat.z, max(p.z for p in cups), max(p.z for p in eyes), min(p.y for p in eyes)))
        self.shown = False

    # ---- the dome
    def surface(self, phi, lam):
        d = Vector((math.cos(lam) * math.cos(phi), math.cos(lam) * math.sin(phi), math.sin(lam)))
        hit, _n, _i, _d = self.bvh.ray_cast(CENTRE + d * 1.2, -d, 1.5)
        return hit

    def outward(self, p):
        """p, or the skin along the same ray from CENTRE if p lies inside it."""
        d = (p - CENTRE).normalized()
        hit, _n, _i, _d = self.bvh.ray_cast(CENTRE + d * 1.2, -d, 1.5)
        if hit is not None and (hit - CENTRE).length > (p - CENTRE).length:
            return hit
        return p

    def cut_lat(self, phi, zcut):
        lo, hi = math.radians(-60), TOP
        for _ in range(40):
            mid = (lo + hi) / 2
            p = self.surface(phi, mid)
            if p is None or p.z < zcut(p):
                lo = mid
            else:
                hi = mid
        return hi

    def meridian(self, phi, lat0, n=64):
        """Dense samples from the cut to the crown and their arc lengths (metres from the cut)."""
        pts = [self.surface(phi, lat0 + (TOP - lat0) * i / n) for i in range(n + 1)]
        s = [0.0]
        for a, b in zip(pts[:-1], pts[1:]):
            s.append(s[-1] + (b - a).length)
        return pts, s

    def dome(self, seg, rows_s, rows_t, zcut, smooth=3):
        """Rows of surface points: first at fixed distances `rows_s` (metres up from the cut: a cuff, a sweatband), then at
        fractions `rows_t` of what is left up to the crown. Returns (grid[row][k], pole, latitude fraction per row)."""
        mer = []
        for k in range(seg):
            phi = 2 * math.pi * k / seg
            mer.append(self.meridian(phi, self.cut_lat(phi, zcut)))
        smax = max(rows_s) if rows_s else 0.0

        def at(k, dist):
            pts, s = mer[k]
            for i in range(1, len(s)):
                if s[i] >= dist:
                    u = (dist - s[i - 1]) / max(s[i] - s[i - 1], 1e-9)
                    return pts[i - 1].lerp(pts[i], u)
            return pts[-1]

        grid, frac = [], []
        for d in rows_s:
            grid.append([at(k, d) for k in range(seg)])
            frac.append(0.0)
        for t in rows_t:
            grid.append([at(k, smax + (mer[k][1][-1] - smax) * t) for k in range(seg)])
            frac.append(t)
        pole = self.surface(0.0, math.radians(90))
        fixed = len(rows_s)
        for _ in range(smooth):                                   # the skin's lumps out, the hem stays on the cut
            new = [r[:] for r in grid]
            for r in range(1, len(grid)):
                for k in range(seg):
                    up = grid[r + 1][k] if r + 1 < len(grid) else pole
                    nb = (grid[r - 1][k] + up + grid[r][(k - 1) % seg] + grid[r][(k + 1) % seg]) / 4
                    w = 0.15 if r < fixed else 0.45
                    new[r][k] = self.outward(grid[r][k].lerp(nb, w))
            grid = new
        return grid, pole, frac

    # ---- renders on the head (before remove())
    def show(self, band=False):
        sc = bpy.context.scene
        if not self.shown:
            for o in (self.arm, self.body):
                sc.collection.objects.link(o)
            self.arm.location = self.arm.location - self.hat       # hat space
            self.shown = True
        pb = self.arm.pose.bones.get("Headband")
        if pb:
            pb.scale = (1, 1, 1) if band else (0.001, 0.001, 0.001)   # as the game does under a hat (hideHeadband)
        bpy.context.view_layer.update()

    def review(self, name, band=False):
        """Four views of the hat on the head: Captures/forge/<name>/sheet.png."""
        out = os.path.join(F.CAPTURES, name)
        os.makedirs(out, exist_ok=True)
        floor = F.setup_render((700, 700))
        bpy.data.objects.remove(floor)                            # hat space: the floor would cut the head
        self.show(band)
        files = []
        for i, (az, el, dist) in enumerate(((22, 10, 1.25), (90, 4, 1.25), (200, 18, 1.3), (0, -12, 1.0))):
            f = os.path.join(out, "view_%d.png" % i)
            F.render_view(f, Vector((0, 0.04, -0.2)), dist, az, el, lens=60, res=(700, 700))
            files.append(f)
        F.make_sheet(files, os.path.join(out, "sheet.png"), 2)
        print("sheet", os.path.join(out, "sheet.png"))

    def icon(self, hat_id, band=False):
        """The wardrobe icon: the head and hat, three-quarter, transparent, 256 px."""
        sc = bpy.context.scene
        if not sc.world:
            bpy.data.objects.remove(F.setup_render((256, 256)))
        self.show(band)
        sc.render.film_transparent = True
        os.makedirs(ICONS, exist_ok=True)
        path = os.path.join(ICONS, hat_id + ".png")
        F.render_view(path, Vector((0, 0.02, -0.16)), 1.05, 28, 14, lens=60, res=(256, 256))
        sc.render.film_transparent = False
        print("icon", path)

    def clearance(self, root):
        """Nearest distance from the hat's surfaces to the eyes and the ear cups (a hat must not cut into either)."""
        verts, polys = [], []
        for o in F.all_descendants(root):
            if o.type != "MESH":
                continue
            mw = o.matrix_world
            base = len(verts)
            verts += [mw @ v.co for v in o.data.vertices]
            polys += [[base + i for i in p.vertices] for p in o.data.polygons]
        bvh = BVHTree.FromPolygons(verts, polys)
        for label, names, sel in (("eyes", ("FND_EyeWhite", "FND_Iris"), lambda p: True),
                                  ("ear cups", ("FND_Headset",), lambda p: abs(p.x) > 0.22)):
            ds = [bvh.find_nearest(self.pts[i])[3] for n in names for i in self.by_mat.get(n, ()) if sel(self.pts[i])]
            ds = [d for d in ds if d is not None]
            print("CLEAR %-8s nearest %.4f m %s" % (label, min(ds), "OK" if min(ds) > 0.003 else "TOUCHES"))
        if self.brows:
            ds = [d for d in (bvh.find_nearest(p)[3] for p in self.brows) if d is not None]
            print("CLEAR %-8s nearest %.4f m %s" % ("brows", min(ds), "OK" if min(ds) > 0.003 else "TOUCHES"))

    def remove(self):
        meshes, arms = [self.body.data], [self.arm.data]
        bpy.data.objects.remove(self.body)
        bpy.data.objects.remove(self.arm)
        for m in meshes:
            bpy.data.meshes.remove(m)
        for a in arms:
            bpy.data.armatures.remove(a)
        bpy.data.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)


def normals(grid, pole):
    rows, seg = len(grid), len(grid[0])
    out = []
    for r in range(rows):
        row = []
        for k in range(seg):
            a = grid[r][(k + 1) % seg] - grid[r][(k - 1) % seg]
            up = grid[r + 1][k] if r + 1 < rows else pole
            dn = grid[r - 1][k] if r > 0 else grid[r][k]
            n = a.cross(up - dn).normalized()
            if n.dot(grid[r][k] - CENTRE) < 0:
                n = -n
            row.append(n)
        out.append(row)
    return out


def strip(part, rows, m, pole=None, close_ring=True):
    """Quads between consecutive rows of points ([row][k], k counter-clockwise seen from above). A strip that runs
    upward faces out of the dome, one that runs downward faces into it; `pole` closes the last row with a fan."""
    before = part._snap()
    bm = part.bm
    vs = [[bm.verts.new(p) for p in row] for row in rows]
    seg = len(rows[0])
    for a, b in zip(vs[:-1], vs[1:]):
        for k in range(seg if close_ring else seg - 1):
            k2 = (k + 1) % seg
            bm.faces.new([a[k], a[k2], b[k2], b[k]])
    if pole is not None:
        pv = bm.verts.new(pole)
        last = vs[-1]
        for k in range(seg):
            bm.faces.new([last[k], last[(k + 1) % seg], pv])
    part._tag(before, m)
    return vs
