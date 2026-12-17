# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Close-up, unmirrored views of the two ends of a long bone (see render_views.py)."""
import sys
import numpy as np
import trimesh
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

path, out = sys.argv[1], sys.argv[2]
mesh = trimesh.load(path, process=False, force="mesh")
v = np.asarray(mesh.vertices, dtype=np.float64)
n = np.asarray(mesh.vertex_normals, dtype=np.float64)
centre = v.mean(axis=0)
p = v - centre
_, _, vt = np.linalg.svd(p[:: max(1, len(p) // 50000)], full_matrices=False)
a0, a1 = vt[0], vt[1]
a2 = np.cross(a0, a1)
h = p @ a0
lo, hi = h.min(), h.max()
fig, axs = plt.subplots(2, 4, figsize=(20, 11), facecolor="black")
names = ["+a1", "+a2", "-a1", "-a2"]
for row, (label, mask) in enumerate([("top end", h > hi - 0.24 * (hi - lo)), ("bottom end", h < lo + 0.24 * (hi - lo))]):
    for k in range(4):
        ax = axs[row][k]
        ang = np.pi / 2 * k
        forward = np.cos(ang) * a1 + np.sin(ang) * a2
        up = a0
        right = np.cross(forward, up)
        q, m = p[mask], n[mask]
        x, y, depth = q @ right, q @ up, q @ forward
        to_light = 0.45 * right - 0.45 * up - 0.77 * forward   # upper-left, behind the observer... see sign below
        to_light = -0.45 * right + 0.45 * up - 0.77 * forward   # light from the observer's upper left
        to_light /= np.linalg.norm(to_light)
        shade = np.clip(m @ to_light, 0, 1) ** 0.8 * 0.9 + 0.1
        facing = (m @ forward) < 0.1
        order = np.argsort(-depth[facing])
        ax.scatter(x[facing][order], y[facing][order], c=shade[facing][order], cmap="gray", vmin=0, vmax=1, s=3.0, linewidths=0)
        ax.set_aspect("equal"); ax.set_facecolor("black"); ax.axis("off")
        ax.set_title(f"{label}, view {k} (looking along {names[k]})", color="white")
plt.tight_layout()
plt.savefig(out, dpi=75, facecolor="black")
print("wrote", out)
