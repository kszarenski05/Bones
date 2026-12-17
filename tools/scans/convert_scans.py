# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Turn the two downloaded scans into .glb files the app can show.

Nothing here adds or reshapes anatomy. The humerus is converted as it is.
The zygomatic bone is only reduced in triangle count for the display mesh.
"""
import sys
import numpy as np
import trimesh

humerus_obj, zygomatic_ply, out_dir = sys.argv[1], sys.argv[2], sys.argv[3]

# ---- Humerus: OBJ + texture -> GLB, no reduction ---------------------------
h = trimesh.load(humerus_obj, process=True, force="mesh")
print("humerus: vertices", len(h.vertices), "triangles", len(h.faces), "visual", h.visual.kind)
_ = h.vertex_normals
h.export(f"{out_dir}/humerus_display.glb", include_normals=True)

# ---- Zygomatic: 7.0M triangles -> display mesh of about 500k ----------------
import fast_simplification
z = trimesh.load(zygomatic_ply, process=False, force="mesh")
before = len(z.faces)
target = 500_000
points, faces = fast_simplification.simplify(
    np.asarray(z.vertices, dtype=np.float32), np.asarray(z.faces, dtype=np.int32),
    target_reduction=1.0 - target / before)
d = trimesh.Trimesh(vertices=points, faces=faces, process=False)
_ = d.vertex_normals
print("zygomatic: triangles", before, "->", len(d.faces), "| extents before", np.round(z.extents, 3), "after", np.round(d.extents, 3))
# How far did reduction move the surface? Sample the reduced mesh and measure to the original vertices.
from scipy.spatial import cKDTree
tree = cKDTree(np.asarray(z.vertices))
dist, _ = tree.query(np.asarray(d.vertices), k=1)
print("zygomatic: reduced-mesh vertices to nearest original vertex, mm: median %.4f, 99th pct %.4f, max %.4f" % (np.median(dist), np.percentile(dist, 99), dist.max()))
d.export(f"{out_dir}/zygomatic_display.glb", include_normals=True)
