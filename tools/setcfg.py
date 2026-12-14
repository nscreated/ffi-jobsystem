#!/usr/bin/env python3
"""Set a BepInEx cfg value, creating the section/key if missing.
  setcfg.py SECTION KEY VALUE [CFGPATH]"""
import os, re, sys

section, key, value = sys.argv[1:4]
cfg = sys.argv[4] if len(sys.argv) > 4 else os.path.expanduser(
    "~/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/config/com.typingcat.ffv.ff1mod.cfg")
# the plugin id (and so the file name) changed 2026-12-13: carry the old settings over first, as the plugin does
old = os.path.join(os.path.dirname(cfg), "com.nscreated.ffv.ff1mod.cfg")
if not os.path.exists(cfg) and os.path.exists(old):
    import shutil
    shutil.copyfile(old, cfg)
lines = open(cfg, encoding="utf-8").read().splitlines()
cur, hdr, done = None, None, False
for n, l in enumerate(lines):
    m = re.match(r"\s*\[(.+)\]\s*$", l)
    if m:
        cur = m.group(1)
        if cur == section:
            hdr = n
        continue
    if cur == section and re.match(r"\s*" + re.escape(key) + r"\s*=", l):
        lines[n] = f"{key} = {value}"
        done = True
        break
if not done:
    if hdr is None:
        lines += ["", f"[{section}]", f"{key} = {value}"]
    else:
        lines.insert(hdr + 1, f"{key} = {value}")
open(cfg, "w", encoding="utf-8").write("\n".join(lines) + "\n")
print(f"set [{section}] {key} = {value}")
