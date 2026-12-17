# The generic skeleton: what BodyParts3D 4.0 has, and what it lacks (step G2, 2026-12-08)

Made by `tools/bp3d/inventory.py` (the inventory, `inventory.json`), `tools/bp3d/coccyx.py` (the coccyx cut, `cut.json`) and pictures drawn by `tools/bp3d/look.py`, from the IS-A set `isa_BP3D_4.0_obj_99.zip` in `downloads\bodyParts3d\`.

## The pack's 238 entries (206 bones, 32 teeth)

- **225 present**: one mesh each, both sides where paired.
- **1 in several meshes**: the sternum (manubrium FJ3290, body FJ3178, xiphoid process FJ3153).
- **1 twice over**: the hyoid (FJ2772 and FJ3201, the same bounds and volume): FJ2772 is used.
- **1 inside another**: the coccyx, inside the sacrum's mesh FJ3393; cut off at the sacrococcygeal joint (below).
- **10 missing**: malleus, incus and stapes, left and right; the four third molars (teeth 18, 28, 38, 48).

## Missing, confirmed from the meshes

| Bone | How it was checked | Status |
| --- | --- | --- |
| Malleus, incus, stapes (left and right) | No table entry or header names them. Each temporal bone's mesh is one piece with a few slivers of 3 to 9 faces, all under 4 mm, on its outer surface far lateral of the middle ear: nothing ossicle-like inside. | Missing; to be located (G6) |
| Third molars (18, 28, 38, 48) | No table entry or header names them. Seen from the biting side, each jaw has seven teeth a side; behind each second molar the bone runs on smoothly, with no socket and nothing hidden. | Missing; to be located (G6). This person has no third molars and no sockets for them: one found elsewhere would sit where this jaw has no socket. |
| Coccyx | Not named in the source; its segments hang below the sacral apex in the sacrum's mesh. | Cut off (below) |

## The coccyx, cut from the sacrum (G2b)

- Along the tail the cross-section swells to 250 mm² at the first coccygeal segment (with its transverse processes) and narrows to a waist of 124 mm² 36 mm above the tip, then widens into the sacral apex. The waist is the sacrococcygeal joint. One plane across the tail's own axis (1° from upright) cuts there; each piece is capped (42 faces each). `cut.json` holds the plane, so the cut is made again the same way.
- The pieces: **sacrum** 117.8 × 88.7 × 108.5 mm (8,924 faces); **coccyx** 31.2 × 19.3 × 36.1 mm (1,170 faces). Both sizes are in adult ranges.
- Four coccygeal segments can be made out (people have three to five); the lowest two are small and hard to tell apart in this mesh.
- Notation: the catalogue (TA2) has the sacrum's 20 landmarks (base, apex, sacral horn and sacral hiatus among them) and the coccyx's 3 (base, coccygeal horn, apex), all already in `landmarks.json`. TA2 gives the segments only as another name of the coccyx ("Vertebrae coccygeae I–IV") and has no term for the coccyx's transverse processes; the sacrococcygeal joint is a joint, and the pack's `joints.json` is still empty. FMA ids: sacrum FMA16202 (the source's), coccyx FMA20229 (FIPAT's TA98 page; the source has no coccyx).

## Other findings

- **The meshes are reduced by 99%** (the README: "Polygon reduction rate = 99%"; no other resolution is offered, and earlier releases were share-alike, which the pack cannot take). The whole skeleton is about 553,000 faces: a femur about 3,200, a temporal bone about 4,900, a scapula about 28,000, a fingertip about 110. At the whole skeleton's size it reads well; close up, small bones and flat areas (the palate) are faceted. No further reduction is needed for the 30 fps floor.
- **Scale**: millimetres, Z up, the body facing −Y. The skeleton stands 1.71 m; femur 466 mm, tibia 380, humerus 307, clavicle 136, hip bone 206 (box lengths): adult male ranges. Against the pack's real scans (box sizes; only the zygomatic's scale is confirmed in mm): hip bone 226 real against 206, rib 2 109 against 117, zygomatic 46 against 56; the humerus scan is not in millimetres.
- **The `M` suffix** marks a left-side mesh mirrored from the right one; only soft tissue (muscles, vessels) has it. No bone or tooth file does: every bone is its own mesh, nothing mirrored.
- **Not in the pack's 206**: two sesamoid bones of each foot (left FJ3266, FJ3270; right FJ3372, FJ3376). Costal cartilages, intervertebral discs and symphyses are in the source too (not bone).
- **Slivers**: some meshes carry a few loose faces beside the bone (the sacrum's tip, the temporal bones); conversion (G3) keeps each bone's main piece and drops loose slivers of a few faces.
