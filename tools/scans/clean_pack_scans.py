# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
"""Keeps the collection's scan files as they came: run it before publishing.

Bones run from the Godot editor (its authoring mode) writes a block of the
scan's details, and any features marked on it, into a scan's display.glb when
the scan is shown. The published collection must hold only what came with each
scan, so this finds and removes what the app added:

  - in display.glb: the bones_annotations block, feature nodes and their
    meshes, materials and data, and KHR_node_visibility;
  - beside it: a model.json holding marks, "not on this scan" or renamed
    view directions (it is moved aside, not deleted).

The bone's own mesh, colour image and their bytes are kept unchanged; the
script checks that before it replaces a file. Every file it replaces or moves
is first copied to build/scan-clean-backup/<date and time>/.

    python tools/scans/clean_pack_scans.py            list what would be cleaned
    python tools/scans/clean_pack_scans.py --clean    clean it

core.tests fails while any of the collection's scans holds such things.
"""
import datetime, glob, hashlib, json, os, shutil, struct, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
MARKERS = ('bones_annotations', 'bones_feature', 'KHR_node_visibility')
DEFAULT_LABELS = {'anterior': 'Anterior', 'posterior': 'Posterior', 'superior': 'Superior', 'inferior': 'Inferior', 'right': 'Right', 'left': 'Left'}


def read_glb(path):
    b = open(path, 'rb').read()
    if b[:4] != b'glTF':
        raise ValueError('not a binary glTF file')
    jl = struct.unpack('<I', b[12:16])[0]
    j = json.loads(b[20:20 + jl])
    o = 20 + jl
    bl = struct.unpack('<I', b[o:o + 4])[0]
    return j, b[o + 8:o + 8 + bl]


def glb_problems(path):
    j, _ = read_glb(path)
    text = json.dumps(j)
    return [m for m in MARKERS if m in text]


def model_json_problems(path):
    m = json.load(open(path, encoding='utf-8'))
    found = []
    if m.get('annotations'):
        found.append(f"{len(m['annotations'])} marks")
    if m.get('notOnScan'):
        found.append('"not on this scan" list')
    labels = m.get('labels') or {}
    if any(labels.get(k, v) != v for k, v in DEFAULT_LABELS.items()):
        found.append('renamed view directions')
    return found


def cleaned_glb(path):
    """The file's bytes without what Bones added; checks the bone's own data is unchanged."""
    j, binchunk = read_glb(path)
    original = (json.loads(json.dumps(j)), binchunk)
    (j.get('extras') or {}).pop('bones_annotations', None)
    if 'extras' in j and not j['extras']:
        del j['extras']
    drop = {i for i, n in enumerate(j['nodes']) if 'bones_feature' in (n.get('extras') or {})}
    drop |= {i for i, n in enumerate(j['nodes']) if n.get('name') == 'Bones_annotations' and 'mesh' not in n and all(c in drop for c in n.get('children', []))}
    keep = [i for i in range(len(j['nodes'])) if i not in drop]
    nmap = {o: n for n, o in enumerate(keep)}
    nodes = []
    for i in keep:
        n = j['nodes'][i]
        if 'children' in n:
            n['children'] = [nmap[c] for c in n['children'] if c in nmap]
            if not n['children']:
                del n['children']
        (n.get('extensions') or {}).pop('KHR_node_visibility', None)
        if 'extensions' in n and not n['extensions']:
            del n['extensions']
        nodes.append(n)
    j['nodes'] = nodes
    for s in j.get('scenes', []):
        s['nodes'] = [nmap[x] for x in s.get('nodes', []) if x in nmap]
    used_meshes = sorted({n['mesh'] for n in nodes if 'mesh' in n})
    mmap = {o: n for n, o in enumerate(used_meshes)}
    for n in nodes:
        if 'mesh' in n:
            n['mesh'] = mmap[n['mesh']]
    j['meshes'] = [j['meshes'][i] for i in used_meshes]
    used_mat, used_acc = set(), set()
    for m in j['meshes']:
        for p in m['primitives']:
            if 'material' in p:
                used_mat.add(p['material'])
            used_acc.update(p['attributes'].values())
            if 'indices' in p:
                used_acc.add(p['indices'])
    if j.get('skins') or j.get('animations'):
        raise ValueError('skins or animations: not handled')
    used_mat = sorted(used_mat)
    matmap = {o: n for n, o in enumerate(used_mat)}
    if 'materials' in j:
        j['materials'] = [j['materials'][i] for i in used_mat]
        if not j['materials']:
            del j['materials']
    used_acc = sorted(used_acc)
    amap = {o: n for n, o in enumerate(used_acc)}
    for m in j['meshes']:
        for p in m['primitives']:
            if 'material' in p:
                p['material'] = matmap[p['material']]
            p['attributes'] = {k: amap[v] for k, v in p['attributes'].items()}
            if 'indices' in p:
                p['indices'] = amap[p['indices']]
    j['accessors'] = [j['accessors'][i] for i in used_acc]
    used_bv = sorted({a['bufferView'] for a in j['accessors'] if 'bufferView' in a} | {im['bufferView'] for im in j.get('images', []) if 'bufferView' in im})
    bvmap = {o: n for n, o in enumerate(used_bv)}
    newbin, views = bytearray(), []
    for i in used_bv:
        bv = dict(j['bufferViews'][i])
        start = bv.get('byteOffset', 0)
        data = binchunk[start:start + bv['byteLength']]
        while len(newbin) % 4:
            newbin += b'\x00'
        bv['byteOffset'] = len(newbin)
        newbin += data
        views.append(bv)
    j['bufferViews'] = views
    for a in j['accessors']:
        if 'bufferView' in a:
            a['bufferView'] = bvmap[a['bufferView']]
    for im in j.get('images', []):
        if 'bufferView' in im:
            im['bufferView'] = bvmap[im['bufferView']]
    while len(newbin) % 4:
        newbin += b'\x00'
    j['buffers'] = [{'byteLength': len(newbin)}]
    for key in ('extensionsUsed', 'extensionsRequired'):
        if key in j:
            j[key] = [e for e in j[key] if e != 'KHR_node_visibility']
            if not j[key]:
                del j[key]
    js = json.dumps(j, separators=(',', ':')).encode()
    while len(js) % 4:
        js += b' '
    out = b'glTF' + struct.pack('<II', 2, 12 + 8 + len(js) + 8 + len(newbin)) + struct.pack('<I', len(js)) + b'JSON' + js + struct.pack('<I', len(newbin)) + b'BIN\x00' + bytes(newbin)
    if bone_data(*original) != bone_data(j, bytes(newbin)):
        raise ValueError("the bone's own mesh or colour would change: left as it is")
    return out


def bone_data(j, binchunk):
    """md5 of every accessor the bone's own (non-feature) nodes use, and of every image."""
    def view_bytes(index):
        bv = j['bufferViews'][index]
        start = bv.get('byteOffset', 0)
        return hashlib.md5(binchunk[start:start + bv['byteLength']]).hexdigest()
    found = []
    for n in j['nodes']:
        if 'mesh' not in n or 'bones_feature' in (n.get('extras') or {}):
            continue
        for p in j['meshes'][n['mesh']]['primitives']:
            for k, v in sorted(p['attributes'].items()) + ([('indices', p['indices'])] if 'indices' in p else []):
                a = j['accessors'][v]
                found.append((k, a['count'], a['type'], a['componentType'], a.get('byteOffset', 0), view_bytes(a['bufferView'])))
    found += [view_bytes(im['bufferView']) for im in j.get('images', []) if 'bufferView' in im]
    return found


def main():
    clean = '--clean' in sys.argv
    stamp = datetime.datetime.now().strftime('%Y-%m-%d-%H%M%S')
    backup = os.path.join(ROOT, 'build', 'scan-clean-backup', stamp)
    found = 0
    for folder in sorted(glob.glob(os.path.join(ROOT, 'packs', '*', 'specimens', '*'))):
        rel = os.path.relpath(folder, ROOT).replace('\\', '/')
        glb, settings = os.path.join(folder, 'display.glb'), os.path.join(folder, 'model.json')
        if os.path.exists(glb) and (problems := glb_problems(glb)):
            found += 1
            print(f'{rel}/display.glb: holds {", ".join(problems)}')
            if clean:
                data = cleaned_glb(glb)
                os.makedirs(os.path.join(backup, rel), exist_ok=True)
                shutil.copy2(glb, os.path.join(backup, rel, 'display.glb'))
                with open(glb + '.cleaning', 'wb') as f:
                    f.write(data)
                os.replace(glb + '.cleaning', glb)
                print('    cleaned (the old file is in ' + os.path.relpath(backup, ROOT).replace('\\', '/') + ')')
        if os.path.exists(settings) and (problems := model_json_problems(settings)):
            found += 1
            print(f'{rel}/model.json: holds {", ".join(problems)}')
            if clean:
                os.makedirs(os.path.join(backup, rel), exist_ok=True)
                shutil.move(settings, os.path.join(backup, rel, 'model.json'))
                print('    moved to ' + os.path.relpath(backup, ROOT).replace('\\', '/'))
    if found == 0:
        print("The collection's scans hold only what came with them.")
    elif not clean:
        print(f'{found} to clean: run again with --clean.')
    sys.exit(1 if found and not clean else 0)


if __name__ == '__main__':
    main()
