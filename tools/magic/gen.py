#!/usr/bin/env python3
"""FFI spells for FFV: the 29 new White / Black / Time spells of the magic plan (docs/MAGIC.md) as new master
rows, written to src/FFV.FF1Mod/FfiMagicRows.cs (FfiMagic adds them when FFV's master data loads).

    python3 tools/magic/gen.py [ffv_master_dir]     (default: extracted/ffv-master)

Every row is a copy of an FFV template row (the nearest FFV spell) with the plan's values; FFV's own rows are
never changed. Statuses that FFV lacks (Invis, Temper, Saber, the Nul spells) take FFI's own condition
definitions: both games share the condition and parameter enums (Last.Defaine).

Id blocks (MASTER-PLAN registry): ability / content / condition / function_group 7101+,
attribute_group and condition_group groups 7101+ (rows 17101+), parameter_group groups 7101+ (rows 17101+).
"""
import csv, os, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
SRC = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "extracted", "ffv-master")
OUT = os.path.join(ROOT, "src", "FFV.FF1Mod", "FfiMagicRows.cs")


def table(name):
    with open(os.path.join(SRC, name), newline="", encoding="utf-8") as f:
        rows = list(csv.DictReader(f))
    return rows[0].keys() and list(rows[0].keys()), {r["id"]: r for r in rows}


COLS, TABLES = {}, {}
for t in ("ability", "content", "condition", "function_group", "attribute_group", "condition_group",
          "parameter_group"):
    COLS[t], TABLES[t] = table(t)

OUTROWS = {t: [] for t in COLS}
MESSAGES = []

# ---- helpers ----
SCHOOL = {"W": ("1", "1"), "B": ("2", "2"), "T": ("501", "3")}  # type_id, ability_group_id
ICON = {"W": "<IC_WMGC>", "B": "<IC_BMGC>", "T": "<IC_TMGC>"}
PRICE = {1: 150, 2: 300, 3: 600, 4: 3000, 5: 6000, 6: 10000}
# FFV ranges: 2 all allies, 4 all enemies, 5 self, 6 one or all, 7 one
ALLIES, ENEMIES, SELF, ONE_OR_ALL, ONE = "2", "4", "5", "6", "7"
# FFV elements: 1 fire 2 ice 3 thunder 4 earth 5 water 6 poison 7 holy 8 wind; attribute type 3 = null
FIRE, ICE, THUNDER, EARTH, WATER, POISON, HOLY, WIND = range(1, 9)
NULL = 3
# FFV conditions
KO, SILENCE, SLEEP, PARALYZE, BLIND, PETRIFY, OLD, POISONED = 5, 6, 7, 8, 9, 11, 37, 10
# parameter ids (Last.Defaine.ParameterType); vertical 1 = add, 3 = percent
ATTACK, ACCURACY, EVASION = 10, 16, 17
ADD, PERCENT = 1, 3

next_id = {"ability": 7101, "content": 7101, "condition": 7101, "function_group": 7101,
           "attribute_group": 7101, "condition_group": 7101, "parameter_group": 7101}
next_row = {"attribute_group": 17101, "condition_group": 17101, "parameter_group": 17101}


def take(t):
    i = next_id[t]; next_id[t] += 1; return i


def emit(t, row):
    OUTROWS[t].append(",".join(str(row[c]) for c in COLS[t]))


def group(t, items):
    """attribute / condition / parameter group rows: one new group id, one row per item."""
    gid = take(t)
    for it in items:
        row = {c: "0" for c in COLS[t]}
        row.update(it); row["id"] = next_row[t]; row["group_id"] = gid
        if t == "attribute_group": row["mes_id_name"] = "None"
        next_row[t] += 1
        emit(t, row)
    return gid


def nul_attrs(elements):
    return group("attribute_group", [{"attribute_id": e, "type_id": NULL} for e in elements])


def immune(conds):
    return group("condition_group", [{"condition_id": c, "type_id": 1, "invocation_rate": 0} for c in conds])


def params(items):
    return group("parameter_group", [{"parameter_id": p, "vertical_id": v, "value": n} for p, v, n in items])


def condition(template, name_key, **over):
    row = dict(TABLES["condition"][str(template)])
    row.update({k: str(v) for k, v in over.items()})
    row["id"] = take("condition"); row["mes_id_name"] = name_key; row["mes_id_description"] = "None"
    emit("condition", row)
    return row["id"]


def fgroup(*fns):
    """function group: FFV's spells all run function 23 (Unique: the ability's process_prog) first."""
    row = {c: "0" for c in COLS["function_group"]}
    row["id"] = take("function_group")
    for i, fn in enumerate(((23, 0),) + fns, 1):
        row[f"function{i}_id"] = fn[0]; row[f"function{i}_value1"] = fn[1]
        if len(fn) > 2: row[f"function{i}_value2"] = fn[2]
    emit("function_group", row)
    return row["id"]


SPELLS = []  # (content id, name) for the summary / AutoTest


def spell(school, lv, name, desc, template, mp, power=None, rng=None, fg=None, menu_fg=None, hit=None, attr=None,
          prog=None, effect=None, **over):
    sab = TABLES["ability"][str(template)]
    tcon = next(c for c in TABLES["content"].values() if c["type_id"] == "4" and c["type_value"] == str(template))
    row = dict(sab)
    aid = take("ability")
    t, g = SCHOOL[school]
    row.update({"id": aid, "sort_id": aid, "ability_lv": lv, "type_id": t, "ability_group_id": g, "use_value": mp,
                "buy": PRICE[lv], "use_job_group_id": 1})
    if power is not None: row["standard_value"] = power; row["data_b"] = power
    if rng is not None: row["renge_id"] = row["menu_renge_id"] = row["battle_renge_id"] = rng
    if fg is not None: row["battle_function_group_id"] = fg
    if menu_fg is not None: row["menu_function_group_id"] = menu_fg
    if hit is not None: row["accuracy_rate"] = hit; row["data_a"] = hit
    if attr is not None: row["attribute_id"] = row["attribute_group_id"] = attr
    if prog is not None: row["process_prog"] = prog
    if effect is not None: row["battle_effect_asset_id"] = effect
    row.update({k: str(v) for k, v in over.items()})
    emit("ability", row)
    cid = take("content")
    n = cid - 7100
    con = dict(tcon)
    con.update({"id": cid, "mes_id_name": f"MSG_FF1_MGC_NAME_{n:02}", "mes_id_description": f"MSG_FF1_MGC_INF_{n:02}",
                "type_value": aid})
    emit("content", con)
    MESSAGES.append((f"MSG_FF1_MGC_NAME_{n:02}", ICON[school] + name))
    MESSAGES.append((f"MSG_FF1_MGC_INF_{n:02}", desc))
    SPELLS.append((cid, aid, school, lv, name))
    return cid


def status_name(school, name):
    """a condition's own name key (shown by Libra and the status lists)."""
    key = f"MSG_FF1_MGC_STATUS_{len([m for m in MESSAGES if 'STATUS' in m[0]]) + 1:02}"
    MESSAGES.append((key, ICON[school] + name))
    return key


# ---- FFV templates (ability ids) ----
CURE, POISONA, SILENCE_SP, PROTECT, CURAGA, HOLY_SP = 108, 110, 111, 112, 120, 124
SLEEP_SP, BREAK, BIO, DEATH = 130, 136, 137, 142
SLOW, HASTE, OLD_SP = 145, 148, 158
EARTHQUAKE = 283

# condition templates (FFV): 53 Resist Thunder (Bar spells), 50 Lifeshield (KO immunity), 25 Protect,
# 96 Attack Up (type 106, parameter group)
C_BAR, C_LIFESHIELD, C_PROTECT, C_ATTACKUP = 53, 50, 25, 96

# ---- White Magic ----
dia_fx = TABLES["ability"][str(HOLY_SP)]["battle_effect_asset_id"]
spell("W", 1, "Dia", "Deals holy damage to the undead.", HOLY_SP, 4, power=30, rng=ONE_OR_ALL,
      invalid_reflection=1)
invis = condition(C_ATTACKUP, status_name("W", "Invis"), condition_type=13, system_type=2, overlapped_type=1,
                  parameter_group_id=params([(EVASION, ADD, 20)]))
spell("W", 1, "Invis", "Raises evasion. Can be cast twice.", PROTECT, 3, rng=ONE, fg=fgroup((9, invis)))
nulshock = condition(C_BAR, status_name("W", "NulShock"), condition_type=20, attribute_group_id=nul_attrs([THUNDER]))
spell("W", 2, "NulShock", "Party becomes immune to lightning.", PROTECT, 6, rng=ALLIES, fg=fgroup((9, nulshock)))
cure_fg = lambda c: fgroup((11, c))
fg = cure_fg(BLIND)
spell("W", 2, "Blindna", "Cures Darkness.", POISONA, 2, rng=ONE, fg=fg, menu_fg=fg)
fg = cure_fg(SILENCE)
spell("W", 2, "Vox", "Cures Silence.", POISONA, 3, rng=ONE, fg=fg, menu_fg=fg)
spell("W", 3, "Diara", "Deals holy damage to the undead.", HOLY_SP, 10, power=65, rng=ONE_OR_ALL,
      invalid_reflection=1)
nulblaze = condition(C_BAR, status_name("W", "NulBlaze"), condition_type=21, attribute_group_id=nul_attrs([FIRE]))
spell("W", 3, "NulBlaze", "Party becomes immune to fire.", PROTECT, 9, rng=ALLIES, fg=fgroup((9, nulblaze)))
spell("W", 3, "Heal", "Restores HP to the party.", CURAGA, 12, power=25, rng=ALLIES)
nulfrost = condition(C_BAR, status_name("W", "NulFrost"), condition_type=22, attribute_group_id=nul_attrs([ICE]))
spell("W", 4, "NulFrost", "Party becomes immune to ice.", PROTECT, 12, rng=ALLIES, fg=fgroup((9, nulfrost)))
fg = cure_fg(PETRIFY)
spell("W", 4, "Stona", "Cures Petrify.", POISONA, 8, rng=ONE, fg=fg, menu_fg=fg)
spell("W", 4, "Protera", "Casts Protect on the party.", PROTECT, 18, rng=ALLIES, fg=fgroup((9, 25)))
spell("W", 5, "Diaga", "Deals holy damage to the undead.", HOLY_SP, 20, power=110, rng=ONE_OR_ALL,
      invalid_reflection=1)
spell("W", 5, "Healara", "Restores HP to the party.", CURAGA, 24, power=55, rng=ALLIES)
invisira = condition(C_ATTACKUP, status_name("W", "Invisira"), condition_type=104, system_type=2, overlapped_type=1,
                     parameter_group_id=params([(EVASION, ADD, 20)]))
spell("W", 5, "Invisira", "Raises the party's evasion.", PROTECT, 15, rng=ALLIES, fg=fgroup((9, invisira)))
nuldeath = condition(C_LIFESHIELD, status_name("W", "NulDeath"), condition_type=23,
                     condition_group_id=immune([KO, PETRIFY, OLD]))
spell("W", 6, "NulDeath", "Party becomes immune to death, petrify and aging.", PROTECT, 25, rng=ALLIES,
      fg=fgroup((9, nuldeath)))
spell("W", 6, "Healaga", "Restores much HP to the party.", CURAGA, 42, power=105, rng=ALLIES)
nulall = condition(C_BAR, status_name("W", "NulAll"), condition_type=24,
                   attribute_group_id=nul_attrs([FIRE, ICE, THUNDER, EARTH, WATER, POISON, WIND]),
                   condition_group_id=immune([POISONED]))
spell("W", 6, "NulAll", "Nullifies all elements and poison.", PROTECT, 35, rng=ONE, fg=fgroup((9, nulall)))
spell("W", 6, "Diaja", "Deals great holy damage to the undead.", HOLY_SP, 30, power=175, rng=ONE_OR_ALL,
      invalid_reflection=1)

# ---- Black Magic ----
spell("B", 1, "Dark", "Inflicts Darkness.", SLEEP_SP, 3, hit=90, rng=ONE_OR_ALL, fg=fgroup((9, BLIND)))
spell("B", 2, "Focus", "Lowers an enemy's evasion.", SLEEP_SP, 4, hit=100, rng=ONE,
      fg=fgroup((6, params([(EVASION, ADD, -25)]))))
spell("B", 3, "Sleepra", "Puts enemies to sleep.", SLEEP_SP, 12, hit=90, rng=ENEMIES)
spell("B", 4, "Focara", "Lowers the evasion of all enemies.", SLEEP_SP, 10, hit=100, rng=ENEMIES,
      fg=fgroup((6, params([(EVASION, ADD, -25)]))))
spell("B", 4, "Quake", "Deals earth damage to all enemies. Misses floating foes.", EARTHQUAKE, 20, power=75,
      rng=ENEMIES, accuracy_rate=128, condition_group_id=1)
spell("B", 5, "Scourge", "Deals poison damage to all enemies.", BIO, 22, power=95, rng=ENEMIES)
spell("B", 6, "Kill", "Kills an enemy outright.", DEATH, 30, hit=90, rng=ONE)

# ---- Time Magic ----
temper = condition(C_ATTACKUP, status_name("T", "Temper"), condition_type=18, system_type=2, overlapped_type=1,
                   parameter_group_id=params([(ATTACK, PERCENT, 15)]))
spell("T", 2, "Temper", "Raises an ally's attack. Can be cast up to four times.", HASTE, 6, rng=ONE,
      fg=fgroup((9, temper)))
spell("T", 2, "Hold", "Paralyzes an enemy.", SLEEP_SP, 6, hit=80, rng=ONE, fg=fgroup((9, PARALYZE)))
spell("T", 3, "Slowra", "Slows enemies.", SLOW, 6, hit=90, rng=ONE_OR_ALL)
spell("T", 4, "Stun", "Paralyzes an enemy weaker than the caster.", SLEEP_SP, 14, hit=100, rng=ONE,
      fg=fgroup((9, PARALYZE)), invalid_boss=1)
saber = condition(C_ATTACKUP, status_name("T", "Saber"), condition_type=101, system_type=2,
                  parameter_group_id=params([(ATTACK, PERCENT, 30), (ACCURACY, ADD, 100)]))
spell("T", 5, "Saber", "Greatly raises the caster's attack and accuracy.", HASTE, 20, rng=SELF,
      fg=fgroup((9, saber)))
# FFI's Fear function only (morale -40); FfiFear makes frightened non-boss enemies flee on their turn
spell("T", 5, "Fear", "Frightens enemies into fleeing.", SLEEP_SP, 18, hit=100, rng=ENEMIES,
      fg=fgroup((27, 40)))


# ---- Spellblade (Mystic Knight): FFI's blades FFV lacks ----
# copies of FFV blades (type 502, group 4, function group 386 = the blade's glow condition); FFV adds a blade's status
# by FFV ability id in its own code, so FfiSpellRules adds Dark's / Hold's on hit, keyed on the active blade; Quake's
# element is the row's attribute, which FFV's blade code reads
BLADES = []   # (content id, ability id, level, name)


def blade(lv, name, desc, template, mp, attr=0, effect=None):
    sab = TABLES["ability"][str(template)]
    tcon = next(c for c in TABLES["content"].values() if c["type_id"] == "4" and c["type_value"] == str(template))
    row = dict(sab)
    aid = take("ability")
    row.update({"id": aid, "sort_id": aid, "ability_lv": lv, "use_value": mp, "attribute_id": attr,
                "attribute_group_id": attr})
    if effect is not None: row["battle_effect_asset_id"] = effect
    emit("ability", row)
    cid = take("content")
    n = cid - 7100
    con = dict(tcon)
    con.update({"id": cid, "mes_id_name": f"MSG_FF1_MGC_NAME_{n:02}", "mes_id_description": f"MSG_FF1_MGC_INF_{n:02}",
                "type_value": aid})
    emit("content", con)
    MESSAGES.append((f"MSG_FF1_MGC_NAME_{n:02}", "<IC_SRD>" + name))
    MESSAGES.append((f"MSG_FF1_MGC_INF_{n:02}", desc))
    BLADES.append((cid, aid, lv, name))


# all three copy Break's row (MAGIC_SWORD1, no element): a copy of a status blade (Silence, Sleep) turns every hit
# into a miss, FFV finding no status for the new id; Dark and Hold keep the look of Silence / Sleep
blade(1, "Dark", "Weapon blinds the enemy it hits.", 100, 2, effect=TABLES["ability"]["94"]["battle_effect_asset_id"])
blade(2, "Hold", "Weapon may paralyze the enemy it hits.", 100, 2, effect=TABLES["ability"]["95"]["battle_effect_asset_id"])
blade(4, "Quake", "Adds earth to the weapon.", 100, 6, attr=EARTH)


# ---- FFI's level 7 spells first merged into FFV's (balance review 2026-12-12, docs/ITEMS.md decision 9);
# last, so every earlier spell keeps its id ----
# Curaja: FFI's full heal of one ally. Curaga's row with Elixir's process (ELIXIR, data_a 1 = all HP, as FFV's Mix
# X-Potion) and Esuna's function group (349: Unique, then cure the statuses of list 203)
ESUNA_FG = 349
spell("W", 6, "Curaja", "Fully restores one ally's HP and cures most ailments.", CURAGA, 40, rng=ONE,
      fg=ESUNA_FG, menu_fg=ESUNA_FG, prog="ELIXIR", data_a=1, data_b=0, standard_value=0)
# Blind: the stronger Dark, every enemy at a better rate
spell("B", 5, "Blind", "Inflicts Darkness on all enemies.", SLEEP_SP, 12, hit=100, rng=ENEMIES,
      fg=fgroup((9, BLIND)))


# ---- blank cells for the magic list (FfiMagic pads each spell level to whole rows of 3) ----
# never owned and in no ability group, so FFV lists them nowhere by itself; each its own id (FFV keys the list's
# usable-ability table by ability id)
BLANKS = []
for i in range(20):
    aid, cid = 7181 + i, 7181 + i
    row = dict(TABLES["ability"][str(CURE)])
    row.update({"id": aid, "sort_id": aid, "ability_lv": 0, "ability_group_id": 0, "use_value": 0, "buy": 0,
                "battle_effect_asset_id": 0, "menu_se_asset_id": 0})
    emit("ability", row)
    con = {"id": cid, "mes_id_name": "MSG_FF1_MGC_BLANK", "mes_id_battle": "None", "mes_id_description": "MSG_FF1_MGC_BLANK",
           "icon_id": 0, "type_id": 4, "type_value": aid}
    emit("content", con)
    BLANKS.append((cid, aid))
MESSAGES.append(("MSG_FF1_MGC_BLANK", ""))


# ---- C# out ----
def cs_list(name, rows):
    body = "\n".join(f'        "{r}",' for r in rows)
    return f"    public static readonly string[] {name} =\n    {{\n{body}\n    }};\n"


def cs_str(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write("// Generated by tools/magic/gen.py from FFV's master data: do not edit by hand.\n")
    f.write("namespace FFV.FF1Mod;\n\ninternal static class FfiMagicRows\n{\n")
    for t in OUTROWS:
        if OUTROWS[t]:
            f.write(cs_list("".join(p.title() for p in t.split("_")), OUTROWS[t]) + "\n")
    f.write("    public static readonly (string Key, string Text)[] Messages =\n    {\n")
    for k, v in MESSAGES:
        f.write(f"        ({cs_str(k)}, {cs_str(v)}),\n")
    f.write("    };\n\n")
    f.write("    /// <summary>(content id, ability id, school W/B/T, level, name) of every new spell.</summary>\n")
    f.write("    public static readonly (int Content, int Ability, char School, int Level, string Name)[] Spells =\n    {\n")
    for cid, aid, s, lv, n in SPELLS:
        f.write(f"        ({cid}, {aid}, '{s}', {lv}, {cs_str(n)}),\n")
    f.write("    };\n\n")
    f.write(f"    public const int TemperCondition = {temper};\n\n")
    f.write("    /// <summary>(content id, ability id, level, name) of the new Spellblade blades.</summary>\n")
    f.write("    public static readonly (int Content, int Ability, int Level, string Name)[] Blades =\n    {\n")
    for cid, aid, lv, n in BLADES:
        f.write(f"        ({cid}, {aid}, {lv}, {cs_str(n)}),\n")
    f.write("    };\n\n")
    f.write("    /// <summary>(content id, ability id) of the blank cells that pad the magic list.</summary>\n")
    f.write("    public static readonly (int Content, int Ability)[] Blanks =\n    {\n")
    for cid, aid in BLANKS:
        f.write(f"        ({cid}, {aid}),\n")
    f.write("    };\n}\n")

print(f"{len(SPELLS)} spells -> {OUT}")
for t, rows in OUTROWS.items():
    print(f"  {t}: {len(rows)}")
