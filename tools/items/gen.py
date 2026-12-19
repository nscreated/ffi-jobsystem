#!/usr/bin/env python3
"""FFI's weapons, armor and items for FFV (docs/ITEMS.md): new master rows, written to
src/FFV.FF1Mod/FfiItemRows.cs (FfiItems adds them when FFV's master data loads), and the generated tables in
docs/ITEMS.md (between the gen:items markers).

    python3 tools/items/gen.py

Input: extracted/{ffi,ffv}-master and -text (as the monster generator), src/FFV.FF1Mod/FfiMagicRows.cs (the new
spells, for the spells equipment casts and the FFI spell -> our spell map).

Design (docs/ITEMS.md, section 2):
  * every FFI weapon / armor piece is a new row: a copy of the FFV piece of the same kind at the same rank
    (accuracy, crit, weight, look, sound), with the attack or defense interpolated at that rank on FFV's ladder,
    and FFI's own element, slayer, resistances and spell; FFV's own effects on the copied row are cleared.
  * attack: rank among all FFI weapons -> the same rank among all FFV weapons (FFI's order across kinds kept);
    the kind decides only which FFV piece it looks and hits like.
  * prices: FFI's own (monsters drop FFI's gil too, tools/monsters/gen.py), so a piece takes as many fights to
    buy as in FFI.
  * who equips: FFI's classes -> their FFV jobs, plus FFV's own rule for that kind of equipment (FFV's job group
    for its swords, helms ...); FFI's "every class" stays every job.
  * consumables FFV also has (same name) are FFV's own rows (Mix, Pharmacology and !Drink key on FFV's ids);
    FFI-only consumables and key items are copies of the nearest FFV item.

Id blocks (MASTER-PLAN registry): weapon / armor / item 1000 + FFI id, content 6000 + FFI content id,
job_group 1001+, ability / content 7201+ (spells cast by equipment), function_group 7201+,
attribute / condition group 7201+ (rows 17201+), species group 201+ (rows 2001+).
"""
import collections, csv, io, math, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..")
sys.path.insert(0, os.path.join(HERE, "..", "monsters"))
from data import table, text  # noqa: E402

OUT = os.path.join(ROOT, "src", "FFV.FF1Mod", "FfiItemRows.cs")
MAGIC = os.path.join(ROOT, "src", "FFV.FF1Mod", "FfiMagicRows.cs")
DOC = os.path.join(ROOT, "docs", "ITEMS.md")

clean = lambda s: re.sub(r"<[^>]+>", "", s or "").strip()
num = lambda r, k: int(r.get(k) or 0)

# ---- FFI -> FFV codes (as tools/monsters/gen.py, so slayers and resistances meet the ported monsters) ----
ATTR = {1: 1, 2: 2, 3: 3, 4: 4, 6: 6, 9: 7}                          # fire ice bolt earth poison holy
ATTR_COND = {5: [6, 7, 8, 9, 12], 6: [10, 11], 7: [27, 28], 8: [5]}   # FFI status "elements" -> FFV conditions
COND = {4: 5, 5: 6, 6: 7, 7: 8, 8: 9, 9: 10, 10: 11, 11: 12}
SPECIES = {5: 6, 7: 5, 4: 2, 3: 2, 2: 1, 6: 1}
HALF = 2                                                              # FFV attribute type: halves damage

# ---- jobs ----
VJOBS = ["Freelancer", "Thief", "Monk", "Red Mage", "White Mage", "Black Mage", "Knight", "Ninja", "Ranger",
         "Geomancer", "Dragoon", "Bard", "Summoner", "Berserker", "Samurai", "Time Mage", "Chemist", "Dancer",
         "Blue Mage", "Mystic Knight", "Beastmaster", "Mime"]                       # FFV job ids 1..22
FREELANCER = 1
# FFI class (1 Warrior 2 Thief 3 Monk 4 Red 5 White 6 Black 7 Knight 8 Ninja 9 Master 10-12 wizards) -> FFV job
FFI_JOB = {1: 7, 7: 7, 2: 2, 8: 8, 3: 3, 9: 3, 4: 4, 10: 4, 5: 5, 11: 5, 6: 6, 12: 6}

# ---- id blocks ----
NEXT = dict(job_group=1001, ability=7201, content=7201, function_group=7201, attr_group=7201, attr_row=17201,
            cond_group=7201, cond_row=17201, species_group=201, species_row=2001)


def take(k):
    v = NEXT[k]; NEXT[k] += 1; return v


def mid_rank(v, pool):
    lo = sum(1 for x in pool if x < v); eq = sum(1 for x in pool if x == v)
    return (lo + max(eq - 1, 0) / 2) / max(len(pool) - 1, 1)


def at_q(q, pool, log=False):
    s = sorted(pool); n = len(s)
    p = min(max(q, 0.0), 1.0) * (n - 1); i = int(p); f = p - i
    a, b = s[i], s[min(i + 1, n - 1)]
    if log:
        a, b = math.log(max(a, 1)), math.log(max(b, 1))
        return math.exp(a + (b - a) * f)
    return a + (b - a) * f


# Prices are FFI's own (issue #5, 2026-12-14). They went through the monster gil curve (FFI gil -> FFV gil by rank),
# which bent FFI's ratios: Potion 40 and Sleeping Bag 50 both cost 70, Hi-Potion 150 cost 400 and 200 cost 400
# too. Monster gil is FFI's own as well now (tools/monsters/gen.py), so FFI's economy holds as it was.
def price(ffi_buy):
    return ffi_buy


def nice_price(v):
    step = 10 if v < 1000 else 100 if v < 10000 else 1000
    return max(step, int(round(v / step)) * step)


def csv_line(values):
    b = io.StringIO(); csv.writer(b, lineterminator="").writerow(values); return b.getvalue()


# ---- data ----
F = {t: table("ffi", t) for t in ("weapon", "armor", "item", "content", "job_group", "ability", "attribute_group",
                                   "condition_group", "species_group", "product", "product_group")}
V = {t: table("ffv", t) for t in ("weapon", "armor", "item", "content", "job_group", "ability", "species_group",
                                   "attribute_group", "condition_group", "function_group", "weapon_group", "product",
                                   "product_group")}
COLS = {t: list(V[t][0].keys()) for t in V}
TF, TV = text("ffi"), text("ffv")
FCONT = {(r["type_id"], r["type_value"]): r for r in F["content"]}
VCONT = {(r["type_id"], r["type_value"]): r for r in V["content"]}
fname = lambda t, i: TF.get(FCONT[(t, str(i))]["mes_id_name"], "?") if (t, str(i)) in FCONT else "?"
vname = lambda t, i: TV.get(VCONT[(t, str(i))]["mes_id_name"], "?") if (t, str(i)) in VCONT else "?"

# FFV job groups: group id -> set of FFV job ids
VGROUP = {int(r["id"]): frozenset(j for j in range(1, 23) if r[f"job{j}_accept"] == "1") for r in V["job_group"]}
FGROUP = {int(r["id"]): frozenset(j for j in range(1, 13) if r.get(f"job{j}_accept") == "1") for r in F["job_group"]}
ALL_FFI = frozenset(range(1, 13))

ROWS = collections.defaultdict(list)       # table -> csv lines
MESSAGES = {}                              # key -> English text
CONTENT_MAP = {}                           # FFI content id -> our content id
REPORT = collections.defaultdict(list)     # section -> rows for the doc


def emit(t, row):
    ROWS[t].append(csv_line([row[c] for c in COLS[t]]))


def ff1_key(k):
    return "None" if k in ("None", "", None) else "MSG_FF1_" + (k[4:] if k.startswith("MSG_") else k)


def add_content(fc, type_id, value):
    """FFI content row fc -> our content 6000 + id, FFI's name / description as MSG_FF1_* keys."""
    cid = 6000 + int(fc["id"])
    row = {"id": cid, "mes_id_name": ff1_key(fc["mes_id_name"]), "mes_id_battle": ff1_key(fc["mes_id_battle"]),
           "mes_id_description": ff1_key(fc["mes_id_description"]), "icon_id": fc["icon_id"], "type_id": type_id,
           "type_value": value}
    for k in ("mes_id_name", "mes_id_battle", "mes_id_description"):
        if fc[k] not in ("None", "") and fc[k] in TF: MESSAGES[row[k]] = TF[fc[k]]
    emit("content", row)
    CONTENT_MAP[int(fc["id"])] = cid
    CONTENT_ROW[cid] = (str(type_id), int(value))
    return cid


# ---- job groups ----
_jg = {}


def job_group(jobs):
    jobs = frozenset(jobs) | {FREELANCER}
    for g, s in VGROUP.items():
        if s == jobs: return g
    if jobs in _jg: return _jg[jobs]
    gid = take("job_group"); _jg[jobs] = gid; _jg_rev[gid] = jobs
    row = {"id": gid}
    for j in range(1, 23): row[f"job{j}_accept"] = 1 if j in jobs else 0
    emit("job_group", row)
    return gid


def ffi_jobs(group):
    return {FFI_JOB[c] for c in FGROUP.get(group, ())}


# ---- attribute / condition / species groups ----
_ag, _cg, _sg = {}, {}, {}


def attr_group(pairs):
    if not pairs: return 0
    key = tuple(sorted(set(pairs)))
    have = collections.defaultdict(set)
    for r in V["attribute_group"]: have[int(r["group_id"])].add((int(r["attribute_id"]), int(r["type_id"])))
    for g, s in have.items():
        if tuple(sorted(s)) == key: return g
    if key in _ag: return _ag[key]
    gid = take("attr_group"); _ag[key] = gid
    for a, t in key:
        emit("attribute_group", dict(id=take("attr_row"), group_id=gid, attribute_id=a, type_id=t, mes_id_name="None"))
    return gid


def cond_group(conds):
    if not conds: return 0
    key = tuple(sorted(set(conds)))
    have = collections.defaultdict(set)
    for r in V["condition_group"]: have[int(r["group_id"])].add(int(r["condition_id"]))
    for g, s in have.items():
        if tuple(sorted(s)) == key: return g
    if key in _cg: return _cg[key]
    gid = take("cond_group"); _cg[key] = gid
    for c in key:
        emit("condition_group", dict(id=take("cond_row"), group_id=gid, condition_id=c, type_id=1, invocation_rate=0))
    return gid


def species_group(species):
    if not species: return 0
    key = tuple(sorted(set(species)))
    have = collections.defaultdict(set)
    for r in V["species_group"]: have[int(r["group_id"])].add(int(r["species_id"]))
    for g, s in have.items():
        if tuple(sorted(s)) == key: return g
    if key in _sg: return _sg[key]
    gid = take("species_group"); _sg[key] = gid
    for s in key:
        emit("species_group", dict(id=take("species_row"), group_id=gid, species_id=s))
    return gid


FATTR = collections.defaultdict(list)
for r in F["attribute_group"]: FATTR[int(r["group_id"])].append((int(r["attribute_id"]), int(r["type_id"])))
FCOND = collections.defaultdict(list)
for r in F["condition_group"]: FCOND[int(r["group_id"])].append(int(r["condition_id"]))
FSPEC = collections.defaultdict(list)
for r in F["species_group"]: FSPEC[int(r["group_id"])].append(int(r["species_id"]))


def resists(fr):
    """FFI armor resistances -> (FFV attribute group, FFV condition group, readable)."""
    pairs, conds = [], []
    for a, t in FATTR.get(num(fr, "resistance_attribute"), []):
        if a in ATTR: pairs.append((ATTR[a], HALF))
        if a in ATTR_COND: conds += ATTR_COND[a]
    conds += [COND[c] for c in FCOND.get(num(fr, "resistance_condition"), []) if c in COND]
    names = {1: "fire", 2: "ice", 3: "lightning", 4: "earth", 6: "poison", 7: "holy"}
    words = [f"½ {names[a]}" for a, _ in sorted(set(pairs))]
    cn = {5: "death", 6: "silence", 7: "sleep", 8: "paralysis", 9: "blind", 10: "poison", 11: "petrify",
          12: "confusion", 27: "slow", 28: "stop"}
    if conds: words.append("blocks " + "/".join(cn.get(c, str(c)) for c in sorted(set(conds))))
    return attr_group(pairs), cond_group(conds), ", ".join(words)


# ---- spells: FFV's and the magic plan's, by name ----
SPELL_ALIAS = {"Life": "Raise", "Full-Life": "Arise", "Warp": "Banish", "Exit": "Teleport",
               }                                         # FFI spells with no same-name spell (docs/ITEMS.md)
VABIL = {r["id"]: r for r in V["ability"]}
SPELLS = {}                                              # name -> (ability row as dict, content id, name key)
for r in V["ability"]:
    if r["ability_group_id"] in ("1", "2", "3") and ("4", r["id"]) in VCONT:
        c = VCONT[("4", r["id"])]
        SPELLS.setdefault(clean(TV.get(c["mes_id_name"], "")), (dict(r), int(c["id"]), c["mes_id_name"]))
_magic = open(MAGIC, encoding="utf-8").read()
_mab = {}
for line in re.findall(r'^\s+"(\d+,[^"]*)",$', _magic.split("Content =")[0], re.M):
    vals = line.split(","); _mab[vals[0]] = dict(zip(COLS["ability"], vals))
for cid, aid, school, lv, name in re.findall(r'\((\d+), (\d+), \'([WBT])\', (\d), "([^"]+)"\)', _magic):
    key = re.search(rf'^\s+"{cid},([^,]+),', _magic, re.M).group(1)
    SPELLS[name] = (_mab[aid], int(cid), key)


def spell(name):
    return SPELLS.get(SPELL_ALIAS.get(name, name))


# spells cast by equipment: an MP-free copy with no school, like FFV's own (913 Protect, 921 Haste ...)
_cast = {}


def cast_ability(ffi_ability):
    if not ffi_ability: return 0, ""
    name = clean(fname("4", ffi_ability))
    if name in _cast: return _cast[name], name
    s = spell(name)
    if s is None: print(f"  ! no spell for {name}"); return 0, name
    row, _, key = s
    aid = take("ability"); cid = take("content")
    new = dict(row)
    new.update({"id": aid, "sort_id": aid, "ability_group_id": 0, "use_value": 0, "condition_group_id": 0, "buy": 0,
                "sell": 0, "menu_function_group_id": 0, "menu_se_asset_id": 0})
    for k in ("renge_id", "menu_renge_id", "battle_renge_id"):
        if new[k] == "6": new[k] = 7                    # one or all -> one, as FFV's copies
    emit("ability", new)
    emit("content", {"id": cid, "mes_id_name": key, "mes_id_battle": "None", "mes_id_description": "None",
                     "icon_id": 0, "type_id": 4, "type_value": aid})
    _cast[name] = aid
    return aid, name


# ---- weapons ----
SPECIAL_W = {27, 14, 12, 32, 79, 80}     # Excalipoor, Chicken Knife, Man-Eater, Blood Sword, Healing / Power Staff
VW = [r for r in V["weapon"] if r["type_id"] == "1" and num(r, "attack") > 0 and num(r, "id") not in SPECIAL_W]
W_LADDER = {"sword": [r for r in VW if r["category_type"] in ("1", "3")],
            "katana": [r for r in VW if r["category_type"] == "4"],
            "knife": [r for r in VW if r["category_type"] == "5"],
            "axe": [r for r in VW if r["category_type"] == "8"],
            "staff": [r for r in VW if r["category_type"] == "10"],
            "flail": [r for r in VW if r["category_type"] == "20"],
            "all": VW}
FW = [r for r in F["weapon"] if r["type_id"] == "1"]
# FFI category -> (ranking family, attack ladder, look ladder)
W_FAMILY = {"1": ("1", "sword", "sword"), "4": ("4", "katana", "katana"), "5": ("5", "knife", "knife"),
            "7": ("all", "all", "flail"), "8": ("8", "axe", "axe"), "9": ("8", "axe", "axe"),
            "10": ("10", "staff", "staff")}
W_CLEAR = ["attribute_id", "attribute_group_id", "effective_species", "additional_condition_group_id",
           "trigger_ability_id", "wear_function_group_id", "wear_condition_group_id", "weak_attribute", "strength",
           "vitality", "agility", "intelligence", "spirit", "magic", "max_hp_up", "max_mp_up", "sales_not_possible"]
STATS = ["strength", "vitality", "agility", "intelligence", "spirit", "magic"]
CAT_WORD = {"1": "sword", "4": "katana", "5": "knife", "7": "nunchaku", "8": "axe", "9": "hammer", "10": "staff"}


def weapon_kind(fr, jobs_ffi):
    cat = fr["category_type"]
    if jobs_ffi == ALL_FFI: return "everyone"
    if cat == "1": return "sword" if 1 in jobs_ffi else "knightsword"
    if cat == "4": return "ninjablade"
    if cat == "10" and not (jobs_ffi & {1, 3, 5}): return "blackstaff"
    return {"5": "knife", "7": "nunchaku", "8": "axe", "9": "hammer", "10": "staff"}[cat]


# FFV's rule for that kind of weapon: the FFV job groups of its own pieces of that kind
W_RULE = {"sword": {5}, "knightsword": {6}, "ninjablade": {4}, "knife": {3}, "nunchaku": set(), "axe": {8},
          "hammer": {8, 13}, "staff": {12}, "blackstaff": {11}}


# FFV keys some weapon data by weapon id outside the master rows: the battle formula (BattleExtraDesc weapon_prog,
# FfiWeaponData answers with the look's entry) and weapon_group (1 = can hold a Spellblade, 2 = Two-Handed): each new
# weapon joins the groups of the FFV weapon whose look it takes
WEAPON_LOOK = []                            # (our weapon id, FFV weapon id): battle formula source
# the battle formula comes from a plain FFV weapon of the category, never from the look weapon: some looks carry
# special formulas (Brave Blade weakens after fleeing, Sage's Staff AQ_BREATH, Judgment Staff ELEMENT_DAMAGE,
# Rune Blade's MP critical)
W_FORMULA = {"1": 19, "4": 60, "5": 2, "7": 85, "8": 49, "9": 49, "10": 78}   # SWORD, BLADE, DAGGER, FRAIL, AXE, AXE, AXE
WGROUPS = collections.defaultdict(set)      # FFV weapon id -> weapon_group group ids
for r in V["weapon_group"]: WGROUPS[num(r, "weapon_id")].add(num(r, "group_id"))
next_wg = [1001]


# ---- same-name equipment (docs/PLAN-SAME-NAME-EQUIPMENT.md) ----
# merged: a common shop piece that differs only a little in power -> FFV's own piece (FFI name -> FFV name); every
# armlet is FFV's accessory (FFI's body-armor armlets by rank)
MERGE = {"2": {"Knife": "Knife", "Dagger": "Dagger", "Mythril Knife": "Mythril Knife",
               "Mythril Hammer": "Mythril Hammer", "Staff": "Staff"},
         "3": {"Leather Armor": "Leather Armor", "Iron Armor": "Iron Armor", "Leather Shield": "Leather Shield",
               "Iron Shield": "Iron Shield", "Mythril Shield": "Mythril Shield", "Leather Cap": "Leather Cap",
               "Copper Armlet": "Silver Armlet", "Silver Armlet": "Silver Armlet", "Ruby Armlet": "Power Armlet",
               "Diamond Armlet": "Diamond Armlet"}}
# kept with a numeral (big power gap, other ability, or chest-only): FFI name -> its FFV namesake, which never appears
# in this mod and allows the same jobs
ROMAN = {"2": {"Broadsword": "Broadsword", "Longsword": "Long Sword", "Mythril Sword": "Mythril Sword",
               "Battle Axe": "Battle Axe", "Rune Blade": "Rune Blade", "Coral Sword": "Coral Sword",
               "Great Sword": "Great Sword", "Defender": "Defender", "Excalibur": "Excalibur", "Masamune": "Masamune",
               "Thor's Hammer": "Thor's Hammer", "Healing Staff": "Healing Staff", "Power Staff": "Power Staff",
               "Ice Brand": "Icebrand"},
         "3": {n: n for n in ("White Robe", "Black Robe", "Diamond Armor", "Mythril Helm", "Diamond Helm", "Ribbon",
                              "Ice Shield", "Flame Shield", "Diamond Shield", "Aegis Shield", "Mythril Gloves",
                              "Gauntlets", "Protect Ring")}}
NUMERAL = " \u2160"                          # "Excalibur Ⅰ" (Roman numeral one, not a capital I)
# permissions: the FFI jobs (Knight, Thief, Monk, Red / White / Black Mage) follow FFI's rules, also on FFV pieces;
# Ninja and the other jobs follow FFV's (the FFV namesake's job group, or FFV's rule for the kind)
FFI6 = frozenset({7, 2, 3, 4, 5, 6})
FFV_PERM = {}                               # ("2" / "3", FFV id) -> jobs in FFI mode, where they differ from FFV's
CONTENT_ROW = {}                            # our content id -> (type, value)


def vrow(t, name):
    cid, tt, v = vcontent_by_name(name)
    if tt != t: raise SystemExit(f"{name}: FFV type {tt}, wanted {t}")
    return cid, next(r for r in V["weapon" if t == "2" else "armor"] if num(r, "id") == v)


def ffi_side(jobs_ffi, group):
    """the FFI jobs that may equip an FFI piece (FFI's own rule)."""
    return (FFI6 if jobs_ffi == ALL_FFI else frozenset(ffi_jobs(group))) & FFI6


def ffv_jobs(t, vr, jobs):
    jobs = frozenset(jobs) | {FREELANCER}
    if jobs != VGROUP[num(vr, "equip_job_group_id")]: FFV_PERM[(t, num(vr, "id"))] = jobs
    return jobs


def weapons():
    for fr in FW:
        fid = num(fr, "id"); cat = fr["category_type"]
        name = clean(fname("2", fid))
        group = num(fr, "equip_job_group_id")
        jobs_ffi = FGROUP.get(group, frozenset())
        if name in MERGE["2"]:
            cid, vr = vrow("2", MERGE["2"][name])
            CONTENT_MAP[int(FCONT[("2", str(fid))]["id"])] = cid
            jobs = ffv_jobs("2", vr, ffi_side(jobs_ffi, group) | (VGROUP[num(vr, "equip_job_group_id")] - FFI6))
            REPORT["weapons"].append((name, CAT_WORD[cat], fr["attack"], vr["attack"], f"FFV's {MERGE['2'][name]} (merged)",
                                      fr["buy"], vr["buy"], jobs, ""))
            continue
        fam, atk_ladder, look_ladder = W_FAMILY[cat]
        qg = mid_rank(num(fr, "attack"), [num(r, "attack") for r in FW])
        attack = round(at_q(qg, [num(r, "attack") for r in VW]))
        pool = [r for r in FW if W_FAMILY[r["category_type"]][0] == fam]
        q = mid_rank(num(fr, "attack"), [num(r, "attack") for r in pool]) if len(pool) >= 4 else qg
        look = sorted(W_LADDER[look_ladder], key=lambda r: num(r, "attack"))
        base = look[round(q * (len(look) - 1))]
        new = dict(base)
        for k in W_CLEAR: new[k] = 0
        new["process_prog"] = "None"
        kind = weapon_kind(fr, jobs_ffi)
        pair = ROMAN["2"].get(name)
        if pair:
            _, vr = vrow("2", pair); others = VGROUP[num(vr, "equip_job_group_id")] - FFI6
        elif kind == "everyone": others = frozenset(range(1, 23)) - FFI6
        else:
            others = set()
            for g in W_RULE.get(kind, ()): others |= VGROUP[g]
            others = frozenset(others) - FFI6
        jobs = set(ffi_side(jobs_ffi, group) | others)
        if pair: ffv_jobs("2", vr, jobs)
        a = ATTR.get(num(fr, "attribute_id"), 0)
        species = [SPECIES[s] for s in FSPEC.get(num(fr, "effective_species"), []) if s in SPECIES]
        trig, trig_name = cast_ability(num(fr, "trigger_ability_id"))
        price_ = price(num(fr, "buy"))
        new.update({"id": 1000 + fid, "sort_id": 1000 + num(fr, "sort_id"), "category_type": cat,
                    "attack": attack, "equip_job_group_id": job_group(jobs), "attribute_id": a,
                    "attribute_group_id": a, "effective_species": species_group(species),
                    "trigger_ability_id": trig, "buy": price_, "sell": price_ // 2})
        for k in STATS: new[k] = fr[k]
        emit("weapon", new)
        WEAPON_LOOK.append((1000 + fid, W_FORMULA[cat]))
        # group 1 (can hold a Spellblade) follows the weapon's own kind, as in FFV: knives, swords and knight swords
        # (FFI's categories 5 and 1), never katanas or the rest; the look's other groups (2 = Two-Handed) as before
        groups_ = set(WGROUPS.get(num(base, "id"), ())) - {1}
        if cat in ("1", "5"): groups_.add(1)
        for g in sorted(groups_):
            ROWS["weapon_group"].append(csv_line([next_wg[0], g, 1000 + fid])); next_wg[0] += 1
        fc = FCONT[("2", str(fid))]
        add_content(fc, 2, 1000 + fid)
        if pair: MESSAGES[ff1_key(fc["mes_id_name"])] += NUMERAL
        extras = []
        if a: extras.append({1: "fire", 2: "ice"}.get(a, f"element {a}"))
        if species: extras.append("slays " + "/".join({1: "humans and mages", 2: "beasts and sea monsters", 5: "dragons", 6: "undead"}.get(s, str(s)) for s in sorted(set(species))))
        if trig: extras.append(f"casts {trig_name}")
        REPORT["weapons"].append((clean(fname("2", fid)), CAT_WORD[cat], fr["attack"], attack,
                                  f"{clean(vname('2', base['id']))}", fr["buy"], price_, jobs, ", ".join(extras)))


# ---- armor ----
SPECIAL_A = {30, 39, 52, 86, 42, 93, 84, 79, 29}
VA = [r for r in V["armor"] if r["type_id"] == "1" and num(r, "id") not in SPECIAL_A]
VA_ID = {num(r, "id"): r for r in V["armor"]}
A_LADDER = {"shield": [r for r in VA if r["parts_group_id"] == "2"],
            "heavy": [r for r in VA if r["parts_group_id"] == "3" and r["equip_job_group_id"] == "22"],
            "light": [r for r in VA if r["parts_group_id"] == "3" and r["equip_job_group_id"] == "23"],
            "robe": [r for r in VA if r["parts_group_id"] == "3" and r["equip_job_group_id"] == "24"],
            "helm": [r for r in VA if r["parts_group_id"] == "4" and r["equip_job_group_id"] == "19"],
            "gauntlet": [r for r in VA if r["parts_group_id"] == "5" and r["equip_job_group_id"] == "25"]}
A_LADDER["body"] = [VA_ID[40]] + A_LADDER["light"]                   # everyone's body pieces: Clothes, armlets
A_LADDER["cap"] = [VA_ID[17], VA_ID[18]]
A_LADDER["glove"] = [VA_ID[78]]
A_LADDER["cloak"] = A_LADDER["shield"]
A_LOOK = {54: 30, 73: 85,
          18: 63}   # Mythril Mail -> FFV's Mythril Armor (def 9): between Iron (6) and Knight's (13), the Red Mage's best

RANK_FAMILY = {"cloak": "shield"}                                    # ranked among the shields                                            # FFI Ribbon, Protect Ring -> FFV's
A_RULE = {"shield": {18}, "heavy": {22}, "light": {23}, "robe": {24}, "helm": {19}, "gauntlet": {25}}
A_CLEAR = ["trigger_ability_id", "wear_function_group_id", "wear_condition_group_id", "resistance_attribute",
           "resistance_condition", "resistance_species", "strength", "vitality", "agility", "intelligence",
           "spirit", "magic", "max_hp_up", "max_mp_up", "sales_not_possible"]
FA = [r for r in F["armor"] if r["type_id"] == "1"]
PART_WORD = {"2": "shield", "3": "body", "4": "head", "5": "hands"}


def armor_kind(fr, jobs_ffi):
    part = fr["parts_group_id"]
    if part == "2": return "cloak" if jobs_ffi & {5, 6} else "shield"
    if jobs_ffi == ALL_FFI: return {"3": "body", "4": "cap", "5": "glove"}[part]
    if part == "3":
        if jobs_ffi & {5, 6, 11, 12} and not jobs_ffi & {1, 2, 3}: return "robe"
        return "light" if jobs_ffi & {2, 3} else "heavy"
    return "helm" if part == "4" else "gauntlet"


def merged_armor():
    """the merged armor (FFV's row kept): (slot, FFI defense, FFV defense, jobs) for keeping FFI's order"""
    out = []
    for fr in FA:
        name = clean(fname("3", num(fr, "id")))
        if name not in MERGE["3"]: continue
        group = num(fr, "equip_job_group_id")
        _, vr = vrow("3", MERGE["3"][name])
        jobs = ffi_side(FGROUP.get(group, frozenset()), group) | (VGROUP[num(vr, "equip_job_group_id")] - FFI6)
        out.append((fr["parts_group_id"], num(fr, "defense"), num(vr, "defense"), frozenset(jobs), num(vr, "id")))
    return out


def keep_order(part, ffi_def, defense, jobs, merged, ladder):
    """a new piece's defense between the merged pieces of its own FFV ladder (same slot, a job can wear both):
    above every one FFI makes weaker, below every one FFI makes stronger (Clothes 1 < Leather Armor 4 in FFI; both
    came out 1). Other families (armlets: low defense, other strengths) are not compared."""
    ids = {num(r, "id") for r in ladder}
    near = [(fd, vd) for p, fd, vd, j, vid in merged if p == part and j & jobs and vid in ids]
    lo = max((vd for fd, vd in near if fd < ffi_def), default=None)
    hi = min((vd for fd, vd in near if fd > ffi_def), default=None)
    if hi is not None and defense >= hi: defense = hi - 1
    if lo is not None and defense <= lo: defense = lo + 1
    return max(0, defense)


ORDER_FIXES = []                                # (name, defense before, after): written to the report


def armors():
    merged = merged_armor()
    for fr in FA:
        fid = num(fr, "id")
        name = clean(fname("3", fid))
        group = num(fr, "equip_job_group_id")
        jobs_ffi = FGROUP.get(group, frozenset())
        if name in MERGE["3"]:
            cid, vr = vrow("3", MERGE["3"][name])
            CONTENT_MAP[int(FCONT[("3", str(fid))]["id"])] = cid
            jobs = ffv_jobs("3", vr, ffi_side(jobs_ffi, group) | (VGROUP[num(vr, "equip_job_group_id")] - FFI6))
            REPORT["armor"].append((name, PART_WORD[fr["parts_group_id"]], fr["defense"],
                                    f"{vr['defense']} / {vr['ability_defense']} / {vr['evasion_rate']}",
                                    f"FFV's {MERGE['3'][name]} (merged)", fr["buy"], vr["buy"], jobs, ""))
            continue
        kind = armor_kind(fr, jobs_ffi)
        fam = RANK_FAMILY.get(kind, kind)
        pool = [r for r in FA if RANK_FAMILY.get(armor_kind(r, FGROUP.get(num(r, "equip_job_group_id"), frozenset())), None)
                == fam or armor_kind(r, FGROUP.get(num(r, "equip_job_group_id"), frozenset())) == fam]
        q = mid_rank(num(fr, "defense"), [num(r, "defense") for r in pool])
        ladder = sorted(A_LADDER[kind], key=lambda r: num(r, "defense"))
        base = VA_ID[A_LOOK[fid]] if fid in A_LOOK else ladder[round(q * (len(ladder) - 1))]
        defense = num(base, "defense") if fid in A_LOOK else round(at_q(q, [num(r, "defense") for r in ladder]))
        new = dict(base)
        for k in A_CLEAR: new[k] = 0
        new["process_prog"] = "None"
        pair = ROMAN["3"].get(name)
        if pair:
            _, vr = vrow("3", pair); others = VGROUP[num(vr, "equip_job_group_id")] - FFI6
        elif jobs_ffi == ALL_FFI: others = frozenset(range(1, 23)) - FFI6
        else:
            others = set()
            for g in A_RULE.get(kind, ()): others |= VGROUP[g]
            others = frozenset(others) - FFI6
        jobs = set(ffi_side(jobs_ffi, group) | others)
        if pair: ffv_jobs("3", vr, jobs)
        kept = keep_order(fr["parts_group_id"], num(fr, "defense"), defense, frozenset(jobs), merged, ladder)
        if kept != defense: ORDER_FIXES.append((name, defense, kept)); defense = kept
        ag, cg, words = resists(fr)
        trig, trig_name = cast_ability(num(fr, "trigger_ability_id"))
        price_ = price(num(fr, "buy"))
        new.update({"id": 1000 + fid, "sort_id": 1000 + num(fr, "sort_id"), "parts_group_id": fr["parts_group_id"],
                    "defense": defense, "equip_job_group_id": job_group(jobs), "resistance_attribute": ag,
                    "resistance_condition": cg, "trigger_ability_id": trig, "buy": price_, "sell": price_ // 2})
        for k in STATS: new[k] = fr[k]
        emit("armor", new)
        add_content(FCONT[("3", str(fid))], 3, 1000 + fid)
        if pair: MESSAGES[ff1_key(FCONT[("3", str(fid))]["mes_id_name"])] += NUMERAL
        extras = [w for w in (words, f"casts {trig_name}" if trig else "") if w]
        REPORT["armor"].append((clean(fname("3", fid)), f"{PART_WORD[fr['parts_group_id']]} ({kind})", fr["defense"],
                                f"{defense} / {base['ability_defense']} / {base['evasion_rate']}",
                                clean(vname("3", base["id"])), fr["buy"], price_, jobs, ", ".join(extras)))


# ---- items ----
VITEM = {num(r, "id"): r for r in V["item"]}
VITEM_BY_NAME = {clean(vname("1", r["id"])): num(r, "id") for r in V["item"]}
# FFI-only consumables: FFI item id -> FFV template item id (and a function group for the cures FFV lacks)
ITEM_COPY = {3: 2, 6: 4, 12: 6, 14: 6, 16: 11, 31: 14, 33: 15, 34: 17, 35: 16}
KEY_TEMPLATE = 43                                                  # FFV Canal Key


def items():
    # cures without FFV's per-item function (23, Unique), which drops a copied item's act: Echo Grass cures
    # silence (function 11), Remedy the statuses of FFV's Mix Remedy (function 12, list 208)
    silence_fg, remedy_fg = take("function_group"), take("function_group")
    ROWS["function_group"].append(csv_line([silence_fg, 11, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]))
    ROWS["function_group"].append(csv_line([remedy_fg, 12, 208, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]))
    # X-Potion, Dry Ether, Sleeping Bag keep their template's function groups; FFV runs its consumables on
    # per-item code a copy does not get, so FfiItemEffects gives them their effect
    for fr in F["item"]:
        fid = num(fr, "id"); fc = FCONT.get(("1", str(fid)))
        if fc is None: continue
        name = clean(TF.get(fc["mes_id_name"], ""))
        if name in VITEM_BY_NAME and fr["type_id"] == "1":           # FFV has it: FFV's own row and content
            vid = VITEM_BY_NAME[name]
            CONTENT_MAP[int(fc["id"])] = int(VCONT[("1", str(vid))]["id"])
            # FFI mode: the price FFI's economy gives it (FFV's own prices are for FFV's gil: an Ether at 1500 and a
            # Cottage at 600 would turn FFI's order upside down)
            if num(fr, "buy") > 2: FFV_PRICE[("1", vid)] = price(num(fr, "buy"))
            FFV_SELL[vid] = num(fr, "sell")                         # FFI pays 1000 for an Elixir, FFV 5
            REPORT["items"].append((name, "FFV's own row", fr["buy"], f'{FFV_PRICE.get(("1", vid), VITEM[vid]["buy"])} (FFV: {VITEM[vid]["buy"]})'))
            continue
        tmpl = ITEM_COPY.get(fid, KEY_TEMPLATE if fr["type_id"] == "2" else None)
        if tmpl is None: print(f"  ! no template for item {fid} {name}"); continue
        new = dict(VITEM[tmpl])
        p_ = price(num(fr, "buy")) if num(fr, "buy") else 0
        new.update({"id": 1000 + fid, "sort_id": 1000 + num(fr, "sort_id"), "buy": p_, "sell": num(fr, "sell")})
        if fid == 12: new["menu_function_group_id"] = new["battle_function_group_id"] = silence_fg   # Echo Grass
        if fid == 14: new["menu_function_group_id"] = new["battle_function_group_id"] = remedy_fg    # Remedy
        emit("item", new)
        add_content(fc, 1, 1000 + fid)
        if fid == 6: MESSAGES[ff1_key(fc["mes_id_description"])] = "Fully restores MP."   # FFI: 5 charges a level
        REPORT["items"].append((name, f"new, copy of {clean(vname('1', tmpl))}", fr["buy"], p_))


# battle abilities for X-Potion and Dry Ether (FfiItemEffects turns their acts into these casts)
XPOTION_ABILITY = 216                       # FFV's Mix X-Potion: ELIXIR, data_a 1 (all HP)
DRY_ETHER = {}


def item_abilities():
    row = dict(VABIL["217"])                  # FFV's Mix Elixir: ELIXIR, data_a 4 (all HP and MP)
    aid = take("ability")
    row.update({"id": aid, "sort_id": aid, "data_a": 2})        # 2: all MP (as 1: all HP)
    emit("ability", row)
    fc = FCONT[("1", "6")]                    # FFI Dry Ether's name
    emit("content", {"id": take("content"), "mes_id_name": ff1_key(fc["mes_id_name"]), "mes_id_battle": "None",
                     "mes_id_description": "None", "icon_id": 0, "type_id": 4, "type_value": aid})
    DRY_ETHER["ability"] = aid


def spells_map():
    for fc in F["content"]:
        if fc["type_id"] != "4": continue
        fa = next((r for r in F["ability"] if r["id"] == fc["type_value"]), None)
        if fa is None or fa["type_id"] not in ("1", "2"): continue
        s = spell(clean(TF.get(fc["mes_id_name"], "")))
        if s: CONTENT_MAP[int(fc["id"])] = s[1]


# ---- chests and FFV-only ladders (docs/ITEMS.md, section 3) ----
CACHE_MAPS = os.path.expanduser("~/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/ff1-cache/map")
# FFV pieces the jobs FFI cannot equip need: (shops: [(town, [names])], chests: [(tier, name)]). The jobs unlock
# with the Earth crystal (Geomancer / Dancer: Fire), so the ladders start in Melmond's shops and tier 3 chests.
LADDERS = {
    # a tier ahead of the swords' pace would leave Dragoons a tier behind (decided 2026-12-12): one town earlier
    "Dragoon (spears)": ([("Elfheim", ["Spear", "Mythril Spear"]), ("Melmond", ["Trident", "Wind Spear"]),
                          ("Crescent Lake", ["Heavy Lance"]), ("Gaia", ["Twin Lance"])],
                         [(3, "Partisan"), (4, "Holy Lance"), (5, "Dragon Lance")]),
    "Ranger (bows)": ([("Melmond", ["Silver Bow"]), ("Crescent Lake", ["Flame Bow", "Frost Bow", "Thunder Bow"]), ("Gaia", ["Killer Bow"])],
                      [(3, "Elven Bow"), (4, "Yoichi's Bow"), (5, "Artemis's Bow")]),
    "Bard (harps)": ([("Melmond", ["Silver Harp"]), ("Crescent Lake", ["Dream Harp"]), ("Gaia", ["Lamia's Harp"])],
                     [(4, "Apollo's Harp")]),
    "Geomancer (bells)": ([("Crescent Lake", ["Diamond Bell"]), ("Gaia", ["Gaia Bell"])], [(4, "Rune Chime"), (5, "Tinklebell")]),
    "Beastmaster (whips)": ([("Melmond", ["Whip"]), ("Crescent Lake", ["Blitz Whip"]), ("Gaia", ["Chain Whip"])],
                            [(3, "Beast Killer"), (4, "Fire Lash"), (5, "Dragon's Whisker")]),
    "Samurai (katanas)": ([("Melmond", ["Ashura"]), ("Crescent Lake", ["Osafune"]), ("Gaia", ["Kotetsu"])],   # by attack
                          [(3, "Kikuichimonji"), (4, "Murasame"), (5, "Murakumo")]),
    "rod casters (rods)": ([("Melmond", ["Rod"]), ("Crescent Lake", ["Flame Rod", "Frost Rod", "Thunder Rod"]), ("Gaia", ["Poison Rod"])],
                           [(3, "Lilith Rod"), (4, "Magus Rod")]),
    "Ninja (Throw)": ([("Melmond", ["Flame Scroll", "Water Scroll", "Lightning Scroll"]), ("Gaia", ["Shuriken"])],
                      [(5, "Fuma Shuriken")]),
    "Chemist (Mix)": ([("Melmond", ["Maiden's Kiss", "Holy Water"]), ("Crescent Lake", ["Turtle Shell"])],
                      [(3, "Dragon Fang"), (5, "Dark Matter")]),
    "Dancer (dancer gear)": ([], [(4, "Rainbow Dress"), (4, "Red Slippers")]),
    # FFI's light-armor classes wore armlets as body armor; armlets are FFV's accessories now, so FFV's robes fill
    # the body slot where FFI sold armlets
    "light-armor classes (robes)": ([("Elfheim", ["Cotton Robe"]), ("Melmond", ["Silk Robe"]),
                                     ("Crescent Lake", ["Sage's Surplice"]), ("Gaia", ["Gaia Gear", "Luminous Robe"])], []),
}
# FFI's Thief and Black Belt had no body armor past Leather Armor but armlets, which are FFV's accessories now:
# FFV's light armor fills their body slot, a step behind the heavy armor sold in the same town (2026-12-12)
LADDERS["light armor"] = ([("Pravoka", ["Copper Cuirass"]), ("Elfheim", ["Kenpo Gi"]), ("Melmond", ["Silver Plate"]),
                           ("Crescent Lake", ["Ninja Suit", "Power Sash"]), ("Gaia", ["Diamond Plate"])], [])
ROBES = {"Cotton Robe", "Silk Robe", "Sage's Surplice", "Gaia Gear", "Luminous Robe"}


def robe_classes():
    """FFI jobs with no body armor of their own besides armlets and robes (FFI's everyone-pieces aside)."""
    body = collections.defaultdict(set)
    for fr in FA:
        if fr["parts_group_id"] != "3": continue
        g = FGROUP.get(num(fr, "equip_job_group_id"), frozenset())
        n = clean(fname("3", num(fr, "id")))
        if g == ALL_FFI or "Armlet" in n or "Robe" in n: continue
        for c in g: body[FFI_JOB[c]].add(n)
    return frozenset(j for j in FFI6 if not body[j])


ROBE_CLASSES = robe_classes()


def ladder_permissions():
    """FFV-only pieces in shops and chests: FFV's rule, except the robes, which the robe classes may wear;
    and no FFV namesake of a Ⅰ piece may be placed."""
    namesakes = set(ROMAN["2"].values()) | set(ROMAN["3"].values())
    for ladder, (shops, cs) in LADDERS.items():
        for name in [n for _, ns in shops for n in ns] + [n for _, n in cs]:
            if name in namesakes: raise SystemExit(f"{name} is the FFV namesake of a Ⅰ piece: not in this mod")
            if name in ROBES:
                _, vr = vrow("3", name); own = VGROUP[num(vr, "equip_job_group_id")]
                ffv_jobs("3", vr, (own - FFI6) | ROBE_CLASSES)


# ---- FFI-mode prices of FFV pieces (user decision 2026-12-12) ----
# Prices follow FFI's shops: a piece costs what its place in FFI's shops says, and a special piece is never
# cheaper than a plain one of the same power.
# - A merged FFV piece (MERGE) costs the FFI piece's price through the shop curve (price(); the cheapest when two
#   FFI pieces merge into one).
# - An FFV-only piece (LADDERS) costs what an FFI piece of its power costs: our FFI rows (and the merged pieces)
#   give a power -> price curve per kind (weapons: attack; armor: defense per slot), made non-decreasing and
#   read on a log scale; a piece with an element, status, stat bonus or ability costs SPECIAL more.
# Applied in FFI mode only, through the FFV-row copies FfiItems swaps in (FfiItemRows.FfvWeapon / FfvArmor).
FFV_SELL = {}                               # FFV item id -> what FFI pays for it
FFV_PRICE = {}                              # ("2" / "3", FFV id) -> buy in FFI mode, where it differs from FFV's
PRICE_REPORT = []                           # (name, FFV's price, ours, why)
SPECIAL = 1.3
W_SPECIAL = ["attribute_id", "attribute_group_id", "trigger_ability_id", "wear_function_group_id",
             "wear_condition_group_id", "effective_species", "additional_condition_group_id", "strength", "vitality",
             "agility", "intelligence", "spirit", "magic", "max_hp_up", "max_mp_up"]
A_SPECIAL = ["trigger_ability_id", "wear_function_group_id", "wear_condition_group_id", "resistance_attribute",
             "resistance_condition", "resistance_species", "strength", "vitality", "agility", "intelligence",
             "spirit", "magic", "max_hp_up", "max_mp_up"]


STATS = {"strength", "vitality", "agility", "intelligence", "spirit", "magic"}


def special(t, r):
    """an element, status, ability or species effect, or a stat bonus of 3 or more (+1 / +2 is ordinary)"""
    return any(num(r, c) >= (3 if c in STATS else 1) for c in (W_SPECIAL if t == "2" else A_SPECIAL))


def curve_price(points, power):
    """price for this power on a monotone fit of (power, price) points (pool-adjacent-violators on log price),
    log-linear in between, proportional beyond the ends"""
    import math
    blocks = []                                    # [power sum, log sum, n]
    for pw, pr in sorted(points):
        blocks.append([pw, math.log(pr), 1])
        while len(blocks) > 1 and blocks[-2][1] / blocks[-2][2] > blocks[-1][1] / blocks[-1][2]:
            x = blocks.pop(); blocks[-1] = [blocks[-1][0] + x[0], blocks[-1][1] + x[1], blocks[-1][2] + x[2]]
    pts = [(b[0] / b[2], b[1] / b[2]) for b in blocks]
    if not pts: return None
    if power <= pts[0][0]: return max(10, math.exp(pts[0][1]) * power / max(pts[0][0], 1))
    if power >= pts[-1][0]: return math.exp(pts[-1][1]) * power / pts[-1][0]
    for (a, la), (b, lb) in zip(pts, pts[1:]):
        if a <= power <= b:
            return math.exp(la + (power - a) / (b - a) * (lb - la)) if b > a else math.exp(lb)


def ffi_prices():
    rows = {t: [dict(zip(COLS[t], l.split(","))) for l in ROWS[t]] for t in ("weapon", "armor")}
    vrows = {"2": {num(r, "id"): r for r in V["weapon"]}, "3": {num(r, "id"): r for r in V["armor"]}}
    # merged pieces: the FFI piece's price
    for t, ffi_rows in (("2", FW), ("3", FA)):
        for fr in ffi_rows:
            name = clean(fname(t, num(fr, "id")))
            if name not in MERGE[t] or num(fr, "buy") <= 2: continue
            if "Armlet" in name: continue      # FFI's body armlets are FFV's accessories: half FFV's prices (below)
            _, vr = vrow(t, MERGE[t][name])
            key = (t, num(vr, "id"))
            FFV_PRICE[key] = min(FFV_PRICE.get(key, 10 ** 9), price(num(fr, "buy")))
    merged = {k: (vrows[k[0]][k[1]], v) for k, v in FFV_PRICE.items() if k[0] in vrows}
    for k, (vr, v) in merged.items():
        PRICE_REPORT.append((clean(vname(k[0], k[1])), num(vr, "buy"), v, "FFI's price (merged)"))
    # armlets: half FFV's accessory prices (user decision 2026-12-17)
    for i, vr in vrows["3"].items():
        n = clean(vname("3", i))
        if "Armlet" not in n: continue
        FFV_PRICE[("3", i)] = num(vr, "buy") // 2
        PRICE_REPORT.append((n, num(vr, "buy"), FFV_PRICE[("3", i)], "armlet: half FFV's price"))
    # what FFI's shops sell (our content ids), and in which of our weapon / armor shops
    sold_in = collections.defaultdict(set)         # our content id -> our groups
    for r in F["product"]:
        c = CONTENT_MAP.get(int(r["content_id"]))
        if c is not None and int(r["group_id"]) < 100: sold_in[c].add(1000 + int(r["group_id"]))
    content_of = {}                                 # ("2"/"3", row id) -> our content id
    for c, (t, v) in CONTENT_ROW.items(): content_of[(t, v)] = c
    for (t, v), c in VCONT.items():
        if t in ("2", "3"): content_of.setdefault((t, int(v)), int(c["id"]))
    def piece(t, r): return content_of.get((t, num(r, "id")))
    # the curve: plain FFI pieces FFI sells (weapons by attack; armor by defense per slot), merged ones included
    sold = [("2", r) for r in rows["weapon"]] + [("3", r) for r in rows["armor"]] + \
           [(t, vr) for (t, _), (vr, _) in merged.items()]
    def price_of(t, r): return FFV_PRICE.get((t, num(r, "id")), num(r, "buy")) if (t, num(r, "id")) in merged else num(r, "buy")
    def points(t, kind):
        pw = "attack" if t == "2" else "defense"
        return [(num(r, pw), price_of(t, r)) for tt, r in sold
                if tt == t and piece(t, r) in sold_in and not special(t, r) and price_of(t, r) > 2
                and (t == "2" or r["type_id"] == kind)]
    # each shop's range of FFI prices, weapons and armor apart
    shop_range = collections.defaultdict(list)
    for tt, r in sold:
        for g in sold_in.get(piece(tt, r), ()): shop_range[(g, tt)].append(price_of(tt, r))
    town_groups = {t[0]: t for t in TOWNS}
    # FFV-only pieces in shops: by power, inside the range of the shop that sells them; a special one costs
    # SPECIAL more and at least the middle of the shop's plain FFI prices. Throwing weapons (used up) and the
    # chest-only pieces (only ever sold back) keep FFV's price.
    plain_mid = {}
    for tt, r in sold:
        if special(tt, r) or price_of(tt, r) <= 2: continue
        for g in sold_in.get(piece(tt, r), ()): plain_mid.setdefault((g, tt), []).append(price_of(tt, r))
    plain_mid = {k: sorted(v)[len(v) // 2] for k, v in plain_mid.items()}
    for ladder, (shops, cs) in LADDERS.items():
        if ladder.startswith("Ninja"): continue
        for town, n in [(town, x) for town, ns in shops for x in ns]:
            cid, t, v = vcontent_by_name(n)
            if t not in ("2", "3"): continue
            vr = vrows[t][v]
            power = num(vr, "attack" if t == "2" else "defense")
            p = curve_price(points(t, vr["type_id"]), power)
            if p is None: continue
            why = f"power {power}"
            g = 1000 + (town_groups[town][2] if t == "2" else town_groups[town][3])
            rng = shop_range.get((g, t))
            if rng:
                lo, hi = min(rng) / 2, max(rng)
                if p < lo or p > hi: why += f", within {town}'s {lo:g}-{hi:g}"
                p = min(max(p, lo), hi)
            sp = special(t, vr)
            if sp:
                p *= SPECIAL; why += ", special"
                mid = plain_mid.get((g, t), 0)
                if p < mid: p = mid; why += f", at least {town}'s middle plain price {mid}"
            p = nice_price(p)
            if (t, v) in FFV_PRICE: continue
            if p != num(vr, "buy"):
                FFV_PRICE[(t, v)] = p
                PRICE_REPORT.append((n, num(vr, "buy"), p, why))


# FFV rows with other stats in FFI mode: Leather Armor a step above Clothes (both def 1 otherwise; 2026-12-12)
FFV_STATS = {("3", 40): {"defense": 2}}


def ffv_rows():
    for (t, vid) in sorted(set(FFV_PERM) | set(FFV_PRICE) | set(FFV_STATS) | {("1", v) for v in FFV_SELL}):
        if t == "1":
            r = dict(VITEM[vid]); r["buy"] = str(FFV_PRICE.get((t, vid), r["buy"])); r["sell"] = str(FFV_SELL[vid])
            ROWS["ffv_item"].append(csv_line([r[c] for c in COLS["item"]])); continue
        r = dict(next(x for x in V["weapon" if t == "2" else "armor"] if num(x, "id") == vid))
        if (t, vid) in FFV_PERM: r["equip_job_group_id"] = job_group(FFV_PERM[(t, vid)])
        if (t, vid) in FFV_PRICE: r["buy"] = str(FFV_PRICE[(t, vid)]); r["sell"] = str(FFV_PRICE[(t, vid)] // 2)
        r.update({k: str(v) for k, v in FFV_STATS.get((t, vid), {}).items()})
        ROWS["ffv_weapon" if t == "2" else "ffv_armor"].append(csv_line([r[c] for c in COLS["weapon" if t == "2" else "armor"]]))

# FFV's Optimal (OwnedCharacterClient.SetStrongestEquip) takes the equippable piece with the highest sort_id, not
# the highest defense or attack (tested 2026-12-13: FFV's Bronze Armor, defense 4, lost to our Clothes, defense 0;
# Leather Armor won once its sort_id was 1006). FFV numbers its pieces weakest to strongest inside each kind; ours
# were 1000 + FFI's, above every FFV piece. In FFI mode every weapon and armor (FFV's through FfvWeapon / FfvArmor,
# swapped back in FFV sessions) gets a sort_id by kind (FFV's order of kinds), then power, then FFV's own order.
def resort():
    def parse(line): return next(csv.reader(io.StringIO(line)))
    for t, power in (("weapon", ("attack",)), ("armor", ("defense", "ability_defense", "evasion_rate"))):
        cols = COLS[t]; ix = {c: i for i, c in enumerate(cols)}
        ours = [parse(l) for l in ROWS[t]]
        over = {int(r[0]): r for r in (parse(l) for l in ROWS["ffv_" + t])}
        ffv = [over.get(num(r, "id")) or [r[c] for c in cols] for r in V[t] if num(r, "id") > 0]
        kind = "category_type" if t == "weapon" else "parts_group_id"
        # FFV's order of kinds: the lowest FFV sort_id of each kind
        first = {}
        for r in V[t]:
            if num(r, "id") > 0: first[r[kind]] = min(first.get(r[kind], 10 ** 9), num(r, "sort_id"))
        # Armor: kind (= slot) first, then power. Weapons all share one hand slot, so a job that can wield
        # several kinds must see attack first: kind first made a weak hammer outrank Masamune (issue #4).
        def key(r):
            k = first.get(r[ix[kind]], 10 ** 8)
            pw = [int(r[ix[c]]) for c in power]
            return (*pw, k, int(r[ix["sort_id"]])) if t == "weapon" else (k, *pw, int(r[ix["sort_id"]]))
        allr = sorted(ffv + ours, key=key)
        for n, r in enumerate(allr, 1): r[ix["sort_id"]] = str(n)
        ROWS[t] = [csv_line(r) for r in ours]
        ROWS["ffv_" + t] = [csv_line(r) for r in ffv]


TIERS = {2: ["Cavern of Earth", "Mount Duergar", "Elven Castle", "Giant's Cave", "Marsh Cave", "Western Keep"],
         3: ["Mount Gulg", "Cavern of Ice", "Citadel of Trials", "Dragon Caves"],
         4: ["Sunken Shrine", "Waterfall Cavern", "Mirage Tower"],
         5: ["Flying Fortress"]}
SWAPS = []                                   # (map, entity id, gil, FFV content id, name, area)


def vcontent_by_name(name):
    for (t, v), c in VCONT.items():
        if t in ("1", "2", "3") and clean(TV.get(c["mes_id_name"], "")) == name: return int(c["id"]), t, int(v)
    raise SystemExit(f"no FFV item named {name}")


def chests():
    import glob, json
    maps = {r["map_name"]: r for r in table("ffi", "map")}
    area = {r["id"]: clean(TF.get(r["area_name"], r["area_name"])) for r in table("ffi", "area")}
    found = []                               # (area, map, entity id, FFI content id, count)
    for f in sorted(glob.glob(os.path.join(CACHE_MAPS, "Map_*", "Map_*", "entity_default.json"))):
        sub = f.split(os.sep)[-2]; m = maps.get(sub)
        for layer in json.load(open(f, encoding="utf-8"))["layers"]:
            for o in layer.get("objects", []):
                p = {x["name"]: x["value"] for x in o.get("properties", [])}
                if p.get("object_type") == 7 and p.get("content_id"):
                    found.append((area.get(m["area_id"], "?") if m else "?", sub, p["entity_id"], p["content_id"],
                                  p.get("content_num", 1)))
    if not found: print("  ! no FFI maps in the cache: chest analysis skipped"); return
    # the upper ladder pieces go into the tier's largest gil chests, the tier's dungeons taking turns
    want = collections.defaultdict(list)
    for ladder, (_, cs) in LADDERS.items():
        for tier, name in cs: want[tier].append(name)
    for tier, names in want.items():
        pools = {a: sorted([c for c in found if c[0] == a and c[3] == 1], key=lambda c: -c[4]) for a in TIERS[tier]}
        order = [a for a in TIERS[tier] if pools[a]]
        k = 0
        for name in names:
            for _ in range(len(order)):
                a = order[k % len(order)]; k += 1
                if pools[a]:
                    c = pools[a].pop(0); cid, _, _ = vcontent_by_name(name)
                    SWAPS.append((c[1], c[2], c[4], cid, name, a)); break
    # what each job can equip from chests, before and after
    our_w = {}                               # our weapon id -> FFV jobs
    for line in ROWS["weapon"]:
        v = line.split(","); our_w[int(v[0])] = VGROUP.get(int(v[6])) or _jg_rev.get(int(v[6]))
    def jobs_for(content):
        """jobs that may equip a weapon content (ours or FFV's, with FFI-mode permissions); None if not a weapon."""
        if content in CONTENT_ROW:
            t, v = CONTENT_ROW[content]
            return our_w.get(v) if t == "2" else None
        c = next((x for x in V["content"] if x["id"] == str(content)), None)
        if c and c["type_id"] == "2":
            w = next(x for x in V["weapon"] if x["id"] == c["type_value"])
            return FFV_PERM.get(("2", num(w, "id"))) or VGROUP[int(w["equip_job_group_id"])]
        return None
    before = collections.Counter(); after = collections.Counter()
    for a, sub, eid, fcid, n in found:
        jobs = jobs_for(CONTENT_MAP.get(int(fcid))) or ()
        for j in jobs: before[j] += 1; after[j] += 1
    for sub, eid, gil, cid, name, a in SWAPS:
        for j in (jobs_for(cid) or ()): after[j] += 1
    REPORT["chest_jobs"] = [(VJOBS[j - 1], before[j], after[j]) for j in range(2, 23)]
    # every chest's final contents (FfiMaps applies them): our content; gil through the shop-price curve, so a
    # chest buys as much as in FFI; the swapped gil chests hold their FFV-only piece
    swapped = {(sub, eid): cid for sub, eid, gil, cid, name, a in SWAPS}
    for a, sub, eid, fcid, n in found:
        if (sub, eid) in swapped: CHESTS.append((sub, eid, swapped[(sub, eid)], 1, False)); continue
        if fcid == 1: CHESTS.append((sub, eid, 1, price(n), True)); continue
        c = CONTENT_MAP.get(int(fcid))
        if c is None: print(f"  ! chest {sub} #{eid}: FFI content {fcid} has no row"); continue
        CHESTS.append((sub, eid, c, n, False))


_jg_rev = {}
CHESTS = []                                # (map, entity id, our content, count, gil)


# ---- shops (docs/ITEMS.md, section 4) ----
# FFI's shop groups per town, in travel order (from the shopkeepers in FFI's maps); the town's spell level on
# FFV's scale (FFV's six levels; FFI's eight spread over the towns) places FFV's Time spells and Spellblades
TOWNS = [  # town, FFV level, weapon, armor, item, [white], [black]
    ("Corneria", 1, 1, 2, 3, [4], [5]),
    ("Pravoka", 2, 6, 7, 8, [9], [10]),
    ("Elfheim", 3, 11, 12, 13, [14, 15], [16, 17]),
    ("Melmond", 4, 18, 19, None, [20], [21]),
    ("Crescent Lake", 5, 22, 23, 24, [25], [26]),
    ("Onrac", 5, None, None, 27, [28], [29]),
    ("Gaia", 6, 30, 31, 32, [33, 39], [34, 40]),
    ("Lufenia", 6, None, None, None, [35], [36]),
]
# FFI's economy (user decision 2026-12-17): an FFI spell costs FFI's price wherever it is sold
SPELL_PRICE = [50, 250, 1000, 4000, 13000, 30000]
# The special sellers (Time Magic, songs, summons) serve jobs of the Earth Crystal, so they start in Melmond, the last
# town before it (user decision 2026-12-19). What FFI never sold goes by its level: 1-2 Melmond, 3-4 Crescent Lake,
# 5 Onrac (Lv. 5+ needs Bahamut), 6 Gaia. FFI's own Time spells stay in FFI's town, the earlier ones move to Melmond.
SELLER_TOWN = {1: "Melmond", 2: "Melmond", 3: "Crescent Lake", 4: "Crescent Lake", 5: "Onrac", 6: "Gaia"}
SELLER_MOVE = {"Fear": "Onrac"}            # FFI's Elfheim, but FFV level 5: of no use before Bahamut
# price by level, on FFI's own price steps: the town's price for its higher level, a step or two less for its lower one
SELLER_PRICE = [1000, 2500, 4000, 13000, 30000, 40000]
SPELL_BUY = {}                             # ability id -> price in FFI mode (FfiItems sets it on FFV's and our rows)
CARAVAN = (37, 38)                         # FFI's Caravan product groups (Bottled Faerie, tonics)
SECRET_BASE = 1300                         # Time Magic seller of town i: product group 1301 + i
BLADE_BASE, SONG_BASE, SUMMON_BASE = 1400, 1500, 1600   # Spellblade / song / summon sellers of town i: + 1 + i
SELLERS = []                               # (kind, where, FFI group there (shop group, church price group), our group)
SONG_PRICE = {}                            # content -> product coefficient (songs, summons FFV never sells)
FFV_SPELLS_ADDED = []                      # (town, spell): FFV's White / Black spells FFI never sold
# FFV's White / Black spells FFI never sold (Libra, Mini, Shell, Reflect, Berserk, Esuna, Poison, Toad, Drain, Bio,
# Osmose) stay out of FFI's shops (user decision 2026-12-13: only what the added jobs need is added)
SELL_FFV_ONLY_SPELLS = False
# songs by level (FFV teaches them at pianos): level -> price SELLER_PRICE, town SELLER_TOWN
SONGS = [("Sinewy Etude", 1), ("Swift Song", 1), ("Mighty March", 2), ("Mana's Paean", 2), ("Hero's Rime", 3),
         ("Requiem", 4), ("Romeo's Ballad", 5), ("Alluring Air", 6)]
# spells moved from FFI's shop: Blink is FFV level 4, castable by a level-3-capped job only after Bahamut, so it is
# sold in the last town before him (2026-12-12)
MOVE_SPELLS = {"Blink": "Crescent Lake"}
SUMMON_LEVELS = (1, 2, 3)                  # Lv. 4+ (and Bahamut) are story rewards (Phase 6)
CHURCHES = {"Corneria": 201, "Pravoka": 202, "Elfheim": 203, "Crescent Lake": 204, "Onrac": 205, "Gaia": 206}
INN_PRICES = []                            # (group, price): inns 1101+, churches 1201+
CHURCH_PRICE = 10                          # a priest's counsel (a hint)
SPELL_REPORT = []                          # (spell, FFV's price, ours, why)
SHOP_REPORT = []                           # (town, shop, [names])


def shops():
    fprod = collections.defaultdict(list)
    for r in sorted(F["product"], key=lambda r: int(r["id"])): fprod[int(r["group_id"])].append(int(r["content_id"]))
    groups = {}                            # our group id -> [our content ids]
    names = {}                             # our group id -> name key
    fgname = {int(r["id"]): r["mes_id_name"] for r in F["product_group"]}
    vc = {int(r["id"]): r for r in V["content"]}
    vab = {r["id"]: r for r in V["ability"]}

    def name(c):
        for cid, _, _, _, n in MAGIC_SPELLS:
            if cid == c: return n
        for cid, _, _, n in MAGIC_BLADES:
            if cid == c: return n + " (blade)"
        if c in vc and vc[c]["type_id"] == "4" and vab.get(vc[c]["type_value"], {}).get("ability_group_id") == "4":
            return clean(TV.get(vc[c]["mes_id_name"], "?")) + " (blade)"
        r = next((x for x in ROWS_CONTENT if x[0] == c), None)
        if r: return clean(MESSAGES.get(r[1], r[1]))
        return clean(TV.get(vc[c]["mes_id_name"], "?")) if c in vc else str(c)

    def school(c):
        """W / B / T of a spell content (ours or FFV's), None if not a spell"""
        for cid, aid, sch, lv, n in MAGIC_SPELLS:
            if cid == c: return sch, lv
        r = vc.get(c)
        if r and r["type_id"] == "4" and r["type_value"] in vab:
            a = vab[r["type_value"]]
            return {"1": "W", "2": "B", "3": "T"}.get(a["ability_group_id"]), int(a["ability_lv"])
        return None

    def add(g, c):
        if c not in groups.setdefault(g, []): groups[g].append(c)

    town_no = {t[0]: i for i, t in enumerate(TOWNS)}
    time_town, sold_armlets = {}, set()    # Time spell -> its town's number
    for i, (town, lv, wg, ag, ig, whites, blacks) in enumerate(TOWNS):
        for fg in [wg, ag, ig] + whites + blacks:
            if fg is None: continue
            g = 1000 + fg
            names[g] = ff1_key(fgname[fg]); MESSAGES[names[g]] = TF.get(fgname[fg], "")
            groups.setdefault(g, [])
            for fc in fprod[fg]:
                c = CONTENT_MAP.get(fc)
                if c is None: print(f"  ! shop {fg}: FFI content {fc} has no row"); continue
                sp = school(c)
                if sp and sp[0] == "T":
                    time_town.setdefault(c, max(i, town_no["Melmond"]))
                elif sp and fg in whites + blacks and (sp[0] == "W") != (fg in whites):
                    # a spell of the other school (FFI's black Confuse is FFV's white Confuse): that school's shop
                    add(1000 + (whites if sp[0] == "W" else blacks)[0], c)
                elif "Armlet" in name(c) and c in sold_armlets: continue   # FFI's Copper and Silver are one row
                else:
                    add(g, c)
                    if "Armlet" in name(c): sold_armlets.add(c)
    # Time Magic: a magus in the Black Magic shop; FFI's spells in their town, FFV's by level
    for cid in sorted(vc):
        sp = school(cid)
        if sp and sp[0] == "T" and cid < 6000 and 1 <= sp[1] <= 6: time_town.setdefault(cid, town_no[SELLER_TOWN[sp[1]]])
    for c, i in time_town.items():
        if name(c) in SELLER_MOVE: i = town_no[SELLER_MOVE[name(c)]]
        if not TOWNS[i][6] or i > town_no["Gaia"]: i = town_no["Gaia"]     # Lufenia has no magus
        add(SECRET_BASE + 1 + i, c)
    for i, t in enumerate(TOWNS):
        g = SECRET_BASE + 1 + i
        if g not in groups: continue
        groups[g].sort(key=lambda c: (school(c)[1], c))
        names[g] = "MSG_FF1_SHOP_TIME"; MESSAGES["MSG_FF1_SHOP_TIME"] = "Time Magic"
        SELLERS.append(("time", "black", t[6][0], g))
    # Spellblades are not sold (user decision 2026-12-13, as FFV): a blade comes with its spell (FfiSpellblade)
    # FFV's White and Black spells FFI's shops do not sell: the town of their level (its first list of the school)
    sold = {c for g in groups.values() for c in g}
    for cid in (sorted(vc) if SELL_FFV_ONLY_SPELLS else []):
        sp = school(cid)
        if not sp or sp[0] not in ("W", "B") or cid >= 6000 or cid in sold or not 1 <= sp[1] <= 6: continue
        town = next((t for t in TOWNS if t[1] >= sp[1] and (t[5] if sp[0] == "W" else t[6])), None)
        if town is None: continue
        add(1000 + (town[5] if sp[0] == "W" else town[6])[0], cid); sold.add(cid)
        FFV_SPELLS_ADDED.append((town[0], name(cid)))
    for n, town in MOVE_SPELLS.items():
        c = next(c for g in groups for c in groups[g] if name(c) == n)
        for g in groups:
            if c in groups[g]: groups[g].remove(c)
        t = next(t for t in TOWNS if t[0] == town)
        add(1000 + (t[5] if school(c)[0] == "W" else t[6])[0], c)
    for g in groups:
        if 1000 < g < 1100: groups[g].sort(key=lambda c: school(c)[1] if school(c) else 0)   # spells by level
    # songs: a bard in the White Magic shop
    by_name = {clean(TV.get(r["mes_id_name"], "")): int(r["id"]) for r in V["content"] if r["type_id"] == "4"}
    for n, lv in SONGS:
        g = SONG_BASE + 1 + town_no[SELLER_TOWN[lv]]
        add(g, by_name[n]); SONG_PRICE[by_name[n]] = SELLER_PRICE[lv - 1]
        names[g] = "MSG_FF1_SHOP_SONG"; MESSAGES["MSG_FF1_SHOP_SONG"] = "Songs"
    for i, t in enumerate(TOWNS):
        if SONG_BASE + 1 + i in groups: SELLERS.append(("song", "white", t[5][0], SONG_BASE + 1 + i))
    # summons Lv. 1-3: an old wizard (FFI's mapobject 28) in the church; Melmond has none: in its White Magic shop
    for a in V["ability"]:
        if a["ability_group_id"] != "5" or ("4", a["id"]) not in VCONT: continue
        c = int(VCONT[("4", a["id"])]["id"]); lv = int(a["ability_lv"])
        n = clean(TV.get(VCONT[("4", a["id"])]["mes_id_name"], ""))
        if lv not in SUMMON_LEVELS: continue
        g = SUMMON_BASE + 1 + town_no[SELLER_TOWN[lv]]
        add(g, c)
        if num(a, "buy") == 0: SONG_PRICE[c] = SELLER_PRICE[lv - 1]
        names[g] = "MSG_FF1_SHOP_SUMMON"; MESSAGES["MSG_FF1_SHOP_SUMMON"] = "Summons"
    for i, t in enumerate(TOWNS):
        if SUMMON_BASE + 1 + i in groups:
            at = ("church", CHURCHES[t[0]]) if t[0] in CHURCHES else ("white", t[5][0])
            SELLERS.append(("summon", *at, SUMMON_BASE + 1 + i))
    # for tools/maps/gen.py, which places the sellers in FFI's maps
    import json
    with open(os.path.join(HERE, "sellers.json"), "w", encoding="utf-8") as f:
        json.dump([{"kind": k, "where": w, "ffi_group": fg, "group": g} for k, w, fg, g in SELLERS], f, indent=1)
    # FFV-only ladders: the town's shop of the piece's kind (items: the item shop, else the weapon shop)
    by_town = {t[0]: t for t in TOWNS}
    for ladder, (shop_list, _) in LADDERS.items():
        for town, pieces in shop_list:
            _, _, wg, ag, ig, _, _ = by_town[town]
            for piece in pieces:
                cid, t, _ = vcontent_by_name(piece)
                g = {"1": ig or wg, "2": wg, "3": ag}[t]
                add(1000 + g, cid)
    # Spellblades: FFV's blade rows have no price (FFV never sells them); the product's coefficient adds to the
    # price (seen in the shop: 0 + coefficient), so they cost the spell price of their level (docs/MAGIC.md)
    blade_lv = {int(VCONT[("4", a["id"])]["id"]): int(a["ability_lv"]) for a in V["ability"]
                if a["ability_group_id"] == "4" and ("4", a["id"]) in VCONT}
    blade_lv.update({c: lv for c, _, lv, _ in MAGIC_BLADES})
    fbuy = {int(c["id"]): num(a, "buy") for a in F["ability"] for c in [FCONT.get(("4", a["id"]))] if c}
    ffi_cost = {}                          # our content -> FFI's price (the lower one where two FFI spells are one)
    for fc, c in CONTENT_MAP.items():
        if fbuy.get(fc): ffi_cost[c] = min(ffi_cost.get(c, 10 ** 9), fbuy[fc])
    for c in sorted({c for g in groups.values() for c in g} | set(ffi_cost)):
        ours = next((aid for cid, aid, _, _, _ in MAGIC_SPELLS if cid == c), None)
        a = None if ours or c not in vc or vc[c]["type_id"] != "4" else vab.get(vc[c]["type_value"])
        if ours is None and (a is None or c in SONG_PRICE): continue     # not a spell, or priced by its product row
        lv = school(c)[1] if ours else int(a["ability_lv"])
        special = (school(c) or (None,))[0] == "T" or (a or {}).get("ability_group_id") == "5"
        SPELL_BUY[ours or int(a["id"])] = ffi_cost.get(c) or (SELLER_PRICE if special else SPELL_PRICE)[lv - 1]
        SPELL_REPORT.append((name(c), num(a, "buy") if a else None, SPELL_BUY[ours or int(a["id"])],
                             "FFI's price" if c in ffi_cost else f"FFV only, level {lv}"))
    for c, v in sorted(SONG_PRICE.items()): SPELL_REPORT.append((name(c), None, v, "FFV only"))
    # inns and churches: FFI's price groups 101-107 / 201-206 (the price is the coefficient; FFI's scripts name
    # the group: SetGilTag / RemoveGil) -> 1101+ / 1201+, prices through the shop curve (FFV's inns: 101+)
    for r in F["product"]:
        if int(r["group_id"]) >= 101:
            g = 1000 + int(r["group_id"])
            groups[g] = []
            names[g] = "None"
            # churches no longer revive: the priest sells a hint for 10 gil (docs/MASTER-PLAN.md 5.3)
            INN_PRICES.append((g, price(int(r["coefficient"])) if g < 1200 else CHURCH_PRICE))
    # FFI's Caravan (decision: stays as in FFI): group 37 the Bottled Faerie (FFI's purchase limit 1), 38 the
    # tonics; opened by FFI's system calls 妖精の瓶ショップ / キャラバンショップ (FfiCaravan)
    limit = {}
    for fg in CARAVAN:
        g = 1000 + fg
        names[g] = ff1_key(fgname[fg]); MESSAGES[names[g]] = TF.get(fgname[fg], "")
        groups.setdefault(g, [])
        for r in F["product"]:
            if int(r["group_id"]) != fg: continue
            c = CONTENT_MAP.get(int(r["content_id"]))
            if c is None: print(f"  ! caravan {fg}: FFI content {r['content_id']} has no row"); continue
            add(g, c)
            if int(r["purchase_limit"]): limit[(g, c)] = int(r["purchase_limit"])
    pid = 1000
    for g in sorted(groups):
        ROWS["product_group"].append(f"{g},{names[g]}")
        inn = next((p for gg, p in INN_PRICES if gg == g), None)
        if inn is not None:
            pid += 1
            ROWS["product"].append(f"{pid},0,{g},{inn},0")
            SHOP_REPORT.append(("", "Inn" if g < 1200 else "Church", g, [f"{inn} gil"]))
            continue
        for c in groups[g]:
            pid += 1
            coef = SPELL_PRICE[blade_lv[c] - 1] if c in blade_lv else SONG_PRICE.get(c, 0)
            ROWS["product"].append(f"{pid},{c},{g},{coef},{limit.get((g, c), 0)}")
        town = "Caravan" if g - 1000 in CARAVAN else next((t[0] for i, t in enumerate(TOWNS) if g in (SECRET_BASE + 1 + i, BLADE_BASE + 1 + i, SONG_BASE + 1 + i, SUMMON_BASE + 1 + i)
                     or g - 1000 in [t[2], t[3], t[4]] + t[5] + t[6]), "?")
        kind = (("Summons (church)" if town in CHURCHES else "Summons (White Magic shop)") if g > SUMMON_BASE else "Songs (White Magic shop)" if g > SONG_BASE else
                "Spellblade (weapon shop)" if g > BLADE_BASE else "Time Magic (Black Magic shop)" if g > SECRET_BASE
                else clean(TF.get(fgname.get(g - 1000, ""), "")))
        SHOP_REPORT.append((town, kind, g, [name(c) for c in groups[g]]))


# ---- out ----
def cs_list(name, rows):
    body = "\n".join(f'        "{r}",' for r in rows)
    return f"    public static readonly string[] {name} =\n    {{\n{body}\n    }};\n"


def cs_str(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


def jobs_text(jobs):
    jobs = set(jobs)
    if len(jobs) == 22: return "all"
    return ", ".join(VJOBS[j - 1] for j in sorted(jobs) if j != FREELANCER)


def write():
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("// Generated by tools/items/gen.py from FFI's and FFV's master data: do not edit by hand.\n")
        f.write("namespace FFV.FF1Mod;\n\ninternal static class FfiItemRows\n{\n")
        for t in ("weapon", "armor", "item", "content", "job_group", "ability", "function_group", "attribute_group",
                  "condition_group", "species_group", "weapon_group", "product", "product_group"):
            f.write(cs_list("".join(p.title() for p in t.split("_")), ROWS[t]) + "\n")
        f.write("    /// <summary>FFV's own weapon / armor rows with FFI-mode job permissions (FfiItems swaps them in while the\n"
                "    /// game is FFI and puts FFV's back otherwise).</summary>\n")
        f.write(cs_list("FfvWeapon", ROWS["ffv_weapon"]) + "\n")
        f.write(cs_list("FfvArmor", ROWS["ffv_armor"]) + "\n")
        f.write(cs_list("FfvItem", ROWS["ffv_item"]) + "\n")
        f.write("    /// <summary>(ability id, price in FFI mode): FFI's spell prices.</summary>\n")
        f.write("    public static readonly (int Ability, int Buy)[] SpellBuy =\n    {\n")
        for a, v in sorted(SPELL_BUY.items()): f.write(f"        ({a}, {v}),\n")
        f.write("    };\n\n")
        f.write("    public static readonly (string Key, string Text)[] Messages =\n    {\n")
        for k, v in MESSAGES.items(): f.write(f"        ({cs_str(k)}, {cs_str(v)}),\n")
        f.write("    };\n\n")
        f.write("    /// <summary>FFI gil chests that hold an FFV-only piece instead (map, chest entity id, our content id).</summary>\n")
        f.write("    public static readonly (string Map, int Entity, int Content)[] ChestSwaps =\n    {\n")
        for sub, eid, gil, cid, name, a in SWAPS: f.write(f"        ({cs_str(sub)}, {eid}, {cid}),   // {name}, was {gil} gil ({a})\n")
        f.write("    };\n\n")
        f.write("    /// <summary>Every FFI chest: (map, entity id, our content, count, gil); FfiMaps puts them in the chests.</summary>\n")
        f.write("    public static readonly (string Map, int Entity, int Content, int Count, bool Gil)[] Chests =\n    {\n")
        for sub, eid, cid, n, g in CHESTS: f.write(f"        ({cs_str(sub)}, {eid}, {cid}, {n}, {'true' if g else 'false'}),\n")
        f.write("    };\n\n")
        f.write("    /// <summary>(our weapon id, the plain FFV weapon of its category whose battle formula it takes).</summary>\n")
        f.write("    public static readonly (int Ours, int Ffv)[] WeaponLook =\n    {\n")
        for o, b in WEAPON_LOOK: f.write(f"        ({o}, {b}),\n")
        f.write("    };\n\n")
        f.write(f"    public const int XPotionAbility = {XPOTION_ABILITY}, DryEtherAbility = {DRY_ETHER['ability']};\n\n")
        f.write("    /// <summary>FFI content id -> our content id (items, weapons, armor, spells): for chests and shops.</summary>\n")
        f.write("    public static readonly (int Ffi, int Ours)[] ContentMap =\n    {\n")
        for k in sorted(CONTENT_MAP): f.write(f"        ({k}, {CONTENT_MAP[k]}),\n")
        f.write("    };\n}\n")

    lines = ["<!-- gen:items (tools/items/gen.py writes this section) -->", "",
             "### Weapons", "",
             "| Weapon | Kind | FFI attack | Attack | Looks / hits like | FFI price | Price | Jobs (besides Freelancer) | Effects |",
             "|---|---|---|---|---|---|---|---|---|"]
    for n, k, fa, a, look, fb, b, jobs, ex in REPORT["weapons"]:
        lines.append(f"| {n} | {k} | {fa} | {a} | {look} | {fb} | {b} | {jobs_text(jobs)} | {ex} |")
    lines += ["", "### Armor", "",
              "| Armor | Slot (kind) | FFI defense | Defense / M.def / evasion | Based on | FFI price | Price | Jobs (besides Freelancer) | Effects |",
              "|---|---|---|---|---|---|---|---|---|"]
    for n, k, fd, d, look, fb, b, jobs, ex in REPORT["armor"]:
        lines.append(f"| {n} | {k} | {fd} | {d} | {look} | {fb} | {b} | {jobs_text(jobs)} | {ex} |")
    lines += ["", "### Items", "", "| Item | Row | FFI price | Price |", "|---|---|---|---|"]
    for n, how, fb, b in REPORT["items"]:
        lines.append(f"| {n} | {how} | {fb} | {b} |")
    lines += ["", "### Chest weapons per job", "",
              "Weapons each job can equip among FFI's chest weapons, and with the FFV-only pieces in gil chests.", "",
              "| Job | FFI chests | With the swaps |", "|---|---|---|"]
    for j, b, a in REPORT["chest_jobs"]: lines.append(f"| {j} | {b} | {a} |")
    lines += ["", "### Gil chests that hold an FFV-only piece", "", "| Dungeon | Map | Chest | Was | Now |", "|---|---|---|---|---|"]
    for sub, eid, gil, cid, name, a in sorted(SWAPS, key=lambda x: (x[5], x[0])):
        lines.append(f"| {a} | {sub} | {eid} | {gil} gil | {name} |")
    towns = ["Pravoka", "Elfheim", "Melmond", "Crescent Lake", "Gaia"]
    lines += ["", "### FFV-only pieces in shops", "", "| For | " + " | ".join(towns) + " |", "|---|" + "---|" * len(towns)]
    for ladder, (shops, _) in LADDERS.items():
        cells = {t: ", ".join(n) for t, n in shops}
        lines.append(f"| {ladder} | " + " | ".join(cells.get(t, "") for t in towns) + " |")
    lines += ["", f"Robe classes (FFV's robes besides FFV's own robe wearers): {jobs_text(ROBE_CLASSES)}.", "",
              "### FFV pieces with FFI-mode permissions", "", "| Piece | FFV's jobs | In this mod |", "|---|---|---|"]
    for (t, vid), jobs in sorted(FFV_PERM.items()):
        vr = next(x for x in V["weapon" if t == "2" else "armor"] if num(x, "id") == vid)
        lines.append(f"| {clean(vname(t, vid))} | {jobs_text(VGROUP[num(vr, 'equip_job_group_id')])} | {jobs_text(jobs)} |")
    lines += ["", "### Spell prices", "", "| Spell | FFV's price | In this mod | Why |", "|---|---|---|---|"]
    for n, a, b, why in sorted(SPELL_REPORT, key=lambda x: (x[2], x[0])): lines.append(f"| {n} | {'-' if a is None else a} | {b} | {why} |")
    lines += ["", "### FFV pieces with FFI-mode prices", "",
              "Merged pieces cost FFI's price; FFV-only pieces cost what an FFI piece of their power costs, "
              f"x{SPECIAL} when special (element, status, stats, ability).", "",
              "| Piece | FFV's price | In this mod | Why |", "|---|---|---|---|"]
    for n, a, b, why in sorted(PRICE_REPORT): lines.append(f"| {n} | {a} | {b} | {why} |")
    lines += ["", "### Shops", "",
              "FFI's lists with our rows. From Melmond on, Time spells are sold by a magus in the Black Magic shop, songs by",
              "a bard in the White Magic shop and summons by an old wizard in the church (Melmond: the White Magic shop).",
              "Spellblades are not sold: each comes with its spell. FFV's White / Black spells FFI",
              "never sold are not sold (decision 7); then the FFV-only ladders.", "",
              "| Town | Shop | Group | Sells |", "|---|---|---|---|"]
    for town, kind, g, ns in SHOP_REPORT: lines.append(f"| {town} | {kind} | {g} | {', '.join(ns)} |")
    lines += ["", "<!-- /gen:items -->"]
    doc = open(DOC, encoding="utf-8").read()
    block = "\n".join(lines)
    if "<!-- gen:items" in doc:
        doc = re.sub(r"<!-- gen:items.*?<!-- /gen:items -->", lambda _: block, doc, flags=re.S)
    else:
        doc = doc.rstrip() + "\n\n## Generated tables\n\n" + block + "\n"
    open(DOC, "w", encoding="utf-8").write(doc)


_mtext = open(MAGIC, encoding="utf-8").read()
MAGIC_SPELLS = [(int(a), int(b), c, int(d), e) for a, b, c, d, e in
                re.findall(r'\((\d+), (\d+), \'([WBT])\', (\d), "([^"]+)"\)', _mtext)]
MAGIC_BLADES = [(int(a), int(b), int(c), d) for a, b, c, d in
                re.findall(r'\((\d+), (\d+), (\d), "([^"]+)"\)', _mtext.split("Blades =")[1].split("};")[0])]
ROWS_CONTENT = []

weapons()
armors()
ladder_permissions()
ffi_prices()
items()
ffv_rows()                                   # after items(): FFI-mode consumable prices
resort()                                     # after ffv_rows(): Optimal goes by sort_id
item_abilities()
spells_map()
chests()
ROWS_CONTENT = [(int(l.split(",")[0]), l.split(",")[1]) for l in ROWS["content"]]
shops()
write()
print(f"wrote {OUT}: " + ", ".join(f"{t} {len(r)}" for t, r in ROWS.items()) +
      f", messages {len(MESSAGES)}, content map {len(CONTENT_MAP)}")
