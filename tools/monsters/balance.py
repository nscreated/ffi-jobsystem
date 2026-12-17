"""Balance by calculation: every monster as the mod has it (scale.py) against the party that meets it, next to FFI.

    python3 tools/monsters/balance.py

Columns: FFI stage / the mod's party level there; the stats (the sheet's value in brackets where scale.py changed
it); hurt: share of a member's HP one attack takes (FFI's in brackets); rounds the party's weapons need (FFI's).
At the end: the battles and the ABP per character up to some FFI levels.
"""
import statistics
import party_model as pm
from data import monster_names, table
from scale import Scale, BOSS_ABP, abp, num

S, names = Scale(), monster_names("ffi")


def monsters():
    print(f"{'name':16}{'stage':>6}  lv  stats")
    for i in sorted(S.sheet, key=lambda i: S.stage[i]):
        o, s, m, L = S.monster(i), S.sheet[i], S.fm[i], S.stage[i]
        v = lambda c: f"{o[c]}" + (f"({s[c]})" if o[c] != s[c] else "")
        print(f"{names[i]:16}{L:3}/{S.level[L]:<3} {o['level']:2}  hp {v('hp')} atk {v('attack')} x {v('attack_count')} def {v('defense')}"
              f" mdef {v('magic_defense')} eva {v('evasion')} meva {v('magic_evasion')} agi {v('agility')} mag {v('magic')}"
              f" | hurt {100 * S.hurt(L, o['attack'], o['attack_count']):.0f}% ({100 * pm.ffi_hurt(L, num(m, 'attack'), num(m, 'attack_count')):.0f}%)"
              f" rounds {S.rounds(L, o['hp'], o['defense'], o['evasion']):.1f} ({num(m, 'hp') / pm.ffi_out(L, num(m, 'defense')):.1f})")


def pacing():
    parties = []
    for p in table("ffi", "monster_party"):
        ids = [num(p, f"monster{i}") for i in range(1, 10) if num(p, f"monster{i}")]
        if ids and not set(ids) & set(BOSS_ABP):
            parties.append((max(S.stage[i] for i in ids), sum(num(S.fm[i], "exp") for i in ids) / 4, abp(ids)))
    fights = total = 0
    for L in range(1, 46):
        near = next(q for w in range(1, 40) if len(q := [p for p in parties if abs(p[0] - L) <= w]) >= 8)
        n = (S.fe[L + 1] - S.fe[L]) / statistics.median(p[1] for p in near)
        fights += n; total += n * statistics.mean(p[2] for p in near)
        if L % 5 == 0: print(f"FFI level {L}: the mod's level {S.level[L]}, about {fights:.0f} battles, {total:.0f} ABP")


monsters(); print(); pacing()
