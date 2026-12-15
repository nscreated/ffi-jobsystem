"""Balance by calculation (issue #14): FFI's fights against the mod's, from both games' data and damage formulas.

    python3 tools/monsters/balance.py [monster_rows_dir]   (default: <FFV>/BepInEx/ff1-cache/monsters/rows)

For each stage and each monster party met there (FFI's encounter sets), with the reference party of
party_model.py at the stage's level:
  * rounds: rounds the party's weapon attacks need to kill the monster party
  * hurt:   share of a member's HP the monster party's attacks take per round
  * exp:    share of a level (EXP to the next level) one fight gives each member
FFI's and the mod's side by side: they should match (gen.py solves HP and attack from the same model).
"""
import csv, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import party_model as pm  # noqa: E402

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
GAME = os.path.expanduser("~/.steam/root/steamapps/common/FINAL FANTASY V PR")
ROWS = sys.argv[1] if len(sys.argv) > 1 else os.path.join(GAME, "BepInEx", "ff1-cache", "monsters", "rows")
M = os.path.join(ROOT, "extracted")


def tab(path): return list(csv.DictReader(open(path, encoding="utf-8")))
def n(r, k): return int(r.get(k) or 0)


fmon = {n(r, "id"): r for r in tab(f"{M}/ffi-master/monster")}
vmon = {n(r, "id"): r for r in tab(f"{ROWS}/monster.csv")}            # 1000 + FFI id
fparty = {n(r, "id"): r for r in tab(f"{M}/ffi-master/monster_party")}
fset = {n(r, "id"): r for r in tab(f"{M}/ffi-master/monster_set")}
fexp = {n(r, "lv"): n(r, "total_exp") for r in tab(f"{M}/ffi-master/exp_table") if r["type_id"] == "1" and r["group_id"] == "1"}
vexp = {n(r, "lv"): n(r, "total_exp") for r in tab(f"{M}/ffv-master/exp_table") if r["type_id"] == "1" and r["group_id"] == "1"}
names = {}
for l in open(f"{M}/ffi-text/system_en", encoding="utf-8"):
    if "\t" in l: k, v = l.rstrip("\n").split("\t", 1); names[k] = v

# stage, party level, FFI encounter sets (the first continent's world cells; FFI's walkthrough levels)
STAGES = [("Corneria", 3, [52, 56]), ("Chaos Shrine area", 5, [53]), ("Pravoka road", 7, [57, 54]),
          ("East of Corneria", 8, [59, 58])]
BOSSES = [("Garland", 2, 106)]


def fight(L, members):
    f = [fmon[m] for m in members]; v = [vmon[1000 + m] for m in members]
    rf = sum(n(r, "hp") / pm.ffi_out(L, n(r, "defense")) for r in f)
    rv = sum(n(r, "hp") / pm.ffv_out(L, n(r, "defense")) for r in v)
    hf = sum(pm.ffi_hurt(L, n(r, "attack"), n(r, "attack_count")) for r in f)
    hv = sum(pm.ffv_hurt(L, n(r, "attack"), max(1, n(r, "attack_count"))) for r in v)
    ef = sum(n(r, "exp") for r in f) / 4 / (fexp[L + 1] - fexp[L])
    ev = sum(n(r, "exp") for r in v) / 4 / (vexp[L + 1] - vexp[L])
    return rf, rv, hf, hv, ef, ev


def label(members):
    c = {}
    for m in members:
        nm = names.get(fmon[m]["mes_id_name"], str(m)); c[nm] = c.get(nm, 0) + 1
    return ", ".join(f"{k} x{v}" for k, v in c.items())


def line(stage, who, r):
    print(f"{stage:17} {who[:34]:34} {r[0]:7.1f}/{r[1]:<7.1f} {100*r[2]:9.0f}/{100*r[3]:<9.0f} {100*r[4]:8.0f}/{100*r[5]:<7.0f}")


print(f"{'stage':17} {'party':34} {'rounds FFI/mod':>15} {'hurt%/rnd FFI/mod':>19} {'exp%lv FFI/mod':>16}")
for stage, L, sets in STAGES:
    seen = set()
    for sid in sets:
        for i in range(1, 9):
            pid = n(fset[sid], f"monster_set{i}")
            if not pid or pid in seen: continue
            seen.add(pid)
            mem = [n(fparty[pid], f"monster{j}") for j in range(1, 10) if n(fparty[pid], f"monster{j}")]
            line(stage, label(mem), fight(L, mem))
for nm, L, mid in BOSSES:
    line("boss", nm, fight(L, [mid]))
