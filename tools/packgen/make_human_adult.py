# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Writes the bone list for the human-adult content pack.

Run from anywhere:  python make_human_adult.py <path to packs/human-adult>

It writes pack.json, bones.json, groups.json and strings/en.json. It never
touches specimens.json, landmarks.json, joints.json, facts.json or any mesh
(it makes each, empty, only when it is missing), so scan
records are safe when the list is regenerated.

The names here are a draft from standard anatomical terminology and still
need review by a qualified anatomist before release.
"""
import json
import os
import sys

ROMAN = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII"]
ORDINAL = ["", "First", "Second", "Third", "Fourth", "Fifth"]

bones = []      # records for bones.json
strings = {}    # key -> English text


def add(bone_id, name, latin, groups, side="midline", kind="bone", **attributes):
    bones.append({
        "id": bone_id,
        "kind": kind,
        "side": side,
        "latin": latin,
        "groups": groups,
        "attributes": {k: str(v) for k, v in attributes.items()},
    })
    strings["bone." + bone_id] = name


def pair(bone_id, name, latin, groups, **attributes):
    add(bone_id + "_l", name, latin, groups, side="left", **attributes)
    add(bone_id + "_r", name, latin, groups, side="right", **attributes)


# ---- Groups: (id, parent, English name) in display order -------------------
GROUPS = [
    ("skeleton", None, "Skeleton"),
    ("axial", "skeleton", "Axial skeleton"),
    ("skull", "axial", "Skull"),
    ("neurocranium", "skull", "Cranial bones"),
    ("viscerocranium", "skull", "Facial bones"),
    ("ossicles", "axial", "Auditory ossicles"),
    ("hyoid", "axial", "Hyoid"),
    ("vertebral_column", "axial", "Vertebral column"),
    ("cervical", "vertebral_column", "Cervical vertebrae"),
    ("thoracic", "vertebral_column", "Thoracic vertebrae"),
    ("lumbar", "vertebral_column", "Lumbar vertebrae"),
    ("sacrococcygeal", "vertebral_column", "Sacrum and coccyx"),
    ("thorax", "axial", "Thoracic cage"),
    ("ribs", "thorax", "Ribs"),
    ("appendicular", "skeleton", "Appendicular skeleton"),
    ("upper_limb", "appendicular", "Upper limb"),
    ("shoulder_girdle", "upper_limb", "Shoulder girdle"),
    ("arm", "upper_limb", "Arm and forearm"),
    ("hand", "upper_limb", "Hand"),
    ("carpals", "hand", "Carpal bones"),
    ("metacarpals", "hand", "Metacarpals"),
    ("hand_phalanges", "hand", "Phalanges of the hand"),
    ("lower_limb", "appendicular", "Lower limb"),
    ("pelvic_girdle", "lower_limb", "Pelvic girdle"),
    ("leg", "lower_limb", "Thigh and leg"),
    ("foot", "lower_limb", "Foot"),
    ("tarsals", "foot", "Tarsal bones"),
    ("metatarsals", "foot", "Metatarsals"),
    ("foot_phalanges", "foot", "Phalanges of the foot"),
    ("dentition", None, "Teeth"),
    ("upper_teeth", "dentition", "Upper teeth"),
    ("lower_teeth", "dentition", "Lower teeth"),
    ("sets", None, "Study sets"),
    ("pelvis", "sets", "Pelvis"),
    ("incisors", "sets", "Incisors"),
    ("canines", "sets", "Canines"),
    ("premolars", "sets", "Premolars"),
    ("molars", "sets", "Molars"),
]

# ---- Skull: 8 cranial + 14 facial = 22 ------------------------------------
add("frontal", "Frontal bone", "Os frontale", ["neurocranium"])
add("occipital", "Occipital bone", "Os occipitale", ["neurocranium"])
add("sphenoid", "Sphenoid bone", "Os sphenoidale", ["neurocranium"])
add("ethmoid", "Ethmoid bone", "Os ethmoidale", ["neurocranium"])
pair("parietal", "Parietal bone", "Os parietale", ["neurocranium"])
pair("temporal", "Temporal bone", "Os temporale", ["neurocranium"])

add("mandible", "Mandible", "Mandibula", ["viscerocranium"])
add("vomer", "Vomer", "Vomer", ["viscerocranium"])
pair("maxilla", "Maxilla", "Maxilla", ["viscerocranium"])
pair("zygomatic", "Zygomatic bone", "Os zygomaticum", ["viscerocranium"])
pair("nasal", "Nasal bone", "Os nasale", ["viscerocranium"])
pair("lacrimal", "Lacrimal bone", "Os lacrimale", ["viscerocranium"])
pair("palatine", "Palatine bone", "Os palatinum", ["viscerocranium"])
pair("inferior_nasal_concha", "Inferior nasal concha", "Concha nasalis inferior", ["viscerocranium"])

# ---- Auditory ossicles: 6 --------------------------------------------------
pair("malleus", "Malleus", "Malleus", ["ossicles"])
pair("incus", "Incus", "Incus", ["ossicles"])
pair("stapes", "Stapes", "Stapes", ["ossicles"])

# ---- Hyoid: 1 --------------------------------------------------------------
add("hyoid", "Hyoid bone", "Os hyoideum", ["hyoid"])

# ---- Vertebral column: 7 + 12 + 5 + sacrum + coccyx = 26 -------------------
add("c1_atlas", "Atlas (C1)", "Atlas", ["cervical"], level="C1")
add("c2_axis", "Axis (C2)", "Axis", ["cervical"], level="C2")
for n in range(3, 8):
    add(f"c{n}", f"C{n} vertebra", f"Vertebra cervicalis {ROMAN[n]}", ["cervical"], level=f"C{n}")
for n in range(1, 13):
    add(f"t{n}", f"T{n} vertebra", f"Vertebra thoracica {ROMAN[n]}", ["thoracic"], level=f"T{n}")
for n in range(1, 6):
    add(f"l{n}", f"L{n} vertebra", f"Vertebra lumbalis {ROMAN[n]}", ["lumbar"], level=f"L{n}")
add("sacrum", "Sacrum", "Os sacrum", ["sacrococcygeal", "pelvis"])
add("coccyx", "Coccyx", "Os coccygis", ["sacrococcygeal", "pelvis"])

# ---- Thoracic cage: sternum + 24 ribs = 25 ---------------------------------
add("sternum", "Sternum", "Sternum", ["thorax"])
for n in range(1, 13):
    pair(f"rib_{n}", f"Rib {n}", f"Costa {ROMAN[n]}", ["ribs"], number=n)

# ---- Shoulder girdle and arm: 4 + 6 ----------------------------------------
pair("clavicle", "Clavicle", "Clavicula", ["shoulder_girdle"])
pair("scapula", "Scapula", "Scapula", ["shoulder_girdle"])
pair("humerus", "Humerus", "Humerus", ["arm"])
pair("radius", "Radius", "Radius", ["arm"])
pair("ulna", "Ulna", "Ulna", ["arm"])

# ---- Hand: 8 carpals + 5 metacarpals + 14 phalanges = 27 per side ----------
for bone_id, name, latin in [
    ("scaphoid", "Scaphoid", "Os scaphoideum"),
    ("lunate", "Lunate", "Os lunatum"),
    ("triquetrum", "Triquetrum", "Os triquetrum"),
    ("pisiform", "Pisiform", "Os pisiforme"),
    ("trapezium", "Trapezium", "Os trapezium"),
    ("trapezoid", "Trapezoid", "Os trapezoideum"),
    ("capitate", "Capitate", "Os capitatum"),
    ("hamate", "Hamate", "Os hamatum"),
]:
    pair(bone_id, name, latin, ["carpals"])

for n in range(1, 6):
    pair(f"metacarpal_{n}", f"{ORDINAL[n]} metacarpal", f"Os metacarpale {ROMAN[n]}", ["metacarpals"], digit=n)

FINGERS = ["", "thumb", "index finger", "middle finger", "ring finger", "little finger"]
for row, latin_row, digits in [
    ("proximal", "proximalis", range(1, 6)),
    ("middle", "media", range(2, 6)),      # the thumb has no middle phalanx
    ("distal", "distalis", range(1, 6)),
]:
    for n in digits:
        pair(f"hand_{row}_phalanx_{n}",
             f"{row.capitalize()} phalanx of the {FINGERS[n]}",
             f"Phalanx {latin_row} digiti {ROMAN[n]} manus",
             ["hand_phalanges"], digit=n, row=row)

# ---- Pelvic girdle and leg: 2 + 8 ------------------------------------------
pair("hip_bone", "Hip bone", "Os coxae", ["pelvic_girdle", "pelvis"])
pair("femur", "Femur", "Femur", ["leg"])
pair("patella", "Patella", "Patella", ["leg"])
pair("tibia", "Tibia", "Tibia", ["leg"])
pair("fibula", "Fibula", "Fibula", ["leg"])

# ---- Foot: 7 tarsals + 5 metatarsals + 14 phalanges = 26 per side ----------
for bone_id, name, latin in [
    ("talus", "Talus", "Talus"),
    ("calcaneus", "Calcaneus", "Calcaneus"),
    ("navicular", "Navicular", "Os naviculare"),
    ("cuboid", "Cuboid", "Os cuboideum"),
    ("medial_cuneiform", "Medial cuneiform", "Os cuneiforme mediale"),
    ("intermediate_cuneiform", "Intermediate cuneiform", "Os cuneiforme intermedium"),
    ("lateral_cuneiform", "Lateral cuneiform", "Os cuneiforme laterale"),
]:
    pair(bone_id, name, latin, ["tarsals"])

for n in range(1, 6):
    pair(f"metatarsal_{n}", f"{ORDINAL[n]} metatarsal", f"Os metatarsale {ROMAN[n]}", ["metatarsals"], digit=n)

TOES = ["", "great toe", "second toe", "third toe", "fourth toe", "little toe"]
for row, latin_row, digits in [
    ("proximal", "proximalis", range(1, 6)),
    ("middle", "media", range(2, 6)),      # the great toe has no middle phalanx
    ("distal", "distalis", range(1, 6)),
]:
    for n in digits:
        pair(f"foot_{row}_phalanx_{n}",
             f"{row.capitalize()} phalanx of the {TOES[n]}",
             f"Phalanx {latin_row} digiti {ROMAN[n]} pedis",
             ["foot_phalanges"], digit=n, row=row)

bone_count = len(bones)

# ---- Teeth: 32 permanent teeth, FDI two-digit numbering --------------------
# Quadrant 1 upper right, 2 upper left, 3 lower left, 4 lower right.
# Position 1 is the central incisor, 8 the third molar.
TOOTH = [
    None,
    ("Central incisor", "Dens incisivus medialis", "incisor", "incisors"),
    ("Lateral incisor", "Dens incisivus lateralis", "incisor", "incisors"),
    ("Canine", "Dens caninus", "canine", "canines"),
    ("First premolar", "Dens premolaris primus", "premolar", "premolars"),
    ("Second premolar", "Dens premolaris secundus", "premolar", "premolars"),
    ("First molar", "Dens molaris primus", "molar", "molars"),
    ("Second molar", "Dens molaris secundus", "molar", "molars"),
    ("Third molar", "Dens molaris tertius", "molar", "molars"),
]
QUADRANT = {
    1: ("upper", "right", lambda p: 9 - p),     # 18..11 -> Universal 1..8
    2: ("upper", "left", lambda p: 8 + p),      # 21..28 -> Universal 9..16
    3: ("lower", "left", lambda p: 25 - p),     # 38..31 -> Universal 17..24
    4: ("lower", "right", lambda p: 24 + p),    # 41..48 -> Universal 25..32
}
for quadrant in (1, 2, 3, 4):
    arch, side, universal = QUADRANT[quadrant]
    for position in range(1, 9):
        name, latin, tooth_type, set_group = TOOTH[position]
        add(f"tooth_{quadrant}{position}",
            f"{arch.capitalize()} {side} {name.lower()}",
            latin,
            [f"{arch}_teeth", set_group],
            side=side, kind="tooth",
            fdi=f"{quadrant}{position}", universal=universal(position),
            arch=arch, quadrant=quadrant, type=tooth_type)

tooth_count = len(bones) - bone_count

# ---- Strings ---------------------------------------------------------------
for group_id, _, name in GROUPS:
    strings["group." + group_id] = name
strings["side.left"] = "left"
strings["side.right"] = "right"
strings["side.midline"] = "midline"


def write(path, value):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(value, handle, indent=2, ensure_ascii=False)
        handle.write("\n")


def main():
    if len(sys.argv) != 2:
        sys.exit("usage: make_human_adult.py <path to packs/human-adult>")
    out = sys.argv[1]

    assert bone_count == 206, bone_count
    assert tooth_count == 32, tooth_count
    assert len({b["id"] for b in bones}) == len(bones), "repeated bone id"

    write(os.path.join(out, "pack.json"), {
        "schema": 1,
        "id": "human-adult",
        "title": "Human skeleton",
        "species": "Homo sapiens",
        "version": "0.1.0",
        "language": "en",
        "notes": "Bone list drafted from standard anatomical terminology. Not yet reviewed by an anatomist.",
    })
    write(os.path.join(out, "bones.json"), {"bones": bones})
    write(os.path.join(out, "groups.json"), {
        "groups": [{"id": g, "parent": p, "order": i} for i, (g, p, _) in enumerate(GROUPS)],
    })
    write(os.path.join(out, "strings", "en.json"), strings)

    # Create the record files only if they are missing; never overwrite scan records.
    for name, key in [("specimens.json", "specimens"), ("landmarks.json", "landmarks"), ("joints.json", "joints"), ("facts.json", "facts")]:
        path = os.path.join(out, name)
        if not os.path.exists(path):
            write(path, {key: []})

    print(f"{bone_count} bones and {tooth_count} teeth written to {out}")


if __name__ == "__main__":
    main()
