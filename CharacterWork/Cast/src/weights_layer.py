"""The owner's weight layer (2026-11-15): what the Cast Workshop's WEIGHTS tab saves, laid over the generated weights.

    <Name>/tune/weights.json    written by the Workshop (Assets/Sauna/Demo3D/SaunaDemo.WorkshopWeights.cs)

The file holds DELTAS against the weights the pipeline generated, per point of a part (Skin, Paw.L, ...), at the point's
rest position (armature space, the same space as the paint points):

    {"version": 1, "character": "Bear", "built": "<the library the edit was made on>", "joints": ["Neck", "Head", ...],
     "parts": [{"name": "Skin", "n": 812, "p": [x, y, z, ...], "c": [pairs per point, ...], "j": [joint index, ...],
                "d": [delta, ...]}]}

A point with no pairs was under the brush and left as generated: it marks where the edit ends, so that after a mesh
change the edit fades out there and is not smeared past its border.

`apply()` is called by c7_export (before anything is sampled from the rig) and by the pose checks (handcheck, neckcheck,
armcheck). It is NOT applied in c3_rig: the UV and texture stages read the vertex groups (the fox's socks follow
`arm_lo`), so an owner edit there would move paint and could change the layout. Applied as  generated + delta, clamped,
and renormalised over the joints that may change (LOCKED joints keep exactly what the pipeline gave them: the lids' and
the jaw's weights feed the corrective keys). A later pipeline fix to the generated weights therefore still arrives; the
owner's edit rides on top of it.

Same mesh as when it was saved: every vertex finds its own point (within `exact`) and gets exactly what the owner saw.
A changed mesh: a vertex takes the distance-weighted deltas of the saved points within `reach` (2.5 x their spacing).
"""
import hashlib
import json

import numpy as np

LOCKED = ("Root", "Jaw", "Eye.", "Lid.", "Grip.")                     # as SaunaDemo.WorkshopWeights.WtLocked


def is_locked(name):
    return any(name == p or name.startswith(p) for p in LOCKED)


def path(root):
    return root / "tune" / "weights.json"


def file_hash(root):
    """sha1 of the weights file ("" = there is none): the library records which file its meshes carry."""
    p = path(root)
    return hashlib.sha1(p.read_bytes()).hexdigest() if p.exists() else ""


def apply(meshes, rig, root, log=print, exact=1e-4, rewrite=False, free=(), settle=False):
    """Lay <root>/tune/weights.json over the vertex groups of `meshes`. Returns the file's sha1 ("" = no file).
    `free`: locked joints (name prefixes) that may change here - (2026-11-25, CHAR-12) a Creator HEAD's NEUTRAL step frees
    the Jaw and the lids: it refits the jaw's corrective after the layer, and its lids have no skin corrective.
    `settle`: (CHAR-12) where the saved deltas landed otherwise than saved (the generated weights under them changed - a new
    rig - so they were clamped or renormalised), the file is written back as they landed (one entry per point, the old file
    in tune/history), so "the mesh minus the file" is the generated weights again (the Workshop's baseline).
    `rewrite`: on a mesh that changed since the save, write the file back as the edit lies on the new mesh. Only the
    EXPORT asks for that; a pose check never modifies the owner's file."""
    p = path(root)
    if not p.exists(): return ""
    def is_locked(name, _lk=globals()["is_locked"]):
        return _lk(name) and not any(name == f or name.startswith(f) for f in free)
    from mathutils import kdtree
    D = json.loads(p.read_text(encoding="utf-8"))
    joints = list(D.get("joints", [])); bones = {b.name for b in rig.data.bones}
    missing = [j for j in joints if j not in bones]
    if missing: log("weights layer: joints not in this rig, their deltas are dropped:", missing)
    total = 0; rebased = []; changed_mesh = False; drift = 0.0; settled = []
    for part in D.get("parts", []):
        o = next((m for m in meshes if m.name == part["name"]), None)
        n = int(part["n"])
        if o is None:
            log("weights layer: no mesh '%s' here; its %d points are skipped" % (part["name"], n)); rebased.append(part); continue
        if n == 0: continue
        P = np.asarray(part["p"], float).reshape(n, 3); cnt = np.asarray(part["c"], int)
        off = np.concatenate([[0], np.cumsum(cnt)]); jj = np.asarray(part["j"], int); dd = np.asarray(part["d"], float)
        kd = kdtree.KDTree(n)
        for i in range(n): kd.insert(P[i], i)
        kd.balance()
        # the saved points' own spacing (median distance to the nearest other point): how far an edit may be carried
        sp = []
        for i in range(0, n, max(1, n // 400)):
            f = kd.find_n(P[i], 2)
            if len(f) > 1: sp.append(f[1][2])
        reach = 2.5 * float(np.median(sp)) if sp else 0.0
        vg = {g.index: g.name for g in o.vertex_groups}; byname = {g.name: g for g in o.vertex_groups}
        n_exact = n_near = 0; worst = 0.0
        # the same mesh as when it was saved? (every saved point has its own vertex): then ONLY those vertices change, exactly
        # as the owner painted them; carrying an edit to neighbours is for a mesh that has changed since
        near_ = [kd.find(v.co) for v in o.data.vertices]
        found = np.zeros(n, bool)
        for _co, i0, d0 in near_:
            if i0 is not None and d0 <= exact: found[i0] = True
        same = bool(found.all())
        if not same:
            changed_mesh = True
            log("weights layer: %s: %d of %d saved points have no vertex of their own (the mesh changed): the edit is carried over by distance" % (o.name, int((~found).sum()), n))
        new_p, new_c, new_j, new_d = [], [], [], []                 # the layer as it lies on THIS mesh (written back when the mesh changed)
        for v in o.data.vertices:
            co, i0, d0 = near_[v.index]
            if i0 is None: continue
            if d0 <= exact: src = [(i0, 1.0)]; n_exact += 1
            elif same: continue
            elif d0 < reach:
                near = kd.find_range(v.co, reach)
                ws = [(i, (1 - d / reach) ** 2) for _c, i, d in near]; s = sum(w for _i, w in ws)
                if s < 1e-9: continue
                # a vertex between saved points takes their blend; one at the rim of the saved cloud takes less and less
                rim = min(1.0, (1 - d0 / reach) * 2.0)
                src = [(i, w / s * rim) for i, w in ws]; n_near += 1
            else: continue
            delta = {}
            for i, w in src:
                for k in range(off[i], off[i + 1]):
                    name = joints[jj[k]]
                    if name in bones and not is_locked(name): delta[name] = delta.get(name, 0.0) + dd[k] * w
            if not delta or max(abs(x) for x in delta.values()) < 1e-6:
                new_p.extend(v.co); new_c.append(0); continue
            cur = {vg[g.group]: g.weight for g in v.groups if vg.get(g.group) in bones}
            locked = sum(w for nm, w in cur.items() if is_locked(nm))
            free = {nm: w for nm, w in cur.items() if not is_locked(nm)}
            for nm, dl in delta.items(): free[nm] = min(1.0, max(0.0, free.get(nm, 0.0) + dl))
            s = sum(free.values())
            if s < 1e-9: continue
            k_ = max(0.0, 1.0 - locked) / s
            worst = max(worst, abs(k_ - 1.0))
            eff = [(nm, w * k_ - cur.get(nm, 0.0)) for nm, w in free.items() if abs(w * k_ - cur.get(nm, 0.0)) > 1e-5]
            if len(src) == 1 and src[0][1] == 1.0:                          # (an exact point: did it land as saved?)
                ed_ = dict(eff); drift = max([drift] + [abs(ed_.get(nm, 0.0) - delta.get(nm, 0.0)) for nm in set(ed_) | set(delta)])
            new_p.extend(v.co); new_c.append(len(eff))
            for nm, dl in eff:
                if nm not in joints: joints.append(nm)
                new_j.append(joints.index(nm)); new_d.append(dl)
            for nm, w in free.items():
                w *= k_
                g = byname.get(nm)
                if g is None:
                    if w <= 1e-6: continue
                    g = o.vertex_groups.new(name=nm); byname[nm] = g; vg[g.index] = nm
                if w <= 1e-6:
                    if nm in cur: g.remove([v.index])
                else: g.add([v.index], w, "REPLACE")
            total += 1
        log("weights layer: %s: %d saved points -> %d vertices on their own point, %d carried over (reach %.1f mm), "
            "largest renormalisation %.3f" % (o.name, n, n_exact, n_near, reach * 1000, worst))
        rebased.append(dict(name=part["name"], n=len(new_c), p=[round(float(x), 7) for x in new_p], c=new_c, j=new_j, d=[round(float(x), 6) for x in new_d]))
        # (settle) the same, one entry per POINT (the Workshop welds a seam's vertices into one point: a duplicate would be laid twice)
        seen_ = set(); sp_, sc_, sj_, sd_ = [], [], [], []; o_ = 0
        for k_i, c_ in enumerate(new_c):
            key_ = tuple(round(float(x), 6) for x in new_p[k_i * 3:k_i * 3 + 3])
            if key_ not in seen_:
                seen_.add(key_); sp_.extend(new_p[k_i * 3:k_i * 3 + 3]); sc_.append(c_); sj_.extend(new_j[o_:o_ + c_]); sd_.extend(new_d[o_:o_ + c_])
            o_ += c_
        settled.append(dict(name=part["name"], n=len(sc_), p=[round(float(x), 7) for x in sp_], c=sc_, j=sj_, d=[round(float(x), 6) for x in sd_]))
    log("weights layer: %s (%s, saved %s): %d vertices changed" % (p.name, D.get("character", "?"), D.get("saved", "?"), total))
    if settle and not changed_mesh and drift > 1e-3:
        import datetime, shutil
        hist = p.parent / "history"; hist.mkdir(exist_ok=True)
        shutil.copy2(p, hist / (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "_weights_before_settle.json"))
        D["joints"] = joints; D["parts"] = settled; D["settled"] = datetime.datetime.now().isoformat(timespec="seconds")
        p.write_text(json.dumps(D, separators=(",", ":")), encoding="utf-8")
        log("weights layer: the saved edit landed otherwise on these generated weights (up to %.3f of a joint: clamped or "
            "renormalised); the file is written back as it landed (the old one is in tune/history)" % drift)
    if changed_mesh and not rewrite:
        log("weights layer: the mesh changed since the save; the file is left as it is (the export rewrites it for the new mesh)")
    if changed_mesh and rewrite:
        # the mesh is not the one the edit was painted on: the file is rewritten as the edit lies on this mesh (the Workshop
        # matches its points to the mesh one to one and would refuse a file made for another mesh); the old one is kept
        import datetime, shutil
        hist = p.parent / "history"; hist.mkdir(exist_ok=True)
        shutil.copy2(p, hist / (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "_weights_before_carry.json"))
        D["joints"] = joints; D["parts"] = rebased; D["carried"] = datetime.datetime.now().isoformat(timespec="seconds")
        p.write_text(json.dumps(D, separators=(",", ":")), encoding="utf-8")
        log("weights layer: the file is rewritten for the new mesh (%d points); the old one is in tune/history" % sum(q["n"] for q in rebased))
    return file_hash(root)
