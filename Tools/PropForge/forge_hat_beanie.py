"""Hat_Beanie: a short harbour fisherman's beanie in red knit, rolled ribbed cuff, a small cream label on the cuff.
Fitted to the founder's head by hat_fit.py; hat space (origin on the rig's Hat bone, front -Y). Under it the game hides
the headset's band (wardrobe.json hideHeadband); the ear cups stay and the cuff clears them.

  blender --factory-startup -b -P Tools/PropForge/forge_hat_beanie.py        (Tools/sla.sh forge hat_beanie)

Writes Assets/SLA/Art/Models/Hat_Beanie.fbx (+ materials/forge json), ArtSource/Blender/Hat_Beanie.blend,
Captures/forge/Hat_Beanie/sheet.png and the wardrobe icons Resources/SLA/Characters/Icons/beanie.png and none.png.
"""
import math
import os
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
import hat_fit as H  # noqa: E402

NAME = "Hat_Beanie"
SEG, RIBS = 96, 24
CUFF = 0.058                                    # rolled cuff height, metres up the head from the hem
OFF_CUFF, OFF_CROWN, OFF_IN = 0.030, 0.021, 0.006


def zcut(p):
    """The hem: over the brow at the front (clear of the eyes), lower at the back, a plane in hat space."""
    return -0.083 - (p.y + 0.17) * 0.156


def build(head):
    root = F.empty(NAME, (0, 0, 0), size=0.1)
    rows_s = [0.0, 0.010, 0.022, 0.034, 0.046, CUFF - 0.004, CUFF]
    rows_t = [0.05, 0.13, 0.23, 0.35, 0.48, 0.61, 0.73, 0.84, 0.93]
    grid, pole, frac = head.dome(SEG, rows_s, rows_t, zcut)
    N = H.normals(grid, pole)
    rib = [math.cos(2 * math.pi * RIBS * k / SEG) for k in range(SEG)]
    nc = len(rows_s)

    def off(r, k):
        if r < nc - 2:
            return OFF_CUFF + 0.0035 * rib[k]                    # the ribbed cuff
        if r == nc - 2:
            return OFF_CUFF - 0.002 + 0.002 * rib[k]             # its rolled top edge
        if r == nc - 1:
            return OFF_CUFF - 0.008                              # folding back in
        t = frac[r]
        return OFF_CROWN + 0.0022 * rib[k] * (1 - t) + 0.007 * H.smoothstep((t - 0.25) / 0.55)   # knit, looser on top

    outer = [[grid[r][k] + N[r][k] * off(r, k) for k in range(SEG)] for r in range(len(grid))]
    npole = (pole - H.CENTRE).normalized()
    top = pole + npole * (OFF_CROWN + 0.007)
    inner = [[grid[r][k] + N[r][k] * OFF_IN for k in range(SEG)] for r in (4, 0)]          # inside the cuff, downward
    lip = []
    for k in range(SEG):
        down = (grid[0][k] - grid[1][k]).normalized()
        lip.append(grid[0][k] + N[0][k] * ((OFF_CUFF + OFF_IN) / 2) + down * 0.008)

    p = F.Part("beanie")
    H.strip(p, inner + [lip] + outer, "SLA_Knit", pole=top)
    p.to_object("Beanie", (0, 0, 0), parent=root, smooth_deg=70)

    # the label: a small cream tag on the cuff, front left
    k = int(round(((-90 + 38) % 360) / 360 * SEG)) % SEG
    r = 2
    Z = N[r][k]
    X = (grid[r][(k + 1) % SEG] - grid[r][(k - 1) % SEG])
    X = (X - Z * X.dot(Z)).normalized()
    Y = Z.cross(X)
    at = grid[r][k] + Z * (OFF_CUFF + 0.0015)
    rot = Matrix((X, Y, Z)).transposed().to_euler()
    lb = F.Part("label")
    lb.box((0.03, 0.019, 0.003), at, "SLA_CapCream", bevel=0.001, seg=1, rot=rot)
    lb.to_object("Label", (0, 0, 0), parent=root)
    F.finish(root)
    return root


def main():
    F.clear_scene()
    head = H.Head()
    root = build(head)
    tris, sockets = F.report(root, NAME)
    head.clearance(root)
    head.review(NAME)
    head.icon("beanie")
    objs = F.all_descendants(root)
    for o in objs:
        o.hide_render = True
    head.icon("none", band=True)                                  # the wardrobe's bare head (every hat script refreshes it)
    for o in objs:
        o.hide_render = False
    head.remove()
    print("source", F.save_source(NAME))
    F.export_fbx(root, os.path.join(F.MODELS, NAME + ".fbx"))
    F.flush_exports()
    F.write_forge_json(NAME, tris, sockets)


if __name__ == "__main__":
    main()
