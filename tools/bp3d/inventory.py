# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""
The generic skeleton's inventory (step G2): every bone and tooth of the pack's
bones.json matched to its mesh in BodyParts3D 4.0 (the IS-A set), by the
English name in each OBJ file's header.

    python3 tools/bp3d/inventory.py <bones.json> <isa_BP3D_4.0_obj_99.zip> <out folder>

Writes <out>/inventory.json: for each pack entry its id, kind, side, status and
meshes (file, FMA concept id, English name, bounds in mm, volume in cm3), and
the meshes of bones the pack does not list. Status is one of:
  present         one mesh
  several         more than one mesh, all of this bone (the sternum's three parts)
  duplicate       two identical meshes (same bounds and volume): one is used
  inside-another  no mesh of its own; part of another bone's mesh (the coccyx in the sacrum)
  missing         no mesh at all
Reads the zip directly; nothing is unpacked.
"""
import json
import re
import sys
import zipfile

ORDINAL = ["", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth"]
SIDE = {"l": "left", "r": "right"}
FINGER = {1: "thumb", 2: "index finger", 3: "middle finger", 4: "ring finger", 5: "little finger"}
TOE = {1: "big toe", 2: "second toe", 3: "third toe", 4: "fourth toe", 5: "little toe"}
# FDI: quadrant 1 upper right, 2 upper left, 3 lower left, 4 lower right; position 1 central incisor to 8 third molar.
QUADRANT = {1: ("upper", "right"), 2: ("upper", "left"), 3: ("lower", "left"), 4: ("lower", "right")}
TOOTH = {1: "central secondary incisor tooth", 2: "lateral secondary incisor tooth", 3: "secondary canine tooth",
         4: "first secondary premolar tooth", 5: "second secondary premolar tooth", 6: "first secondary molar tooth",
         7: "second secondary molar tooth", 8: "third secondary molar tooth"}
PAIRED = {"parietal": "parietal bone", "temporal": "temporal bone", "maxilla": "maxilla", "zygomatic": "zygomatic bone",
          "nasal": "nasal bone", "lacrimal": "lacrimal bone", "palatine": "palatine bone", "inferior_nasal_concha": "inferior nasal concha",
          "clavicle": "clavicle", "scapula": "scapula", "humerus": "humerus", "radius": "radius", "ulna": "ulna",
          "scaphoid": "scaphoid", "lunate": "lunate", "triquetrum": "triquetral", "pisiform": "pisiform", "trapezium": "trapezium",
          "trapezoid": "trapezoid", "capitate": "capitate", "hamate": "hamate", "hip_bone": "hip bone", "femur": "femur",
          "patella": "patella", "tibia": "tibia", "fibula": "fibula", "talus": "talus", "calcaneus": "calcaneus",
          "cuboid": "cuboid bone", "medial_cuneiform": "medial cuneiform bone", "intermediate_cuneiform": "intermediate cuneiform bone",
          "lateral_cuneiform": "lateral cuneiform bone", "malleus": "malleus", "incus": "incus", "stapes": "stapes"}
SINGLE = {"frontal": "Frontal bone", "occipital": "Occipital bone", "sphenoid": "Sphenoid bone", "ethmoid": "Ethmoid", "mandible": "Mandible",
          "vomer": "Vomer", "hyoid": "Hyoid bone", "c1_atlas": "Atlas", "c2_axis": "Axis", "sacrum": "Sacrum", "coccyx": "Coccyx"}
SEVERAL = {"sternum": ["Manubrium", "Body of sternum", "Xiphoid process"]}
INSIDE = {"coccyx": ("sacrum", "No mesh of its own: its segments are inside the sacrum's mesh, below the sacral apex (to be cut at the sacrococcygeal joint, step G2b).")}
EXTRA_NAMES = ["Sesamoid bone of left foot", "Sesamoid bone of right foot"]
# The coccyx and the sacrum after the cut (step G2b, tools/bp3d/coccyx.py): FMA ids (the coccyx's from FIPAT's TA98 page, the source has no coccyx), and notes.
CUT = {
    "sacrum": {"fma": "FMA16202", "cut": "cut.json", "note": "The source's sacrum mesh carries the coccyx below the sacral apex; it is cut at the sacrococcygeal joint (cut.json) and the sacrum is the part above, capped."},
    "coccyx": {"fma": "FMA20229", "cut": "cut.json", "note": "Cut from the source's sacrum mesh at the sacrococcygeal joint (cut.json), capped. Four segments can be made out (the number varies from three to five in people); the lowest two are small and hard to tell apart in this mesh."},
}


def cap(text):
    return text[:1].upper() + text[1:]


def names_for(bone_id):
    """The English name(s) BodyParts3D gives a pack bone or tooth."""
    if bone_id in SEVERAL:
        return SEVERAL[bone_id]
    if bone_id in SINGLE:
        return [SINGLE[bone_id]]
    m = re.fullmatch(r"tooth_(\d)(\d)", bone_id)
    if m:
        jaw, side = QUADRANT[int(m.group(1))]
        return [f"{cap(side)} {jaw} {TOOTH[int(m.group(2))]}"]
    m = re.fullmatch(r"([cltCLT])(\d+)", bone_id)
    if m:
        region = {"c": "cervical", "t": "thoracic", "l": "lumbar"}[m.group(1).lower()]
        return [f"{cap(ORDINAL[int(m.group(2))])} {region} vertebra"]
    m = re.fullmatch(r"(.+)_([lr])", bone_id)
    if not m:
        return []
    stem, side = m.group(1), SIDE[m.group(2)]
    if stem in PAIRED:
        return [f"{cap(side)} {PAIRED[stem]}"]
    if stem == "navicular":
        return [f"Navicular bone of {side} foot"]
    r = re.fullmatch(r"rib_(\d+)", stem)
    if r:
        return [f"{cap(side)} {ORDINAL[int(r.group(1))]} rib"]
    r = re.fullmatch(r"(metacarpal|metatarsal)_(\d)", stem)
    if r:
        return [f"{cap(side)} {ORDINAL[int(r.group(2))]} {r.group(1)} bone"]
    r = re.fullmatch(r"(hand|foot)_(proximal|middle|distal)_phalanx_(\d)", stem)
    if r:
        digit = (FINGER if r.group(1) == "hand" else TOE)[int(r.group(3))]
        return [f"{cap(r.group(2))} phalanx of {side} {digit}"]
    return []


def read_headers(zip_path):
    """Each OBJ file's header: file id, FMA concept id, English name, bounds (mm) and volume (cm3)."""
    meshes = []
    with zipfile.ZipFile(zip_path) as z:
        for info in z.infolist():
            if not info.filename.endswith(".obj"):
                continue
            head = {}
            with z.open(info) as f:
                for raw in f:
                    line = raw.decode("utf-8", "replace").strip()
                    if not line.startswith("#"):
                        break
                    m = re.match(r"#\s*([^:]+?)\s*:\s*(.*)", line)
                    if m:
                        head[m.group(1)] = m.group(2)
            nums = [float(x) for x in re.findall(r"-?\d+(?:\.\d+)?", head.get("Bounds(mm)", ""))]
            meshes.append({
                "file": info.filename.split("/")[-1],
                "fma": head.get("Concept ID", ""),
                "name": head.get("English name", ""),
                "boundsMm": [nums[:3], nums[3:6]] if len(nums) == 6 else [],
                "volumeCm3": float(head["Volume(cm3)"]) if head.get("Volume(cm3)") else None,
            })
    return meshes


def size(mesh):
    lo, hi = mesh["boundsMm"]
    return [round(hi[i] - lo[i], 1) for i in range(3)]


def main():
    bones_path, zip_path, out = sys.argv[1], sys.argv[2], sys.argv[3]
    bones = json.load(open(bones_path, encoding="utf-8"))["bones"]
    import os
    landmarks_path = os.path.join(os.path.dirname(bones_path), "landmarks.json")
    landmarks = json.load(open(landmarks_path, encoding="utf-8"))["landmarks"] if os.path.exists(landmarks_path) else []
    meshes = read_headers(zip_path)
    by_name = {}
    for mesh in meshes:
        by_name.setdefault(mesh["name"], []).append(mesh)
    entries, used = [], set()
    for bone in bones:
        wanted = names_for(bone["id"])
        found = [m for name in wanted for m in by_name.get(name, [])]
        entry = {"id": bone["id"], "kind": bone["kind"], "side": bone["side"], "names": wanted}
        if bone["id"] in INSIDE and not found:
            entry["status"] = "inside-another"
            entry["inside"], entry["note"] = INSIDE[bone["id"]]
        elif not found:
            entry["status"] = "missing"
        elif len(found) > 1 and len(wanted) == 1:
            same = all(m["boundsMm"] == found[0]["boundsMm"] and m["volumeCm3"] == found[0]["volumeCm3"] for m in found)
            entry["status"] = "duplicate" if same else "several"
            if same:
                entry["note"] = f"{len(found)} identical meshes (same bounds and volume): {found[0]['file']} is used."
        else:
            entry["status"] = "several" if len(found) > 1 else "present"
        entry["meshes"] = [dict(m, sizeMm=size(m)) for m in found]
        if bone["id"] in CUT:
            entry.update(CUT[bone["id"]])
            entry["landmarks"] = [l["id"] for l in landmarks if l.get("bone") == bone["id"]]
        used.update(m["file"] for m in found)
        entries.append(entry)
    extras = [dict(m, sizeMm=size(m)) for name in EXTRA_NAMES for m in by_name.get(name, [])]
    counts = {}
    for e in entries:
        counts[e["status"]] = counts.get(e["status"], 0) + 1
    result = {
        "source": "BodyParts3D 4.0 (Database Center for Life Science), IS-A set isa_BP3D_4.0_obj_99.zip; CC BY 4.0",
        "units": "mm, Z up (the source's own)",
        "counts": counts,
        "bones": entries,
        "notInThePack": {"note": "Bones in the source that the pack's 206 do not list.", "meshes": extras},
        "mSuffix": "An FJ id ending in M is a left-side mesh mirrored from the right one; it is used only for soft tissue (muscles, vessels); no bone or tooth file has it.",
    }
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "inventory.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(result, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print(json.dumps(counts))
    for e in entries:
        if e["status"] != "present":
            print(e["id"], e["status"], [m["file"] for m in e["meshes"]])
    print("bone or tooth files ending in M:", [f for f in sorted(used) if f.endswith("M.obj")])


if __name__ == "__main__":
    main()
