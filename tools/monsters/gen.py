#!/usr/bin/env python3
"""FFI -> FFV monster port: generates the rows, names and AI scripts the mod (FfiMonsters.cs) adds to FFV.

    python3 tools/monsters/gen.py [out_dir]      (default: <FFV>/BepInEx/ff1-cache/monsters)

Input: extracted/{ffi,ffv}-master, -text, -ai (dumped from both games, see docs/MONSTERS.md).
Output (out_dir):
    rows/<table>.csv   FFV-format master rows (header line first), added next to FFV's own rows
    messages.tsv       key \t English text (monster and ability names)
    ai/<name>.json     monster AI scripts (FFV mnemonics), registered under the monster_ai group
    report.tsv         every monster: FFI stats -> FFV stats, abilities (for review)
Nothing of FFV is replaced: every row has a new id (see IDS below).

Design (docs/MONSTERS.md has the long form):
  * stats are mapped by rank (quantile mapping): a monster's place among FFI monsters becomes the same
    place among FFV monsters, separately for regular monsters and bosses. The hardest FFI monster ends up
    where the hardest FFV monster is; order inside FFI is kept, so each stays recognisable relative to
    the others. HP / exp / gil interpolate in log space, the rest linearly.
  * FFI's attack count (hits) has no FFV meaning (FFV's attack_count is the damage multiplier), so
    hits x attack ("physical power") is ranked against FFV attack x multiplier and split back.
  * abilities: FFI spells and skills map to the FFV ability with the same effect; when the FFI name
    differs from FFV's, a copy of that FFV ability is added under the FFI name (new id), with the FFI
    status effect where they differ.
  * AI: FFI's single weighted table becomes an ATB rotation (see make_ai).
"""
import collections, csv, io, json, math, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from data import table, by_id, text, ai_scripts, acts  # noqa: E402
import party_model  # noqa: E402

# ---- id ranges for everything added (FFV's own max ids in brackets) ----
IDS = dict(
    monster=1000,          # + FFI monster id            [517]
    monster_asset=1000,    # + FFI monster_asset id       [301]
    ai=1000,               # + FFI monster id             [384]
    party=1000,            # + FFI monster_party id       [660]
    monster_set=1000,      # + FFI monster_set id         [256]
    encount_area=1000,     # + FFI encount_area id        [287]
    grid=5,                # + FFI encount_area_grid id   [3] -> 6, 7 (see encounters())
    grid_number=500,       # + FFI cell numbers (FFV uses 100..412) -> 600..763
    ability=3001,          # sequential                   [1175]
    content=5001,          # sequential                   [1690]
    function_group=3001,   # sequential                   [606]
    attr_group=3001, attr_row=10001,      # group ids / row ids [473 / 470]
    cond_group=3001, cond_row=10001,      #                    [2004 / 2204]
    species_group=101, species_row=1001,  #                    [14 / 23]
    command=1001, command_group_row=1001, control_group=1001,  # Control lists [252 / 545 / 190]
)

GAME = os.path.expanduser("~/.steam/root/steamapps/common/FINAL FANTASY V PR")
clean = lambda s: re.sub(r"<[^>]+>", "", s or "").strip()

# ---- FFI -> FFV codes ----
ATTR = {1: 1, 2: 2, 3: 3, 4: 4, 6: 6, 9: 7}               # fire ice bolt earth poison holy(Dia)
ATTR_TYPE = {1: 1, 2: 2}                                   # FFI weak / resist -> FFV weak / half
COND = {4: 5, 5: 6, 6: 7, 7: 8, 8: 9, 9: 10, 10: 11, 11: 12}   # KO silence sleep paralyze blind poison stone confuse
# FFI status "elements" resisted -> FFV conditions immune
ATTR_COND = {5: [6, 7, 8, 9, 12], 6: [10, 11], 7: [27, 28], 8: [5]}
SPECIES = {5: 6, 7: 5, 4: 2, 3: 2, 2: 1, 6: 1}             # undead dragon beast aquatic mage giant
BOSS_EXTRA_GROUP = 537
GIMMICKS = {"Magic Pot", "Crystelle"}                        # FFV monsters left out of the scaling pools                                      # FFV's usual boss immunity group

# FFI ability -> (FFV base ability, overrides). Same FFI/FFV name -> used directly, else copied under the
# FFI name. 'status' = FFV condition id put on the copy, 'range' = battle range (4 = all enemies).
ATTACK, CONFUSED_ATTACK, FLEE, NOTHING = 381, 721, 415, 608
SHELL = -1          # resolved to FFV's Shell spell by name
ABIL = {
    1: (ATTACK, {}), 95: (FLEE, {}),
    8: (117, {}), 9: (126, {}), 11: (130, {}), 12: (128, {}), 14: (111, {}),
    19: (130, {"status": 9}), 20: (145, {}), 22: (SHELL, {}),
    24: (114, {}), 25: (132, {}), 26: (134, {}), 27: (130, {"status": 8}), 33: (130, {"range": 4}),
    35: (148, {}), 36: (133, {}), 37: (120, {}), 40: (114, {}), 41: (138, {}), 43: (137, {}),
    44: (154, {}), 46: (112, {}), 48: (117, {}), 49: (140, {}), 51: (142, {}), 52: (130, {"status": 8}),
    53: (120, {}), 56: (120, {}), 57: (139, {}), 59: (136, {}), 60: (130, {"status": 9}),
    62: (SHELL, {}), 64: (125, {}), 65: (141, {}), 66: (161, {}), 67: (151, {}), 68: (142, {}), 100: (120, {}),
    # monster skills
    69: (457, {}), 79: (457, {}), 70: (472, {}), 74: (472, {}), 80: (472, {}), 81: (472, {}), 82: (472, {}),
    71: (488, {"ffi_status": True}), 72: (488, {"ffi_status": True}), 76: (488, {"ffi_status": True}),
    78: (488, {"ffi_status": True}), 92: (488, {"ffi_status": True}), 88: (488, {"ffi_status": True}),
    73: (488, {"ffi_status": True, "range": 4}), 83: (488, {"ffi_status": True, "range": 4}),
    84: (488, {"ffi_status": True, "range": 4}), 87: (488, {"ffi_status": True, "range": 4, "hit": 40}),
    90: (488, {"ffi_status": True, "range": 4}),
    75: (467, {}), 77: (541, {}), 85: (435, {}), 86: (473, {}), 89: (455, {"attr": 0}),
    91: (548, {"ffi_status": True}), 93: (294, {}), 94: (471, {"attr": 0}),
}
# ---- Blue Magic (MASTER-PLAN 4.6, docs/MAGIC.md "Blue Magic") ----
# FFV's monsters use the Blue spell's own id (ability type 504), and FFV's end-of-battle check teaches what a Blue
# Mage saw of that type. FFI skills of the same kind teach through a type-504 copy that FFV's link table
# (BlueMagicData.BlueMagicLearningAbilityIds: Blue spell -> teaching ability ids) maps to the spell; FfiBlueMagic
# adds those links from blue.tsv, in FFI mode only.
# FFI skills that teach the Blue spell of their kind: FFI ability id -> FFV Blue spell
BLUE_FFI = {70: 399, 74: 399, 80: 399, 81: 399, 82: 399,      # Blaze -> Flame Thrower
            73: 392, 90: 392,                                 # Flash, Ink -> Flash
            84: 404,                                          # Mind Blast
            91: 410,                                          # Poison Darts -> 1000 Needles
            94: 398, 93: 385,                                 # Chaos: Cyclone -> Aeroga, Tsunami -> Aqua Breath
            89: 412}                                          # Nuke (Warmech) -> Missile
# the FFV Blue spells FFI has no skill for, given to FFI monsters that suit them, in travel order (the job opens
# at the Earth Crystal, after Lich): each monster gains the skill as an extra action (BLUE_WEIGHT of its table)
BLUE_TEACH = {
    "Goblin": 400, "Goblin Guard": 400,          # Goblin Punch      Chaos Shrine, world (revisit)
    "Crawler": 390,                              # Pond's Chorus     Marsh Cave
    "Shadow": 401,                               # Dark Spark        Marsh Cave
    "Gargoyle": 396,                             # Aero              Marsh Cave, Cavern of Earth
    "Werewolf": 394,                             # Moon Flute        Marsh Cave, Cavern of Earth
    "Mummy": 388,                                # Level 2 Old       Cavern of Earth
    "Piscodemon": 391,                           # Lilliputian Lyric Cavern of Earth
    "Hill Gigas": 402,                           # Off-Guard         Cavern of Earth, Mount Gulg
    "Troll": 409,                                # ???               Cavern of Earth
    "Earth Elemental": 387,                      # Level 4 Graviga   Cavern of Earth (Lich's floor)
    "Ogre Mage": 406,                            # Magic Hammer      Mount Gulg
    "Sphinx": 393,                               # Time Slip         Mount Gulg
    "Fire Elemental": 389,                       # Level 3 Flare     Mount Gulg
    "Lava Worm": 408,                            # Self-Destruct     Mount Gulg
    "Specter": 383,                              # Doom              Cavern of Ice
    "Dark Wizard": 386,                          # Level 5 Death     Cavern of Ice
    "Sahagin Prince": 385, "Sea Troll": 385,     # Aqua Breath       Sunken Shrine
    "Water Naga": 411,                           # White Wind        Sunken Shrine (before Kraken)
    "Wyvern": 397,                               # Aera              Mirage Tower
    "Sabertooth": 395,                           # Death Claw        Mirage Tower
    "Guardian": 412, "Soldier": 412,             # Missile           Mirage Tower, Flying Fortress
    "Vampire": 405, "Vampire Lord": 405,         # Vampire           Mirage Tower, Flying Fortress
    "Spirit Naga": 403,                          # Transfusion       Flying Fortress
    "Death Knight": 384,                         # Roulette          Flying Fortress, Chaos Shrine
    "Air Elemental": 398,                        # Aeroga            Flying Fortress, Chaos Shrine
    "Stone Golem": 407,                          # Mighty Guard      Flying Fortress, Chaos Shrine (the strongest)
}
BLUE_WEIGHT = float(os.environ.get("BLUE_TEST_WEIGHT", "0.2"))   # the env var: tests only
CONTROL_ATTACK = 91                                            # FFV's Control command "Attack"
CONTROL_TEMPLATE = 92                                          # FFV's Control command Goblin Punch (its row is copied)
DROP_ABIL = {10}   # Focus: no FFV counterpart (lowers evasion); its weight goes to the rest
# strength order for boss phases (higher = stronger), by FFV base id
TIER = {141: 9, 455: 9, 138: 8, 139: 8, 140: 8, 294: 8, 471: 8, 467: 8, 142: 7, 161: 7, 151: 7,
        132: 6, 133: 6, 134: 6, 457: 6, 472: 6, 473: 6, 435: 6, 488: 5, 154: 5, 137: 5, 120: 5,
        126: 3, 127: 3, 128: 3, 130: 3, 145: 3}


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


def qmap(v, src, dst, log=False):
    return at_q(mid_rank(v, src), dst, log)


# ---- stage scaling (issue #14, 2026-12-14) ----
# Rank mapping (qmap per stat) kept each stat's order but bent FFI's proportions: an Ogre had 50x a Goblin's HP
# (FFI 12.5x) and ~100 damage a hit against a level-3 party. Now a regular monster gets the party level FFI fights
# it at, L (its EXP x STAGE_B = FFI's EXP to the next level at L). Its HP and attack are solved from a reference
# party at L in both games (party_model.py: both games' damage formulas, growth and the gear of that point of the
# game): a fight takes as many rounds and costs as large a share of the party's HP as in FFI. EXP follows FFV's
# level table: FFI's EXP x (FFV's EXP to the next level / FFI's) at L. Gil is FFI's own (shop prices are FFI's
# too: tools/items/gen.py). Check: tools/monsters/balance.py.
STAGE_B = 2.0
# FFI's bosses: the party level of their story battle (FFI walkthrough levels)
BOSS_LEVEL = {106: 2, 114: 10, 129: 12, 120: 16, 122: 22, 124: 27, 126: 32, 121: 40, 123: 41, 125: 42, 127: 43,
              128: 45}


def num(r, k):
    try: return int(r.get(k) or 0)
    except ValueError: return 0


def csv_line(values):
    b = io.StringIO(); csv.writer(b, lineterminator="").writerow(values); return b.getvalue()


class Gen:
    def __init__(self):
        self.ti, self.tv = text("ffi"), text("ffv")
        self.fm, self.vm = table("ffi", "monster"), table("ffv", "monster")
        self.vab = by_id(table("ffv", "ability")); self.fab = by_id(table("ffi", "ability"))
        self.ability_cols = list(table("ffv", "ability")[0].keys())
        self.rows = collections.defaultdict(list)    # table -> list of dict rows
        self.messages = {}
        self.next = dict(IDS)
        self.abil_map = {}                           # FFI ability id -> FFV ability id
        self.blue_links = collections.defaultdict(set)   # Blue spell -> our teaching ability ids (blue.tsv)
        self.blue_copies, self.control_groups, self.control_cmds = {}, {}, {}
        self.base_of = {}                            # added ability id -> the FFV ability it copies
        self.status_fg = {}                          # FFV condition id -> function_group id
        self.vfg = {int(r["id"]): r for r in table("ffv", "function_group")}
        self.ffg = {int(r["id"]): r for r in table("ffi", "function_group")}
        self.vnames = self._ffv_ability_names()
        self.fnames = {}
        for r in table("ffi", "content"):
            if r["type_id"] == "4":
                self.fnames.setdefault(int(r["type_value"]), clean(self.ti.get(r["mes_id_name"], "")))
        self._pools()

    def take(self, key):
        v = self.next[key]; self.next[key] += 1; return v

    def _ffv_ability_names(self):
        out = {}
        for r in table("ffv", "content"):
            if r["type_id"] == "4":
                out.setdefault(int(r["type_value"]), clean(self.tv.get(r["mes_id_name"], "")))
        return out

    # ---------- pools ----------
    def stage_level(self, exp):
        """the party level FFI fights a monster with this EXP at: its EXP x STAGE_B reaches FFI's EXP to the next level"""
        fe = self.exp_tables[0]
        for L in range(1, 98):
            if fe[L + 1] - fe[L] >= STAGE_B * max(exp, 1): return min(L, 50)
        return 50                                                           # Warmech's 32000

    def exp_ratio(self, L):
        fe, ve = self.exp_tables
        return (ve[L + 1] - ve[L]) / max(fe[L + 1] - fe[L], 1)

    def ffv_count(self, L):
        """FFV's median hit multiplier (attack_count) of its regular monsters within 3 levels of L"""
        xs = sorted(num(r, "attack_count") for r in self.vpool[False] if abs(num(r, "lv") - L) <= 3) or [2]
        return max(1, xs[len(xs) // 2])

    def _pools(self):
        vn = {int(r["id"]): clean(self.tv.get(r["mes_id_name"], "")) for r in self.vm}
        seen, v = set(), []
        for r in self.vm:
            name = vn[int(r["id"])]
            if num(r, "hp") <= 1 or name in ("", "???", "None") or name in GIMMICKS: continue
            # regular pool: real random encounters only (they give exp); bosses: no inert parts
            if r["boss"] != "1" and num(r, "exp") <= 0: continue
            if r["boss"] == "1" and num(r, "attack") < 5: continue
            key = (name, r["hp"])
            if key in seen: continue
            seen.add(key); v.append(r)
        self.vpool = {b: [r for r in v if (r["boss"] == "1") == b] for b in (False, True)}
        self.fpool = {b: [r for r in self.fm if (r["boss"] == "1") == b] for b in (False, True)}
        self.exp_tables = tuple({num(r, "lv"): num(r, "total_exp") for r in table(g, "exp_table")
                                 if r["type_id"] == "1" and r["group_id"] == "1"} for g in ("ffi", "ffv"))
        # casters: FFV monsters whose AI uses any magic/skill, FFI monsters with any non-attack action
        vsc = {int(r["id"]): r["script_name"] for r in table("ffv", "monster_ai_script")}
        vai = ai_scripts("ffv")
        def vcaster(r):
            s = vai.get(vsc.get(num(r, "script_id"), ""))
            return s and any(self.vab.get(a, {}).get("type_id") in ("1", "2", "13", "501", "9") for a, _ in acts(s))
        cast = sorted(num(r, "magic") for r in v if vcaster(r) and num(r, "magic") > 0)
        top = cast[int(len(cast) * 0.95)]                          # outliers (Omega 199+) left out
        self.vcast = [x for x in cast if x <= top]
        self.fsc = {int(r["id"]): r["script_name"] for r in table("ffi", "monster_ai_script")}
        self.fai = ai_scripts("ffi")

    def f_acts(self, m):
        s = self.fai.get(self.fsc.get(num(m, "script_id"), ""))
        return acts(s) if s else [(1, 1)]

    # ---------- abilities ----------
    def ffi_status(self, fid):
        g = self.ffg.get(num(self.fab[fid], "battle_function_group_id"))
        if g and g["function1_id"] in ("9", "11"):
            return COND.get(int(g["function1_value1"]))
        return None

    def status_group(self, cond):
        if cond in self.status_fg: return self.status_fg[cond]
        for gid, r in self.vfg.items():
            if r["function1_id"] == "23" and r["function2_id"] == "9" and r["function2_value1"] == str(cond) \
                    and r["function3_id"] == "0":
                self.status_fg[cond] = gid; return gid
        gid = self.take("function_group")
        self.rows["function_group"].append(dict(zip(list(self.vfg[334].keys()),
            [gid, 23, 0, 0, 0, 9, cond, 0, 0, 0, 0, 0, 0])))
        self.status_fg[cond] = gid
        return gid

    def ability(self, fid):
        if fid in self.abil_map: return self.abil_map[fid]
        if fid in DROP_ABIL or fid not in ABIL: self.abil_map[fid] = None; return None
        base, ov = ABIL[fid]
        if base == SHELL: base = self._shell()
        fname = self.fnames.get(fid) or ""
        vname = self.vnames.get(base, "")
        status = self.ffi_status(fid) if ov.get("ffi_status") else ov.get("status")
        plain = fname == vname and status is None and "range" not in ov and "attr" not in ov and "hit" not in ov
        if base in (ATTACK, FLEE) or plain:
            self.abil_map[fid] = base; return base
        # same FFI ability text with the same changes -> reuse the copy (e.g. the several Blazes)
        key = (base, fname, status, ov.get("range"), ov.get("attr"), ov.get("hit"))
        for k, v in self.abil_map.items():
            if getattr(self, "_akey", {}).get(k) == key: self.abil_map[fid] = v; return v
        new = dict(self.vab[base]); nid = self.take("ability")
        new["id"] = str(nid); new["sort_id"] = str(nid)
        # a monster's copy belongs to no spell school (as FFV's own monster copies): otherwise FFV lists it,
        # unowned and blank, in the party's White / Black / Time Magic lists
        new["ability_group_id"] = "0"; new["buy"] = "0"
        if status is not None:
            new["battle_function_group_id"] = str(self.status_group(status))
        if "range" in ov:
            for c in ("renge_id", "menu_renge_id", "battle_renge_id"): new[c] = str(ov["range"])
        if "attr" in ov:
            new["attribute_id"] = str(ov["attr"]); new["attribute_group_id"] = str(ov["attr"])
        if "hit" in ov:
            new["accuracy_rate"] = str(ov["hit"]); new["data_a"] = str(ov["hit"])
        self.rows["ability"].append(new)
        key_msg = f"MSG_FF1_ABL_{nid}"
        self.messages[key_msg] = fname or vname
        self.rows["content"].append(dict(id=self.take("content"), mes_id_name=key_msg, mes_id_battle="None",
                                         mes_id_description="None", icon_id=0, type_id=4, type_value=nid))
        self._akey = getattr(self, "_akey", {}); self._akey[fid] = key
        self.abil_map[fid] = nid
        self.base_of[nid] = base
        return nid

    def teacher_of(self, ffi_skill):
        """an FFI skill that teaches a Blue spell: a copy of its monster ability with FFV's Blue Magic type (504,
        as FFV's own teaching abilities; FFV's end-of-battle check only looks at that type), linked at runtime to
        the Blue spell (blue.tsv -> FfiBlueMagic). The skill keeps FFI's power."""
        v = self.ability(ffi_skill)
        if v is None: return None
        if v in self.blue_copies: return self.blue_copies[v]
        src = next(r for r in self.rows["ability"] + table("ffv", "ability") if str(r["id"]) == str(v))
        new = dict(src); nid = self.take("ability")
        new.update(id=str(nid), sort_id=str(nid), type_id="504")
        self.rows["ability"].append(new)
        con = next((r for r in self.rows["content"] + table("ffv", "content") if str(r["type_id"]) == "4" and str(r["type_value"]) == str(v)), None)
        if con is not None:
            c = dict(con); c.update(id=self.take("content"), type_value=nid); self.rows["content"].append(c)
        nm = self.vnames.get(v) or self.messages.get(f"MSG_FF1_ABL_{v}")
        if nm: self.vnames[nid] = nm
        self.blue_copies[v] = nid; self.blue_links[BLUE_FFI[ffi_skill]].add(nid)
        return nid

    def blue_name_key(self, blue):
        return next(r["mes_id_name"] for r in table("ffv", "content") if r["type_id"] == "4" and r["type_value"] == str(blue))

    def control_group(self, blues):
        """Control (Beastmaster): Attack and the Blue spells the monster teaches, as FFV's own groups (a
        controlled monster's use teaches them, the way FFV teaches Mighty Guard or White Wind)"""
        key = tuple(sorted(blues))
        if key in self.control_groups: return self.control_groups[key]
        gid = self.take("control_group"); self.control_groups[key] = gid
        tmpl = {r["id"]: r for r in table("ffv", "command")}[str(CONTROL_TEMPLATE)]
        for cid in [CONTROL_ATTACK] + [self.control_command(b, tmpl) for b in key]:
            self.rows["command_group"].append(dict(id=self.take("command_group_row"), group_type=gid, command_id=cid))
        return gid

    def control_command(self, blue, tmpl):
        if blue in self.control_cmds: return self.control_cmds[blue]
        cid = self.take("command"); row = dict(tmpl)
        row.update(id=str(cid), ability_id=str(blue), mes_id_name=self.blue_name_key(blue), mes_id_name2=self.blue_name_key(blue))
        self.rows["command"].append(row); self.control_cmds[blue] = cid
        return cid

    def _shell(self):
        for i, n in self.vnames.items():
            if n == "Shell" and self.vab.get(i, {}).get("type_id") == "1": return i
        return 112

    # ---------- groups ----------
    def attr_group(self, pairs):
        if not pairs: return 0
        key = tuple(sorted(pairs))
        cache = self.__dict__.setdefault("_ag", {})
        if key in cache: return cache[key]
        gid = self.take("attr_group"); cache[key] = gid
        for a, t in key:
            self.rows["attribute_group"].append(dict(id=self.take("attr_row"), group_id=gid, attribute_id=a,
                                                     type_id=t, mes_id_name="None"))
        return gid

    def cond_group(self, conds):
        if not conds: return 0
        key = tuple(sorted(set(conds)))
        cache = self.__dict__.setdefault("_cg", {})
        if key in cache: return cache[key]
        gid = self.take("cond_group"); cache[key] = gid
        for c in key:
            self.rows["condition_group"].append(dict(id=self.take("cond_row"), group_id=gid, condition_id=c,
                                                     type_id=1, invocation_rate=0))
        return gid

    def species_group(self, species):
        if not species: return 0
        key = tuple(sorted(set(species)))
        vg = collections.defaultdict(set)
        for r in table("ffv", "species_group"): vg[int(r["group_id"])].add(int(r["species_id"]))
        for g, s in vg.items():
            if tuple(sorted(s)) == key: return g
        cache = self.__dict__.setdefault("_sg", {})
        if key in cache: return cache[key]
        gid = self.take("species_group"); cache[key] = gid
        for s in key:
            self.rows["species_group"].append(dict(id=self.take("species_row"), group_id=gid, species_id=s))
        return gid

    # ---------- monsters ----------
    def monster(self, m):
        fid = num(m, "id"); boss = m["boss"] == "1"
        fp, vp = self.fpool[boss], self.vpool[boss]
        col = lambda pool, k: [num(r, k) for r in pool]
        q = lambda k, vk=None, log=False: qmap(num(m, k), col(fp, k), col(vp, vk or k), log)
        dq = mid_rank(num(m, "hp"), col(fp, "hp"))                  # difficulty = HP rank (MP only)
        mp = at_q(dq, col(vp, "mp"), log=True)
        # stage scaling (see STAGE_B): the party level L, HP and power from FFI's own numbers
        lv = BOSS_LEVEL.get(fid) if boss else self.stage_level(num(m, "exp"))
        lv = lv or self.stage_level(num(m, "exp"))
        defense = round(q("defense"))
        hp = party_model.solve_hp(lv, num(m, "hp"), num(m, "defense"), defense)
        mult = self.ffv_count(lv)                                       # FFV's hit multiplier at this level
        atk = party_model.solve_attack(lv, num(m, "attack"), num(m, "attack_count"), mult)
        exp_ = num(m, "exp") * self.exp_ratio(lv)
        gil_ = num(m, "gill")
        acts_ = self.f_acts(m)
        name = clean(self.ti.get(m["mes_id_name"], m["mes_id_name"]))
        caster = any(a not in (1, 95) for a, _ in acts_) or name in BLUE_TEACH
        fcast = [num(r, "intelligence") for r in self.fm if any(a not in (1, 95) for a, _ in self.f_acts(r))]
        magic = qmap(num(m, "intelligence"), fcast, self.vcast) if caster else 0
        if caster: mp = max(mp, 200)
        # resistances
        ffi_ag = collections.defaultdict(list)
        for r in table("ffi", "attribute_group"): ffi_ag[int(r["group_id"])].append((int(r["attribute_id"]), int(r["type_id"])))
        ffi_cg = collections.defaultdict(list)
        for r in table("ffi", "condition_group"): ffi_cg[int(r["group_id"])].append(int(r["condition_id"]))
        pairs, conds = [], []
        for a, t in ffi_ag.get(num(m, "resistance_attribute"), []):
            if a in ATTR and t in ATTR_TYPE: pairs.append((ATTR[a], ATTR_TYPE[t]))
            if a in ATTR_COND and t == 2: conds += ATTR_COND[a]
        conds += [COND[c] for c in ffi_cg.get(num(m, "resistance_condition"), []) if c in COND]
        if boss:
            conds += [int(r["condition_id"]) for r in table("ffv", "condition_group") if r["group_id"] == str(BOSS_EXTRA_GROUP)]
        fsg = collections.defaultdict(list)
        for r in table("ffi", "species_group"): fsg[int(r["group_id"])].append(int(r["species_id"]))
        species = [SPECIES[s] for s in fsg.get(num(m, "species"), []) if s in SPECIES]
        initial = 601 if num(m, "initial_condition") == 29 else 0     # FFI regen -> FFV regen group
        key = f"MSG_MON_NAME_FF1_{fid}"
        self.messages[key] = name
        drop, steal = self.drops(m)
        row = {c: "0" for c in self.vm[0].keys()}
        row.update(id=fid + IDS["monster"], mes_id_name=key,
                   cursor_x_position=m["cursor_x_position"], cursor_y_position=m["cursor_y_position"],
                   in_type_id=m["in_type_id"], disappear_type_id=m["disappear_type_id"],
                   species=self.species_group(species), resistance_attribute=self.attr_group(pairs),
                   resistance_condition=self.cond_group(conds), initial_condition=initial,
                   lv=max(1, round(lv)), hp=max(1, round(hp)), mp=round(mp),
                   exp=max(1, round(exp_)) if num(m, "exp") > 0 else 0, gill=gil_,
                   attack_count=mult, agility=round(q("agility")), magic=round(magic), attack=max(1, round(atk)),
                   defense=defense, ability_defense=round(q("magic_evasion_rate", "ability_defense")),
                   accuracy_rate=75, evasion_rate=round(q("evasion_rate")),
                   magic_evasion_rate=round(q("magic_evasion_rate")), boss=m["boss"],
                   drop_rate=100 if drop else 0, drop_content_id1=drop or 0, drop_content_id1_value=1 if drop else 0,
                   steal_content_id1=steal[0], steal_content_id2=steal[1],
                   script_id=fid + IDS["ai"], monster_asset_id=num(m, "monster_asset_id") + IDS["monster_asset"],
                   battle_effect_asset_id=0, command_group_type=12, release_ability_random_group_id=139,
                   # FFI's touch status (Ghoul paralysis, Cobra poison ...): the same column in FFV, FFV's condition id
                   attack_plus=COND.get(num(m, "attack_plus"), 0))
        self.rows["monster"].append(row)
        ai_name = f"sc_ai_ff1_{fid:03d}_{re.sub(r'[^A-Za-z0-9]', '', name)}"
        self.rows["monster_ai_script"].append(dict(id=fid + IDS["ai"], script_name=ai_name))
        mnem, summary, blues = self.make_ai(m, row, acts_, boss, name)
        if blues: row["command_group_type"] = self.control_group(blues)
        self.ai[ai_name] = {"Name": f"BattleAI-monster-FF1-{name}", "Title": {"main": f"FF1 {name} (ATB)"},
                            "EntryPoint": 0, "Count": 1, "Mnemonics": mnem}
        self.report.append((fid, name, boss, m, row, summary))

    def drops(self, m):
        fc = by_id(table("ffi", "content")); vc = table("ffv", "content")
        vby = {}
        for r in vc:
            if r["type_id"] == "1": vby.setdefault(clean(self.tv.get(r["mes_id_name"], "")), int(r["id"]))
        potion = vby.get("Potion", 0)
        drop = 0
        for i in range(1, 9):
            c = num(m, f"drop_content_id{i}")
            if c and c in fc:
                n = clean(self.ti.get(fc[c]["mes_id_name"], ""))
                if n in vby: drop = vby[n]; break
        return drop, (potion, drop)

    # ---------- AI ----------
    def make_ai(self, m, row, acts_, boss, name):
        """ATB rotation built from FFI's weighted action table.
        regular: turns 1-2 use FFI's weights; turn 3 halves the attack weight (a 'skill turn'), so a
                 monster with skills shows them about every third action, as often as FFI's odds allow.
        bosses : the same rotation, plus a second phase at <= 50% HP that drops plain attacks to a third
                 and opens with its strongest ability; Chaos (the last boss) gets a third phase at 25%.
        all    : confused -> attacks an ally (FFV's confused-attack ability), like FFV's own scripts."""
        weights = collections.OrderedDict()
        blues = set()
        for a, w in acts_:
            v = self.teacher_of(ffi_skill=a) if a in BLUE_FFI else self.ability(a)
            if v is None: continue
            if a in BLUE_FFI: blues.add(BLUE_FFI[a])
            weights[v] = weights.get(v, 0) + (w if w > 0 else 1)
        if not weights: weights[ATTACK] = 1
        if name in BLUE_TEACH:           # the Blue spell this monster teaches, as one more action
            t = BLUE_TEACH[name]; blues.add(t)   # as FFV's own scripts: the Blue spell's own id
            weights[t] = weights.get(t, 0) + max(1, round(sum(weights.values()) * BLUE_WEIGHT / (1 - BLUE_WEIGHT)))
        def norm(d):
            tot = sum(d.values()); out = collections.OrderedDict()
            for k, v in d.items():
                if v > 0: out[k] = max(1, round(100 * v / tot))
            return out
        base = norm(weights)
        skill_turn = norm({k: (v * 0.5 if k == ATTACK else v) for k, v in base.items()})
        turns = [base, base, skill_turn] if len(base) > 1 else [base]
        phases = []
        if boss:
            strongest = max((k for k in base if k not in (ATTACK, FLEE)), key=lambda k: self.tier(k), default=None)
            p2 = norm({k: (v / 3 if k == ATTACK else v) for k, v in base.items() if k != FLEE})
            p2turns = ([collections.OrderedDict([(strongest, 100)])] if strongest else []) + [p2, p2]
            phases.append((0.5, p2turns))
            if num(m, "id") == 128:   # Chaos
                p3 = norm({k: (v / 4 if k == ATTACK else v * (2 if self.tier(k) >= 8 else 1)) for k, v in base.items()})
                phases.append((0.25, [collections.OrderedDict([(strongest, 100)]), p3, p3]))
        hp = int(row["hp"])
        prog = []          # (label name or None, mnemonic, operands, comment)
        def emit(mn, ops=None, comment=None, label=None): prog.append([label, mn, ops or {}, comment])
        emit("Nop", comment="jump target", label="top")
        emit("SyncAI", {"iValues": ["@end"]}, "wait until the monster can act")
        emit("IsMyCondition", {"iValues": [12, "@confused"]}, "confused -> attack allies")
        for i, (frac, _) in reversed(list(enumerate(phases))):
            emit("IsParameterValue", {"iValues": [0, 33, 2, max(1, int(hp * frac)), f"@phase{i}"]}, f"HP <= {int(frac*100)}%")
        def table_(ts, comment):
            emit("StartTable", {"iValues": [0]}, comment)
            for j, t in enumerate(ts):
                emit("Act", {"iValues": list(t.keys()), "rValues": list(t.values())}, f"turn {j+1}")
            emit("EndTable")
            emit("JumpBattleAI", {"iValues": [0]})
        table_(turns, "normal")
        for i, (frac, ts) in enumerate(phases):
            emit("Nop", comment=f"phase {i+2}", label=f"phase{i}")
            if i + 1 < len(phases):
                emit("IsParameterValue", {"iValues": [0, 33, 2, max(1, int(hp * phases[i+1][0])), f"@phase{i+1}"]})
            table_(ts, f"phase {i+2}")
        emit("Nop", comment="confused", label="confused")
        emit("StartTable", {"iValues": [1]})
        emit("Act", {"iValues": [CONFUSED_ATTACK]})
        emit("EndTable")
        emit("JumpBattleAI", {"iValues": [0]})
        emit("Nop", comment="battle end", label="end")
        emit("Exit")
        where = {p[0]: i for i, p in enumerate(prog) if p[0]}
        out = []
        for i, (lab, mn, ops, comment) in enumerate(prog):
            e = {"label": f"{i:04d}", "mnemonic": mn}
            if ops:
                e["operands"] = {k: [where[x[1:]] if isinstance(x, str) and x.startswith("@") else x for x in v]
                                 for k, v in ops.items()}
            if comment: e["comment"] = comment
            out.append(e)
        nm = lambda k: self.vnames.get(k) or self.messages.get(f"MSG_FF1_ABL_{k}", str(k))
        summary = " / ".join(",".join(f"{nm(k)}:{v}" for k, v in t.items()) for t in turns)
        for frac, ts in phases:
            summary += f" || <={int(frac*100)}%: " + " / ".join(",".join(f"{nm(k)}:{v}" for k, v in t.items()) for t in ts)
        return out, summary, blues

    def tier(self, k):
        return TIER.get(self.base_of.get(k, k), 4)

    # ---------- parties ----------
    def parties(self):
        vp = table("ffv", "monster_party")
        cols = list(vp[0].keys())
        pat = lambda r: tuple(r[f"battle_pattern{i}"] for i in range(1, 7))
        nes = sorted({r["not_escape"] for r in vp})       # same codes in both games (FFI uses 0 and 2)
        common = {ne: collections.Counter(pat(r) for r in vp if r["not_escape"] == ne).most_common(1)[0][0] for ne in nes}
        fexp = {num(m, "id"): num(m, "exp") for m in self.fm}
        fparty = table("ffi", "monster_party")
        totals = [sum(fexp.get(num(r, f"monster{i}"), 0) for i in range(1, 10)) for r in fparty]
        vap = [num(r, "get_ap") for r in vp]
        for r, tot in zip(fparty, totals):
            ne = r["not_escape"] if r["not_escape"] in common else "0"
            out = {c: "0" for c in cols}
            # FFI's background for the party's terrain, as row 1000 + FFI id (FfiBattleBg adds those rows; it puts
            # FFV's background 1 back when the game is not FFI or the bundles are missing)
            out.update(id=num(r, "id") + IDS["party"], battle_background_asset_id=1000 + num(r, "battle_background_asset_id"),
                       # FFI's own track as 1000 + FFI's bgm id (FfiMusic adds those tracks; without FFI battle music
                       # it puts FFV's battle / boss theme back)
                       battle_bgm_asset_id=1000 + num(r, "battle_bgm_asset_id"), appearance_production=r["appearance_production"],
                       script_name=0, not_escape=ne, get_ap=round(qmap(tot, totals, vap)))
            for i, v in enumerate(common[ne], 1): out[f"battle_pattern{i}"] = v
            for i in range(1, 10):
                mid = num(r, f"monster{i}")
                out[f"monster{i}"] = mid + IDS["monster"] if mid else 0
                for k in ("x_position", "y_position", "group"):
                    out[f"monster{i}_{k}"] = r[f"monster{i}_{k}"]
            self.rows["monster_party"].append(out)

    def encounters(self):
        """FFI's world encounter data under new ids: grid -> cells (encount_area, per terrain 'foot' a
        monster_set) -> monster_set (parties + rates) -> monster_party. Map 1001 (WorldMap.cs) points at
        grid 11 when [Monsters] Ffi = On."""
        # FFV reads a cell number as grid * 100 + cell (100.. grid 1, 200.. grid 2): FFI's grid 1 (100..) becomes
        # grid 11 (1100..), so ids and numbers stay consistent
        off = IDS["grid_number"]
        for r in table("ffi", "encount_area_grid"):
            self.rows["encount_area_grid"].append(dict(r, id=num(r, "id") + IDS["grid"], base_number=num(r, "base_number") + off))
        for r in table("ffi", "encount_area"):
            out = dict(r, id=num(r, "id") + IDS["encount_area"], encount_area_grid_number=num(r, "encount_area_grid_number") + off)
            for i in range(1, 33):
                k = f"foot{i:02d}_monster_set"; v = num(r, k)
                out[k] = v + IDS["monster_set"] if v else 0
            self.rows["encount_area"].append(out)
        for r in table("ffi", "monster_set"):
            out = dict(r, id=num(r, "id") + IDS["monster_set"])
            for i in range(1, 17):
                v = num(r, f"monster_set{i}")
                out[f"monster_set{i}"] = v + IDS["party"] if v else 0
            self.rows["monster_set"].append(out)

    def assets(self):
        for r in table("ffi", "monster_asset"):
            self.rows["monster_asset"].append(dict(r, id=num(r, "id") + IDS["monster_asset"]))

    # ---------- output ----------
    def run(self, out):
        self.ai, self.report = {}, []
        for m in self.fm: self.monster(m)
        self.parties(); self.assets(); self.encounters()
        os.makedirs(os.path.join(out, "rows"), exist_ok=True)
        os.makedirs(os.path.join(out, "ai"), exist_ok=True)
        headers = {t: list(table("ffv", t)[0].keys()) for t in self.rows}
        for t, rows in self.rows.items():
            with open(os.path.join(out, "rows", t + ".csv"), "w", encoding="utf-8", newline="") as f:
                f.write(",".join(headers[t]) + "\n")
                for r in rows: f.write(csv_line([r.get(c, 0) for c in headers[t]]) + "\n")
        with open(os.path.join(out, "blue.tsv"), "w", encoding="utf-8") as f:
            for b, ids in sorted(self.blue_links.items()):
                for i in sorted(ids): f.write(f"{b}\t{i}\n")
        with open(os.path.join(out, "messages.tsv"), "w", encoding="utf-8") as f:
            for k, v in self.messages.items(): f.write(f"{k}\t{v}\n")
        for n, d in self.ai.items():
            with open(os.path.join(out, "ai", n + ".json"), "w", encoding="utf-8") as f:
                json.dump(d, f, ensure_ascii=False, separators=(",", ":"))
        cols = ["hp", "lv", "mp", "attack", "attack_count", "defense", "ability_defense", "agility", "magic",
                "evasion_rate", "exp", "gill"]
        fcols = ["hp", "lv", "mp", "attack", "attack_count", "defense", "magic_evasion_rate", "agility",
                 "intelligence", "evasion_rate", "exp", "gill"]
        with open(os.path.join(out, "report.tsv"), "w", encoding="utf-8") as f:
            f.write("ffi_id\tname\tboss\t" + "\t".join(f"{a}(ffi)->{b}" for a, b in zip(fcols, cols)) + "\tactions\n")
            for fid, name, boss, m, row, summary in self.report:
                f.write(f"{fid}\t{name}\t{int(boss)}\t" + "\t".join(f"{m.get(a, '')}->{row[b]}" for a, b in zip(fcols, cols)) + f"\t{summary}\n")
        print(f"wrote {out}: " + ", ".join(f"{t} {len(r)}" for t, r in self.rows.items()) +
              f", ai {len(self.ai)}, messages {len(self.messages)}")


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(GAME, "BepInEx", "ff1-cache", "monsters")
    Gen().run(out)
