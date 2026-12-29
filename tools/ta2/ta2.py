#!/usr/bin/env python3
# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Terminologia Anatomica 2, chapter 2 (Bones), read into rows and into a draft list of landmarks for each bone.

    python ta2.py rows   <FIPAT-TA2-Part-2.pdf, or its words as made by "pdftotext -tsv">  <out folder>
    python ta2.py drafts <out folder>  <packs/human-adult/bones.json>
    python ta2.py enter  <out folder>  <packs/human-adult/bones.json>  <reading.json>  <landmarks.json to write>
    python ta2.py bones  <out folder>  <packs/human-adult/bones.json>  <reading.json>  [--dry]

"rows" writes <out>/rows.tsv and <out>/rows.json: one row for each numbered term of the chapter, with its
number, how far it is set in (its level under the terms above it), the six columns of the table (Latin term,
Latin synonym, UK English, US English, English synonym, Other), the endnotes named in "Other", and its page.
It checks that the numbers run on without a gap and that each row has its Latin and English, and says so.

"drafts" writes <out>/bones/<bone>.json: for each bone of the pack whose Latin name is a term of the chapter
(or whose name in TA2 is given in names.json beside this file, where TA2 names it otherwise than the pack),
the terms under it as draft landmark entries in the shape of landmarks.json, each with a "_draft" part (its
level, Latin synonyms, the Other column, endnotes) for the person checking it. Nothing is entered into the
pack: a draft is read through, region by region, and what is kept is entered by hand. <out>/drafts.md lists
what was made and which bones have no term of their own.

"enter" writes the names catalogue's landmarks.json from the rows and the reading (reading.json beside this
file): the sets of numbered bones that share terms (every vertebra, rib, metacarpal, phalanx, tooth), which
terms each bone or set holds, and what was decided term by term (left out of some of a set's bones; not asked,
as not seen on the surface of a single dry bone; the kind of mark). Each term gets its Latin and English names
from TA2, its US spelling, its English synonyms, its Latin synonyms and the other terms TA2 gives (eponyms
apart), and its name without the bone's ("Head" for "Head of humerus") as a synonym where no other landmark
of the bone has it. It refuses to write when two landmarks of one bone would share a form of their names.

"bones" writes each bone's own names from TA2 into bones.json: its number ("ta2"), and the other names TA2 gives
it, English ("synonyms") and Latin ("latinSynonyms"), with "TA2" among its "sources". A bone's term is the one
of its Latin name (or of names.json, as for the drafts), or the number the reading gives it under "bones" (a
numbered bone TA2 names by itself: the first rib, C7). A name is left out where it is already the bone's (its
name in the pack's strings, its Latin, an everyday name), and where it would be a form of another bone's name
too: typed, it would name neither. A tooth gets its number only (one name of TA2 covers several teeth). Nothing
else of bones.json changes; with --dry nothing is written.

The source: FIPAT. Terminologia Anatomica. 2nd ed. FIPAT.library.dal.ca. Federative International Programme
for Anatomical Terminology, 2019. Its individual terms are in the public domain; the PDF itself (CC BY-ND 4.0)
is kept unaltered in downloads/fipat and is never part of the pack.

Needs Python 3.9 or later; "rows" from the PDF needs pdftotext (poppler) on the path.
"""
import csv
import json
import os
import re
import subprocess
import sys
import tempfile

COLUMNS = ("latin", "latin_synonym", "en_gb", "en_us", "en_synonym", "other")
# Where each column begins across the page, in points (the table is the same on every page).
STARTS = (95.0, 210.0, 323.0, 437.0, 550.0, 675.0)
NUMBER_BEFORE = 95.0
# A term is set in by this much for each level under the terms above it.
LEVEL_FROM, LEVEL_STEP = 100.5, 5.65
# Below this the page's foot line stands (the site's name, the part, the page number).
FOOT_FROM = 530.0
# Words within this of each other down the page are on one line.
SAME_LINE = 3.0

MARKINGS = ("foramen", "fossa", "process", "tubercle", "tuberosity", "condyle", "epicondyle", "facet", "notch", "groove", "sulcus", "line", "crest",
            "spine", "border", "margin", "surface", "canal", "head", "neck", "body", "shaft", "ramus", "angle", "eminence", "fissure", "meatus",
            "sinus", "trochanter", "malleolus", "protuberance", "fovea", "pit", "ridge", "arch", "lamina", "pedicle", "suture", "hiatus", "aperture",
            "incisure", "trochlea", "capitulum", "impression")
PLURALS = {"foramina": "foramen", "fossae": "fossa", "processes": "process", "tubercles": "tubercle", "facets": "facet", "lines": "line",
           "crests": "crest", "spines": "spine", "borders": "border", "margins": "margin", "surfaces": "surface", "canals": "canal",
           "grooves": "groove", "sulci": "sulcus", "sinuses": "sinus", "arches": "arch", "laminae": "lamina", "pedicles": "pedicle",
           "impressions": "impression", "notches": "notch", "rami": "ramus", "angles": "angle", "pits": "pit", "ridges": "ridge",
           "foveae": "fovea", "fissures": "fissure", "condyles": "condyle", "eminences": "eminence", "sutures": "suture"}
POINTS = {"foramen", "pit", "fovea", "aperture", "hiatus"}
LINES = {"line", "crest", "border", "margin", "groove", "sulcus", "suture", "fissure", "ridge", "canal", "notch", "incisure", "spine"}


def words_of(source):
    """Every word of the PDF with its page and its place: (page, left, top, text). From the PDF, or from its words file."""
    made = None
    if source.lower().endswith(".pdf"):
        made = tempfile.NamedTemporaryFile(suffix=".tsv", delete=False)
        made.close()
        subprocess.run(["pdftotext", "-tsv", source, made.name], check=True)
        source = made.name
    try:
        with open(source, encoding="utf-8", newline="") as f:
            return [(int(r["page_num"]), float(r["left"]), float(r["top"]), r["text"])
                    for r in csv.DictReader(f, delimiter="\t", quoting=csv.QUOTE_NONE) if r["level"] == "5"]
    finally:
        if made:
            os.unlink(made.name)


def lines_of(words):
    """The words gathered into lines, in reading order: (page, top, [(left, text), ...])."""
    lines = []
    for page, left, top, text in sorted(words, key=lambda w: (w[0], w[2], w[1])):
        if top >= FOOT_FROM:
            continue
        if lines and lines[-1][0] == page and top - lines[-1][1] <= SAME_LINE:
            lines[-1][2].append((left, text))
        else:
            lines.append((page, top, [(left, text)]))
    return [(page, top, sorted(found)) for page, top, found in lines]


def is_heading(found, chapter):
    """A chapter's heading line, "Caput II: OSSA ... Chapter 2: BONES": its name in capitals, which the list of contents has not."""
    texts = [t for _, t in found]
    return len(texts) >= 3 and texts[0] == "Caput" and texts[1] == chapter + ":" and texts[2].isupper()


def rows_of(words):
    """The numbered terms of chapter 2, each a row of the table."""
    rows, row, inside = [], None, False
    for page, top, found in lines_of(words):
        if is_heading(found, "II"):
            inside = True
            continue
        if not inside:
            continue
        if is_heading(found, "III"):
            break
        left, text = found[0]
        numbered = left < NUMBER_BEFORE and re.fullmatch(r"\d{1,5}", text)
        if numbered:
            row = {"number": int(text), "page": page, "level": None, "cells": [[] for _ in COLUMNS]}
            rows.append(row)
            found = found[1:]
        elif row is None or [t for _, t in found[:2]] == ["Latin", "term"]:
            # Above the first term of the chapter: the titles of the columns.
            continue
        for left, text in found:
            column = max(i for i, start in enumerate(STARTS) if left >= start or i == 0)
            if column == 0 and row["level"] is None and numbered:
                row["level"] = max(0, round((left - LEVEL_FROM) / LEVEL_STEP))
            row["cells"][column].append(text)
    out = []
    for row in rows:
        cells = {name: " ".join(words) for name, words in zip(COLUMNS, row["cells"])}
        endnotes = [int(n) for n in re.findall(r"Endnote (\d+)", cells["other"])]
        cells["other"] = re.sub(r"\s*Endnote \d+", "", cells["other"]).strip(" ;")
        out.append({"number": row["number"], "level": row["level"] or 0, **cells, "endnotes": endnotes, "page": row["page"]})
    return out


def check_rows(rows):
    """What is wrong with the rows, in words; nothing when they are sound."""
    wrong = []
    for before, after in zip(rows, rows[1:]):
        if after["number"] != before["number"] + 1:
            wrong.append(f"after {before['number']} comes {after['number']}")
        if after["level"] > before["level"] + 1:
            wrong.append(f"{after['number']} is set in {after['level'] - before['level']} levels under {before['number']}")
    for row in rows:
        for name in ("latin", "en_gb", "en_us"):
            if not row[name]:
                wrong.append(f"{row['number']} has no {name}")
    return wrong


def split_names(cell):
    return [part.strip() for part in cell.split(";") if part.strip()]


def slug(name):
    return re.sub(r"[^a-z0-9]+", "_", name.lower()).strip("_")


def marking_of(english):
    """The kind of marking an English name says it is, or "other"."""
    for word in re.findall(r"[a-z]+", english.lower()):
        word = PLURALS.get(word, word)
        if word in MARKINGS:
            return word
    return "other"


def mark_of(marking):
    return "point" if marking in POINTS else "line" if marking in LINES else "area"


def write_rows(rows, out):
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "rows.tsv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(("number", "level") + COLUMNS + ("endnotes", "page")) + "\n")
        for row in rows:
            f.write("\t".join([str(row["number"]), str(row["level"])] + [row[name] for name in COLUMNS]
                              + [" ".join(str(n) for n in row["endnotes"]), str(row["page"])]) + "\n")
    with open(os.path.join(out, "rows.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(rows, f, ensure_ascii=False, indent=1)
        f.write("\n")


def is_capitals(row):
    """A bone, or a part of the skeleton, heads its terms in capitals: "HUMERUS"."""
    return row["latin"].isupper()


# How a line that names a group of bones begins: it heads what follows it, and belongs to no bone before it.
GROUPS = ("Ossa ", "Skeleton ", "Cingulum ", "Columna ", "Juncturae ")


def plain(latin):
    """A term without the brackets that mark it as not always present: "(Os suturale)"."""
    return latin.strip("()[] ")


def under(rows, at, bones=()):
    """
    The rows that belong to the bone at a place.
    A bone in capitals ("HUMERUS", "OS COXAE") heads every term up to the next heading in capitals, its parts set
    in under one another (the hip bone's ilium, ischium and pubis are within it), less any lines at the foot
    that name the group of bones that follows.
    A bone not in capitals (the bones of the skull, of the wrist, of the foot) heads the terms up to the next
    line, not set in, that begins another bone: a heading in capitals, a group of bones, an "Os ...", or the
    Latin name of a bone of the pack.
    """
    found = []
    if is_capitals(rows[at]):
        for row in rows[at + 1:]:
            if is_capitals(row):
                break
            found.append(row)
        while found and found[-1]["level"] == 0 and plain(found[-1]["latin"]).startswith(GROUPS):
            found.pop()
        return found
    for row in rows[at + 1:]:
        latin = row["latin"]
        # A term in brackets is one not always present ("(Os japonicum)" within the zygomatic bone): it begins no bone.
        if row["level"] == 0 and not latin.startswith("(") and (is_capitals(row) or latin.startswith(GROUPS) or latin.startswith("Os ") or latin.lower() in bones):
            break
        found.append(row)
    return found


def own_terms(rows, bones):
    """Where each bone's own term stands in the rows: the Latin names that begin a bone, TA2's name for a bone where it is not the pack's, and each term's place."""
    latin_names = {bone["latin"].lower() for bone in bones}
    # Where TA2's name for a bone is not the pack's Latin name: the bone's id without its side, and TA2's term.
    names_file = os.path.join(os.path.dirname(os.path.abspath(__file__)), "names.json")
    names = {}
    if os.path.exists(names_file):
        with open(names_file, encoding="utf-8") as f:
            names = {stem: latin.lower() for stem, latin in json.load(f).items()}
    latin_names |= set(names.values())
    # A term may be named more than once in the chapter: the place with the most under it is the bone's own.
    by_latin = {}
    for at, row in enumerate(rows):
        key = plain(row["latin"]).lower()
        if key not in by_latin or len(under(rows, at, latin_names)) > len(under(rows, by_latin[key], latin_names)):
            by_latin[key] = at
    return latin_names, names, by_latin


def drafts(out, bones_file):
    with open(os.path.join(out, "rows.json"), encoding="utf-8") as f:
        rows = json.load(f)
    with open(bones_file, encoding="utf-8") as f:
        bones = json.load(f)["bones"]
    latin_names, names, by_latin = own_terms(rows, bones)
    folder = os.path.join(out, "bones")
    os.makedirs(folder, exist_ok=True)
    made, none, seen = [], [], set()
    for bone in bones:
        stem = bone["id"][:-2] if bone["id"].endswith(("_l", "_r")) else bone["id"]
        if stem in seen:
            continue
        seen.add(stem)
        at = by_latin.get(names.get(stem, bone["latin"].lower()))
        if at is None:
            none.append(f"{stem} ({bone['latin']})")
            continue
        entries, ids = [], set()
        for order, row in enumerate(under(rows, at, latin_names), start=1):
            # A term in brackets is not always present: its names are kept without them, and the draft says so.
            sometimes = row["latin"].startswith("(")
            name = plain(row["en_gb"])
            identity = f"{stem}.{slug(name)}"
            while identity in ids:
                identity += "_"
            ids.add(identity)
            marking = marking_of(name)
            entries.append({
                "id": identity, "bone": stem, "ta2": str(row["number"]), "latin": plain(row["latin"]), "en": name,
                "en_us": plain(row["en_us"]) if plain(row["en_us"]) != name else "", "synonyms": split_names(row["en_synonym"]), "eponyms": [], "everyday": [],
                "marking": marking, "mark": mark_of(marking), "order": order * 10, "study": True, "core": False, "note": "", "sources": ["TA2"],
                "_draft": {"level": row["level"], "not_always_present": sometimes, "latin_synonyms": split_names(row["latin_synonym"]),
                           "other": split_names(row["other"]), "endnotes": row["endnotes"], "page": row["page"]},
            })
        head = rows[at]
        with open(os.path.join(folder, stem + ".json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump({"bone": stem, "ta2": str(head["number"]), "latin": head["latin"], "en": head["en_gb"], "en_us": head["en_us"],
                       "synonyms": split_names(head["en_synonym"]), "other": split_names(head["other"]), "landmarks": entries},
                      f, ensure_ascii=False, indent=1)
            f.write("\n")
        made.append((stem, head["number"], head["latin"], len(entries)))
    with open(os.path.join(out, "drafts.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("# Draft landmark lists from Terminologia Anatomica 2, chapter 2\n\n")
        f.write("Drafts only: read through region by region before anything is entered into landmarks.json.\n")
        f.write("A structure not seen on dry bone is kept with \"study\": false. The \"_draft\" part of an entry is for the reader and is not entered.\n\n")
        f.write(f"## Bones with a draft ({len(made)})\n\n| Bone | TA2 | Latin | Terms under it |\n|---|---|---|---|\n")
        for stem, number, latin, count in made:
            f.write(f"| {stem} | {number} | {latin} | {count} |\n")
        f.write(f"\n## Bones of the pack with no term of their own Latin name ({len(none)})\n\n")
        for line in none:
            f.write(f"- {line}\n")
    return made, none


# ---- enter: the reading made into landmarks.json -------------------------------------------------------

# The kind of mark that suits a name, by the first of these words in it (else an area).
MARK_WORDS = {
    "point": ("foramen", "foramina", "pit", "pits", "fovea", "foveae", "hiatus", "aperture", "opening", "openings", "canal", "canals"),
    "line": ("line", "lines", "linea", "crest", "crests", "border", "borders", "margin", "margins", "groove", "grooves", "sulcus", "sulci",
             "suture", "fissure", "fissures", "ridge", "ridges", "lip", "notch", "notches", "incisure"),
    "brush": ("surface", "surfaces", "part", "plate", "lamina", "wing", "ala", "labyrinth", "ramus", "body", "shaft", "crown", "root",
              "plateau", "ilium", "ischium", "pubis", "manubrium", "acetabulum_never"),
    "area": ("process", "processes", "tubercle", "tubercles", "tuberosity", "condyle", "epicondyle", "facet", "facets", "fossa", "fossae",
             "head", "neck", "eminence", "protuberance", "trochlea", "capitulum", "impression", "angle", "trochanter", "malleolus", "horn",
             "hook", "hamulus", "apex", "base", "spine", "spines", "arch", "cells", "meatus", "notch_never"),
}
# Small things whose name says body, surface or part are still marked as an area.
SMALL_BONES = {"malleus", "incus", "stapes", "hyoid", "scaphoid", "trapezium", "hamate", "navicular", "cuboid"}
# Words that mark a name as English, not Latin.
ENGLISH_WORDS = {"of", "for", "the", "and", "to", "with", "bone", "bones", "surface", "border", "margin", "groove", "process", "notch", "line",
                 "crest", "angle", "canal", "tubercle", "plate", "wing", "cells", "opening", "air", "turbinate", "spine", "head", "neck",
                 "body", "shaft", "part", "edge", "facet", "tuberosity", "ridge", "pit", "cavity", "lip", "horn", "hook", "root", "crown",
                 "tooth", "teeth", "rib", "ribs", "foramen", "foramina", "sinus", "fossa", "arch", "apex", "base", "eminence", "joint",
                 "ligament", "muscle", "artery", "vein", "nerve", "sheath", "space", "line", "posterior", "anterior", "superior", "inferior",
                 "medial", "lateral", "greater", "lesser", "upper", "lower", "internal", "external", "middle", "bony", "first", "second",
                 "third", "fifth", "spur", "shelf", "prominence", "pulp", "chamber", "groove", "gap", "hole", "bump", "knob"}
# Words written alike in Latin and English names: they say nothing of which a name is.
for _shared in ("fossa", "foramen", "foramina", "sinus", "apex", "posterior", "anterior", "superior", "inferior"):
    ENGLISH_WORDS.discard(_shared)
SIDE_WORDS = {"left", "l", "lt", "sinister", "sinistra", "sinistrum", "right", "r", "rt", "dexter", "dextra", "dextrum"}
FILLER = {"the", "a", "an", "of", "bone", "bones"}


def tidy(text):
    """A name as answers are compared (core/Study/AnswerMatcher.Tidy): lower case, accents plain, filler and side words out, run together."""
    import unicodedata
    lower = text.lower().replace("\u00e6", "ae").replace("\u0153", "oe").replace("\u00df", "ss")
    plain_text = "".join(c for c in unicodedata.normalize("NFD", lower) if unicodedata.category(c) != "Mn")
    words = re.sub(r"[^0-9a-z]+", " ", plain_text).split()
    return "".join(w for w in words if w not in FILLER and w not in SIDE_WORDS)


def numbers_of(text):
    """ "521-551", "915,917,922-938" as the numbers they name."""
    found = []
    for part in str(text).split(","):
        part = part.strip()
        if "-" in part:
            first, last = (int(n) for n in part.split("-"))
            found.extend(range(first, last + 1))
        elif part:
            found.append(int(part))
    return found


def mark_for(english, holder):
    for word in re.findall(r"[a-z]+", english.lower()):
        for mark in ("point", "line", "brush", "area"):
            if word in MARK_WORDS[mark]:
                return "area" if mark == "brush" and holder in SMALL_BONES else mark
    return "area"


def is_eponym(name):
    """A name after a person: Lister's tubercle, Angle of Louis, Canalis Vidii (a capital after the first word, not a numeral)."""
    words = name.split()
    return "'s" in name or "\u2019s" in name or any(w[:1].isupper() and not re.fullmatch(r"[IVXL]+", w) for w in words[1:])


def other_terms(cell):
    """TA2's Other column as names: a pointer to another chapter ("See Auris media in ...") is not a name and is left out."""
    names = []
    for name in split_names(cell):
        name = re.split(r"(?:^|\s)See\s", name)[0].strip()
        if name:
            names.append(name)
    return names


def is_english(name):
    return any(w in ENGLISH_WORDS for w in re.findall(r"[a-z]+", name.lower()))


def teeth_of(selector, bones):
    """ "teeth", "teeth:incisor,canine" (incisors and canines), "teeth:upper": the teeth of the pack so chosen, by their own ids."""
    wanted = selector.split(":", 1)[1].split(",") if ":" in selector else []
    chosen = []
    for bone in bones:
        if bone.get("kind") != "tooth":
            continue
        attributes = bone.get("attributes", {})
        # "teeth:incisor,canine": a tooth of any kind named; "teeth:upper": any tooth of that arch.
        if not wanted or any(w in (attributes.get("type"), attributes.get("arch")) for w in wanted):
            chosen.append(bone["id"])
    return chosen


def enter(out, bones_file, reading_file, landmarks_file):
    with open(os.path.join(out, "rows.json"), encoding="utf-8") as f:
        rows = {row["number"]: row for row in json.load(f)}
    with open(bones_file, encoding="utf-8") as f:
        bones = json.load(f)["bones"]
    with open(reading_file, encoding="utf-8") as f:
        reading = json.load(f)
    stems = {bone["id"][:-2] if bone.get("kind") != "tooth" and bone["id"].endswith(("_l", "_r")) else bone["id"] for bone in bones}
    problems = []

    sets = []
    members = {}
    for entry in reading["sets"]:
        chosen = teeth_of(entry["bones"], bones) if isinstance(entry["bones"], str) else list(entry["bones"])
        members[entry["id"]] = chosen
        sets.append({"id": entry["id"], "en": entry["en"], "latin": entry["latin"], "ta2": entry["ta2"], "bones": chosen, "note": entry["note"]})

    def bones_named(value):
        if isinstance(value, list):
            return value
        if value.startswith("teeth"):
            return teeth_of(value, bones)
        return members[value]

    # What a holder's terms say after "of" when they name it: "Head of humerus", "Head of rib".
    def heads_of(holder):
        names = []
        if holder in members:
            names.append(next(s["en"] for s in sets if s["id"] == holder))
            if holder.endswith("_tooth"):
                names.append("Tooth")
        draft = os.path.join(out, "bones", holder + ".json")
        if os.path.exists(draft):
            with open(draft, encoding="utf-8") as f:
                names.append(json.load(f)["en"])
        names += {"c1_atlas": ["Atlas"], "c2_axis": ["Axis"], "t1": ["First thoracic vertebra"], "rib_1": ["First rib"], "rib_2": ["Second rib"],
                  "metacarpal_3": ["Third metacarpal bone"], "metatarsal_1": ["First metatarsal bone"], "metatarsal_5": ["Fifth metatarsal bone"]}.get(holder, [])
        heads = set()
        for name in names:
            name = name.lower()
            heads.add(name)
            if name.endswith(" bone"):
                heads.add(name[:-5])
        return heads

    terms = {int(k): v for k, v in reading["terms"].items()}
    dropped = {int(k) for k in reading["dropped"]}
    landmarks = []
    for holder, ranges in reading["holders"]:
        if holder not in stems and holder not in members:
            problems.append(f"{holder} is neither a bone nor a set")
            continue
        heads = heads_of(holder)
        in_set = any(holder in chosen for chosen in members.values())
        ids = set()
        for number in numbers_of(ranges):
            if number in dropped:
                continue
            row = rows[number]
            decided = terms.get(number, {})
            sometimes = row["latin"].startswith("(")
            name = plain(row["en_gb"])
            short = ""
            for head in sorted(heads, key=len, reverse=True):
                if name.lower().endswith(" of " + head):
                    short = name[: -len(" of " + head)]
                    break
            others = other_terms(row["other"])
            eponyms = [o for o in others if is_eponym(o)]
            english = [o for o in others if o not in eponyms and is_english(o)]
            latin_others = [o for o in others if o not in eponyms and o not in english]
            synonyms = [plain(n) for n in split_names(row["en_synonym"])] + english
            latin_synonyms = [plain(n) for n in split_names(row["latin_synonym"])] + latin_others
            identity = f"{holder}.{slug(short or name)}"
            if identity in ids:
                identity = f"{holder}.{slug(name)}"
            if identity in ids:
                problems.append(f"{identity} twice")
            ids.add(identity)
            marking = decided.get("marking") or marking_of(name)
            note = decided.get("note", "")
            if sometimes:
                note = ("Not always present. " + note).strip()
            entry = {"id": identity, "bone": holder, "ta2": str(number), "latin": plain(row["latin"]), "latinSynonyms": [], "en": name,
                     "enUs": plain(row["en_us"]) if plain(row["en_us"]) != name else "", "synonyms": [], "eponyms": eponyms, "everyday": [],
                     "marking": marking, "mark": decided.get("mark") or mark_for(name, holder),
                     "order": number + (2000 if in_set and holder in stems else 0), "study": decided.get("study", True), "core": False,
                     "note": note, "sources": ["TA2"]}
            seen = {tidy(entry["en"]), tidy(entry["enUs"]), tidy(entry["latin"])}
            for synonym in ([short] if short else []) + synonyms:
                if synonym and tidy(synonym) not in seen:
                    seen.add(tidy(synonym))
                    entry["synonyms"].append(synonym)
            for synonym in latin_synonyms:
                if synonym and tidy(synonym) not in seen:
                    seen.add(tidy(synonym))
                    entry["latinSynonyms"].append(synonym)
            if "except" in decided:
                entry["except"] = bones_named(decided["except"])
            entry["_short"] = short
            landmarks.append(entry)

    # Two landmarks of one bone must not share a form: a name without the bone's goes; any other sharing is reported.
    def forms(entry):
        return [entry["en"], entry["enUs"], entry["latin"]] + entry["synonyms"] + entry["latinSynonyms"] + entry["eponyms"]

    def landmarks_of(stem):
        holders = {stem} | {set_id for set_id, chosen in members.items() if stem in chosen}
        return [e for e in landmarks if e["bone"] in holders and (e["bone"] == stem or stem not in e.get("except", []))]

    for _ in range(3):
        changed = False
        for stem in sorted(stems):
            owners = {}
            for entry in landmarks_of(stem):
                for form in forms(entry):
                    key = tidy(form)
                    if key:
                        owners.setdefault(key, []).append((entry, form))
            for key, found in owners.items():
                if len({e["id"] for e, _ in found}) < 2:
                    continue
                for entry, form in found:
                    if form in entry["synonyms"] and (form == entry["_short"] or form not in split_names(rows[int(entry["ta2"])]["en_synonym"])):
                        entry["synonyms"].remove(form)
                        changed = True
                    elif form in entry["latinSynonyms"]:
                        entry["latinSynonyms"].remove(form)
                        changed = True
                    elif form in entry["eponyms"]:
                        entry["eponyms"].remove(form)
                        changed = True
        if not changed:
            break
    for stem in sorted(stems):
        owners = {}
        for entry in landmarks_of(stem):
            for form in forms(entry):
                if tidy(form):
                    owners.setdefault(tidy(form), set()).add(entry["id"])
        for key, ids in owners.items():
            if len(ids) > 1:
                problems.append(f"on {stem}, {' and '.join(sorted(ids))} share the name '{key}'")
    if problems:
        for line in sorted(set(problems)):
            print("  wrong: " + line)
        return None
    for entry in landmarks:
        del entry["_short"]
        if not entry["latinSynonyms"]:
            del entry["latinSynonyms"]
        if not entry.get("except", True):
            del entry["except"]
    with open(landmarks_file, "w", encoding="utf-8", newline="\n") as f:
        f.write("{\n  \"sets\": [\n")
        f.write(",\n".join("    " + json.dumps(s, ensure_ascii=False) for s in sets))
        f.write("\n  ],\n  \"landmarks\": [\n")
        f.write(",\n".join("    " + json.dumps(e, ensure_ascii=False) for e in landmarks))
        f.write("\n  ]\n}\n")
    return sets, landmarks


# ---- bones: each bone's own number and other names, into bones.json ---------------------------------------

def sentence(name):
    """A heading in capitals ("HIP BONE") as a name: "Hip bone"."""
    return name.capitalize() if name.isupper() else name


def bone_names(out, bones_file, reading_file, strings_file, dry=False):
    with open(os.path.join(out, "rows.json"), encoding="utf-8") as f:
        rows = json.load(f)
    with open(bones_file, encoding="utf-8", newline="") as f:
        before = f.read()
    with open(reading_file, encoding="utf-8") as f:
        given = {stem: int(number) for stem, number in json.load(f).get("bones", {}).get("numbers", {}).items()}
    with open(strings_file, encoding="utf-8") as f:
        strings = json.load(f)
    pack = json.loads(before)
    bones = pack["bones"]
    by_number = {row["number"]: row for row in rows}
    _, names, by_latin = own_terms(rows, bones)

    def stem_of(bone):
        return bone["id"][:-2] if bone.get("kind") != "tooth" and bone["id"].endswith(("_l", "_r")) else bone["id"]

    # Each bone's term, and the names TA2 gives it, in TA2's order: English, then Latin.
    found, problems = {}, []
    for bone in bones:
        stem = stem_of(bone)
        if stem in found:
            continue
        if stem in given:
            row = by_number.get(given[stem])
            if row is None:
                problems.append(f"{stem}: the reading gives it number {given[stem]}, which is no row")
                continue
        else:
            at = by_latin.get(names.get(stem, bone["latin"].lower()))
            if at is None:
                continue
            row = rows[at]
        others = other_terms(row["other"])
        eponyms = [o for o in others if is_eponym(o)]
        english_others = [o for o in others if o not in eponyms and is_english(o)]
        latin_others = [o for o in others if o not in eponyms and o not in english_others]
        english = [sentence(plain(row["en_gb"])), sentence(plain(row["en_us"]))]
        # "Second cuneiform, Cuneiform 2" is two names.
        for cell in split_names(row["en_synonym"]):
            english += [plain(part.strip()) for part in cell.split(",") if part.strip()]
        english += english_others
        latin = [sentence(plain(row["latin"]))] + [plain(n) for n in split_names(row["latin_synonym"])]
        found[stem] = {"number": row["number"], "english": english, "latin": latin, "latin_others": latin_others, "aside": eponyms,
                       "tooth": bone.get("kind") == "tooth"}
    for stem in given:
        if stem not in found:
            problems.append(f"{stem}: named by the reading, and no bone of the pack")

    # What each bone is called already, in English and in Latin: nothing of that is entered again.
    own = {}
    for bone in bones:
        called = own.setdefault(stem_of(bone), {"synonyms": set(), "latinSynonyms": set()})
        called["synonyms"].update(tidy(form) for form in [strings.get("bone." + bone["id"], "")] + bone.get("everyday", []) + bone.get("eponyms", []) if tidy(form))
        called["latinSynonyms"].update(tidy(form) for form in [bone.get("latin", "")] if tidy(form))
    kept, left_out = {}, []
    for stem, term in found.items():
        kept[stem] = {"synonyms": [], "latinSynonyms": []}
        if term["tooth"]:
            continue
        # A name written alike in both ("Atlas", "Vertebra prominens") is entered in each: a session may count English names alone, or Latin alone.
        english_seen = set()
        for field, forms in (("synonyms", term["english"]), ("latinSynonyms", term["latin"] + term["latin_others"])):
            seen = set(own[stem][field])
            for at, form in enumerate(forms):
                key = tidy(form)
                if not key or key in seen:
                    continue
                # A name of the Other column with no English word in it is taken as Latin, unless it is one of the bone's English names ("Inferior nasal concha").
                if field == "latinSynonyms" and at >= len(term["latin"]) and key in english_seen:
                    continue
                seen.add(key)
                kept[stem][field].append(form)
            if field == "synonyms":
                english_seen = seen
        # What the Other column gives as a run of numbered bones ("Vertebrae sacrales I-V") is no name to type.
        left_out += [f"{stem}: '{form}' is a run of numbers, not a name" for form in term["aside"]]
    for _ in range(3):
        # Nothing is entered that is a name of another bone too: typed, it would name neither.
        owners = {}
        for stem in own:
            for key in own[stem]["synonyms"] | own[stem]["latinSynonyms"]:
                owners.setdefault(key, set()).add(stem)
        for stem, fields in kept.items():
            for form in fields["synonyms"] + fields["latinSynonyms"]:
                owners.setdefault(tidy(form), set()).add(stem)
        changed = False
        for stem, fields in kept.items():
            for field in ("synonyms", "latinSynonyms"):
                for form in list(fields[field]):
                    if len(owners[tidy(form)]) > 1:
                        fields[field].remove(form)
                        left_out.append(f"{stem}: '{form}' is also a name of {', '.join(sorted(owners[tidy(form)] - {stem}))}")
                        changed = True
        if not changed:
            break
    if problems:
        for line in problems:
            print("  wrong: " + line)
        return None

    for bone in bones:
        stem = stem_of(bone)
        if stem not in found:
            continue
        bone["ta2"] = str(found[stem]["number"])
        for field in ("synonyms", "latinSynonyms"):
            if kept[stem][field]:
                bone[field] = list(kept[stem][field])
            else:
                bone.pop(field, None)
        sources = [s for s in bone.get("sources", []) if s != "TA2"]
        bone["sources"] = ["TA2"] + sources
    after = json.dumps(pack, indent=2, ensure_ascii=True) + "\n"
    if not dry and after != before:
        with open(bones_file, "w", encoding="utf-8", newline="\n") as f:
            f.write(after)
    return found, kept, left_out, after != before


def main(argv):
    if len(argv) == 4 and argv[1] == "rows":
        rows = rows_of(words_of(argv[2]))
        write_rows(rows, argv[3])
        wrong = check_rows(rows)
        print(f"{len(rows)} rows, {rows[0]['number']} to {rows[-1]['number']}, pages {rows[0]['page']} to {rows[-1]['page']}; "
              f"deepest level {max(r['level'] for r in rows)}; {sum(1 for r in rows if r['endnotes'])} with endnotes")
        for line in wrong:
            print("  wrong: " + line)
        print("rows are sound" if not wrong else f"{len(wrong)} things to look at")
        return 1 if wrong else 0
    if len(argv) == 4 and argv[1] == "drafts":
        made, none = drafts(argv[2], argv[3])
        print(f"{len(made)} bones with a draft, {sum(count for *_, count in made)} terms under them; {len(none)} bones with no term of their own Latin name")
        return 0
    if len(argv) == 6 and argv[1] == "enter":
        made = enter(argv[2], argv[3], argv[4], argv[5])
        if made is None:
            print("nothing written")
            return 1
        sets, landmarks = made
        print(f"{len(sets)} sets, {len(landmarks)} landmarks ({sum(1 for e in landmarks if e['study'])} asked; "
              f"{sum(1 for e in landmarks if e['bone'] in {s['id'] for s in sets})} held by sets) written to {argv[5]}")
        return 0
    if len(argv) in (5, 6) and argv[1] == "bones" and (len(argv) == 5 or argv[5] == "--dry"):
        strings_file = os.path.join(os.path.dirname(os.path.abspath(argv[3])), "strings", "en.json")
        made = bone_names(argv[2], argv[3], argv[4], strings_file, dry=len(argv) == 6)
        if made is None:
            print("nothing written")
            return 1
        found, kept, left_out, changed = made
        for line in left_out:
            print("  left out: " + line)
        print(f"{len(found)} bones with a term of their own ({sum(1 for t in found.values() if t['tooth'])} of them teeth, by number only); "
              f"{sum(len(k['synonyms']) for k in kept.values())} English and {sum(len(k['latinSynonyms']) for k in kept.values())} Latin names more; "
              f"{len(left_out)} left out; "
              + ("nothing to change" if not changed else "not written (--dry)" if len(argv) == 6 else f"written to {argv[3]}"))
        return 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))
