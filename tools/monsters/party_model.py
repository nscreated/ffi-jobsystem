"""A reference party at each level, in FFI and in the mod, and both games' physical damage formulas (issue #14).

scale.py limits the user's balance sheet with it (what a monster's attack may take from the party that meets it);
balance.py prints the comparison with FFI. Expected values only: hit and evasion rolls are left out, both games roll them.

  FFI  hit = max(1, rand(A, 2A) - D) (its expectation: e_hit); player A = weapon + str/2, hits = 1 + accuracy/32;
       HP: base + per level vit/4 + 1, + 22.5 on a "strong" level (growth_curve hp_value1); a stat gains 1 on its
       flagged levels, else 1 in 4
  FFV  hit = max(1, A + rand(0, A/8) - D) x M; player M = 2 + lv x str / 128, monster
       M = attack_count; HP = base_hp(lv) x (vit + 32) / 32; stats are the job's (no growth with level)

The party: FFI Fighter x2 + Black Mage x2; the mod's Knight x2 + Black Mage x2. Gear: the best a party has by that
level in FFI (shops and chests on the way), FFI's value and the mod's (docs/ITEMS.md).
"""
import functools
from data import table, by_id


def _n(r, k): return int(r.get(k) or 0)


@functools.lru_cache(None)
def _tabs():
    """(FFI growth rows, FFV HP by level, FFI job stats, FFV jobs): read on first use, after data.set_root"""
    return (table("ffi", "growth_curve"), {_n(r, "lv"): r for r in table("ffv", "growth_curve") if r["group_id"] == "1"},
            {_n(r, "job_id"): r for r in table("ffi", "character_status")}, by_id(table("ffv", "job")))


FIGHTER, BLACK_MAGE = 1, 6                     # FFI jobs
KNIGHT, V_BLACK_MAGE = 7, 6                    # FFV jobs (str 47 vit 44; str 15 vit 22)

# from level: fighter weapon (FFI, mod), mage weapon, fighter armor total (body + shield + head + hands), mage armor
GEAR = [
    (1, (9, 23), (6, 9), (8, 3), (2, 1)),            # Corneria: Rapier, Staff; Leather set; Clothes + Cap
    (5, (13, 37), (6, 9), (21, 8), (5, 3)),          # Pravoka: Saber; Chain Mail, Iron Shield; Copper Armlet
    (10, (23, 66), (12, 32), (38, 26), (17, 4)),     # Elfheim: Mythril gear; Power Staff, Silver Armlet
    (20, (23, 66), (12, 32), (54, 34), (17, 4)),     # Ice Armor
    (27, (26, 84), (12, 32), (58, 38), (26, 10)),    # Gaia: Flame Sword, Flame Mail and Shield; robes
    (33, (29, 98), (12, 32), (74, 56), (26, 10)),    # Ice Brand, Diamond set
    (40, (45, 118), (12, 32), (74, 56), (26, 10)),   # Excalibur
]


def gear(L):
    g = GEAR[0]
    for row in GEAR:
        if L >= row[0]: g = row
    return g


def ffi_char(job, L):
    """(hp, strength, accuracy) of an FFI character at L"""
    fgrow, _, fstat, _ = _tabs()
    s = fstat[job]; hp, st, vit, acc = _n(s, "hp"), _n(s, "strength"), _n(s, "vitality"), _n(s, "accuracy_rate")
    for g in fgrow:
        if _n(g, "group_id") != job or _n(g, "lv") > L: continue
        st += 1 if _n(g, "strength") else 0.25
        vit += 1 if _n(g, "vitality") else 0.25
        acc += _n(g, "accuracy_rate")
        hp += vit / 4 + 1 + (22.5 if _n(g, "hp_value1") else 0)
    return hp, st, acc


def ffv_char(job, L):
    """(hp, strength) of an FFV character at L (+2 for the characters' own bonus)"""
    _, vgrow, _, vjob = _tabs()
    j = vjob[job]
    return _n(vgrow[min(L, 99)], "hp_value1") * (_n(j, "vitality") + 2 + 32) / 32, _n(j, "strength") + 2


def party(L):
    """[(ffi (hp, A, hits, armor), mod (hp, W, M, armor))] for the four members"""
    _, fw, mw, fa, ma = gear(L)
    out = []
    for fj, vj, w, a in ((FIGHTER, KNIGHT, fw, fa), (FIGHTER, KNIGHT, fw, fa),
                         (BLACK_MAGE, V_BLACK_MAGE, mw, ma), (BLACK_MAGE, V_BLACK_MAGE, mw, ma)):
        fhp, fst, facc = ffi_char(fj, L)
        vhp, vst = ffv_char(vj, L)
        out.append(((fhp, w[0] + fst / 2, 1 + int(facc) // 32, a[0]), (vhp, w[1], 2 + L * vst // 128, a[1])))
    return out


def e_hit(lo, hi, d):
    """expected max(1, x - d) for x uniform in [lo, hi]"""
    if hi <= lo: return max(1.0, lo - d)
    a, b = lo - d, hi - d                                      # x - d uniform in [a, b]
    if a >= 1: return (a + b) / 2
    if b <= 1: return 1.0
    p1 = (1 - a) / (b - a)                                     # share at or below 1 -> 1
    return p1 * 1 + (1 - p1) * (1 + b) / 2


def ffi_hit(A, d): return e_hit(A, 2 * A, d)                # FFI: rand(A, 2A) - D
def ffv_hit(A, d): return e_hit(A, 1.125 * A, d)            # FFV: A + rand(0, A/8) - D


def ffi_out(L, defense):
    """FFI party's weapon damage per round against this defense"""
    return sum(ffi_hit(A, defense) * hits for (_, A, hits, _a), _v in party(L))


def ffi_hurt(L, attack, hits):
    """share of a member's HP one monster's attacks take, averaged over the party"""
    return sum(ffi_hit(attack, a) * max(1, hits) / hp for (hp, _A, _h, a), _v in party(L)) / 4
