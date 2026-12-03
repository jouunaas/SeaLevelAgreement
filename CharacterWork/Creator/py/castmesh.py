"""(2026-11-20, CHAR-08) The Character Creator's model file, `.castmesh`, which the Cast Workshop loads from disk at runtime
(Assets/Characters/Cast/Runtime/CastModelFile.cs): a head, a body or a character in setup opens without an install or a
player build. A module (`write`) for the Creator's steps, and a command for any rigged file:

  blender -b --python castmesh.py -- <in .blend | .fbx | .glb> <out.castmesh> [id=<name>] [mats=CA_Fur:<dir>/<Id>_Body,...]

The file (little-endian; strings = u16 byte count + UTF-8):
  "CMSH" u32 version(1) str id
  u32 nBones, per bone: str name, i32 parent, f32[3] head        (armature space, metres, Blender axes: Z up, -Y front)
  u32 nMeshes, per mesh:
    str name, u32 nVerts, f32[n*3] positions, f32[n*3] normals   (armature space; vertices split per corner where the
                                                                  UV or the normal differs, as an FBX export does)
    u32 nUV, per layer: str name, f32[n*2]
    u32 nInfluence (4), u16[n*4] bone indices, f32[n*4] weights  (the 4 biggest, summing to 1; a part with no weights:
                                                                  its parent bone, else `rigid_default`)
    u32 nSub, per submesh: str material, u32 nTris, u32[nTris*3] (Blender winding: the loader flips it)
    u32 nKeys, per key: str name, f32[n*3] position deltas, f32[n*3] normal deltas
  u32 nMats, per material: str name, u32 nMaps, per map: str slot, str path (relative to the .castmesh)
The loader maps Blender axes to Unity's (x, y, z) -> (-x, z, -y) and gives CastActor that exact map.
"""
import struct
import sys
from pathlib import Path

import bpy
import numpy as np


def log(*a): print("CREATOR castmesh", *a, flush=True)


class _W:
    def __init__(self): self.b = bytearray()
    def u16(self, v): self.b += struct.pack("<H", v)
    def u32(self, v): self.b += struct.pack("<I", v)
    def i32(self, v): self.b += struct.pack("<i", v)
    def s(self, t): d = t.encode("utf-8"); self.u16(len(d)); self.b += d
    def arr(self, a, dt): self.b += np.ascontiguousarray(a, dtype=dt).tobytes()


MAP_SLOT = {"BaseColor": "_BaseMap", "Fur": "_FurMap", "Heat": "_HeatMap", "Mask": "_MaskMap", "Normal": "_NormalMap"}


def write(out, arm, meshes, ident, mats=None, rigid_default="Head"):
    """Writes `meshes` (mesh objects, skinned to `arm` by vertex groups or parented to one of its bones) as a .castmesh.
    `mats` = {material name: path prefix} -> <prefix>_BaseColor.png, _Fur, _Heat, _Mask, _Normal where they exist."""
    out = Path(out); mats = mats or {}
    A_INV = np.array(arm.matrix_world.inverted()) if arm else np.eye(4)
    bones = list(arm.data.bones) if arm else []
    BI = {b.name: i for i, b in enumerate(bones)}
    w = _W(); w.b += b"CMSH"; w.u32(1); w.s(ident)
    w.u32(len(bones))
    for b in bones:
        w.s(b.name); w.i32(BI[b.parent.name] if b.parent else -1); w.arr(np.array(b.head_local, float), "<f4")
    MATS = {}; total = 0
    w.u32(len(meshes))
    for o in meshes:
        mods = [m for m in o.modifiers if m.type == "ARMATURE"]
        for m in mods: m.show_viewport = False                          # (the mesh at rest: not the armature's pose)
        me = o.data
        M = A_INV @ np.array(o.matrix_world); R = M[:3, :3]; t = M[:3, 3]
        nV = len(me.vertices)
        P = np.empty(nV * 3, np.float32); me.vertices.foreach_get("co", P); P = P.reshape(-1, 3) @ R.T + t
        me.calc_loop_triangles()
        nL = len(me.loops)
        lv = np.empty(nL, np.int64); me.loops.foreach_get("vertex_index", lv)
        try:
            CN = np.empty(nL * 3, np.float32); me.corner_normals.foreach_get("vector", CN); CN = CN.reshape(-1, 3)
        except AttributeError:
            me.calc_normals_split(); CN = np.empty(nL * 3, np.float32); me.loops.foreach_get("normal", CN); CN = CN.reshape(-1, 3)
        Rn = np.linalg.inv(R).T; CN = CN @ Rn.T; CN /= np.maximum(np.linalg.norm(CN, axis=1, keepdims=True), 1e-12)
        UVL = []
        for lay in me.uv_layers[:2]:
            U = np.empty(nL * 2, np.float32); lay.data.foreach_get("uv", U); UVL.append((lay.name, U.reshape(-1, 2)))
        ca = me.color_attributes.get("Col")
        if ca is not None and ca.domain == "CORNER" and len(ca.data) == nL:   # (the founder's baked AO, linear: CastModelFile makes mesh.colors of the two)
            C = np.empty(nL * 4, np.float32); ca.data.foreach_get("color", C); C = C.reshape(-1, 4)
            UVL.append(("__col_rg", C[:, :2].copy())); UVL.append(("__col_ba", C[:, 2:].copy()))
        K = np.concatenate([lv[:, None].astype(np.float64)] + [u for _, u in UVL] + [np.round(CN, 4)], 1)
        K[:, 1:] = np.round(K[:, 1:], 5)
        _, first, inv = np.unique(K, axis=0, return_index=True, return_inverse=True)
        inv = inv.reshape(-1); n = len(first); src_v = lv[first]
        w.s(o.name); w.u32(n); w.arr(P[src_v], "<f4"); w.arr(CN[first], "<f4")
        w.u32(len(UVL))
        for nm, U in UVL: w.s(nm); w.arr(U[first], "<f4")
        idx = np.zeros((nV, 4), np.uint16); wts = np.zeros((nV, 4), np.float32)
        gb = {g.index: BI.get(g.name, -1) for g in o.vertex_groups}
        if any(v >= 0 for v in gb.values()):
            for v in me.vertices:
                gs = sorted(((g.weight, gb.get(g.group, -1)) for g in v.groups if gb.get(g.group, -1) >= 0 and g.weight > 1e-5), reverse=True)[:4]
                s_ = sum(x for x, _ in gs)
                for k, (x, bi) in enumerate(gs): idx[v.index, k] = bi; wts[v.index, k] = x / s_ if s_ > 0 else 0
        else:
            bi = BI.get(o.parent_bone, BI.get(o.get("rigid", rigid_default), 0)) if bones else 0
            idx[:, 0] = max(bi, 0); wts[:, 0] = 1.0
        nz = wts.sum(1) <= 0
        if nz.any(): idx[nz, 0] = BI.get(rigid_default, BI.get("Root", 0)); wts[nz, 0] = 1.0
        w.u32(4); w.arr(idx[src_v], "<u2"); w.arr(wts[src_v], "<f4")
        nT = len(me.loop_triangles)
        TL = np.empty(nT * 3, np.int64); me.loop_triangles.foreach_get("loops", TL); TL = TL.reshape(-1, 3)
        TM = np.empty(nT, np.int64); me.loop_triangles.foreach_get("material_index", TM)
        T = inv[TL]
        slots = [(s.material.name if s.material else "CA_Fur") for s in o.material_slots] or [o.get("material", "CA_Fur")]
        subs = [(slots[min(mi, len(slots) - 1)], T[TM == mi]) for mi in sorted(set(TM.tolist()))]
        w.u32(len(subs))
        for nm, tr in subs:
            base = nm.split(".")[0]; MATS.setdefault(base, None); w.s(base); w.u32(len(tr)); w.arr(tr, "<u4")
        kb = me.shape_keys.key_blocks if me.shape_keys else []
        keys = list(kb[1:]) if len(kb) > 1 else []
        w.u32(len(keys))
        if keys:
            B0 = np.empty(nV * 3, np.float32); kb[0].data.foreach_get("co", B0); B0 = B0.reshape(-1, 3)
            try: N0 = np.array(kb[0].normals_split_get(), np.float32).reshape(-1, 3) @ Rn.T
            except Exception: N0 = None
            for k in keys:
                C = np.empty(nV * 3, np.float32); k.data.foreach_get("co", C); D = (C.reshape(-1, 3) - B0) @ R.T
                DN = np.zeros((n, 3), np.float32)
                if N0 is not None:
                    try: DN = (np.array(k.normals_split_get(), np.float32).reshape(-1, 3) @ Rn.T - N0)[first]
                    except Exception: pass
                w.s(k.name); w.arr(D[src_v], "<f4"); w.arr(DN, "<f4")
        for m in mods: m.show_viewport = True
        total += n
        log("%-14s %6d verts, %6d tris, %d uv, %d keys, %s" % (o.name, n, nT, len(UVL), len(keys), [s for s, _ in subs]))
    w.u32(len(MATS))
    for nm in MATS:
        maps = []
        pre = mats.get(nm)
        if pre:
            for suf, slot in MAP_SLOT.items():
                f = Path(str(pre) + "_" + suf + ".png")
                if f.exists():
                    try: rel = str(f.relative_to(out.parent)).replace("\\", "/")
                    except ValueError: rel = str(f).replace("\\", "/")
                    maps.append((slot, rel))
        w.s(nm); w.u32(len(maps))
        for slot, p in maps: w.s(slot); w.s(p)
    out.parent.mkdir(parents=True, exist_ok=True); out.write_bytes(bytes(w.b))
    log("written %s: %d bones, %d meshes, %d verts, %.1f MB" % (out, len(bones), len(meshes), total, len(w.b) / 1e6))
    return total


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:]
    SRC, OUT = Path(argv[0]), Path(argv[1]); OPT = dict(a.split("=", 1) for a in argv[2:])
    if SRC.suffix == ".blend": bpy.ops.wm.open_mainfile(filepath=str(SRC))
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        if SRC.suffix.lower() == ".fbx": bpy.ops.import_scene.fbx(filepath=str(SRC), use_custom_normals=True, automatic_bone_orientation=False)
        else: bpy.ops.import_scene.gltf(filepath=str(SRC))
    arms = [o for o in bpy.data.objects if o.type == "ARMATURE"]
    ms = [o for o in bpy.data.objects if o.type == "MESH" and (not o.hide_render or OPT.get("hidden") == "1")]
    write(OUT, arms[0] if arms else None, ms, OPT.get("id", SRC.stem), dict(x.split(":", 1) for x in OPT.get("mats", "").split(",") if ":" in x))
