#!/usr/bin/env python3
"""Read-only: report whether named properties in a decompiled interop class have get/set.
  has_setter.py FILE.cs PropName [PropName ...]"""
import re, sys

path, names = sys.argv[1], sys.argv[2:]
lines = open(path, encoding="utf-8", errors="replace").read().splitlines()
for name in names:
    pat = re.compile(r"^(\s*)public [^=;(]*\b" + re.escape(name) + r"\s*$")
    hits = 0
    for i, l in enumerate(lines):
        m = pat.match(l)
        if not m:
            continue
        ind = m.group(1)
        get = st = False
        j = i + 1
        while j < len(lines) and lines[j] != ind + "}":
            s = lines[j].strip()
            if s == "get": get = True
            if s == "set": st = True
            j += 1
        hits += 1
        print(f"{name}: get={get} set={st}  (line {i+1})")
    if not hits:
        print(f"{name}: not found as a property")
