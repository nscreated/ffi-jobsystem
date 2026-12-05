#!/usr/bin/env python3
"""Read-only: print asset paths (and types) inside bundles whose file name matches a regex.
  list_container.py GAME --bundles REGEX [--names REGEX]"""
import argparse, glob, os, re
import UnityPy

ap = argparse.ArgumentParser()
ap.add_argument("game")
ap.add_argument("--bundles", required=True)
ap.add_argument("--names", default=".*")
a = ap.parse_args()

root = None
for d in os.listdir(a.game):
    if d.endswith("_Data"):
        root = os.path.join(a.game, d, "StreamingAssets", "aa", "StandaloneWindows64")
bre, nre = re.compile(a.bundles, re.I), re.compile(a.names, re.I)
for path in sorted(glob.glob(os.path.join(root, "*.bundle"))):
    if not bre.search(os.path.basename(path)):
        continue
    print("==", os.path.basename(path))
    env = UnityPy.load(path)
    for key, ref in sorted(env.container.items(), key=lambda kv: kv[0]):
        if not nre.search(key):
            continue
        try:
            t = (ref.deref() if hasattr(ref, "deref") else ref).type.name
        except Exception:
            t = "?"
        print(f"  {t:12} {key}")
