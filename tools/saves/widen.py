#!/usr/bin/env python3
"""Test data for 7.1 (MASTER-PLAN rule: a save with more than five owned characters).

Reads a save SaveCheck kept (SAVEKEEP=file, plain JSON) and its .state file, adds N reserve characters
(owned, not in the party) cloned from the members with new owned ids and their own names, and writes
<out> and <out>.state (the state the load must show). Status rows: reserve k uses 11 (the free 5th row),
then cycles 7..10 - enough for a capacity test; real reserves get their own rows (rule 7).

  python3 tools/saves/widen.py kept.json wide.json 4
then load it on a fresh boot: SAVECHECK=true SAVELOAD='Z:\\...\\wide.json' tools/autotest.sh
"""
import json, re, sys

src, out, n = sys.argv[1], sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 4
d = json.load(open(src))
u = json.loads(d["userData"])
oc = json.loads(u["ownedCharacterList"])
chars = [json.loads(c) for c in oc["target"]]
state = open(src + ".state").read()

added = []
for k in range(n):
    c = dict(chars[k % len(chars)])
    cid = len(chars) + 1
    c["id"] = str(cid)
    c["characterStatusId"] = str(11 if k == 0 else 7 + (k - 1) % 4)
    c["name"] = f"Res{cid}"
    c["isEnableCorps"] = "False"
    chars.append(c)
    added.append(f"{cid}:s{c['characterStatusId']}j{c['jobId']}'{c['name']}'")

oc["target"] = [json.dumps(c, separators=(",", ":")) for c in chars]
u["ownedCharacterList"] = json.dumps(oc, separators=(",", ":"))
d["userData"] = json.dumps(u, separators=(",", ":"))
json.dump(d, open(out, "w"), separators=(",", ":"))

m = re.search(r"owned (\d+) \[([^\]]*)\]", state)
state = state[:m.start()] + f"owned {len(chars)} [{m.group(2)} {' '.join(added)}]" + state[m.end():]
open(out + ".state", "w").write(state)
print(f"{out}: {len(chars)} owned ({', '.join(added)} added)")
