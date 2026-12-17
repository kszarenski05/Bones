# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Print the material and mesh summary of a .glb file."""
import json, struct, sys
with open(sys.argv[1], "rb") as f:
    magic, version, length = struct.unpack("<4sII", f.read(12))
    clen, ctype = struct.unpack("<I4s", f.read(8))
    doc = json.loads(f.read(clen))
print("materials:", json.dumps(doc.get("materials"), indent=1))
print("images:", [{k: v for k, v in i.items() if k != "uri"} for i in doc.get("images", [])])
for mesh in doc.get("meshes", []):
    for prim in mesh["primitives"]:
        acc = doc["accessors"]
        print("primitive attributes:", {k: acc[v]["count"] for k, v in prim["attributes"].items()}, "indices:", acc[prim["indices"]]["count"] // 3, "triangles")
