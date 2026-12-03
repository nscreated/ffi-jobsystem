#!/usr/bin/env python3
"""Read-only: list/export TextAssets from a game's bundles.
  dump_text.py GAME --names REGEX [--bundles REGEX] [--export DIR]
Without --export it only lists. Never modifies the game."""
import argparse, os, re, glob
import UnityPy

ap = argparse.ArgumentParser()
ap.add_argument("game")
ap.add_argument("--names", default=".*", help="regex on TextAsset name")
ap.add_argument("--bundles", default=".*", help="regex on bundle file name")
ap.add_argument("--export", help="folder to write files into")
a = ap.parse_args()

root = None
for d in os.listdir(a.game):
    if d.endswith("_Data"):
        root = os.path.join(a.game, d, "StreamingAssets", "aa", "StandaloneWindows64")
if not root or not os.path.isdir(root):
    raise SystemExit("bundle folder not found under " + a.game)

nre, bre = re.compile(a.names, re.I), re.compile(a.bundles, re.I)
count = 0
for path in sorted(glob.glob(os.path.join(root, "*.bundle"))):
    bname = os.path.basename(path)
    if not bre.search(bname):
        continue
    try:
        env = UnityPy.load(path)
    except Exception as e:
        print("!! cannot load", bname, e)
        continue
    for obj in env.objects:
        if obj.type.name != "TextAsset":
            continue
        try:
            d = obj.read()
        except Exception:
            continue
        name = getattr(d, "m_Name", "") or getattr(d, "name", "")
        if not nre.search(name):
            continue
        raw = d.m_Script
        data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
        count += 1
        print(f"{bname}\t{name}\t{len(data)} bytes")
        if a.export:
            os.makedirs(a.export, exist_ok=True)
            with open(os.path.join(a.export, name.replace("/", "_")), "wb") as f:
                f.write(data)
print(f"-- {count} TextAssets matched")
