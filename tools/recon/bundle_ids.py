#!/usr/bin/env python3
"""Read-only: show the serialized-file (CAB) names and AssetBundle names of bundles.
  bundle_ids.py GAME --bundles REGEX"""
import argparse, glob, os, re
import UnityPy

ap = argparse.ArgumentParser()
ap.add_argument("game")
ap.add_argument("--bundles", required=True)
a = ap.parse_args()

root = None
for d in os.listdir(a.game):
    if d.endswith("_Data"):
        root = os.path.join(a.game, d, "StreamingAssets", "aa", "StandaloneWindows64")
bre = re.compile(a.bundles, re.I)
for path in sorted(glob.glob(os.path.join(root, "*.bundle"))):
    if not bre.search(os.path.basename(path)):
        continue
    env = UnityPy.load(path)
    print("==", os.path.basename(path))
    print("   CABs:", [getattr(x, "name", None) for x in env.assets][:4])
    for obj in env.objects:
        if obj.type.name == "AssetBundle":
            d = obj.read()
            print("   m_Name =", getattr(d, "m_Name", None), "| m_AssetBundleName =", getattr(d, "m_AssetBundleName", None))
            break
