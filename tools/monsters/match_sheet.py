#!/usr/bin/env python3
"""match.py's result as a workbook for review: research/ff1-monster-balance.xlsx (git-ignored: game data).

    python3 tools/monsters/export_csv.py; python3 tools/monsters/translate.py      once: the lists this reads
    python3 tools/monsters/match_sheet.py [out.xlsx]                               needs openpyxl
"""
import os, sys
from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter
import archetypes as A, data, gen
from match import AMOUNT, FFI_LEVEL, HERE, PARTY_LEVEL, STATS, Match, lerp

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "research", "ff1-monster-balance.xlsx")
LABEL = dict(level="Level", hp="HP", mp="MP", attack="Attack", attack_count="Hits (x)", defense="Defense", magic_defense="Magic def",
             evasion="Evasion", magic_evasion="Magic eva", agility="Agility", magic="Magic", exp="EXP")
M, G = Match(), gen.Gen(); M.cap_spells(G)
F, V, FN = M.f, M.v.m, data.monster_names("ffi")
FS, VS = dict(A.FFI_SCENES), [s for s, _ in A.FFV_SCENES]
part = lambda f: "early" if f < 1 / 3 else "middle" if f < 2 / 3 else "late"
def where(x): k = min(int(x), 5) if x < 6 else 5; return VS[k], part(x - k)
def fname(i):                                                        # fiends and Vampire exist twice
    return FN[i] + {121: " (rematch)", 123: " (rematch)", 125: " (rematch)", 127: " (rematch)", 129: " (boss)"}.get(i, "")


def flags(i):
    o, x, out = M.out[i], M.pos[i], []
    h, sp, boss = M.hurt(x, o), M.spells(G, i), M.arch[i] in "OZ"
    if h > (.45 if boss else .35): out.append(f"One attack takes {100 * h:.0f}% of an average member's HP.")
    if sp and sp[0][2] > .6: out.append(f"{sp[0][0]} takes about {100 * sp[0][2]:.0f}% of an average member's HP" + (" even at magic 0." if o["magic"] == 0 else "."))
    if FN[i] == "Lava Worm": out.append(f"Self-Destruct deals its current HP (up to {o['hp']}) to one target: likely a KO.")
    return out


def note(i):
    a, x, o = M.arch[i], M.pos[i], M.out[i]; s, p = where(x); out = [f"{A.ARCH[a][0]}. {M.why[i]}."]
    if i in A.BOSS: out.append(f"Stats from {A.BOSS[i][2]}.")
    elif i in A.REMATCH: out.append(f"{100 * A.REMATCH[i]:.0f}% of the way from Atomos (HP) and the Guardians of the Seal (the rest) to Exdeath, so the four rise towards Chaos.")
    else:
        near = [V[m]["name"] for m, _ in M.v.members(a, x)[:3]]
        out.append(f"FFV Act {s[0]} Scene {s[2]}, {p}; closest models: {', '.join(near)}.")
        t = M.rank["exp"][i]; out.append(f"Toughness in FFI among its archetype: {'top' if t > .75 else 'upper half' if t > .5 else 'lower half' if t > .25 else 'bottom'} quarter.".replace("half quarter", "half"))
        if a == "M": out.append("FFV has no real multi-hitters: an ordinary monster's total damage, split into more blows.")
        if i in A.WEAPON_PROOF: out.append(f"Defense set to {100 * A.WEAPON_PROOF[i]:.0f}% of the best weapon of the area, above FFV's range, to keep FFI's 'use magic' lesson.")
        c, v = M.crowd[i]
        if c > v * 1.25: out.append(f"Comes in groups of about {c:.1f} (FFV: {v:.1f}), so HP and attack sit lower in the range.")
    if i in (51, 52): out.append("Gives EXP because it is also met as a random enemy.")
    if i in M.fixed: out.append(f"{' and '.join(M.fixed[i])} raised to stay above its weaker version.")
    if i in M.capped: out.append(f"Magic lowered from {M.capped[i]} to {o['magic']} because of its strongest spell.")
    return " ".join(out)


wb = Workbook(); HEAD, INK = PatternFill("solid", fgColor="1F3A5F"), Font(bold=True, color="FFFFFF", name="Calibri", size=11)
SOFT, WARN = PatternFill("solid", fgColor="EAF0F7"), PatternFill("solid", fgColor="FCE8C8")


def sheet(title, head, rows, widths, wrap=(), freeze="A2", warn=None, soft=()):
    ws = wb.create_sheet(title); ws.append(head)
    for r in rows: ws.append(r)
    for c in ws[1]: c.fill, c.font, c.alignment = HEAD, INK, Alignment(wrap_text=True, vertical="center")
    ws.row_dimensions[1].height = 32
    for k in range(1, len(head) + 1): ws.column_dimensions[get_column_letter(k)].width = widths.get(head[k - 1], 10)
    for row in ws.iter_rows(min_row=2):
        for c in row:
            h = head[c.column - 1]; c.alignment = Alignment(wrap_text=h in wrap, vertical="top")
            if h in soft: c.fill = SOFT
            if warn and h == warn and c.value: c.fill = WARN
            if isinstance(c.value, float): c.number_format = "0%" if "%" in h else "0.0"
            elif isinstance(c.value, int): c.number_format = "#,##0"
    ws.freeze_panes = freeze; ws.auto_filter.ref = ws.dimensions
    return ws


# ---- Monsters ----
tr = M.tr; rows = []
head = ["FFI id", "Name", "Archetype", "FFI scene", "Met in", "FFV scene", "Part"] + [LABEL[s] for s in STATS] + \
       ["Gil (FFI)", "Note", "Check", "Hurt %", "Rounds", "FFI HP", "FFI attack x hits", "Abilities", "Touch status", "Species", "Weak", "Resist", "Status immune"]
for i in sorted(M.out, key=lambda i: (M.pos[i], i)):
    o, x, t = M.out[i], M.pos[i], tr[i]; s, p = where(x)
    rows.append([i, fname(i), A.ARCH[M.arch[i]][0], M.scene[i], FS[M.scene[i]], s, p] + [o[c] for c in STATS] +
                [F[i]["gil"], note(i), " ".join(flags(i)) or None, float(M.hurt(x, o)), float(M.rounds(x, o)), F[i]["hp"], f"{F[i]['attack']} x {max(1, F[i]['attack_count'])}",
                 F[i]["abilities"], t["attack_status"], F[i]["species"], t["weak"], t["resist"], t["status_immune"]])
wb.remove(wb.active)
about = wb.create_sheet("Read me")
sheet("Monsters", head, rows, {"FFI id": 7, "Name": 20, "Archetype": 19, "FFI scene": 8, "Met in": 30, "FFV scene": 8, "Part": 8, "Note": 70, "Check": 38,
      "Abilities": 36, "Touch status": 12, "Species": 18, "Weak": 14, "Resist": 24, "Status immune": 36, "FFI attack x hits": 11}, wrap=("Note", "Check", "Abilities", "Met in", "Status immune", "Resist"),
      freeze="C2", warn="Check", soft=[LABEL[s] for s in STATS])

# ---- FFV ranges ----
rows = []; show = [s for s in STATS]
for k, (s, place) in enumerate(A.FFV_SCENES):
    for a, (an, _) in A.ARCH.items():
        own = [i for i in A.FFV_ORDER[k] if a in M.v.arch[i]]
        if a in "OZQ" or (k >= 6 and not own): continue
        row = [s, place, an, len(own), "; ".join(V[i]["name"] for i in own)]
        for c in show:
            vals = [V[i][c] for i in own]; row.append("" if not vals else str(vals[0]) if min(vals) == max(vals) else f"{min(vals)}-{max(vals)}")
        if k < 6:
            for c in show:
                lo, hi = M.v.range(a, c, k + .02)[0], M.v.range(a, c, k + .98)[1]; lo, hi = sorted((int(lo + .5), int(hi + .5))); row.append(str(lo) if lo == hi else f"{lo}-{hi}")
        else: row += ["not used"] * len(show)
        rows.append(row)
sheet("FFV ranges", ["FFV scene", "Place", "Archetype", "Monsters", "Who"] + [f"{LABEL[c]} (actual)" for c in show] + [f"{LABEL[c]} (used)" for c in show], rows,
      {"FFV scene": 8, "Place": 34, "Archetype": 19, "Monsters": 10, "Who": 44, **{f"{LABEL[c]} (actual)": 12 for c in show}, **{f"{LABEL[c]} (used)": 12 for c in show}},
      wrap=("Who", "Place"), freeze="D2", soft=[f"{LABEL[c]} (used)" for c in show])

# ---- FFV monsters ----
rows = []
for k, ids in enumerate(A.FFV_ORDER):
    for i in ids:
        if i in A.FFV_GIMMICK: continue
        rows.append([i, V[i]["name"], VS[k], "; ".join(sorted(A.ARCH[a][0] for a in M.v.arch[i])) or ("Set aside: far above its area" if i in A.FFV_FREAK else "Set aside"),
                     "by hand" if k < 6 else "by rule"] + [V[i][c] for c in STATS] + [V[i]["abilities"]])
for i in sorted(A.FFV_GIMMICK): rows.append([i, V[i]["name"], "", "Gimmick, set aside", "by hand"] + [V[i][c] for c in STATS] + [V[i]["abilities"]])
for i in sorted({b[0] for b in A.BOSS.values()} | {A.ATOMOS}):
    if i not in M.v.pos: rows.append([i, V[i]["name"], "", "Boss model", "by hand"] + [V[i][c] for c in STATS] + [V[i]["abilities"]])
sheet("FFV monsters", ["FFV id", "Name", "FFV scene", "Archetype", "Tagged"] + [LABEL[s] for s in STATS] + ["Abilities"], rows,
      {"Name": 20, "Archetype": 36, "Abilities": 60}, wrap=("Archetype",), freeze="C2")

# ---- Scenes ----
rows = []
for (s, place), (lo, hi), b in zip(A.FFI_SCENES, A.TO_FFV, M.battle_sizes()):
    k = int(lo); f, v = b[1], b[2]
    rows.append([s, place, VS[k], A.FFV_SCENES[k][1] + ("" if hi - lo == 1 else ", first half" if lo == k else ", second half"), round(M.battles[s]),
                 round(lerp(FFI_LEVEL, hi)), int(lerp(M.level, hi)), round(lerp(PARTY_LEVEL, hi)), float(f[0]), float(v[0]), round(f[1]), round(v[1]), float(f[1] / v[1]), float(f[2] / v[2])])
shead = ["FFI scene", "FFI places", "FFV scene", "FFV places", "Battles (est.)", "FFI level at end", "Mod level at end", "FFV level there", "FFI monsters per battle",
         "FFV monsters per battle", "HP per battle, FFI", "HP per battle, FFV", "HP, % of FFV", "Attack x hits, % of FFV"]
sheet("Scenes", shead, rows, {"FFI places": 38, "FFV places": 50, **{h: 13 for h in shead[4:]}}, wrap=("FFI places", "FFV places"))
sheet("Archetypes", ["Archetype", "Meaning", "FFI monsters", "FFV models (World 1-2)", "FFI members"],
      [[n, d, sum(a == c for a in M.arch.values()), len(A.FFV_ARCH.get(c, [])), "; ".join(fname(i) for i in sorted(M.arch, key=M.pos.get) if M.arch[i] == c)] for c, (n, d) in A.ARCH.items()],
      {"Archetype": 20, "Meaning": 60, "FFI monsters": 10, "FFV models (World 1-2)": 13, "FFI members": 90}, wrap=("Meaning", "FFI members"))

# ---- Read me ----
end = int(lerp(M.level, 6)); flagged = sum(bool(flags(i)) for i in M.out)
text = [("FFI monsters, matched to FFV by act and archetype", "t"),
 ("Each FFI monster gets the stats FFV gives a monster of the same kind at the same point of the story. Nothing here is in the game yet.", ""),
 ("How a stat is set", "h"),
 ("1. The monster is placed in an FFI scene and an archetype, and the scene is mapped to FFV (sheet Scenes).", ""),
 ("2. FFV's range for that archetype there comes from its World 1 and 2 monsters. Cells with few or no monsters borrow from nearby scenes (sheet FFV ranges: 'actual' is FFV's own, 'used' is after borrowing).", ""),
 ("3. FFI's own ranking decides the place in the range: FFI's toughest Bruiser gets the top, its weakest the bottom.", ""),
 ("4. Bosses copy a named FFV boss. Chaos is the Exdeath of World 2's end. The four rematches lead up to him.", ""),
 ("Unchanged from FFI", "h"), ("Name, sprite, attacks, attack pattern, species, weaknesses, resistances, immunities, gil.", ""),
 ("Choices to know about", "h"),
 ("Hits (x) multiplies damage in FFV, so it follows FFV like attack does. It is not FFI's number of blows.", ""),
 ("Magic is 0 for most monsters because it is in FFV too; spells still hit with their own power.", ""),
 (f"EXP is FFV's, tripled up to the Marsh Cave and eased back to normal by the end of the Cavern of Earth, because FFI has far fewer early battles. The party is then about level {end} at Chaos.", ""),
 ("Evasion and magic evasion never exceed FFI's own, in percent.", ""),
 ("Story bosses give no EXP, as in FFV.", ""),
 ("World 3 is placed and tagged by rule, for the record. No FFI monster uses it.", ""),
 ("How far to trust the checks", "h"),
 ("Hurt %: one normal attack's share of a member's HP, averaged over two Knights and two Black Mages in the mod's gear. Rounds: how long that party's weapons need for one such monster. Both are calculated, not played.", ""),
 ("Not in the checks: healing, buffs, status effects, the party's spells. Battles and FFI levels per scene are estimates. FFV's World 2 party levels come from a fan FAQ; World 1's are my estimate.", ""),
 (f"{flagged} monsters have something in the Check column worth a look.", "")]
for k, (t, kind) in enumerate(text, 1):
    c = about.cell(k, 1, t); c.alignment = Alignment(wrap_text=True, vertical="top"); c.font = Font(bold=bool(kind), size={"t": 16, "h": 12}.get(kind, 11))
about.column_dimensions["A"].width = 115; about.sheet_view.showGridLines = False
wb.save(OUT); print(os.path.abspath(OUT), {w.title: w.max_row - 1 for w in wb}, "flagged:", [(fname(i), flags(i)) for i in M.out if flags(i)])
