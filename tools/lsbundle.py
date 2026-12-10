#!/usr/bin/env python3
"""List the container of Addressables bundles: lsbundle.py <game install dir> <prefix>[,<prefix>...]
Prints type, container path and size (textures) for every bundle whose file name starts with a prefix.
Run with the extractor venv: tools/extractor/.venv/bin/python -I tools/lsbundle.py ..."""
import glob, os, sys
import UnityPy

game, prefixes = sys.argv[1], sys.argv[2].split(",")
base = glob.glob(os.path.join(game, "*_Data", "StreamingAssets", "aa", "StandaloneWindows64"))[0]
for p in prefixes:
    for b in sorted(glob.glob(os.path.join(base, p + "_assets_all_*.bundle")) + glob.glob(os.path.join(base, p + "_*.bundle"))):
        print("==", os.path.basename(b), os.path.getsize(b))
        env = UnityPy.load(b)
        for k, r in env.container.items():
            extra = ""
            if r.type.name == "Texture2D":
                o = r.read(); extra = f" {o.m_Width}x{o.m_Height}"
            print(f"  {r.type.name:10} {k}{extra}")
        break
