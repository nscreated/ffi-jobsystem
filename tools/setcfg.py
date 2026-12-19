#!/usr/bin/env python3
"""Set BepInEx cfg values of one section, creating the section / keys if missing.
  setcfg.py SECTION KEY VALUE [KEY VALUE ...]"""
import os, re, sys

section, pairs = sys.argv[1], sys.argv[2:]
if not pairs or len(pairs) % 2: sys.exit(__doc__)
cfg = os.path.expanduser(
    "~/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/config/com.typingcat.ffv.ff1mod.cfg")
# the plugin id (and so the file name) changed 2026-12-13: carry the old settings over first, as the plugin does
old = os.path.join(os.path.dirname(cfg), "com.nscreated.ffv.ff1mod.cfg")
if not os.path.exists(cfg) and os.path.exists(old):
    import shutil
    shutil.copyfile(old, cfg)
lines = open(cfg, encoding="utf-8").read().splitlines()
want, cur, hdr = dict(zip(pairs[::2], pairs[1::2])), None, None
left = dict(want)
for n, l in enumerate(lines):
    if m := re.match(r"\s*\[(.+)\]\s*$", l):
        cur = m.group(1)
        if cur == section: hdr = n
    elif cur == section and (m := re.match(r"\s*([^#=]+?)\s*=", l)) and m.group(1) in left:
        lines[n] = f"{m.group(1)} = {left.pop(m.group(1))}"
if left and hdr is None:
    lines += ["", f"[{section}]"]
    hdr = len(lines) - 1
if left: lines[hdr + 1:hdr + 1] = [f"{k} = {v}" for k, v in left.items()]
open(cfg, "w", encoding="utf-8").write("\n".join(lines) + "\n")
for k, v in want.items(): print(f"set [{section}] {k} = {v}")
