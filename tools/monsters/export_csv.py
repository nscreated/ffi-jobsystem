#!/usr/bin/env python3
"""Vanilla monster lists of FFI and FFV Pixel Remaster as readable CSVs, from the games' own master tables.

  python3 tools/monsters/export_csv.py [outdir]      default: extracted/csv (git-ignored: game data)

Writes ffi_monsters.csv and ffv_monsters.csv: one row per row of the game's monster table, the same columns in
both. Numbers are the game's own, unscaled. Ids of items, elements, statuses, species and abilities become names;
an id without a known meaning stays visible ("status 79"). Left out: columns that are 0 in every row of both
games, and display / engine ids (cursor, entrance, sprite, effect, command and flag groups).
"""
import collections, csv, os, re, sys
import data

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(data.ROOT, "csv")
clean = lambda s: re.sub(r"<[^>]+>", "", s or "").strip()

# Element and species names are not in the tables. FFI's: docs/MONSTERS.md. FFV's: the same, with water / wind
# read off the monsters (5: Sandboil and Ifrit weak, Acrophies absorbs; 8: Moldwynd, Enchanted Fan absorb).
ELEMENT = {"ffi": {1: "Fire", 2: "Ice", 3: "Lightning", 4: "Earth", 5: "Status", 6: "Poison/Stone", 7: "Time",
                   8: "Death", 9: "Dia"},
           "ffv": {1: "Fire", 2: "Ice", 3: "Lightning", 4: "Earth", 5: "Water", 6: "Poison", 7: "Holy", 8: "Wind"}}
# attribute_group.type_id
TYPES = {"ffi": {1: "weak", 2: "resist"}, "ffv": {1: "weak", 2: "resist", 3: "immune", 4: "absorb"}}
SPECIES = {"ffi": {1: "Regenerative", 2: "Mage", 3: "Aquatic", 4: "Beast", 5: "Undead", 6: "Giant", 7: "Dragon",
                   8: "Magical"},
           "ffv": {1: "Human", 2: "Creature", 3: "Aevis", 4: "Desert", 5: "Dragon", 6: "Undead"}}
# statuses without a name in the text (the rest: condition.mes_id_name)
STATUS = {"ffi": {9: "Poison", 10: "Petrify", 11: "Confusion"},
          "ffv": {9: "Blind", 10: "Poison", 11: "Petrify", 13: "Mini", 14: "Toad", 19: "Float", 69: "Float",
                  73: "Blind"}}
REGEN_FFI = 29                     # FFI's initial_condition holds the condition itself, not a group
NORMAL = {"ffi": {1}, "ffv": {381, 721, 608}}   # not listed: the plain attack (FFV: also the confused one, and "do nothing")


def groups(game, table, col, *more):
    out = collections.defaultdict(list)
    for r in data.table(game, table):
        out[int(r["group_id"])].append(tuple(int(r[c]) for c in (col, *more)))
    return out


def export(game):
    text = data.text(game)
    items = {int(r["id"]): clean(text.get(r["mes_id_name"], r["mes_id_name"])) for r in data.table(game, "content")}
    abil = {k: clean(v) for k, v in data.ability_names(game).items()}
    ability = lambda a: abil[a] if abil.get(a, "None") not in ("", "None") and not abil[a].startswith("MSG_") else f"ability {a}"
    status = {}
    for r in data.table(game, "condition"):
        n = clean(text.get(r["mes_id_name"], "")) if r["mes_id_name"] != "None" else ""
        status[int(r["id"])] = STATUS[game].get(int(r["id"])) or (n if n not in ("", "None") else f"status {r['id']}")
    if game == "ffi": status[REGEN_FFI] = "Regen"
    attr, cond, spec = (groups(game, "attribute_group", "attribute_id", "type_id"),
                        groups(game, "condition_group", "condition_id"), groups(game, "species_group", "species_id"))
    script = {r["id"]: r["script_name"] for r in data.table(game, "monster_ai_script")}
    ai = data.ai_scripts(game)
    parties = collections.Counter()
    for p in data.table(game, "monster_party"):
        for m in {p[f"monster{i}"] for i in range(1, 10)}: parties[m] += 1
    join = lambda names: "; ".join(dict.fromkeys(names))
    item = lambda i: "" if int(i) == 0 else items.get(int(i), f"item {i}")
    sts = lambda ids: join(status.get(i, f"status {i}") for i in ids)

    rows = []
    for m in data.table(game, "monster"):
        n = lambda c: int(m[c])
        res = attr.get(n("resistance_attribute"), [])
        el = lambda t: join(ELEMENT[game].get(a, f"element {a}") for a, k in res if TYPES[game].get(k) == t)
        other = [(a, k) for a, k in res if k not in TYPES[game]]
        assert not other, (game, m["id"], other)
        init = [n("initial_condition")] if game == "ffi" and n("initial_condition") else \
            [c for c, in cond.get(n("initial_condition"), [])]
        acts = [a for a, _ in data.acts(ai[script[m["script_id"]]]) if a not in NORMAL[game]]
        rows.append({
            "id": m["id"], "name": clean(text.get(m["mes_id_name"], m["mes_id_name"])), "boss": m["boss"],
            "species": join(SPECIES[game][s] for s, in spec.get(n("species"), [])),
            "level": m["lv"], "hp": m["hp"], "mp": m["mp"], "exp": m["exp"], "gil": m["gill"],
            "attack": m["attack"], "attack_count": m["attack_count"], "accuracy": m["accuracy_rate"],
            "critical": m["critical_rate"], "defense": m["defense"], "magic_defense": m["ability_defense"],
            "evasion": m["evasion_rate"], "magic_evasion": m["magic_evasion_rate"], "agility": m["agility"],
            "magic": m["magic"], "intelligence": m["intelligence"], "luck": m["luck"],
            "weak": el("weak"), "resist": el("resist"), "immune": el("immune"), "absorb": el("absorb"),
            "status_immune": sts(c for c, in cond.get(n("resistance_condition"), [])),
            "initial_status": sts(init),
            "attack_status": sts([n("attack_plus")]) if n("attack_plus") else "",
            "drop_rate": m["drop_rate"], "drop_1": item(m["drop_content_id1"]), "drop_2": item(m["drop_content_id2"]),
            "steal_common": item(m["steal_content_id1"]), "steal_rare": item(m["steal_content_id2"]),
            "abilities": join(ability(a) for a in acts),
            "battle_parties": parties[m["id"]],
        })
    path = os.path.join(OUT, f"{game}_monsters.csv")
    os.makedirs(OUT, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, list(rows[0])); w.writeheader(); w.writerows(rows)
    print(f"{os.path.abspath(path)}: {len(rows)} monsters")


for g in ("ffi", "ffv"): export(g)
