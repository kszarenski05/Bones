# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""
Pictures of BodyParts3D meshes, to look at by eye (step G2): drawn flat-shaded
in the parallel view, nearer faces over farther ones.

    python3 tools/bp3d/look.py <inventory.json> <obj folder> <picture.png> <view> <width> <bone id> [<bone id> ...] [--points <skeleton.json>]

view: front, back, left, right, top, bottom (the source is Z up, the body facing -Y).
A bone id may end in * to take every pack id starting with it (tooth_1* is the upper right teeth).
--points draws the skeleton file's feature points of the bones drawn (taken back to the source's axes), each with its landmark's name.
"""
import json
import sys

import numpy as np
import trimesh
from PIL import Image, ImageDraw

VIEWS = {
    # (the way the eye looks, the screen's up), in the source's axes: X left of the body to right? X is the body's left, -Y its front, Z up.
    "front": (np.array([0, 1, 0]), np.array([0, 0, 1])),
    "back": (np.array([0, -1, 0]), np.array([0, 0, 1])),
    "left": (np.array([-1, 0, 0]), np.array([0, 0, 1])),
    "right": (np.array([1, 0, 0]), np.array([0, 0, 1])),
    "top": (np.array([0, 0, -1]), np.array([0, -1, 0])),
    "bottom": (np.array([0, 0, 1]), np.array([0, 1, 0])),
}


def main():
    inv_path, folder, out, view, width = sys.argv[1:6]
    ids = sys.argv[6:]
    points = []
    if "--points" in ids:
        at = ids.index("--points")
        skeleton = json.load(open(ids[at + 1], encoding="utf-8"))
        ids = ids[:at] + ids[at + 2:]
        for f in skeleton.get("features", []):
            if f["bone"] in ids:
                x, y, z = f["at"]
                points.append((np.array([x, -z, y]) * 1000.0, f["landmark"].split(".", 1)[1] + (" " + f["side"][0].upper() if f.get("side") else "")))
    width = int(width)
    inventory = json.load(open(inv_path, encoding="utf-8"))["bones"]
    files = []
    for want in ids:
        for e in inventory:
            if (want.endswith("*") and e["id"].startswith(want[:-1])) or e["id"] == want:
                files += [m["file"] for m in e["meshes"][:1 if e["status"] == "duplicate" else None]]
    look, up = VIEWS[view]
    right = np.cross(look, up)
    tris, normals = [], []
    for f in files:
        m = trimesh.load(f"{folder}/{f}", process=False)
        tris.append(m.vertices[m.faces])
        normals.append(m.face_normals)
    tris = np.concatenate(tris)
    normals = np.concatenate(normals)
    xs = tris @ right
    ys = tris @ up
    depth = (tris @ look).mean(axis=1)
    lo = np.array([xs.min(), ys.min()])
    hi = np.array([xs.max(), ys.max()])
    span = hi - lo
    height = int(width * span[1] / span[0]) if span[0] > 0 else width
    scale = (width - 20) / span[0]
    if height > 2400:
        height = 2400
        scale = (height - 20) / span[1]
        width = int(span[0] * scale) + 20
    img = Image.new("RGB", (width, height + 20), (20, 22, 26))
    draw = ImageDraw.Draw(img)
    light = -look * 0.8 + up * 0.4 + right * 0.3
    light = light / np.linalg.norm(light)
    shade = np.clip(normals @ light, 0, 1)
    facing = (normals @ -look) > -0.2
    order = np.argsort(-depth)
    px = (xs - lo[0]) * scale + 10
    py = (hi[1] - ys) * scale + 10
    for i in order:
        if not facing[i]:
            continue
        c = int(60 + 180 * shade[i])
        draw.polygon([(px[i, k], py[i, k]) for k in range(3)], fill=(c, c, int(c * 0.93)))
    for at, name in points:
        x, y = (at @ right - lo[0]) * scale + 10, (hi[1] - at @ up) * scale + 10
        draw.ellipse([x - 5, y - 5, x + 5, y + 5], fill=(232, 149, 58), outline=(16, 18, 21))
        draw.text((x + 8, y - 7), name, fill=(232, 149, 58))
    img.save(out)
    print(out, img.size, len(files), "meshes", len(tris), "faces")


if __name__ == "__main__":
    main()
