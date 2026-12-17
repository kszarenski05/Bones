# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""
The generic skeleton made for the app (step G3): BodyParts3D 4.0's meshes,
one node per pack bone, standing assembled, with a file saying what each
bone is in it (present, or missing and why), where the source's files went,
the coccyx cut, the credit and every change made.

    python3 tools/bp3d/skeleton.py <isa_BP3D_4.0_obj_99.zip> <pack folder> <inventory.json> <cut.json> [--report <report.json>]

Writes <pack>/skeleton/skeleton.glb and <pack>/skeleton/skeleton.json.

The generic skeleton is a map and a board, not bone (hard rule 2): it is
never listed, studied or measured as a scan. Changes made to the source:
millimetres to metres; Z up and the body facing -Y to Y up and the body
facing +Z (glTF's axes; the body's left stays +X); each bone's own vertices
about its middle, its node placed there, so that it stands where the source
has it; loose slivers of a few faces beside a bone dropped; one of the
hyoid's two identical meshes; the sternum's three meshes as one bone; the
sacrum's mesh cut in two at the sacrococcygeal joint (cut.json), each piece
capped.
"""
import json
import os
import sys
import zipfile

import numpy as np
import trimesh

# No bytecode cache beside the tools: it would carry this computer's folder names into the tree.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import coccyx as coccyx_cut  # noqa: E402

FOLDER = "isa_BP3D_4.0_obj_99/"
CREDIT = "BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International"
# The source's axes (mm, Z up, the body facing -Y, its left +X) to glTF's (m, Y up, the front +Z, the left +X).
TO_GLTF = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], dtype=float) * 0.001
WHY_MISSING = {
    "malleus": "The source has no ear ossicles, and none are inside its temporal bones.",
    "incus": "The source has no ear ossicles, and none are inside its temporal bones.",
    "stapes": "The source has no ear ossicles, and none are inside its temporal bones.",
    "tooth": "The source's person has no third molars, and no sockets for them behind the second molars.",
}
SLIVER_FACES, SLIVER_SHARE = 30, 0.01
# Where a missing bone would sit, for the map's ring round it (D-266, D-267): a drawn aid, not bone.
# The ear ossicles in the middle ear, as a share of the temporal bone's box: across from its inner (medial)
# side, up from its foot, back to front; placed by eye on the left side's picture from the side (the opening
# of the ear canal, behind the jaw's condyle), the right side the same on its own box. The malleus is the
# outermost, the stapes the innermost.
EAR_IN_TEMPORAL = {"malleus": (0.60, 0.33, 0.50), "incus": (0.56, 0.33, 0.50), "stapes": (0.52, 0.33, 0.50)}


def load(z, name):
    text = z.read(FOLDER + name).decode("utf-8", "replace")
    return trimesh.load(trimesh.util.wrap_as_stream(text), file_type="obj", process=True)


def main_piece(mesh):
    """The bone without loose slivers: pieces of fewer than 30 faces and under 1% of the bone are dropped."""
    parts = mesh.split(only_watertight=False)
    if len(parts) <= 1:
        return mesh, 0
    total = len(mesh.faces)
    kept = [p for p in parts if len(p.faces) >= SLIVER_FACES or len(p.faces) >= total * SLIVER_SHARE]
    dropped = sum(len(p.faces) for p in parts) - sum(len(p.faces) for p in kept)
    return trimesh.util.concatenate(kept), dropped


def to_gltf(points):
    return np.asarray(points, dtype=float) @ TO_GLTF.T


def ring_place(bone, placed):
    """Where a missing bone would sit, in glTF's axes (m): see EAR_IN_TEMPORAL; a third molar one tooth's step behind the second molar, along the arch from the first."""
    if bone.startswith("tooth_"):
        quadrant = bone[len("tooth_")]
        second, first = placed[f"tooth_{quadrant}7"], placed[f"tooth_{quadrant}6"]
        middle = lambda v: (v.min(axis=0) + v.max(axis=0)) / 2.0
        return middle(second) + (middle(second) - middle(first))
    stem, side = bone.rsplit("_", 1)
    box = placed["temporal_" + side]
    low, high = box.min(axis=0), box.max(axis=0)
    across, up, forward = EAR_IN_TEMPORAL[stem]
    x = low[0] + across * (high[0] - low[0]) if side == "l" else high[0] - across * (high[0] - low[0])
    return np.array([x, low[1] + up * (high[1] - low[1]), low[2] + forward * (high[2] - low[2])])


def side_of(bone_id):
    return "left" if bone_id.endswith("_l") else "right" if bone_id.endswith("_r") else ""


def features(sacrum, coccyx, origin, normal):
    """The catalogue's landmarks at the joint, placed on the two pieces (source axes, mm): bases, apices and horns."""
    origin, normal = np.asarray(origin), np.asarray(normal)
    found = []
    # The middle of the cut face, where the coccyx's base meets the sacrum's apex: the middle of the cut's outline.
    on = coccyx.vertices[np.abs((coccyx.vertices - origin) @ normal) < 1e-3]
    cap_mid = on.mean(axis=0)
    found.append(("coccyx.base", "coccyx", "", cap_mid))
    found.append(("sacrum.apex", "sacrum", "", cap_mid))
    found.append(("coccyx.apex", "coccyx", "", coccyx.vertices[np.argmin(coccyx.vertices @ normal)]))
    middle_x = cap_mid[0]

    def horns(mesh, landmark, bone, below, above):
        # The back of the body is +Y in the source: the most posterior point in reach of the joint, on each side of the middle.
        height = (mesh.vertices - origin) @ normal
        near = mesh.vertices[(height >= below) & (height <= above)]
        for side, sign in (("left", 1), ("right", -1)):
            half = near[(near[:, 0] - middle_x) * sign > 2.0]
            if len(half):
                found.append((landmark, bone, side, half[np.argmax(half[:, 1])]))

    horns(sacrum, "sacrum.sacral_horn", "sacrum", 0.0, 14.0)
    # The coccygeal horns reach up to meet the sacral horns: each is the coccyx's point nearest its sacral horn, near the joint.
    reach = coccyx.vertices[((coccyx.vertices - origin) @ normal >= -8.0)]
    for _, _, side, sacral in [f for f in found if f[0] == "sacrum.sacral_horn"]:
        found.append(("coccyx.coccygeal_horn", "coccyx", side, reach[np.argmin(np.linalg.norm(reach - sacral, axis=1))]))
    # The base of the sacrum: the middle of the first sacral vertebra's upper surface, the part of the top of its body that faces up.
    v, n = sacrum.vertices, sacrum.vertex_normals
    centre = v.mean(axis=0)
    body = (np.abs(v[:, 0] - middle_x) < 12.0) & (v[:, 1] < centre[1]) & (v[:, 2] >= v[:, 2].max() - 20.0) & (n @ np.array([0.0, 0.0, 1.0]) > 0.6)
    found.append(("sacrum.base", "sacrum", "", v[body].mean(axis=0)))
    return found


def main():
    zip_path, pack, inventory_path, cut_path = sys.argv[1:5]
    report_path = sys.argv[sys.argv.index("--report") + 1] if "--report" in sys.argv else ""
    inventory = json.load(open(inventory_path, encoding="utf-8"))
    cut = json.load(open(cut_path, encoding="utf-8"))
    landmarks = {l["id"]: l for l in json.load(open(os.path.join(pack, "landmarks.json"), encoding="utf-8"))["landmarks"]}
    scene = trimesh.Scene()
    entries, report, points, placed = [], [], [], {}
    with zipfile.ZipFile(zip_path) as z:
        sacrum_piece = coccyx_piece = None
        for e in inventory["bones"]:
            bone = e["id"]
            if e["status"] == "missing":
                stem = "tooth" if bone.startswith("tooth_") else bone.rsplit("_", 1)[0]
                entries.append({"bone": bone, "status": "missing", "why": WHY_MISSING.get(stem, "The source has no mesh of it.")})
                continue
            files = [m["file"] for m in e["meshes"]]
            note = ""
            if e["status"] == "duplicate":
                files = files[:1]
                note = f"The source has it twice over ({', '.join(m['file'] for m in e['meshes'])}, identical): {files[0]} is used."
            if bone in ("sacrum", "coccyx"):
                if sacrum_piece is None:
                    whole = load(z, "FJ3393.obj")
                    sacrum_piece, coccyx_piece = coccyx_cut.pieces(whole, cut["plane"]["origin"], cut["plane"]["normal"])
                mesh = sacrum_piece if bone == "sacrum" else coccyx_piece
                files = ["FJ3393.obj"]
                note = ("The source's sacrum carries the coccyx below its apex: cut there at the sacrococcygeal joint, " if bone == "sacrum"
                        else "Cut from the source's sacrum at the sacrococcygeal joint, ") + "each piece closed where it was cut."
            else:
                mesh = trimesh.util.concatenate([load(z, f) for f in files])
                if e["status"] == "several":
                    note = f"In the source as {len(files)} meshes ({', '.join(m['name'] for m in e['meshes'])}): drawn as one bone."
            mesh, dropped = main_piece(mesh)
            mesh.merge_vertices()
            points_m = to_gltf(mesh.vertices)
            placed[bone] = points_m
            middle = (points_m.min(axis=0) + points_m.max(axis=0)) / 2.0
            # A turn and a scale (no mirror), so the faces keep their winding.
            local = trimesh.Trimesh(points_m - middle, mesh.faces.copy(), process=False)
            transform = np.eye(4)
            transform[:3, 3] = middle
            scene.add_geometry(local, node_name=bone, geom_name=bone, transform=transform)
            entry = {"bone": bone, "status": "present", "node": bone, "source": [f.removesuffix(".obj") for f in files], "fma": e.get("fma") or (e["meshes"][0]["fma"] if e["meshes"] else "")}
            if note:
                entry["note"] = note
            if bone == "coccyx":
                entry["fma"] = "FMA20229"
            entries.append(entry)
            report.append({"bone": bone, "faces": int(len(local.faces)), "slivers": int(dropped)})
        for landmark, bone, side, at in features(sacrum_piece, coccyx_piece, cut["plane"]["origin"], cut["plane"]["normal"]):
            if landmark not in landmarks or landmarks[landmark]["bone"] != bone:
                sys.exit(f"refused: {landmark} is not a landmark of the {bone} in the catalogue")
            point = {"landmark": landmark, "bone": bone}
            if side:
                point["side"] = side
            point["at"] = [round(float(x), 5) for x in to_gltf(at)]
            points.append(point)
    for entry in entries:
        if entry["status"] == "missing":
            entry["at"] = [round(float(x), 5) for x in ring_place(entry["bone"], placed)]
    folder = os.path.join(pack, "skeleton")
    os.makedirs(folder, exist_ok=True)
    glb = trimesh.exchange.gltf.export_glb(scene, include_normals=True)
    with open(os.path.join(folder, "skeleton.glb"), "wb") as f:
        f.write(glb)
    data = {
        "schema": 1,
        "kind": "generic",
        "about": "A generic skeleton: a map of the whole skeleton and a board for its puzzles, made from a reference model, not from bone. It is never listed, studied or measured as a scan.",
        "file": "skeleton.glb",
        "units": "m",
        "axes": "Y up, the body facing +Z, its left +X",
        "source": "BodyParts3D 4.0, the Database Center for Life Science (DBCLS), Research Organization of Information and Systems, Japan: an adult male reference model built from MRI",
        "sourcePage": "https://dbarchive.biosciencedbc.jp/en/bodyparts3d/download.html",
        "licence": "CC BY 4.0",
        "licencePage": "https://dbarchive.biosciencedbc.jp/en/bodyparts3d/lic.html",
        "credit": CREDIT,
        "changes": [
            "Millimetres to metres; Z up and the body facing -Y to Y up and the body facing +Z.",
            "Each bone's vertices about its middle, its node placed there, so that it stands where the source has it.",
            f"Loose slivers beside a bone (pieces of fewer than {SLIVER_FACES} faces and under {int(SLIVER_SHARE * 100)}% of it) dropped.",
            "One of the hyoid's two identical meshes; the sternum's three meshes (manubrium, body, xiphoid process) as one bone.",
            "The sacrum's mesh cut in two at the sacrococcygeal joint, the sacrum and the coccyx, each piece closed where it was cut.",
        ],
        "missingAt": "Where a missing bone would sit, for a ring drawn round it on the map: the ear ossicles in the middle ear, placed on the temporal bone's box; a third molar one tooth's step behind the second molar. Not bone, and not a model of it.",
        "bones": entries,
        "features": points,
    }
    with open(os.path.join(folder, "skeleton.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
        f.write("\n")
    present = sum(1 for e in entries if e["status"] == "present")
    print(f"{present} bones, {len(entries) - present} missing, {len(points)} feature points, {sum(r['faces'] for r in report)} faces, "
          f"{sum(r['slivers'] for r in report)} sliver faces dropped from {sum(1 for r in report if r['slivers'])} bones, glb {len(glb):,} bytes")
    if report_path:
        with open(report_path, "w", encoding="utf-8", newline="\n") as f:
            json.dump(report, f, indent=1)
            f.write("\n")


if __name__ == "__main__":
    main()
