#!/usr/bin/env python3
"""FFI's monsters in FFV's stat system, at their FFI strength (no scaling), as a CSV for review.

  python3 tools/monsters/export_csv.py            first: writes the vanilla lists this reads
  python3 tools/monsters/translate.py [out.csv]   default: research/ff1-monsters-translated.csv (git-ignored: game data)

Each stat is converted by what it does in the damage / hit formulas:
  attack         x 1.5 / 1.0625 (FFI rolls 1-2x attack, FFV 1-1.125x), x (1 + critical / 200)
  evasion, magic_evasion   / 2 (FFI counts in 200ths, FFV in percent)
  magic_defense  FFI magic evasion / 8; agility 15 + half (FFV's ATB speed); both are judgment calls
  magic          intelligence for monsters that cast or use skills, else 0
  mp             average MP spent per turn (FFV's costs, FFI's odds) x TURNS, at least the priciest spell
  hp, attack_count, defense   unchanged
Level stays empty: FFI's monsters have none.
"""
import collections, csv, os, sys
import data, gen

TURNS = {False: 10, True: 30}                    # turns of casting the MP covers: regular, boss
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "research", "ff1-monsters-translated.csv")
ELEMENT = {"Fire": "Fire", "Ice": "Ice", "Lightning": "Lightning", "Earth": "Earth", "Poison/Stone": "Poison", "Dia": "Holy"}
# FFI resists statuses through "elements"; in FFV they are status immunities (gen.ATTR_COND)
IMMUNE = {"Status": ["Silence", "Sleep", "Paralyze", "Blind", "Confuse"], "Poison/Stone": ["Poison", "Petrify"],
          "Time": ["Slow", "Stop"], "Death": ["KO"]}
STATUS = {"Paralysis": "Paralyze", "Darkness": "Blind", "Confusion": "Confuse"}
SPECIES = {"Undead": "Undead", "Dragon": "Dragon", "Beast": "Creature", "Aquatic": "Creature", "Mage": "Human", "Giant": "Human"}
ATTACK, FLEE = 1, 95                             # FFI ability ids

split = lambda s: [x for x in s.split("; ") if x]
join = lambda xs: "; ".join(dict.fromkeys(xs))
half_up = lambda x: int(x + 0.5)


def read(name):
    with open(os.path.join(data.ROOT, "csv", name), encoding="utf-8") as f: return list(csv.DictReader(f))


def main():
    g = gen.Gen(); raw = data.by_id(g.fm)
    cols = list(read("ffv_monsters.csv")[0])
    cols.insert(cols.index("abilities") + 1, "ability_details")
    cols.insert(cols.index("species") + 1, "ff1_species")

    def spell(a):
        """(FFI name, FFV ability used, MP cost); None where FFV has no counterpart"""
        if a not in gen.ABIL: return g.fnames[a], None, 0
        base = gen.ABIL[a][0]
        if base == gen.SHELL: base = g._shell()
        return g.fnames[a], g.vnames[base], gen.num(g.vab[base], "use_value")

    rows = []
    for r in read("ffi_monsters.csv"):
        n = lambda c: int(r[c])
        boss = r["boss"] == "1"
        acts = [(a, max(w, 1)) for a, w in g.f_acts(raw[n("id")])]
        total = sum(w for _, w in acts)
        share = collections.OrderedDict()
        for a, w in acts:
            if a != ATTACK: share[spell(a)] = share.get(spell(a), 0) + w
        caster = any(a not in (ATTACK, FLEE) for a, _ in acts)
        per_turn = sum(k[2] * w for k, w in share.items()) / total
        mp = half_up(max([per_turn * TURNS[boss]] + [k[2] for k in share]))
        lost = [x for x in split(r["weak"]) if x not in ELEMENT] + [x for x in split(r["resist"]) if x not in ELEMENT and x not in IMMUNE]
        if lost: print("no FFV element:", r["name"], lost)
        out = {c: r.get(c, "") for c in cols}
        out.update(
            id=f"ff1-{n('id'):03d}", level="", mp=mp,
            species=join(SPECIES[s] for s in split(r["species"]) if s in SPECIES), ff1_species=r["species"],
            attack=half_up(n("attack") * 1.5 / 1.0625 * (1 + n("critical") / 200)), attack_count=max(1, n("attack_count")),
            accuracy=75, critical=0, magic_defense=half_up(n("magic_evasion") / 8), evasion=half_up(n("evasion") / 2),
            magic_evasion=min(95, half_up(n("magic_evasion") / 2)), agility=half_up(15 + n("agility") / 2),
            magic=n("intelligence") if caster else 0, intelligence=0, luck=0,
            weak=join(ELEMENT[x] for x in split(r["weak"]) if x in ELEMENT),
            resist=join(ELEMENT[x] for x in split(r["resist"]) if x in ELEMENT),
            status_immune=join([s for x in split(r["resist"]) for s in IMMUNE.get(x, [])] +
                               [STATUS.get(x, x) for x in split(r["status_immune"])]),
            attack_status=join(STATUS.get(x, x) for x in split(r["attack_status"])),
            abilities=join(f"{k[0]} ({k[2]} MP)" if k[1] else f"{k[0]} (no FFV version)" for k in share),
            ability_details=join(f"{k[0]}{'' if k[1] in (k[0], None) else ' [FFV ' + k[1] + ']'}: {k[2] if k[1] else '-'} MP, "
                                 f"{100 * w / total:.0f}% of turns" for k, w in share.items()))
        rows.append(out)
    with open(OUT, "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, cols); w.writeheader(); w.writerows(rows)
    print(f"{os.path.abspath(OUT)}: {len(rows)} monsters")


if __name__ == "__main__": main()
