#!/usr/bin/env python3
"""Read-only: export TextAssets whose container path matches a regex.
  export_assets.py GAME --bundles REGEX --paths REGEX --out DIR
Files are written under DIR with the 'Assets/GameAssets/Serial/Res/Map/' prefix removed."""
import argparse, glob, os, re
import UnityPy

ap = argparse.ArgumentParser()
ap.add_argument("game")
ap.add_argument("--bundles", required=True)
ap.add_argument("--paths", default=".*")
ap.add_argument("--out", required=True)
a = ap.parse_args()

root = None
for d in os.listdir(a.game):
    if d.endswith("_Data"):
        root = os.path.join(a.game, d, "StreamingAssets", "aa", "StandaloneWindows64")
bre, pre = re.compile(a.bundles, re.I), re.compile(a.paths, re.I)
n = 0
for path in sorted(glob.glob(os.path.join(root, "*.bundle"))):
    if not bre.search(os.path.basename(path)):
        continue
    env = UnityPy.load(path)
    for key, ref in env.container.items():
        if not pre.search(key):
            continue
        try:
            d = ref.read()
            raw = d.m_Script
        except Exception:
            continue
        data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
        rel = key.replace("Assets/GameAssets/Serial/Res/Map/", "")
        dest = os.path.join(a.out, rel)
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, "wb") as f:
            f.write(data)
        n += 1
print(f"-- {n} files written to {a.out}")
