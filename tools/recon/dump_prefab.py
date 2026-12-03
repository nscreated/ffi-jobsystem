#!/usr/bin/env python3
"""Read-only: print the GameObject tree (with component types) of prefabs in a bundle.
  dump_prefab.py GAME --bundles REGEX [--root NAME_REGEX]"""
import argparse, glob, os, re
import UnityPy

ap = argparse.ArgumentParser()
ap.add_argument("game")
ap.add_argument("--bundles", required=True)
ap.add_argument("--root", default=".*")
a = ap.parse_args()

root = None
for d in os.listdir(a.game):
    if d.endswith("_Data"):
        root = os.path.join(a.game, d, "StreamingAssets", "aa", "StandaloneWindows64")
bre, rre = re.compile(a.bundles, re.I), re.compile(a.root, re.I)

def pid(p):
    return getattr(p, "path_id", getattr(p, "m_PathID", 0))

def comp_ptrs(go):
    for c in go.m_Components:
        yield c.component if hasattr(c, "component") else c

def comp_name(ptr):
    try:
        o = ptr.deref()
        t = o.type.name
        if t == "MonoBehaviour":
            d = o.read()
            try:
                return (lambda s: f"{getattr(s,'m_Namespace','')}.{s.m_ClassName}")(d.m_Script.read())
            except Exception:
                return "MonoBehaviour"
        return t
    except Exception:
        return "?"

def transform_of(go):
    for p in comp_ptrs(go):
        try:
            o = p.deref()
            if o.type.name in ("Transform", "RectTransform"):
                return o.read()
        except Exception:
            pass
    return None

def walk(tr, depth):
    go = tr.m_GameObject.read()
    names = [comp_name(p) for p in comp_ptrs(go) if comp_name(p) not in ("Transform",)]
    print("  " * depth + f"{go.m_Name}  [{', '.join(names)}]")
    for ch in tr.m_Children:
        try:
            walk(ch.read(), depth + 1)
        except Exception as e:
            print("  " * (depth + 1) + f"(error: {e})")

for path in sorted(glob.glob(os.path.join(root, "*.bundle"))):
    if not bre.search(os.path.basename(path)):
        continue
    print("==", os.path.basename(path))
    env = UnityPy.load(path)
    for obj in env.objects:
        if obj.type.name not in ("Transform", "RectTransform"):
            continue
        tr = obj.read()
        if pid(tr.m_Father) != 0:
            continue
        name = tr.m_GameObject.read().m_Name
        if rre.search(name):
            print(f"--- prefab root: {name}")
            walk(tr, 1)
