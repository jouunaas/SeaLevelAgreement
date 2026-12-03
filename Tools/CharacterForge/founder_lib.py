"""Helpers for the founder build (headless Blender 5.1 only). See forge_founder.py.

Adapted 2026-12-03 from MokkiWeekend CharacterWork/Creator/py/head_rig.py (geodesic distance over mesh edges `geo`,
the (1-x^2)^2 falloff, the jaw share d_up/(d_up+d_lo) through a smoothstep) and body_rig.py (bone-heat skinning with
`parent_set(type="ARMATURE_AUTO")`, then every unweighted vertex to its nearest joint). Read from the donor by path;
the donor is untouched.
"""
import heapq
import math

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree


# ---- geometry ----------------------------------------------------------------------------------------------------------
def components(me):
    """Connected components of a mesh: list of vertex-index lists."""
    adj = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        adj[a].append(b)
        adj[b].append(a)
    seen = [False] * len(me.vertices)
    comps = []
    for s in range(len(me.vertices)):
        if seen[s]:
            continue
        stack, comp = [s], []
        seen[s] = True
        while stack:
            v = stack.pop()
            comp.append(v)
            for w in adj[v]:
                if not seen[w]:
                    seen[w] = True
                    stack.append(w)
        comps.append(comp)
    return comps


def boundary_loops(me):
    """Ordered boundary loops (vertex indices) of a mesh."""
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.edges.ensure_lookup_table()
    edges = [e for e in bm.edges if e.is_boundary]
    nb = {}
    for e in edges:
        a, b = e.verts[0].index, e.verts[1].index
        nb.setdefault(a, []).append(b)
        nb.setdefault(b, []).append(a)
    bm.free()
    loops, used = [], set()
    for s in nb:
        if s in used:
            continue
        loop, prev, cur = [s], None, s
        used.add(s)
        while True:
            nxt = [w for w in nb[cur] if w != prev and w not in used]
            if not nxt:
                break
            prev, cur = cur, nxt[0]
            loop.append(cur)
            used.add(cur)
        loops.append(loop)
    return loops


def fit_sphere(P):
    """Least-squares sphere through points (N,3) -> centre, radius."""
    P = np.asarray(P, dtype=float)
    A = np.c_[2 * P, np.ones(len(P))]
    b = (P ** 2).sum(1)
    x, *_ = np.linalg.lstsq(A, b, rcond=None)
    c = x[:3]
    r = math.sqrt(max(x[3] + c.dot(c), 1e-12))
    return Vector(c), r


def edge_graph(me, coords=None):
    co = coords if coords is not None else [v.co for v in me.vertices]
    adj = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        d = (Vector(co[a]) - Vector(co[b])).length
        adj[a].append((b, d))
        adj[b].append((a, d))
    return adj


def geo(adj, seeds, limit=1e9):
    """Dijkstra over mesh edges from seed vertices (MokkiWeekend head_rig.geo): distance per vertex (inf = unreached)."""
    dist = [math.inf] * len(adj)
    h = []
    for s in seeds:
        dist[s] = 0.0
        h.append((0.0, s))
    heapq.heapify(h)
    while h:
        d, v = heapq.heappop(h)
        if d > dist[v] or d > limit:
            continue
        for w, l in adj[v]:
            nd = d + l
            if nd < dist[w]:
                dist[w] = nd
                heapq.heappush(h, (nd, w))
    return dist


def falloff(d, R):
    """MokkiWeekend head_rig.falloff: (1-x^2)^2 inside R, 0 outside."""
    if d >= R:
        return 0.0
    x = d / R
    return (1 - x * x) ** 2


def smoothstep(x):
    x = min(1.0, max(0.0, x))
    return x * x * (3 - 2 * x)


# ---- objects -----------------------------------------------------------------------------------------------------------
def mesh_object(name, verts, faces, mats=None, face_mats=None, coll=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], [tuple(f) for f in faces])
    me.update()
    o = bpy.data.objects.new(name, me)
    (coll or bpy.context.scene.collection).objects.link(o)
    if mats:
        for m in mats:
            me.materials.append(m)
        if face_mats is not None:
            me.polygons.foreach_set("material_index", face_mats)
    return o


def split_components(o, groups):
    """Split object `o` by connected components: groups = {name: predicate(centroid Vector) -> bool}, evaluated in
    order; the remainder stays in `o`. Returns {name: object or None}."""
    me = o.data
    comps = components(me)
    out = {}
    for name, pred in groups.items():
        pick = [c for c in comps if pred(sum((me.vertices[i].co for i in c), Vector()) / len(c))]
        if not pick:
            out[name] = None
            continue
        keep = set(i for c in pick for i in c)
        comps = [c for c in comps if c[0] not in keep]
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.verts.ensure_lookup_table()
        dup = o.copy()
        dup.data = me.copy()
        dup.name = name
        o.users_collection[0].objects.link(dup)
        bm2 = bmesh.new()
        bm2.from_mesh(dup.data)
        bm2.verts.ensure_lookup_table()
        bmesh.ops.delete(bm2, geom=[v for v in bm2.verts if v.index not in keep], context="VERTS")
        bm2.to_mesh(dup.data)
        bm2.free()
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index in keep], context="VERTS")
        bm.to_mesh(me)
        bm.free()
        me = o.data
        out[name] = dup
    return out


def set_material(o, mat):
    o.data.materials.clear()
    o.data.materials.append(mat)
    for p in o.data.polygons:
        p.material_index = 0


def join(objs, name):
    objs = [o for o in objs if o]
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o.data.name = name
    return o


def nearest_tree(points):
    t = KDTree(len(points))
    for i, p in enumerate(points):
        t.insert(Vector(p), i)
    t.balance()
    return t


def seg_dist(p, a, b):
    ab = b - a
    t = 0.0 if ab.length_squared < 1e-12 else max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (p - (a + ab * t)).length, t


def mat_srgb(name, rgb, rough=0.6, metallic=0.0, emit=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    lin = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in rgb]
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = lin + [1.0]
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metallic
    if emit:
        b.inputs["Emission Color"].default_value = lin + [1.0]
        b.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = lin + [1.0]
    return m
