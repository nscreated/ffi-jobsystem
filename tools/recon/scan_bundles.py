#!/usr/bin/env python3
"""Read-only recon of a game's Addressables bundles.
  --list   : print bundle base names only (fast)
  otherwise: list/export Texture2D/Sprite assets matching --names
             from bundles whose file name matches --bundles."""
import argparse, os, re, sys, glob
import UnityPy

ap = argparse.ArgumentParser()
ap.add_argument("game", help="game install folder")
ap.add_argument("--list", action="store_true", help="list bundle base names and exit")
ap.add_argument("--bundles", default="title|advert|splash|logo",
                help="regex on bundle FILE names")
ap.add_argument("--names", default="logo|title",
                help="regex on asset names")
ap.add_argument("--export", help="folder to write PNGs into")
args = ap.parse_args()

cands = sorted(glob.glob(os.path.join(args.game, "*_Data", "StreamingAssets",
                                      "aa", "StandaloneWindows64", "*.bundle")))
if not cands:
    sys.exit("No bundles found. Check the game path.")

def base(p):
    return re.split(r"_(assets|scenes)_all_", os.path.basename(p))[0]

if args.list:
    for n in sorted({base(b) for b in cands}):
        print(n)
    sys.exit(0)

bre, nre = re.compile(args.bundles, re.I), re.compile(args.names, re.I)
count = 0
for b in cands:
    bn = os.path.basename(b)
    if not bre.search(bn):
        continue
    try:
        env = UnityPy.load(b)
    except Exception as e:
        print(f"[skip] {bn}: {e}")
        continue
    for obj in env.objects:
        if obj.type.name not in ("Texture2D", "Sprite"):
            continue
        try:
            d = obj.read()
            name = d.m_Name
            if not nre.search(name):
                continue
            img = d.image
            print(f"{bn} | {obj.type.name:9} | {name} | {img.width}x{img.height}")
            count += 1
            if args.export:
                out = os.path.join(args.export, base(b))
                os.makedirs(out, exist_ok=True)
                img.save(os.path.join(out, f"{obj.type.name}_{name}_{obj.path_id}.png"))
        except Exception as e:
            print(f"[err] {bn} {obj.type.name}: {e}")
print(f"\n{count} matching assets.")
