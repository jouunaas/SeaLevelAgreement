"""(2026-12-01, CHAR-18 D) A body's skin weights from the owner's Voxel Heat Diffuse Skinning add-on (Blender extension
"voxel_skinning", Mesh Online): its own command-line program `vhd.exe` voxelises the mesh and diffuses heat from each
bone. The add-on is a paid product installed in the owner's Blender: it is RUN from there and never copied into the
project; a computer without it falls back to Blender's bone heat (body_rig.py).

  find()                                   -> the program's path, or None (env MOKKI_VHD overrides the search)
  weights(skin, rig, bone_names, work, opts, log) -> (W (n, k) over bone_names, "") or (None, why)

The files are the add-on's own format (its voxel_heat_diffuse_skinning.py): mesh "v,x,y,z" / "f,i,j,k", bones
"b,name,hx,hy,hz,tx,ty,tz", weights back as "b,name" then "w,vertex,bone,weight". Written to `work` (the body's
build/voxel), the program run there. Its settings (profile `voxel`): resolution 128, loops 5, samples 64, influence 8,
falloff 0.2 (the add-on's defaults), solidify false.
"""
import glob
import os
import subprocess
import time
from pathlib import Path

import numpy as np


def find():
    env = os.environ.get("MOKKI_VHD")
    if env and Path(env).is_file(): return Path(env)
    base = Path(os.environ.get("APPDATA", "")) / "Blender Foundation" / "Blender"
    hits = sorted(glob.glob(str(base / "*" / "extensions" / "*" / "voxel_skinning" / "bin" / "Windows" / "x64" / "vhd.exe")) +
                  glob.glob(str(base / "*" / "scripts" / "addons" / "*voxel*" / "bin" / "Windows" / "x64" / "vhd.exe")), reverse=True)
    return Path(hits[0]) if hits else None


def weights(skin, rig, bone_names, work, opts, log=print):
    exe = find()
    if exe is None: return None, "the Voxel Heat Diffuse Skinning add-on was not found in the Blender installs"
    work = Path(work); work.mkdir(parents=True, exist_ok=True)
    me = skin.data; Mw = np.array(skin.matrix_world); Rw = np.array(rig.matrix_world)
    V = np.array([v.co[:] for v in me.vertices]) @ Mw[:3, :3].T + Mw[:3, 3]
    with open(work / "mesh.txt", "w", encoding="utf-8") as f:
        f.write("# voxel heat diffuse mesh export.\n")
        for p in V: f.write("v,%r,%r,%r\n" % (float(p[0]), float(p[1]), float(p[2])))
        for poly in me.polygons: f.write("f," + ",".join(str(i) for i in poly.vertices) + "\n")
    with open(work / "bone.txt", "w", encoding="utf-8") as f:
        f.write("# voxel heat diffuse bone export.\n")
        for n in bone_names:
            b = rig.data.bones[n]; h = Rw[:3, :3] @ np.array(b.head_local) + Rw[:3, 3]; t = Rw[:3, :3] @ np.array(b.tail_local) + Rw[:3, 3]
            f.write("b,%s,%r,%r,%r,%r,%r,%r\n" % (n.replace(",", "\\;"), *[float(c) for c in h], *[float(c) for c in t]))
    out = work / "weight.txt"
    if out.exists(): out.unlink()
    args = [str(exe), "mesh.txt", "bone.txt", "weight.txt", str(int(opts.get("resolution", 128))), str(int(opts.get("loops", 5))),
            str(int(opts.get("samples", 64))), str(int(opts.get("influence", 8))), str(float(opts.get("falloff", 0.2))),
            "y" if opts.get("solidify") else "n", "n"]
    t0 = time.time()
    try:
        # (SLA 2026-12-03) stdin from DEVNULL: started under a GUI player's step runner the inherited stdin is no handle at
        # all, and Popen failed with WinError 6, so the step fell back to bone heat without the owner seeing why
        r = subprocess.run(args, cwd=str(work), capture_output=True, text=True, stdin=subprocess.DEVNULL, timeout=int(opts.get("timeout", 600)))
    except Exception as e:
        return None, "vhd.exe did not run: %s" % e
    if r.returncode != 0 or not out.exists():
        return None, "vhd.exe exit %s, %s" % (r.returncode, (r.stdout or "")[-300:].strip().replace("\n", " | "))
    W = np.zeros((len(V), len(bone_names))); names = []; col = {n: i for i, n in enumerate(bone_names)}
    with open(out, encoding="utf-8") as f:
        for line in f:
            tk = line.strip("\r\n").split(",")
            if tk[0] == "b": names.append(tk[1].replace("\\;", ","))
            elif tk[0] == "w":
                vi, bi, w = int(tk[1]), int(tk[2]), float(tk[3])
                c = col.get(names[bi]) if bi < len(names) else None
                if c is not None and vi < len(V): W[vi, c] = w
    log("voxel weights: %s, %d vertices, %d joints in %.1f s (resolution %s); %d vertices with none"
        % (exe, len(V), len(bone_names), time.time() - t0, args[4], int((W.sum(1) < 1e-6).sum())))
    return W, ""
