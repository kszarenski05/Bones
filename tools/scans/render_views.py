# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Render unmirrored orthographic views of a mesh so its anatomy can be checked by eye.

usage: render_views.py <mesh> <out.png> [max_points]
The long axis (first principal axis) is drawn vertically. Four views turn the
bone a quarter turn each time about that axis. Each view is drawn as an
observer would see it (image right = camera right), so nothing is mirrored.
"""
import sys
import numpy as np
import trimesh
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

path, out = sys.argv[1], sys.argv[2]
limit = int(sys.argv[3]) if len(sys.argv) > 3 else 400000
mesh = trimesh.load(path, process=False, force="mesh")
v = np.asarray(mesh.vertices, dtype=np.float64)
n = np.asarray(mesh.vertex_normals, dtype=np.float64)
if len(v) > limit:
    pick = np.random.default_rng(0).choice(len(v), limit, replace=False)
    v, n = v[pick], n[pick]

centre = v.mean(axis=0)
p = v - centre
# Principal axes: columns of `axes`, longest first.
_, _, vt = np.linalg.svd(p[:: max(1, len(p) // 50000)], full_matrices=False)
a0, a1 = vt[0], vt[1]
a2 = np.cross(a0, a1)          # right-handed frame (a0, a1, a2)
print("lengths along principal axes:", [round(float(np.ptp(p @ a)), 1) for a in (a0, a1, a2)])

fig, axs = plt.subplots(1, 4, figsize=(20, 9), facecolor="black")
light_cam = np.array([-0.4, 0.5, -0.75]); light_cam /= np.linalg.norm(light_cam)
for k, ax in enumerate(axs):
    ang = np.pi / 2 * k
    # Camera looks along `forward`, with the long axis up.
    forward = np.cos(ang) * a1 + np.sin(ang) * a2
    up = a0
    right = np.cross(forward, up)
    x, y, depth = p @ right, p @ up, p @ forward
    # Light comes from over the observer's shoulder.
    to_light = -(light_cam[0] * right + light_cam[1] * up + light_cam[2] * forward)
    shade = np.clip(n @ to_light, 0, 1) * 0.85 + 0.15
    facing = (n @ forward) < 0.15           # drop most back-facing points
    order = np.argsort(-depth[facing])       # far points first, near points on top
    ax.scatter(x[facing][order], y[facing][order], c=shade[facing][order], cmap="gray", vmin=0, vmax=1, s=0.6, linewidths=0)
    ax.set_aspect("equal"); ax.set_facecolor("black"); ax.axis("off")
    ax.set_title(f"view {k}: looking along {'+a1' if k==0 else '+a2' if k==1 else '-a1' if k==2 else '-a2'}", color="white")
plt.tight_layout()
plt.savefig(out, dpi=70, facecolor="black")
print("wrote", out)
