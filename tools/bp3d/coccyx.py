# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""
The coccyx cut from the sacrum (step G2b). In BodyParts3D 4.0 the sacrum's
mesh (FJ3393, "Sacrum") carries the coccyx below its apex. This finds the
sacrococcygeal joint, the narrowest cross-section of the tail between the
first coccygeal segment (its widest part, with the transverse processes)
and the sacral apex, and cuts the mesh there with one plane across the
tail's own axis; each piece is capped where it is cut.

    python3 tools/bp3d/coccyx.py <isa_BP3D_4.0_obj_99.zip> <out folder for the two meshes> <cut.json>

Writes sacrum.obj and coccyx.obj (mm, Z up, as the source) to the out folder,
and the cut (its plane, the section's area, each piece's size and faces) to
cut.json, so that it is done again the same way when the skeleton is made.
"""
import json
import os
import sys
import zipfile

import numpy as np
import trimesh

SOURCE = "isa_BP3D_4.0_obj_99/FJ3393.obj"


def section_area(mesh, origin, normal):
    section = mesh.section(plane_origin=origin, plane_normal=normal)
    if section is None:
        return 0.0, 0
    flat, _ = section.to_2D()
    polygons = flat.polygons_full
    return (max(p.area for p in polygons) if polygons else 0.0), len(flat.entities)


def centroid_at(mesh, z):
    section = mesh.section(plane_origin=[0, 0, z], plane_normal=[0, 0, 1])
    flat, to_3d = section.to_2D()
    polygon = max(flat.polygons_full, key=lambda p: p.area)
    return (to_3d @ np.array([polygon.centroid.x, polygon.centroid.y, 0.0, 1.0]))[:3]


def cap(piece, origin, normal):
    """Close the cut: the section where the piece meets the plane, filled with triangles facing out of the piece."""
    section = piece.section(plane_origin=origin, plane_normal=normal)
    flat, to_3d = section.to_2D()
    caps = []
    for polygon in flat.polygons_full:
        vertices, faces = trimesh.creation.triangulate_polygon(polygon)
        flat_v = np.column_stack([vertices, np.zeros(len(vertices)), np.ones(len(vertices))])
        caps.append(trimesh.Trimesh((to_3d @ flat_v.T).T[:, :3], faces, process=False))
    lid = trimesh.util.concatenate(caps)
    # Facing out: away from the piece's own side of the plane.
    inside = piece.vertices.mean(axis=0) - origin
    out = -normal if np.dot(inside, normal) > 0 else normal
    if np.dot(lid.face_normals.mean(axis=0), out) < 0:
        lid.invert()
    return trimesh.util.concatenate([piece, lid])


def pieces(mesh, origin, normal):
    """The source's sacrum cut by the plane: the sacrum above it and the coccyx below, each capped where it is cut."""
    origin, normal = np.asarray(origin, dtype=float), np.asarray(normal, dtype=float)
    sacrum = cap(trimesh.intersections.slice_mesh_plane(mesh, normal, origin), origin, normal)
    coccyx = cap(trimesh.intersections.slice_mesh_plane(mesh, -normal, origin), origin, -normal)
    return sacrum, coccyx


def main():
    zip_path, out_folder, cut_path = sys.argv[1:4]
    with zipfile.ZipFile(zip_path) as z:
        text = z.read(SOURCE).decode("utf-8", "replace")
    header = [line for line in text.splitlines() if line.startswith("#")]
    mesh = trimesh.load(trimesh.util.wrap_as_stream(text), file_type="obj", process=True)
    tip = mesh.vertices[:, 2].min()
    # The tail's axis near the joint, from the middles of its sections 24 to 44 mm above the tip.
    middles = np.array([centroid_at(mesh, tip + dz) for dz in np.arange(24, 46, 2.0)])
    centre = middles.mean(axis=0)
    axis = np.linalg.svd(middles - centre)[2][0]
    axis = axis if axis[2] > 0 else -axis
    # The first coccygeal segment is the widest part of the lowest 30 mm; the joint is the narrowest section above it, below the sacrum widening again.
    steps = np.arange(-24.0, 12.0, 0.25)
    areas = [section_area(mesh, centre + axis * t, axis)[0] for t in steps]
    low = [i for i, t in enumerate(steps) if (centre + axis * t)[2] - tip <= 30]
    widest = max(low, key=lambda i: areas[i])
    above = [i for i in range(widest, len(steps)) if areas[i] > 0]
    joint = min(above, key=lambda i: areas[i])
    origin = centre + axis * steps[joint]
    area, loops = section_area(mesh, origin, axis)
    if loops != 1:
        sys.exit(f"refused: the joint's section has {loops} outlines, not one: look at the mesh before cutting")
    sacrum, coccyx = pieces(mesh, origin, axis)
    os.makedirs(out_folder, exist_ok=True)
    note = ["# Cut from BodyParts3D 4.0 FJ3393 (Sacrum) at the sacrococcygeal joint for Bones; the cut face is capped. Its header follows."]
    for name, piece in (("sacrum", sacrum), ("coccyx", coccyx)):
        with open(os.path.join(out_folder, name + ".obj"), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(note + header) + "\n")
            f.write(trimesh.exchange.obj.export_obj(piece, include_normals=False, include_texture=False, header=None))
    result = {
        "source": "BodyParts3D 4.0, " + SOURCE + " (Sacrum, FMA16202)",
        "units": "mm, Z up (the source's own)",
        "plane": {"origin": [round(float(x), 3) for x in origin], "normal": [round(float(x), 4) for x in axis]},
        "aboveTheTipMm": round(float(origin[2] - tip), 1),
        "sectionAreaMm2": round(area, 1),
        "firstCoccygealSegmentAreaMm2": round(areas[widest], 1),
        "pieces": {
            name: {"faces": int(len(piece.faces)), "sizeMm": [round(float(x), 1) for x in piece.extents], "capFaces": int(len(piece.faces) - len(trimesh.intersections.slice_mesh_plane(mesh, n, origin).faces))}
            for name, piece, n in (("sacrum", sacrum, axis), ("coccyx", coccyx, -axis))
        },
        "how": "The narrowest section across the tail's own axis between the first coccygeal segment's widest part and the sacrum; one plane; each piece capped.",
    }
    with open(cut_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(result, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print(json.dumps(result, indent=1))


if __name__ == "__main__":
    main()
