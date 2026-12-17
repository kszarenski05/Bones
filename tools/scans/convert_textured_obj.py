# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Convert a textured OBJ scan to a .glb the app can show, without reshaping it.

usage: convert_textured_obj.py <scan.obj> <texture image> <out.glb> [--max-texture N]

- Geometry and texture coordinates are copied as they are.
- Surface normals are taken from the file when it has them; otherwise they are
  computed from the scan's own triangles.
- The texture is shown as captured: any colour multiplier in the .mtl file is
  ignored. With --max-texture the image is scaled down (never up) for display.
- The material is written as a plain non-metal so the bone is lit like bone.
"""
import sys
import numpy as np
import trimesh
from PIL import Image

Image.MAX_IMAGE_PIXELS = None
args = sys.argv[1:]
max_texture = None
if "--max-texture" in args:
    i = args.index("--max-texture")
    max_texture = int(args[i + 1])
    del args[i:i + 2]
obj_path, texture_path, out_path = args

# Read the OBJ directly so positions, texture coordinates and normals are taken
# exactly as written, corner by corner.
v, vt, vn, corners = [], [], [], []
with open(obj_path, "r", errors="ignore") as handle:
    for line in handle:
        if line.startswith("v "):
            v.append(line.split()[1:4])
        elif line.startswith("vt "):
            vt.append(line.split()[1:3])
        elif line.startswith("vn "):
            vn.append(line.split()[1:4])
        elif line.startswith("f "):
            parts = [c.split("/") for c in line.split()[1:]]
            for k in range(1, len(parts) - 1):          # split polygons into triangles
                for c in (parts[0], parts[k], parts[k + 1]):
                    vi = int(c[0])
                    ti = int(c[1]) if len(c) > 1 and c[1] else 0
                    ni = int(c[2]) if len(c) > 2 and c[2] else 0
                    corners.append((vi, ti, ni))
v = np.asarray(v, dtype=np.float64)
vt = np.asarray(vt, dtype=np.float64) if vt else np.zeros((0, 2))
vn = np.asarray(vn, dtype=np.float64) if vn else np.zeros((0, 3))
corners = np.asarray(corners, dtype=np.int64)
for column, count in ((0, len(v)), (1, len(vt)), (2, len(vn))):   # negative indices count from the end
    negative = corners[:, column] < 0
    corners[negative, column] += count + 1
vi, ti, ni = corners[:, 0] - 1, corners[:, 1] - 1, corners[:, 2] - 1
faces = np.arange(len(corners)).reshape(-1, 3)
pos = v[vi]
uv = vt[ti] if len(vt) and (ti >= 0).all() else np.zeros((len(corners), 2))
file_has_normals = len(vn) > 0 and (ni >= 0).all()

if file_has_normals:
    normals = vn[ni]
    normal_source = "from the file"
else:
    # Average the triangle normals around each scanned point, weighted by triangle area.
    tri = v[vi.reshape(-1, 3)]
    face_normal = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])   # length = 2 x area
    summed = np.zeros((len(v), 3))
    for corner in range(3):
        np.add.at(summed, vi.reshape(-1, 3)[:, corner], face_normal)
    length = np.linalg.norm(summed, axis=1, keepdims=True)
    summed = summed / np.where(length > 0, length, 1.0)
    normals = summed[vi]
    normal_source = "computed from the scan's triangles"

# Merge corners that are identical in position, texture coordinate and normal.
packed = np.hstack([pos, uv, normals]).astype(np.float32)
unique, inverse = np.unique(packed, axis=0, return_inverse=True)
inverse = inverse.reshape(-1)
new_faces = inverse[faces]

image = Image.open(texture_path)
original_size = image.size
if max_texture and max(image.size) > max_texture:
    scale = max_texture / max(image.size)
    size = (round(image.size[0] * scale), round(image.size[1] * scale))
    resized = image.convert("RGB").resize(size, Image.LANCZOS)
    tmp = out_path + ".texture.jpg"
    resized.save(tmp, "JPEG", quality=95)
    image = Image.open(tmp)

material = trimesh.visual.material.PBRMaterial(
    baseColorTexture=image, baseColorFactor=[255, 255, 255, 255],
    metallicFactor=0.0, roughnessFactor=0.75)
out = trimesh.Trimesh(vertices=unique[:, 0:3], faces=new_faces, vertex_normals=unique[:, 5:8], process=False)
out.visual = trimesh.visual.TextureVisuals(uv=unique[:, 3:5], material=material)
out.export(out_path, include_normals=True)

print(f"triangles {len(new_faces)} (source {len(faces)}), vertices {len(unique)}, normals {normal_source}")
print(f"extents {np.round(out.extents, 2)}, texture {original_size} -> {image.size}")
