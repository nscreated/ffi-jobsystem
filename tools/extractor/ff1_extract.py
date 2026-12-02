#!/usr/bin/env python3
"""FFV-Total-Replacement asset extractor.

Reads assets from YOUR OWN Final Fantasy (FFI) Pixel Remaster install and writes
them to <FFV folder>/BepInEx/ff1-cache/ for the plugin to use. Nothing is
redistributed; the cache is built on your machine from your own game files.
"""
import argparse
import glob
import os
import sys

# ---- Manifest: add a line here to extract another asset ---------------------
# (bundle base name, Unity type, asset name, output file, expected (w, h) or None)
MANIFEST = [
    ("common_title", "Texture2D", "TitleLogoImage_EN", "title_logo_en.png", (1728, 530)),
]
# -----------------------------------------------------------------------------

FFI_DIRNAME = "FINAL FANTASY PR"
FFV_DIRNAME = "FINAL FANTASY V PR"
AA_REL = os.path.join("StreamingAssets", "aa", "StandaloneWindows64")


def steam_common_dirs():
    home = os.path.expanduser("~")
    return [
        os.path.join(home, ".steam", "root", "steamapps", "common"),
        os.path.join(home, ".local", "share", "Steam", "steamapps", "common"),
        os.path.join(home, ".var", "app", "com.valvesoftware.Steam", ".local",
                     "share", "Steam", "steamapps", "common"),
    ]


def detect(dirname):
    for c in steam_common_dirs():
        p = os.path.join(c, dirname)
        if os.path.isdir(p):
            return p
    return ""


def bundle_dir(game):
    hits = glob.glob(os.path.join(game, "*_Data", AA_REL))
    return hits[0] if hits else None


def ask(prompt, default):
    shown = f" [{default}]" if default else ""
    try:
        ans = input(f"{prompt}{shown}: ").strip().strip('"').strip("'")
    except EOFError:
        ans = ""
    return os.path.expanduser(ans) if ans else default


def main():
    ap = argparse.ArgumentParser(description=__doc__,
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--ffi", help="Final Fantasy (FFI) Pixel Remaster install folder")
    ap.add_argument("--ffv", help="Final Fantasy V Pixel Remaster install folder")
    ap.add_argument("--out", help="override output folder (default: <ffv>/BepInEx/ff1-cache)")
    args = ap.parse_args()

    print("FFV Total Replacement - FFI asset extractor\n")

    ffi = args.ffi or ask("Path to your FINAL FANTASY (FFI) Pixel Remaster folder", detect(FFI_DIRNAME))
    if not ffi or not bundle_dir(ffi):
        sys.exit(f"ERROR: no Unity bundles found under '{ffi}'. "
                 "Point me at the folder containing 'FINAL FANTASY.exe'.")

    if args.out:
        out = args.out
    else:
        ffv = args.ffv or ask("Path to your FINAL FANTASY V Pixel Remaster folder", detect(FFV_DIRNAME))
        if not ffv or not os.path.isdir(ffv):
            sys.exit(f"ERROR: FFV folder '{ffv}' not found.")
        out = os.path.join(ffv, "BepInEx", "ff1-cache")
    os.makedirs(out, exist_ok=True)

    print("\nLoading UnityPy (first run can take a few seconds)...")
    import UnityPy

    bdir = bundle_dir(ffi)
    failures = 0
    for prefix, utype, name, outfile, size in MANIFEST:
        print(f"\n- {outfile}  <-  {prefix} / {utype} / {name}")
        bundles = sorted(glob.glob(os.path.join(bdir, f"{prefix}_assets_all_*.bundle")))
        if not bundles:
            print(f"  FAILED: bundle '{prefix}' not found")
            failures += 1
            continue
        done = False
        for b in bundles:
            env = UnityPy.load(b)
            for obj in env.objects:
                if obj.type.name != utype:
                    continue
                data = obj.read()
                if data.m_Name != name:
                    continue
                img = data.image
                if size and (img.width, img.height) != size:
                    print(f"  WARNING: size {img.width}x{img.height}, expected {size[0]}x{size[1]}")
                dest = os.path.join(out, outfile)
                tmp = dest + ".tmp"
                img.save(tmp, format="PNG")
                os.replace(tmp, dest)
                print(f"  OK: {img.width}x{img.height} -> {dest}")
                done = True
                break
            if done:
                break
        if not done:
            print("  FAILED: asset not found in bundle")
            failures += 1

    print("\nDone." if not failures else f"\nFinished with {failures} failure(s).")
    sys.exit(1 if failures else 0)


if __name__ == "__main__":
    main()
