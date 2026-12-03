"""(2026-11-25, CHAR-12) The open sculpt's corrective (`jawOpenFix`), shared by the head's NEUTRAL step and a character's
export.

A head modelled with its mouth OPEN is closed by turning its jaw; the game opens it again by turning the jaw by jawDeg x
jawOpen AND driving the key jawOpenFix with jawOpen (CastActor). With the key K (a delta per vertex) and the skinning A
(per vertex: w x the jaw's turn + (1 - w) x nothing, w = the share of the jaw and every joint under it in the game's 4
biggest weights), the mouth at jawOpen = open_at is A(N + open_at K): it equals the open target T when
    K = (A^-1 T - N) / open_at.
So K depends on the weights: an edit that changes a vertex's jaw share (painting a lower-lip joint, which hangs on the
Jaw) left the old key behind and the open mouth tore by up to 62 mm (the boy rabbit, 2026-11-25). Every place that lays
weights on refits the key here - and since 2026-11-26 the new weights decide how much a point opens (retarget): painted
off the jaw, a point stays put (the owner: "the jaw doesnt have any weights ... but the neck still moves").
"""
import numpy as np
from mathutils import Matrix, Vector


def under_jaw(arm):
    """the Jaw and every joint under it (lower lips, tongue): they turn with the jaw"""
    return {b.name for b in arm.data.bones if b.name == "Jaw" or "Jaw" in [p.name for p in b.parent_recursive]}


def share(o, arm, under=None):
    """per vertex of mesh `o`: the jaw's share of the game's weights (the 4 biggest, normalised: what the FBX carries)"""
    bones = {b.name for b in arm.data.bones}; under = under if under is not None else under_jaw(arm)
    gi = {g.index: g.name for g in o.vertex_groups}; w = np.zeros(len(o.data.vertices))
    for v in o.data.vertices:
        gs = sorted(((g.weight, gi.get(g.group)) for g in v.groups if g.weight > 1e-5 and gi.get(g.group) in bones), reverse=True)[:4]
        s_ = sum(x for x, _ in gs)
        if s_ > 0: w[v.index] = sum(x for x, nm in gs if nm in under) / s_
    return w


def opening(arm, o, theta):
    """the jaw's opening turn by `theta` (radians, + opens) about its rest head, in `o`'s own axes: (3x3, 3)"""
    jb = arm.data.bones["Jaw"]; piv = Vector(jb.head_local)
    Mj = np.array(Matrix.Translation(piv) @ Matrix.Rotation(theta, 4, "X") @ Matrix.Translation(-piv))
    Mo = np.array(arm.matrix_world.inverted()) @ np.array(o.matrix_world)
    M = np.linalg.inv(Mo) @ Mj @ Mo
    return M[:3, :3], M[:3, 3]


def skin(X, w, Lj, tj):
    """A X: each vertex w x the jaw's turn + (1 - w) x itself"""
    Y = X @ Lj.T + tj
    return X + w[:, None] * (Y - X)


def solve(N, T, w, Lj, tj, open_at):
    """the key K with A(N + open_at K) = T"""
    Lm = np.eye(3)[None] + w[:, None, None] * (Lj - np.eye(3))[None]
    t = w[:, None] * tj[None]
    P = np.linalg.solve(Lm, (T - t)[..., None])[..., 0]
    return (P - N) / open_at


def key_delta(o, name="jawOpenFix"):
    """(basis coordinates, the key's delta) or (basis, None)"""
    n = len(o.data.vertices); N = np.empty(n * 3, np.float32)
    sk = o.data.shape_keys
    if not sk: o.data.vertices.foreach_get("co", N); return N.reshape(n, 3).astype(float), None
    sk.reference_key.data.foreach_get("co", N); N = N.reshape(n, 3).astype(float)
    kb = sk.key_blocks.get(name)
    if kb is None: return N, None
    K = np.empty(n * 3, np.float32); kb.data.foreach_get("co", K)
    return N, K.reshape(n, 3).astype(float) - N


def retarget(N, K, w_old, w_new, Lj, tj, open_at):
    """(2026-11-26) the key for new jaw shares, THE WEIGHTS DECIDING how much each point opens. A point whose share changed
    opens by its new share's turn plus its corrective's part scaled by new / old share (never more than it had): taken
    off the jaw (share 0) it does not move at all; more jaw, it turns more and keeps its corrective. Points whose share did
    not change keep their key exactly (the upper lip, the corners: no jaw share, their key brings back the sculpt).
    Before: the open mouth was kept where the OLD weights put it, so painting the Jaw off the neck changed nothing - the
    owner's bear: 104 points he took off still moved 93 mm at a full mouth (2026-11-26). -> (K, the open target)"""
    ch = np.abs(w_new - w_old) > 1e-4
    T_old = skin(N + open_at * K, w_old, Lj, tj)
    if not ch.any(): return K.copy(), T_old
    g = np.where(w_old > 1e-4, np.clip(w_new / np.maximum(w_old, 1e-9), 0, 1), np.where(w_new > 1e-4, 1.0, 0.0))
    T = np.where(ch[:, None], skin(N, w_new, Lj, tj) + g[:, None] * (T_old - skin(N, w_old, Lj, tj)), T_old)
    K2 = K.copy(); i = np.nonzero(ch)[0]
    K2[i] = solve(N[i], T[i], w_new[i], Lj, tj, open_at)
    return K2, T


def refit(o, arm, w_old, w_new, jaw_deg, open_at, log=print):
    """After the weights of `o` changed (w_old -> w_new jaw shares): the key fitted again, the new weights deciding how much
    each point opens (retarget). Returns the largest change of the key (mm), or None when `o` has no jawOpenFix."""
    N, K = key_delta(o)
    if K is None: return None
    if np.abs(w_new - w_old).max() < 1e-5: return 0.0
    Lj, tj = opening(arm, o, np.radians(jaw_deg * open_at))
    K2, T = retarget(N, K, w_old, w_new, Lj, tj, open_at)
    o.data.shape_keys.key_blocks["jawOpenFix"].data.foreach_set("co", (N + K2).astype(np.float32).ravel())
    ch = float(np.linalg.norm(K2 - K, axis=1).max()) * 1000
    chk = float(np.linalg.norm(skin(N + open_at * K2, w_new, Lj, tj) - T, axis=1).max()) * 1000
    log("jawOpenFix on %s refit for the new weights (they decide how much each point opens): %d vertices' jaw share changed, "
        "the key moved up to %.1f mm; at open_at off the target by %.3f mm" % (o.name, int((np.abs(w_new - w_old) > 1e-4).sum()), ch, chk))
    return ch
