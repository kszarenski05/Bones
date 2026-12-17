# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
import sys, numpy as np, trimesh
path = sys.argv[1]
m = trimesh.load(path, process=False, force='mesh')
print("file:", path)
print("vertices:", len(m.vertices), "triangles:", len(m.faces))
print("bounds min:", np.round(m.bounds[0], 3), "max:", np.round(m.bounds[1], 3))
print("extents:", np.round(m.extents, 3))
print("watertight:", m.is_watertight)
print("visual kind:", m.visual.kind, "| has uv:", getattr(m.visual, 'uv', None) is not None)
vc = getattr(m.visual, 'vertex_colors', None)
if m.visual.kind == 'vertex' and vc is not None:
    print("vertex colour sample:", vc[:3].tolist(), "distinct:", len(np.unique(vc, axis=0)))
