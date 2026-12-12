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
  * prices: through the monster gil curve (tools/monsters/gen.py maps FFI gil to FFV gil by rank): a piece costs
    20 x curve(FFI price / 20), so it takes about as many fights to buy as in FFI.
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


# the monster gil curve: regular monsters' gil, FFI -> FFV, by rank in log space (as tools/monsters/gen.py)
_FG = [int(r["gill"]) for r in table("ffi", "monster") if r["boss"] == "0" and int(r["gill"] or 0) > 0]
_VG = [int(r["gill"]) for r in table("ffv", "monster") if r["boss"] == "0" and int(r["gill"] or 0) > 0]


def price(ffi_buy):
    if ffi_buy <= 2: return ffi_buy                      # FFI's "not for sale" marker stays
    return nice_price(20 * at_q(mid_rank(ffi_buy / 20, _FG), _VG, log=True))


def nice_price(v):
    step = 10 if v < 1000 else 100 if v < 10000 else 1000
    return max(step, int(round(v / step)) * step)


def csv_line(values):
    b = io.StringIO(); csv.writer(b, lineterminator="").writerow(values); return b.getvalue()


# ---- data ----
F = {t: table("ffi", t) for t in ("weapon", "armor", "item", "content", "job_group", "ability", "attribute_group",
                                   "condition_group", "species_group")}
V = {t: table("ffv", t) for t in ("weapon", "armor", "item", "content", "job_group", "ability", "species_group",
                                   "attribute_group", "condition_group", "function_group")}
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
    return cid


# ---- job groups ----
_jg = {}


def job_group(jobs):
    jobs = frozenset(jobs) | {FREELANCER}
    for g, s in VGROUP.items():
        if s == jobs: return g
    if jobs in _jg: return _jg[jobs]
    gid = take("job_group"); _jg[jobs] = gid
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
               "Curaja": "Curaga", "Blind": "Dark"}     # FFI spells with no same-name spell (docs/ITEMS.md)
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


def weapons():
    for fr in FW:
        fid = num(fr, "id"); cat = fr["category_type"]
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
        jobs_ffi = FGROUP.get(num(fr, "equip_job_group_id"), frozenset())
        kind = weapon_kind(fr, jobs_ffi)
        jobs = set(range(1, 23)) if kind == "everyone" else ffi_jobs(num(fr, "equip_job_group_id"))
        for g in W_RULE.get(kind, ()): jobs |= VGROUP[g]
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
        fc = FCONT[("2", str(fid))]
        add_content(fc, 2, 1000 + fid)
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
A_LOOK = {54: 30, 73: 85}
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


def armors():
    for fr in FA:
        fid = num(fr, "id")
        jobs_ffi = FGROUP.get(num(fr, "equip_job_group_id"), frozenset())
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
        jobs = set(range(1, 23)) if jobs_ffi == ALL_FFI else ffi_jobs(num(fr, "equip_job_group_id"))
        for g in A_RULE.get(kind, ()): jobs |= VGROUP[g]
        ag, cg, words = resists(fr)
        trig, trig_name = cast_ability(num(fr, "trigger_ability_id"))
        price_ = price(num(fr, "buy"))
        new.update({"id": 1000 + fid, "sort_id": 1000 + num(fr, "sort_id"), "parts_group_id": fr["parts_group_id"],
                    "defense": defense, "equip_job_group_id": job_group(jobs), "resistance_attribute": ag,
                    "resistance_condition": cg, "trigger_ability_id": trig, "buy": price_, "sell": price_ // 2})
        for k in STATS: new[k] = fr[k]
        emit("armor", new)
        add_content(FCONT[("3", str(fid))], 3, 1000 + fid)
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
    silence_fg = take("function_group")
    ROWS["function_group"].append(csv_line([silence_fg, 23, 0, 0, 0, 11, 6, 0, 0, 0, 0, 0, 0]))
    esuna_fg = int(VABIL["119"]["battle_function_group_id"])
    for fr in F["item"]:
        fid = num(fr, "id"); fc = FCONT.get(("1", str(fid)))
        if fc is None: continue
        name = clean(TF.get(fc["mes_id_name"], ""))
        if name in VITEM_BY_NAME and fr["type_id"] == "1":           # FFV has it: FFV's own row and content
            vid = VITEM_BY_NAME[name]
            CONTENT_MAP[int(fc["id"])] = int(VCONT[("1", str(vid))]["id"])
            REPORT["items"].append((name, "FFV's own row", fr["buy"], VITEM[vid]["buy"]))
            continue
        tmpl = ITEM_COPY.get(fid, KEY_TEMPLATE if fr["type_id"] == "2" else None)
        if tmpl is None: print(f"  ! no template for item {fid} {name}"); continue
        new = dict(VITEM[tmpl])
        p_ = price(num(fr, "buy")) if num(fr, "buy") else 0
        new.update({"id": 1000 + fid, "sort_id": 1000 + num(fr, "sort_id"), "buy": p_, "sell": p_ // 2})
        if fid == 12: new["menu_function_group_id"] = new["battle_function_group_id"] = silence_fg   # Echo Grass
        if fid == 14: new["menu_function_group_id"] = new["battle_function_group_id"] = esuna_fg     # Remedy
        emit("item", new)
        add_content(fc, 1, 1000 + fid)
        REPORT["items"].append((name, f"new, copy of {clean(vname('1', tmpl))}", fr["buy"], p_))


def spells_map():
    for fc in F["content"]:
        if fc["type_id"] != "4": continue
        fa = next((r for r in F["ability"] if r["id"] == fc["type_value"]), None)
        if fa is None or fa["type_id"] not in ("1", "2"): continue
        s = spell(clean(TF.get(fc["mes_id_name"], "")))
        if s: CONTENT_MAP[int(fc["id"])] = s[1]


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
                  "condition_group", "species_group"):
            f.write(cs_list("".join(p.title() for p in t.split("_")), ROWS[t]) + "\n")
        f.write("    public static readonly (string Key, string Text)[] Messages =\n    {\n")
        for k, v in MESSAGES.items(): f.write(f"        ({cs_str(k)}, {cs_str(v)}),\n")
        f.write("    };\n\n")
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
    lines += ["", "<!-- /gen:items -->"]
    doc = open(DOC, encoding="utf-8").read()
    block = "\n".join(lines)
    if "<!-- gen:items" in doc:
        doc = re.sub(r"<!-- gen:items.*?<!-- /gen:items -->", lambda _: block, doc, flags=re.S)
    else:
        doc = doc.rstrip() + "\n\n## Generated tables\n\n" + block + "\n"
    open(DOC, "w", encoding="utf-8").write(doc)


weapons()
armors()
items()
spells_map()
write()
print(f"wrote {OUT}: " + ", ".join(f"{t} {len(r)}" for t, r in ROWS.items()) +
      f", messages {len(MESSAGES)}, content map {len(CONTENT_MAP)}")
