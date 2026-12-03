"""Transfer a face rig from the same export onto its continuous body skin."""

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree


def smooth(amount):
    amount = min(1.0, max(0.0, amount))
    return amount * amount * (3 - 2 * amount)


def bind_face(body, donor, head_build, placement, source_frame, face_source, log):
    # The facial solve works on a small sample. Match in its open, undeformed
    # state, then transfer the neutral pose and the animation keys as deltas.
    with bpy.data.libraries.load(str(head_build / "head_rig.blend")) as (source, imported):
        assert "Skin" in source.objects, "The face rig must contain Skin."
        imported.objects = ["Skin"]
    rest = imported.objects[0]
    assert len(rest.data.vertices) == len(donor.data.vertices), "Face topology changed after rigging. Rebuild the face sample."
    count = len(rest.data.vertices)
    tree = KDTree(count)
    reference = np.empty((count, 3), dtype=np.float32)
    for vertex in rest.data.vertices:
        point = placement @ vertex.co
        reference[vertex.index] = point
        tree.insert(point, vertex.index)
    tree.balance()
    bpy.data.objects.remove(rest, do_unlink=True)

    inverse_frame = Matrix(source_frame).inverted()
    skin = np.empty((len(body.data.vertices), 3), dtype=np.float32)
    body.data.vertices.foreach_get("co", skin.ravel())
    surface = skin.copy()
    group_names = {group.index: group.name for group in donor.vertex_groups}
    body_groups = {group.name: group for group in body.vertex_groups}
    matches = []
    candidates = 0
    base = float(face_source.get("transfer_min_z", float(face_source["min_z"]) + 0.004))
    blend_height = float(face_source["full_weight_z"]) - base
    inner, outer = map(float, face_source["transfer_half_width"])
    assert blend_height > 0 and 0 < inner < outer, "Set an increasing face transfer width and height."
    for vertex in body.data.vertices:
        point = inverse_frame @ vertex.co
        # In a T-pose the raised arms can be as high as the neck.
        alpha = smooth((point.z - base) / blend_height) * smooth((outer - abs(point.x)) / (outer - inner))
        if alpha == 0:
            continue
        candidates += 1
        _, index, distance = tree.find(vertex.co)
        if distance > 0.008:
            continue
        matches.append((vertex.index, index, alpha, distance))
        weights = {body.vertex_groups[g.group].name: g.weight * (1 - alpha) for g in vertex.groups}
        for group in donor.data.vertices[index].groups:
            name = group_names[group.group]
            if name == "Root":
                name = "Neck"
            weights[name] = weights.get(name, 0.0) + alpha * group.weight
        for group in [body.vertex_groups[g.group] for g in vertex.groups]:
            group.remove([vertex.index])
        strongest = sorted(((name, w) for name, w in weights.items() if w > 0.001), key=lambda pair: -pair[1])[:4]
        total = sum(w for _, w in strongest)
        for name, weight in strongest:
            if name not in body_groups:
                body_groups[name] = body.vertex_groups.new(name=name)
            body_groups[name].add([vertex.index], weight / total, "REPLACE")

    assert matches and len(matches) >= 0.95 * candidates, f"The face sample matches only {len(matches)}/{candidates} skin vertices. Check export and source frames."
    target, origin, amount, distance = map(np.asarray, zip(*matches))
    target, origin = target.astype(int), origin.astype(int)
    weights = amount[:, None]
    keys = donor.data.shape_keys
    neutral = np.empty_like(reference)
    baseline = keys.reference_key.data if keys else donor.data.vertices
    baseline.foreach_get("co", neutral.ravel())
    surface[target] += weights * (neutral[origin] - reference[origin])
    body.data.vertices.foreach_set("co", surface.ravel())
    if keys:
        body.shape_key_add(name="Basis", from_mix=False)
        for key in keys.key_blocks[1:]:
            pose = np.empty_like(neutral)
            key.data.foreach_get("co", pose.ravel())
            result = surface.copy()
            result[target] += weights * (pose[origin] - neutral[origin])
            body.shape_key_add(name=key.name, from_mix=False).data.foreach_set("co", result.ravel())
    body.data.update()
    log(f"continuous skin: {len(matches)}/{candidates} face vertices matched, max {distance.max() * 1000:.2f} mm, {len(body.data.polygons)} skin faces kept")
