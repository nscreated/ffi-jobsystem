"""The ABP of FFI's battles in the mod."""
from stats import STATS

# ---- ABP (a party's, get_ap) ----
# In FFV it follows the highest monster level in the battle (rank correlation 0.77) and not the number of monsters
# (0.10). The balance sheet's levels are FFV's, so FFV's averages by level apply as they are: (level, ABP).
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
