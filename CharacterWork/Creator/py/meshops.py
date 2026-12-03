"""(2026-11-20, CHAR-08) Mesh operations the Creator's Blender steps share (bmesh): welding a Tripo parts surface back into
one, closing the hairline cracks along its part borders, rig helpers."""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.kdtree import KDTree


def stitch(bm, tol):
    """T-junctions along the part borders: a border vertex of one part lies ON a border edge of its neighbour (the two
    parts were cut with different vertex counts along the seam). The weld cannot join them: the edge is split at the
    vertex and the two are welded. Without it ~300 hairline cracks stay along the seams. (from Cast/src/bustprep.py)"""
    total = 0
    for _ in range(4):
        bm.verts.ensure_lookup_table(); bm.edges.ensure_lookup_table()
        be = [e for e in bm.edges if e.is_boundary]
        bv = list({v for e in be for v in e.verts})
        if not bv: break
        kd = KDTree(len(bv))
        for i, v in enumerate(bv): kd.insert(v.co, i)
        kd.balance()
        splits = {}
        for e in be:
            a, b = e.verts[0].co, e.verts[1].co; ab = b - a; L2 = ab.length_squared
            if L2 < 1e-14: continue
            for (co, i, d) in kd.find_range((a + b) / 2, math.sqrt(L2) * 0.5 + tol):
                w = bv[i]
                if w in e.verts: continue
                t = (w.co - a).dot(ab) / L2
                if 0.01 < t < 0.99 and (a + ab * t - w.co).length < tol: splits.setdefault(e, []).append((t, w))
        if not splits: break
        n = 0
        for e, lst in splits.items():
            if not e.is_valid: continue
            lst = sorted(lst, key=lambda tw: tw[0]); ed = e; v0 = e.verts[0]
            for t, w in lst:
                far = ed.other_vert(v0); tot = far.co - v0.co
                if tot.length < 1e-12: break
                tt = (w.co - v0.co).dot(tot) / tot.length_squared
                if not 0.001 < tt < 0.999: continue
                ne, nv = bmesh.utils.edge_split(ed, v0, tt)
                nv.co = w.co.copy(); n += 1
                ed = next((x for x in nv.link_edges if x.other_vert(nv) is far), None)
                v0 = nv
                if ed is None: break
        bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if any(e.is_boundary for e in v.link_edges)], dist=tol * 0.25)
        total += n
    return total


def weld_objects(objs, name, weld=1e-5, stitch_tol=5e-4, label_layer=None, labels=None):
    """joins mesh objects into ONE welded surface (a new object `name`); `labels` = per object an int written to the int
    vertex attribute `label_layer` (the role each vertex came from; on a welded border the first wins)"""
    bm = bmesh.new(); lay = bm.verts.layers.int.new(label_layer) if label_layer else None
    for k, o in enumerate(objs):
        me = o.data; M = o.matrix_world; vs = []
        for v in me.vertices:
            nv = bm.verts.new(M @ v.co); vs.append(nv)
            if lay is not None: nv[lay] = labels[k]
        for p in me.polygons:
            try: bm.faces.new([vs[i] for i in p.vertices])
            except ValueError: pass
    n0 = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld)
    ns = stitch(bm, stitch_tol)
    bm.normal_update()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob, n0, len(me.vertices), ns


def join_objects(objs, name):
    """the pieces of one kind (a hat and its tassel, the whiskers) as one object (not welded)"""
    bm = bmesh.new()
    for o in objs:
        t = o.data.copy(); t.transform(o.matrix_world); bm.from_mesh(t); bpy.data.meshes.remove(t)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob


def bridge_source_neck(mesh, z_range):
    """Bridge the two open source loops near the neck in the export's frame."""
    bm = bmesh.new(); bm.from_mesh(mesh)
    lo, hi = map(float, z_range)
    boundary = {e for e in bm.edges if e.is_boundary}
    rings = []
    while boundary:
        pending = [min(boundary, key=lambda edge: edge.index)]
        boundary.remove(pending[0])
        ring = []
        while pending:
            edge = pending.pop(); ring.append(edge)
            adjoining = {other for v in edge.verts for other in v.link_edges if other in boundary}
            boundary.difference_update(adjoining)
            pending.extend(sorted(adjoining, key=lambda other: other.index))
        verts = {v for edge in ring for v in edge.verts}
        if len(ring) == len(verts) and len(verts) > 10 and all(lo < v.co.z < hi for v in verts):
            rings.append(ring)
    assert len(rings) == 2, f"Expected two source neck loops between {lo:g} and {hi:g}, found {len(rings)}."
    edges = rings[0] + rings[1]
    faces = bmesh.ops.bridge_loops(bm, edges=edges, use_pairs=True)["faces"]
    assert faces and all(edge.is_manifold for edge in edges), "The source neck loops could not be joined."
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    bm.to_mesh(mesh); bm.free(); mesh.update()
    return len(rings[0]), len(rings[1]), len(faces)


def make_rig(name, bones):
    """an armature from [(name, parent or None, head (x,y,z), tail (x,y,z))]"""
    arm_d = bpy.data.armatures.new(name); arm = bpy.data.objects.new(name, arm_d); bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
    eb = {}
    for n, p, h, t in bones:
        b = arm_d.edit_bones.new(n); b.head = Vector(h); b.tail = Vector(t)
        if (b.tail - b.head).length < 1e-5: b.tail = b.head + Vector((0, 0, 0.02))
        if p: b.parent = eb[p]
        eb[n] = b
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def mesh_verts(o):
    V = np.empty(len(o.data.vertices) * 3); o.data.vertices.foreach_get("co", V); V = V.reshape(-1, 3)
    M = np.array(o.matrix_world); return V @ M[:3, :3].T + M[:3, 3]


def face_source_parts(objects, profile):
    """Take a face-rig sample from a full-body export in source coordinates."""
    config = profile.get("face_source")
    if not config:
        return objects
    allowed = set(config["parts"])
    selected = [o for o in objects if o.name.rsplit("_", 1)[-1].isdigit() and int(o.name.rsplit("_", 1)[-1]) in allowed]
    skin = next(o for o in selected if o.name.rsplit("_", 1)[-1] == str(config["skin"]))
    for o in objects:
        if o not in selected:
            bpy.data.objects.remove(o, do_unlink=True)
    # (SLA 2026-12-03) `cut_all`: the height cut on every selected part, not only the skin (the founder's right eye's low cap
    # is a loose piece of the shorts, part 28: the cut leaves only the cap); a part left empty is dropped
    for o in ([o for o in selected] if config.get("cut_all") else [skin]):
        bm = bmesh.new()
        bm.from_mesh(o.data)
        below = [v for v in bm.verts if (o.matrix_world @ v.co).z < config["min_z"]]
        bmesh.ops.delete(bm, geom=below, context="VERTS")
        bm.to_mesh(o.data)
        bm.free()
    for o in [o for o in selected if len(o.data.vertices) == 0]:
        selected.remove(o); bpy.data.objects.remove(o, do_unlink=True)
    return selected


def split_parts(obs, NUM, split):
    """(2026-11-22, round 11; the owner's boy rabbit: Tripo gave his LEFT EYEBALL and his TONGUE as one part) profile
    `split`: [part numbers] - each cut into its separate pieces (loose parts): the biggest keeps the number, the others get
    new ones after the file's last (in size order). Opt-in: no other head changes. Used by IMPORT and PARTS alike (both read
    the source file again). `NUM` (object name -> part number) is updated in place; returns the objects in number order."""
    import bpy
    obs = list(obs)
    for n_ in split or []:
        o_ = next((o for o in obs if NUM[o.name] == int(n_)), None)
        if o_ is None: print("CREATOR split: no part %s" % n_); continue
        for o in bpy.context.view_layer.objects: o.select_set(False)
        bpy.context.view_layer.objects.active = o_; o_.select_set(True)
        before = set(bpy.data.objects)
        bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.separate(type="LOOSE"); bpy.ops.object.mode_set(mode="OBJECT")
        pieces = sorted([o_] + [o for o in bpy.data.objects if o not in before and o.type == "MESH"], key=lambda o: -len(o.data.vertices))
        nxt = max(NUM.values()) + 1
        for k_, o in enumerate(pieces):
            if k_ == 0: NUM[o.name] = int(n_)
            else: NUM[o.name] = nxt; nxt += 1
            if o not in obs: obs.append(o)
        print("CREATOR split: part %s into %d pieces: %s" % (n_, len(pieces), [(NUM[o.name], len(o.data.vertices)) for o in pieces]))
    return sorted(obs, key=lambda o: NUM[o.name])
