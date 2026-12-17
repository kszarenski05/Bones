# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Six unmirrored orthographic views of a mesh: along + and - each principal axis."""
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
rng = np.random.default_rng(1)
if len(v) > 500000:
    pick = rng.choice(len(v), 500000, replace=False)
    v, n = v[pick], n[pick]
p = v - v.mean(axis=0)
_, _, vt = np.linalg.svd(p[::10], full_matrices=False)
a0, a1 = vt[0], vt[1]
a2 = np.cross(a0, a1)
np.save(out + ".axes.npy", np.stack([a0, a1, a2]))
print("extent along a0,a1,a2:", [round(float(np.ptp(p @ a)), 1) for a in (a0, a1, a2)])
# (forward, up) pairs. right = forward x up.
views = [("look +a2, up a0", a2, a0), ("look -a2, up a0", -a2, a0),
         ("look +a1, up a0", a1, a0), ("look -a1, up a0", -a1, a0),
         ("look +a0, up a1", a0, a1), ("look -a0, up a1", -a0, a1)]
fig, axs = plt.subplots(2, 3, figsize=(18, 12), facecolor="black")
for ax, (label, forward, up) in zip(axs.ravel(), views):
    right = np.cross(forward, up)
    x, y, depth = p @ right, p @ up, p @ forward
    to_light = -0.45 * right + 0.45 * up - 0.77 * forward
    to_light /= np.linalg.norm(to_light)
    shade = np.clip(n @ to_light, 0, 1) ** 0.8 * 0.9 + 0.1
    facing = (n @ forward) < 0.1
    order = np.argsort(-depth[facing])
    ax.scatter(x[facing][order], y[facing][order], c=shade[facing][order], cmap="gray", vmin=0, vmax=1, s=1.6, linewidths=0)
    ax.set_aspect("equal"); ax.set_facecolor("black"); ax.axis("off")
    ax.set_title(label + "   (image right = forward x up)", color="white")
plt.tight_layout()
plt.savefig(out, dpi=70, facecolor="black")
print("wrote", out)
