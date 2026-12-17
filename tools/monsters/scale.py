"""The user's balance sheet (stats.py) fitted to FFV's rules: the stats gen.py gives each FFI monster.

The sheet (research/monster_scaling.xlsx, "combined") ranks both games' monsters by danger, the average of all
stats, and multiplies each FFI monster's stats by one number (about 3) so its danger equals its FFV neighbours'.
That is right for amounts. It breaks where a stat is not an amount, so here:

  1. Evasion, magic evasion, agility, attack_count and magic go back to their value before the multiplier.
     The first two are percentages (42 monsters had 95+ evasion: weapons never hit); agility is a speed;
     attack_count and magic are FFV's damage multipliers, so scaling them too applied the number twice.
  2. Attack, defense and magic defense are limited by the party that meets the monster (party_model.py).
     The sheet's danger follows FFV's game, but FFI meets many monsters much earlier: Garland (as dangerous as
     FFV's level 20 monsters) is fought at level 3.
  3. The danger taken away in 1 and 2 goes into a regular monster's HP, up to twice the sheet's: FFV's monsters
     of the same danger have more HP and lower other stats. Bosses keep the sheet's HP, already a FFV boss's. Level, MP, EXP and gil are the sheet's.

ABP is not in the sheet: abp() follows FFV's own (see there).
"""
import math, statistics
from data import table, by_id
import party_model as pm
from stats import STATS, COLS

# The party level FFI meets a monster at: FFI's EXP to the next level there = the monster's EXP x STAGE_B
STAGE_B = 2.0
# Story bosses and the Death Eye (1 EXP, the last dungeon's): the level of the battle in FFI's walkthroughs
STAGE = {106: 2, 114: 10, 129: 12, 120: 16, 122: 22, 124: 27, 126: 32, 121: 40, 123: 41, 125: 42, 127: 43, 128: 45,
         52: 40}
# The share of a member's HP one monster's attack may take (party average): kept up to the first number, then
# flattened towards the second, so stronger monsters still hit harder
HURT = {False: (0.22, 0.45), True: (0.30, 0.50)}         # regular, boss
EVASION, MAGIC_EVASION = (20, 40), (30, 60)              # the same for the percentages (FFV's usual maxima)
BLOCK = 0.4                                              # defense may take this share of a fighter's weapon attack
SPELL = 0.75                                             # a damage spell's share of a member's HP (party average)
# from stage: magic defense limit, half the power of the best attack spell sold by then (Fire 15, Fira 50, Bio
# 105 / Scourge 95, Firaga 185)
MAGIC_BLOCK = [(1, 7), (10, 25), (14, 47), (20, 92)]


def num(r, k): return int(r.get(k) or 0)


def soft(x, lim):
    """x up to lim[0], then flattened: rises ever more slowly and never passes lim[1]"""
    a, b = lim
    return x if x <= a else a + (b - a) * (1 - math.exp(-(x - a) / (b - a)))


class Scale:
    def __init__(self):
        self.fm = by_id(table("ffi", "monster"))
        self.fe, self.ve = ({num(r, "lv"): num(r, "total_exp") for r in table(g, "exp_table")
                             if r["type_id"] == "1" and r["group_id"] == "1"} for g in ("ffi", "ffv"))
        if set(self.fm) != set(STATS): raise SystemExit(f"stats.py and FFI's monsters differ: {set(self.fm) ^ set(STATS)}")
        self.sheet = {i: dict(zip(COLS, v)) for i, v in STATS.items()}
        self.stage = {i: STAGE.get(i) or self._stage(num(m, "exp")) for i, m in self.fm.items()}
        self.level = self._levels()

    def _stage(self, exp):
        return next((L for L in range(1, 50) if self.fe[L + 1] - self.fe[L] >= STAGE_B * max(exp, 1)), 50)

    def _levels(self):
        """FFI level -> the level of the mod's party after the same battles, with the sheet's EXP"""
        def ratio(L):
            for w in (1, 2, 3, 5, 9, 20):
                x = [self.sheet[i]["exp"] / num(m, "exp") for i, m in self.fm.items()
                     if i not in STAGE and abs(self.stage[i] - L) <= w]
                if len(x) >= 3: return statistics.median(x)
        out, tot = {1: 1}, self.ve[1]
        for L in range(1, 50):
            tot += (self.fe[L + 1] - self.fe[L]) * ratio(L)
            out[L + 1] = max(l for l, e in self.ve.items() if e <= tot)
        return out

    # ---------- the party at an FFI stage: the gear of that point, the level the sheet's EXP gives ----------
    def party(self, stage):
        _, fw, mw, fa, ma = pm.gear(stage); L = self.level[stage]; out = []
        for job, w, a in ((pm.KNIGHT, fw[1], fa[1]),) * 2 + ((pm.V_BLACK_MAGE, mw[1], ma[1]),) * 2:
            hp, st = pm.ffv_char(job, L)
            out.append((hp, w, 2 + L * st // 128, a))
        return out

    def hurt(self, stage, attack, count):
        """share of a member's HP one attack takes, averaged over the party"""
        return sum(pm.ffv_hit(attack, a) * count / hp for hp, _w, _m, a in self.party(stage)) / 4

    def rounds(self, stage, hp, defense, evasion=0):
        """rounds the party's weapons need"""
        return hp / sum(pm.ffv_hit(w, defense) * m for _, w, m, _a in self.party(stage)) / (1 - evasion / 100)

    def monster(self, fid, powers=()):
        """the stats of FFI monster fid; powers: the FFV power of each damage spell it casts"""
        m, s, stage = self.fm[fid], self.sheet[fid], self.stage[fid]
        boss = m["boss"] == "1"; k = max(1.0, s["scaler"])
        out = {c: s[c] for c in COLS if c != "scaler"}
        out["attack_count"] = max(1, num(m, "attack_count"))
        for c in ("agility", "magic"): out[c] = round(s[c] / k)
        out["evasion"] = round(soft(s["evasion"] / k, EVASION))
        out["magic_evasion"] = round(soft(s["magic_evasion"] / k, MAGIC_EVASION))
        want = soft(self.hurt(stage, s["attack"], out["attack_count"]), HURT[boss])
        while out["attack"] > 1 and self.hurt(stage, out["attack"], out["attack_count"]) > want + 1e-9: out["attack"] -= 1
        # FFI's armor that its own weapons barely scratch (Green Slime, Black Flan, Iron Golem: meant for magic) stays
        (_hp, A, _h, _a), _ = pm.party(stage)[0]
        armor = BLOCK if boss else max(BLOCK, num(m, "defense") / (1.5 * A))
        out["defense"] = min(s["defense"], 255, round(pm.gear(stage)[1][1] * armor))
        out["magic_defense"] = min(s["magic_defense"], [v for L, v in MAGIC_BLOCK if stage >= L][-1])
        # FFV's spell damage is about power x (4 + level x magic / 256): magic is lowered, at most to 0, for the strongest
        hp = sum(q[0] for q in self.party(stage)) / 4
        while out["magic"] > 0 and max(powers, default=0) * (4 + s["level"] * out["magic"] // 256) > SPELL * hp: out["magic"] -= 1
        moved = sum(s[c] - out[c] for c in ("attack", "attack_count", "defense", "magic_defense", "evasion",
                                            "magic_evasion", "agility", "magic"))
        if not boss: out["hp"] = min(s["hp"] + max(0, moved), 2 * s["hp"])
        return out


# ---- ABP (a party's, get_ap) ----
# In FFV it follows the highest monster level in the battle (rank correlation 0.77) and not the number of monsters
# (0.10). The sheet's levels are on FFV's scale, so FFV's averages by level apply as they are: (level, ABP).
ABP = [(14, 1.0), (25, 1.6), (32, 2.2), (40, 4.0), (50, 5.0)]
# Story bosses (FFV's give 5 early, about 10 in the middle, 20 late, 0 for the last one) and Warmech
BOSS_ABP = {106: 5, 114: 8, 129: 8, 120: 10, 122: 10, 124: 12, 126: 15, 121: 20, 123: 20, 125: 20, 127: 20, 128: 0, 119: 20}


def abp(members):
    """ABP of a battle against these FFI monster ids"""
    special = [BOSS_ABP[m] for m in members if m in BOSS_ABP]
    if special or not members: return max(special, default=0)
    L = max(STATS[m][0] for m in members)
    if L <= ABP[0][0]: return round(ABP[0][1])
    for (a, x), (b, y) in zip(ABP, ABP[1:]):
        if L <= b: return round(x + (y - x) * (L - a) / (b - a))
    return round(ABP[-1][1])
