#!/usr/bin/env python3
"""Print top-level public members of decompiled interop classes (skips nested types)."""
import re, sys
SKIP = re.compile(r"Native(Method|Field|Class)|BackingField|_index_|static string _|__c\b|_d__|DisplayClass")
for path in sys.argv[1:]:
    print("===", path)
    try:
        lines = open(path, encoding="utf-8", errors="replace").read().splitlines()
    except OSError as e:
        print("!! cannot read:", e); continue
    pub = [(len(l) - len(l.lstrip()), l.strip()) for l in lines if l.lstrip().startswith("public")]
    if len(pub) < 2:
        continue
    cls_indent = pub[0][0]
    deeper = [i for i, _ in pub if i > cls_indent]
    if not deeper:
        continue
    ind = min(deeper)
    shown = 0
    for i, text in pub:
        if i == ind and not SKIP.search(text):
            print("  " + text[:150]); shown += 1
            if shown >= 150:
                print("  ..."); break
