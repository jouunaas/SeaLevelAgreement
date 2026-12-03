"""The owner's SHAPE layer (2026-11-16, the Cast Workshop's SHAPE tab; agents/briefs/CHAR-02-workshop-shape-anim-face.md):
sculpt offsets made by hand in the Workshop, laid over the GENERATED mesh at every export, so they survive a rebuild.

    <Name>/tune/shape.json           written by the Workshop (Assets/Sauna/Demo3D/SaunaDemo.WorkshopShape.cs)
    <Name>/tune/shape.index.json     written here: which vertex each saved point landed on, and the part's vertex count
    <Name>/tune/shape_orphans.json   written here: saved offsets that no vertex could take (never dropped silently; the
                                     Workshop warns while the file exists)
    build/unity/<Id>_shape.json      written here, installed into Resources/Cast: the offsets THESE meshes carry (the
                                     Workshop takes them off again, so paint, weights and shape stay keyed to the
                                     generated surface)

shape.json: {"version": 1, "character", "built", "saved", "player",
             "layers": [{"name": "base" | "face:<face>", "parts": [{"name": "Skin", "n": 812,
                         "p": [x, y, z, ...]   the point's GENERATED rest position (armature space, metres),
                         "nrm": [...]          its generated normal, "j": [...] its Jaw weight (the two rims of a closed
                                               mouth lie on one position: the jaw weight tells them apart),
                         "d": [dx, dy, dz, ...] the offset}]}],
             "mask": [{"name", "n", "p", "m"}]   the Workshop's painted protect mask (not used here)}

How a saved point finds its vertex (the export log says which way each one went):
  1. ON ITS OWN VERTEX: a vertex within 0.1 mm of the saved position (the same mesh as when it was saved; of two vertices
     there, the one whose Jaw weight is nearer); or, when the part kept the vertex count it had at the last export, the
     vertex recorded for it then (shape.index.json), if it is within 1 cm.
  2. MATCHED BY POSITION: the mesh changed there: a vertex takes the distance-weighted offsets of the saved points within
     2.5 x their spacing whose normals agree with its own (dot > 0.3), fading out at the rim of the saved cloud.
  3. DROPPED: a saved offset that no vertex took: written to tune/shape_orphans.json.
An offset goes into the base mesh AND into every shape key of the mesh (the deltas of the face shapes and correctives stay
what they were, on top of the new base). Applied in c7_export right after the head-freeze check and after the weights layer
was matched, before anything is sampled; the UVs and every map stay as generated (the paint rides on the same texels).
On a changed mesh the export rewrites shape.json as the layer now lies on it (the old file goes to tune/history).
"""
import datetime
import hashlib
import json
import shutil

import numpy as np

EXACT = 1e-4          # a saved point "is" a vertex within this (m)
INDEX_REACH = 0.01    # a recorded vertex index is trusted when the vertex is within this of the saved position (m)


def path(root):
    return root / "tune" / "shape.json"


def index_path(root):
    return root / "tune" / "shape.index.json"


def orphans_path(root):
    return root / "tune" / "shape_orphans.json"


def file_hash(root):
    """sha1 of tune/shape.json ("" = there is none): the library records which file its meshes carry ("shapeLayer")."""
    p = path(root)
    return hashlib.sha1(p.read_bytes()).hexdigest() if p.exists() else ""


def _vertex_data(o):
    me = o.data; n = len(me.vertices)
    co = np.empty(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(n, 3)
    nr = np.empty(n * 3); me.vertices.foreach_get("normal", nr); nr = nr.reshape(n, 3)
    jaw = np.zeros(n)
    g = o.vertex_groups.get("Jaw")
    if g is not None:
        gi = g.index
        for v in me.vertices:
            for e in v.groups:
                if e.group == gi: jaw[v.index] = e.weight
    return co, nr, jaw


def _kd(P):
    from mathutils import kdtree
    kd = kdtree.KDTree(len(P))
    for i, p in enumerate(P): kd.insert(p, i)
    kd.balance()
    return kd


def _spacing(kd, P):
    sp = []
    for i in range(0, len(P), max(1, len(P) // 400)):
        f = kd.find_n(P[i], 2)
        if len(f) > 1: sp.append(f[1][2])
    return float(np.median(sp)) if sp else 0.002


def _r(a, k=7):
    return [round(float(x), k) for x in np.asarray(a).ravel()]


def lay(o, part, idx_part, log, exact=EXACT):
    """One saved part onto mesh object `o`: returns (offsets (nv, 3), per-vertex `have`, stats, orphans, index entry).
    Does not modify the mesh."""
    n = int(part["n"])
    P = np.asarray(part["p"], float).reshape(n, 3)
    N = np.asarray(part.get("nrm", [0.0] * (3 * n)), float).reshape(n, 3)
    J = np.asarray(part.get("j", [0.0] * n), float)
    Dd = np.asarray(part["d"], float).reshape(n, 3)
    co, nr, jaw = _vertex_data(o)
    nv = len(co)
    off = np.zeros((nv, 3)); have = np.zeros(nv, bool)
    landed = np.zeros(n, bool); vert_of = np.full(n, -1, int)
    kd = _kd(P)
    # 1a. the same position (and of two there, the nearer jaw weight)
    for v in range(nv):
        c = kd.find_range(co[v], exact)
        if not c: continue
        i = min(c, key=lambda e: (abs(J[e[1]] - jaw[v]), e[2]))[1]
        off[v] = Dd[i]; have[v] = True; landed[i] = True
        if vert_of[i] < 0: vert_of[i] = v
    by_pos = int(landed.sum()); by_index = 0
    # 1b. the vertex recorded at the last export, when the part still has the vertex count it had
    if not landed.all() and idx_part and idx_part.get("nv") == nv and len(idx_part.get("i", [])) == n:
        for i, j in enumerate(idx_part["i"]):
            if landed[i] or j is None or j < 0 or j >= nv or have[j]: continue
            if np.linalg.norm(co[j] - P[i]) < INDEX_REACH:
                off[j] = Dd[i]; have[j] = True; landed[i] = True; vert_of[i] = j; by_index += 1
    # 2. the mesh changed: by position and normal. Changed = a saved point found no vertex, OR the part's vertex count is not
    #    the one recorded at the last export (a subdivided mesh keeps its old vertices, so every saved point lands, but the
    #    new vertices between them must take the offsets round them or the edit shows a crease)
    used = np.zeros(n, bool); n_near = 0; carried_max = 0.0; carried_big = 0
    topo = bool(idx_part) and idx_part.get("nv") is not None and int(idx_part["nv"]) != nv
    changed = (not landed.all()) or topo
    # (2026-11-19, CHAR-06 round 6) the mouth builder's own vertices (its rings and the inside: `m_spoke` >= 0) never take
    # offsets by position: they are a mouth made anew (RabbitV2 closed at rest: 844 offsets sculpted on her old open lips
    # landed on the new lips by nearness). Offsets saved ON them later land on their own vertex (1a) as usual; the old ones
    # go to the orphans file.
    builder = np.zeros(nv, bool); bw = np.ones(nv)
    at_ = o.data.attributes.get("m_spoke") if hasattr(o, "data") else None
    if at_ is not None and len(at_.data) == nv:
        sp_ = np.empty(nv, np.float32); at_.data.foreach_get("value", sp_); builder = sp_ >= -0.5
        # ... except its outer face rings, which lie on the sculpt's own surface round the mouth: they take the offsets there,
        # fading to nothing before the lips (with none at all, the seam's own vertices kept his ~3 mm offsets beside new
        # vertices with 0: a step round her mouth in the game)
        ar_ = o.data.attributes.get("m_ring"); al_ = o.data.attributes.get("m_lip")
        if ar_ is not None and len(ar_.data) == nv:
            rg_ = np.empty(nv, np.float32); ar_.data.foreach_get("value", rg_)
            ml_ = np.zeros(nv, np.float32)
            if al_ is not None and len(al_.data) == nv: al_.data.foreach_get("value", ml_)
            pr_ = builder & (rg_ >= -0.5)
            if pr_.any():
                K_ = float(rg_[pr_].max()) + 1.0; KL_ = float(rg_[pr_ & (ml_ > 0.5)].max()) if (pr_ & (ml_ > 0.5)).any() else 4.0
                f_ = np.clip((rg_ - (KL_ + 2.0)) / max(K_ - (KL_ + 2.0), 1.0), 0.0, 1.0)
                bw = np.where(builder, np.where(pr_, f_ * f_ * (3 - 2 * f_), 0.0), 1.0)
    if changed:
        reach = 2.5 * _spacing(kd, P)
        for v in range(nv):
            if have[v] or bw[v] <= 0.0: continue
            near = kd.find_range(co[v], reach)
            if not near: continue
            ws = [(i, (1 - d / reach) ** 2) for _c, i, d in near if float(np.dot(nr[v], N[i])) > 0.3 or not N[i].any()]
            s = sum(w for _i, w in ws)
            if s < 1e-9: continue
            d0 = min(d for _c, _i, d in near)
            rim = min(1.0, (1 - d0 / reach) * 2.0)
            vec = sum(Dd[i] * w for i, w in ws) / s * rim * float(bw[v])
            if np.linalg.norm(vec) < 1e-7: continue
            off[v] = vec; have[v] = True; n_near += 1
            m_ = float(np.linalg.norm(vec)); carried_max = max(carried_max, m_); carried_big += m_ > 1e-4
            for i, _w in ws: used[i] = True
    mag = np.linalg.norm(Dd, axis=1)
    matched = int((used & ~landed & (mag > 1e-7)).sum())
    drop = np.where(~landed & ~used & (mag > 1e-7))[0]
    orphans = [dict(part=part["name"], p=_r(P[i]), nrm=_r(N[i], 5), j=round(float(J[i]), 4), d=_r(Dd[i])) for i in drop]
    moved = np.linalg.norm(off, axis=1) > 1e-7
    st = dict(saved=n, own=int(landed.sum()), own_by_index=by_index, matched=matched, dropped=len(drop), moved=int(moved.sum()),
              carried_vertices=n_near, carried_max_mm=carried_max * 1000, carried_over_01mm=int(carried_big),
              largest_mm=float(np.linalg.norm(off, axis=1).max() * 1000) if nv else 0.0, changed=changed)
    return off, have, st, orphans, dict(nv=nv, i=[int(x) for x in vert_of]), (co, nr, jaw)


def _key_deltas(me, nv):
    """Every shape key's delta from the key it is relative to, (keys, nv, 3)."""
    if not me.shape_keys: return []
    kbs = me.shape_keys.key_blocks; cos = {}
    for kb in kbs:
        k = np.empty(nv * 3); kb.data.foreach_get("co", k); cos[kb.name] = k.reshape(nv, 3)
    return [(kb.name, cos[kb.name] - cos[kb.relative_key.name]) for kb in kbs if kb.relative_key.name != kb.name]


def write_offsets(o, off):
    """`off` (nv, 3) into the mesh's base AND every shape key (the keys' deltas stay what they were). Returns (vertices
    moved, keys, the largest change of any key's delta in mm: the check that deltas stay deltas)."""
    me = o.data; nv = len(me.vertices)
    vs = np.where(np.linalg.norm(off, axis=1) > 1e-9)[0]
    if not len(vs): return 0, 0, 0.0
    before = _key_deltas(me, nv)
    co = np.empty(nv * 3); me.vertices.foreach_get("co", co); co = co.reshape(nv, 3); co[vs] += off[vs]
    me.vertices.foreach_set("co", co.ravel())
    if me.shape_keys:
        for kb in me.shape_keys.key_blocks:
            k = np.empty(nv * 3); kb.data.foreach_get("co", k); k = k.reshape(nv, 3); k[vs] += off[vs]
            kb.data.foreach_set("co", k.ravel())
    me.update()
    after = dict(_key_deltas(me, nv))
    worst = max((float(np.abs(after[n] - d).max()) for n, d in before if n in after), default=0.0)
    return len(vs), len(before), worst * 1000.0


def apply(meshes, root, log=print, rewrite=False):
    """Lay <root>/tune/shape.json's base layer over `meshes` (Blender mesh objects, generated). Returns a dict: hash (the
    file's sha1, "" = no file), installed (the sidecar for Resources/Cast: what these meshes carry), stats per part,
    faces (the "face:<name>" layers matched the same way, NOT applied: c7 turns them into shape keys)."""
    p = path(root)
    out = dict(hash="", installed=dict(version=1, layer="", parts=[]), stats={}, faces={}, orphans=0)
    if not p.exists():
        if orphans_path(root).exists(): log("shape layer: no tune/shape.json, but an orphans file from an earlier export is there (kept)")
        return out
    D = json.loads(p.read_text(encoding="utf-8"))
    out["hash"] = file_hash(root); out["installed"]["layer"] = out["hash"]
    idx = json.loads(index_path(root).read_text(encoding="utf-8")) if index_path(root).exists() else {}
    byname = {m.name: m for m in meshes}
    orphans = []; changed_any = False
    index_saved = dict(version=1, file=out["hash"], parts={}, faces={})     # the saved points' vertices (file kept as it is)
    index_rebased = dict(version=1, file="", parts={}, faces={})            # ... for the file rewritten for this mesh
    rebased = {}; base_writes = []
    # every layer is matched on the GENERATED mesh first; the base offsets are written into the mesh after that
    for L in D.get("layers", []):
        lname = L.get("name", "base")
        for part in L.get("parts", []):
            o = byname.get(part["name"])
            n = int(part.get("n", 0))
            if n == 0: continue
            if o is None:
                log("shape layer: %s: no mesh '%s' here: its %d points go to the orphans file" % (lname, part["name"], n))
                orphans += [dict(layer=lname, part=part["name"], p=part["p"][i * 3:i * 3 + 3], d=part["d"][i * 3:i * 3 + 3]) for i in range(n)]
                continue
            ip = (idx.get("parts", {}) if lname == "base" else idx.get("faces", {}).get(lname, {})).get(part["name"])
            off, have, st, orph, ient, (co, nr, jaw) = lay(o, part, ip, log)
            for e in orph: e["layer"] = lname
            orphans += orph
            vs = np.where(np.linalg.norm(off, axis=1) > 1e-7)[0]
            (index_saved["parts"] if lname == "base" else index_saved["faces"].setdefault(lname, {}))[part["name"]] = ient
            (index_rebased["parts"] if lname == "base" else index_rebased["faces"].setdefault(lname, {}))[part["name"]] = dict(nv=ient["nv"], i=[int(x) for x in vs])
            log("shape layer: %s %s: %d saved points -> %d on their own vertex (%d of them by index), %d matched by position, "
                "%d dropped; %d vertices moved, largest offset %.2f mm%s" % (lname, part["name"], st["saved"], st["own"], st["own_by_index"],
                                                                            st["matched"], st["dropped"], st["moved"], st["largest_mm"],
                                                                            " (the mesh changed since the save)" if st["changed"] else ""))
            out["stats"]["%s/%s" % (lname, part["name"])] = st
            if st["changed"]:
                changed_any = True
            rebased.setdefault(lname, []).append(dict(name=part["name"], n=int(len(vs)), p=_r(co[vs]), nrm=_r(nr[vs], 5), j=_r(jaw[vs], 4), d=_r(off[vs])))
            if lname == "base":
                base_writes.append((o, off))
                out["installed"]["parts"].append(dict(name=o.name, n=int(len(vs)), p=_r(co[vs] + off[vs]), d=_r(off[vs]), j=_r(jaw[vs], 4)))
            else:
                out["faces"].setdefault(lname, []).append((o, off))
    for o, off in base_writes:
        nmov, nkeys, dk = write_offsets(o, off)
        if nmov: log("shape layer: %s: %d vertices moved in the base and in its %d shape keys; the largest change of a key's delta %.4f mm (deltas stay deltas)" % (o.name, nmov, nkeys, dk))
    new_index = index_saved
    out["orphans"] = len(orphans)
    if orphans and rewrite:
        if orphans_path(root).exists():   # an earlier export's orphans are kept, never overwritten
            hist = p.parent / "history"; hist.mkdir(exist_ok=True)
            shutil.copy2(orphans_path(root), hist / (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "_shape_orphans.json"))
        orphans_path(root).write_text(json.dumps(dict(version=1, file=out["hash"], written=datetime.datetime.now().isoformat(timespec="seconds"),
                                                      points=orphans), separators=(",", ":")), encoding="utf-8")
        log("shape layer: %d saved offsets could not be placed: written to %s (the Workshop warns until it is deleted)" % (len(orphans), orphans_path(root).name))
    if changed_any and rewrite:
        hist = p.parent / "history"; hist.mkdir(exist_ok=True)
        shutil.copy2(p, hist / (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "_shape_before_carry.json"))
        D["layers"] = [dict(name=k, parts=v) for k, v in rebased.items()]; D["carried"] = datetime.datetime.now().isoformat(timespec="seconds")
        p.write_text(json.dumps(D, separators=(",", ":")), encoding="utf-8")
        out["hash"] = file_hash(root); out["installed"]["layer"] = out["hash"]
        index_rebased["file"] = out["hash"]; new_index = index_rebased
        log("shape layer: the mesh changed since the save: tune/shape.json is rewritten as the layer now lies (the old one is in tune/history)")
    elif changed_any:
        log("shape layer: the mesh changed since the save; the file is left as it is (the export rewrites it for the new mesh)")
    if rewrite:   # (a check run never touches the owner's files)
        index_path(root).write_text(json.dumps(new_index, separators=(",", ":")), encoding="utf-8")
    return out
