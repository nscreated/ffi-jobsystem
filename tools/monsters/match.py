#!/usr/bin/env python3
"""FFI's monsters with the stats FFV gives a monster of the same archetype at the same point of the story.

    python3 tools/monsters/match.py            prints the checks; match() returns the rows for match_sheet.py

archetypes.py says where each monster is met and what kind it is. From that:
  1. FFV's trend: each stat as a smooth curve over the story, from its ordinary World 1-2 monsters.
  2. FFV's range for an archetype at a point: how its members differ from the trend (20th to 80th percentile),
     nearby monsters counting most. HP, attack and so on as a multiple of the trend; defenses, evasions and magic
     as plain values, because most of FFV's are 0 and have no multiple.
  3. FFI's monster takes its place in that range by its FFI rank among its archetype: the toughest Bruiser of FFI
     gets the top of the Bruiser range, the weakest the bottom.
Bosses copy a named FFV boss. EXP is FFV's too, raised early on (EXP_BOOST) so the party's level follows FFV's (PARTY_LEVEL).
"""
import bisect, collections, csv, math, os, statistics
import archetypes as A, data, party_model as pm
from gen import num

HERE = os.path.dirname(os.path.abspath(__file__))
AMOUNT = ["level", "hp", "attack", "attack_count", "agility", "exp"]
PLAIN = ["mp", "defense", "magic_defense", "evasion", "magic_evasion", "magic"]
STATS = ["level", "hp", "mp", "attack", "attack_count", "defense", "magic_defense", "evasion", "magic_evasion", "agility", "magic", "exp"]
BROAD = 0.45                                     # width of the trend's window, in scenes
# party level over FFV's story (position: level). World 2 from a World 2 FAQ (21 at its start, 26 Barrier Tower, 31
# Exdeath's castle); World 1 is an estimate that ends at that 21
PARTY_LEVEL = [(0, 1), (.5, 5), (1, 9), (1.5, 13), (2, 17), (3, 21), (4, 25), (5, 29), (6, 33)]
# FFI has far fewer early battles than FFV: EXP is tripled at first, FFV's own from World 2 on
EXP_BOOST = [(0, 3), (2, 3), (3, 1), (6, 1)]
# FFI's party level at the same points (its bosses' levels in walkthroughs)
FFI_LEVEL = [(0, 1), (.4, 3), (1, 5), (2, 10), (3, 16), (3.5, 22), (4, 25), (4.5, 27), (5, 29), (5.5, 32), (6, 45)]


def lerp(table, x):
    for (a, p), (b, q) in zip(table, table[1:]):
        if x <= b: return p + (q - p) * (max(x, a) - a) / (b - a)
    return table[-1][1]


def wquant(pairs, q):
    """weighted quantile of [(value, weight)], interpolated"""
    pairs = sorted(pairs); tot = sum(w for _, w in pairs); acc, pts = 0, []
    for v, w in pairs: pts.append(((acc + w / 2) / tot, v)); acc += w
    if q <= pts[0][0]: return pts[0][1]
    for (a, x), (b, y) in zip(pts, pts[1:]):
        if q <= b: return x + (y - x) * (q - a) / (b - a)
    return pts[-1][1]


def read(name):
    with open(os.path.join(data.ROOT, "csv", name), encoding="utf-8") as f: rows = list(csv.DictReader(f))
    for r in rows:
        for c in STATS + ["id", "gil"]: r[c] = int(r[c])
    return {r["id"]: r for r in rows}


class Ffv:
    def __init__(self):
        self.m = read("ffv_monsters.csv")
        self.pos = {i: s + (k + .5) / len(ids) for s, ids in enumerate(A.FFV_ORDER) for k, i in enumerate(ids)}
        self.arch = collections.defaultdict(set)
        for a, ids in A.FFV_ARCH.items():
            for i in ids: self.arch[i].add(a)
        big = {i for a in "LR" for i in A.FFV_ARCH[a]} | A.FFV_FREAK
        self.base = [i for i in self.pos if i not in big]
        self.grid = [k / 20 for k in range(0, 181)]
        self.curve = {s: self._curve(s) for s in AMOUNT}
        for i in self.pos:                                       # World 3: by rule, for the record only
            if self.pos[i] >= 6: self.arch[i].add(self.rule(i))

    def _curve(self, s):
        """log-linear local regression, twice, the second time without the far-off monsters; never falls"""
        pts = [(self.pos[i], math.log(self.m[i][s])) for i in self.base if self.m[i][s] > 0]
        def fit(x, use):
            w = [(math.exp(-.5 * ((p - x) / BROAD) ** 2), p - x, y) for p, y in use]
            a, b, c = (sum(k * d ** n for k, d, _ in w) for n in (0, 1, 2)); e, f = (sum(k * d ** n * y for k, d, y in w) for n in (0, 1))
            return (c * e - b * f) / (a * c - b * b)
        first = [fit(p, pts) for p, _ in pts]
        sd = statistics.pstdev(y - f for (_, y), f in zip(pts, first))
        kept = [q for q, f in zip(pts, first) if abs(q[1] - f) < 1.5 * sd]
        out, top = [], -9
        for x in self.grid: top = max(top, fit(x, kept)); out.append(math.exp(top))
        return out

    def trend(self, s, x):
        k = min(len(self.grid) - 2, max(0, int(x * 20))); f = x * 20 - k
        return self.curve[s][k] * (1 - f) + self.curve[s][k + 1] * f

    def rule(self, i):
        r = self.m[i]; k = lambda s: r[s] / self.trend(s, self.pos[i]); ab = r["abilities"]
        if r["hp"] < 20 or r["evasion"] >= 90: return "Q"
        if "Dragon" in r["species"] and k("hp") > 1.5: return "R"
        if k("hp") > 3: return "L"
        if any(w in ab for w in ("Cura", "Protect", "Shell", "White Wind")): return "H"
        if sum(w in ab for w in ("Fir", "Blizz", "Thund", "Bio", "Sleep", "Slow", "Stop", "Silence", "Flare", "Drain", "Confuse", "Haste")) >= 2: return "K"
        if any(w in ab for w in ("Death", "Break", "Doom", "Petri", "Level 5")): return "D"
        if r["defense"] >= 25: return "T"
        if r["evasion"] >= 20: return "E"
        if k("attack") * k("attack_count") > 1.3 * k("hp"): return "G"
        if any(w in ab for w in ("Breath", "Quake", "quake", "Blaze", "Wave", "Frost", "Tornado", "Aqua", "Lightning")): return "X"
        if not set(x.strip() for x in ab.split(";")) - {"Critical Attack", "Flee", ""}: return "F" if k("hp") < .7 else "B"
        return "C"

    def members(self, a, x):
        """[(id, weight)] of World 1-2 monsters of archetype a, nearest to x first"""
        near = [(i, math.exp(-abs(self.pos[i] - x) / .6)) for i in A.FFV_ARCH[a]]
        return sorted(near, key=lambda q: -q[1])

    def range(self, a, s, x):
        """(low, high) of stat s for archetype a at story position x"""
        mem = self.members(a, x)
        if s in AMOUNT:
            t = self.trend(s, x)
            # codes, not values: levels far off the story (Mini Magician 11), one-hit attackers (Imp 90 x 1)
            ok = lambda i, k: {"level": .87 < k < 1.2, "attack_count": self.m[i][s] > 1, "attack": self.m[i]["attack_count"] > 1}.get(s, True)
            v = [(math.log(k), w) for i, w in mem if self.m[i][s] > 0 and ok(i, k := self.m[i][s] / self.trend(s, self.pos[i]))]
            return tuple(t * math.exp(wquant(v, q)) for q in (.2, .8))
        v = [(self.m[i][s], w) for i, w in mem]
        return (wquant(v, .5),) * 2 if s == "mp" else tuple(wquant(v, q) for q in (.2, .8))


class Match:
    def __init__(self, ffi_csv=None):
        self.v = Ffv(); self.f = read("ffi_monsters.csv"); self.xp = {g: {num(r, "lv"): num(r, "total_exp") for r in data.table(g, "exp_table") if r["type_id"] == "1" and r["group_id"] == "1"}
                                                                      for g in ("ffi", "ffv")}
        with open(ffi_csv or os.path.join(HERE, "..", "..", "research", "ff1-monsters-translated.csv"), encoding="utf-8") as f:
            self.tr = {int(r["id"][4:]): r for r in csv.DictReader(f)}
        self.pos, self.arch, self.scene, self.why = {}, {}, {}, {}
        names = [s for s, _ in A.FFI_SCENES]
        for i, (a, s, frac, why) in A.FFI.items():
            lo, hi = A.TO_FFV[names.index(s)]
            self.pos[i], self.arch[i], self.scene[i], self.why[i] = lo + (hi - lo) * frac, a, s, why
        self.crowd = self._crowds()
        self.rank = {s: self._ranks(s) for s in STATS if s != "mp"}
        self.out = {i: self._boss(i) if i in A.BOSS or i in A.REMATCH else self._regular(i) for i in A.FFI}
        self._families()
        self._pace()
        self._mp()
        for o in self.out.values():
            for s in STATS: o[s] = max(0 if s in PLAIN + ["exp"] else 1, int(o[s] + .5))

    def _crowds(self):
        """{id: (monsters in FFI's battles with it, monsters in FFV's battles at that point)}, means"""
        size = collections.defaultdict(list)
        for ids in self.parties():
            for i in set(ids): size[i].append(len(ids))
        self.vparties = []
        for p in data.table("ffv", "monster_party"):
            ids = [num(p, f"monster{k}") for k in range(1, 10) if num(p, f"monster{k}")]
            if ids and all(i in self.v.pos for i in ids) and not set(ids) & (A.FFV_GIMMICK | A.FFV_FREAK):
                self.vparties.append((max(self.v.pos[i] for i in ids), ids))
        near = lambda x: statistics.mean(len(b) for p, b in self.vparties if abs(p - min(max(x, .5), 5.5)) <= .5)
        return {i: (statistics.mean(size[i]), near(self.pos[i])) for i in self.pos}

    # ---- FFI's own rank inside the archetype ----
    def _ffi(self, i, s):
        """FFI's value for ranking: size stats against what FFI's other monsters have at that point"""
        m = self.f[i]
        if s == "magic": return m["intelligence"] and int(m["intelligence"])
        if s == "magic_defense": return m["magic_evasion"]
        if s in ("level", "exp"): return self._ffi(i, "hp") * self._ffi(i, "power")
        v = {"power": m["attack"] * max(1, m["attack_count"])}.get(s, m[s] if s in m else 0)
        if s in ("hp", "attack", "power"): return v / self.usual[s](self.pos[i])
        return v

    def _ranks(self, s):
        if not hasattr(self, "usual"):
            self.usual = {}
            for k in ("hp", "attack", "power"):
                val = lambda i: self.f[i]["attack"] * max(1, self.f[i]["attack_count"]) if k == "power" else self.f[i][k]
                pts = [(self.pos[i], math.log(max(1, val(i)))) for i in self.pos if self.arch[i] not in "OZLR"]
                n = len(pts); mx, my = (sum(p[c] for p in pts) / n for c in (0, 1))   # one straight log line
                b = sum((x - mx) * (y - my) for x, y in pts) / sum((x - mx) ** 2 for x, _ in pts)
                self.usual[k] = lambda x, a=my - b * mx, b=b: math.exp(a + b * x)
        out = {}
        for a in set(self.arch.values()) - {"O", "Z"}:
            vals = {i: self._ffi(i, s) for i in self.arch if self.arch[i] == a}; order = sorted(vals.values()); n = len(order)
            for i, v in vals.items(): out[i] = (bisect.bisect_left(order, v) + bisect.bisect_right(order, v)) / 2 / n
        return out

    def _regular(self, i):
        o = {}
        for s in STATS:
            lo, hi = self.v.range(self.arch[i], s, self.pos[i]); t = self.rank.get(s, {}).get(i, .5)
            if s in ("hp", "attack", "attack_count"): t *= min(1, self.crowd[i][1] / self.crowd[i][0])   # comes in bigger groups than FFV's
            o[s] = lo * (hi / lo) ** t if s in AMOUNT else lo + (hi - lo) * t
        if int(self.tr[i]["magic"]) == 0: o["magic"] = 0         # no spells or skills
        for s in ("evasion", "magic_evasion"): o[s] = min(o[s], int(self.tr[i][s]))   # never harder to hit than in FFI
        if self.arch[i] == "M":                                  # FFV has no real multi-hitters: an ordinary total in more blows
            t = self.rank["exp"][i]; x = self.pos[i]
            o["attack"] = self.v.trend("attack", x) * self.v.trend("attack_count", x) * (1 + .25 * t) / o["attack_count"]
        if i in A.WEAPON_PROOF:
            k = [s for s, _ in A.FFI_SCENES].index(self.scene[i])
            o["defense"] = pm.gear(lerp(FFI_LEVEL, A.TO_FFV[k][1]))[1][1] * A.WEAPON_PROOF[i]
        return o

    def _boss(self, i):
        pick = lambda m, d=(): {**{s: self.v.m[m][s] for s in STATS}, **dict(d)}
        if i in A.REMATCH:
            g, a, e, f = pick(A.SEAL_GUARDIAN), pick(A.ATOMOS), pick(A.EXDEATH), A.REMATCH[i]
            g["hp"] = a["hp"]; g["level"] = a["level"]
            return {s: g[s] + (e[s] - g[s]) * f for s in STATS}
        m, d, _ = A.BOSS[i]; o = pick(m, d)
        if i not in (128, 119): o["level"] = self.v.trend("level", self.pos[i]) * 1.1    # FFV's boss levels are codes (Wing Raptor 1, Guardians 77)
        o["exp"] = self.v.trend("exp", self.pos[i]) * {51: 2, 52: 4, 119: 12}.get(i, 0)     # FFV's bosses give none
        return o

    def _families(self):
        """a stronger version never gets less HP or total attack than the weaker one"""
        self.fixed = {}
        for fam in A.FAMILIES:
            for a, b in zip(fam, fam[1:]):
                p, q = self.out[a], self.out[b]
                if q["hp"] < p["hp"] * 1.1 and (a, b) != (127, 128): q["hp"] = p["hp"] * 1.1; self.fixed.setdefault(b, []).append("HP")
                if q["attack"] * q["attack_count"] < p["attack"] * p["attack_count"] * 1.05:
                    q["attack"] = p["attack"] * p["attack_count"] * 1.05 / q["attack_count"]; self.fixed.setdefault(b, []).append("attack")

    # ---- EXP: the party must arrive at FFV's level after FFI's number of battles ----
    def parties(self):
        for p in data.table("ffi", "monster_party"):
            ids = [num(p, f"monster{k}") for k in range(1, 10) if num(p, f"monster{k}")]
            if ids: yield ids

    def _pace(self):
        """EXP_BOOST on FFV's EXP, then the party's level after each scene with FFI's number of battles"""
        for i, o in self.out.items(): o["exp"] *= lerp(EXP_BOOST, self.pos[i])
        edges = [0] + [hi for _, hi in A.TO_FFV]; self.battles = {}; total = 0; self.level = [(0, 1)]
        reg = [(max(self.pos[i] for i in ids), ids) for ids in self.parties() if not any(self.arch[i] in "OZ" for i in ids)]
        self.reg = reg
        for k, (s, _) in enumerate(A.FFI_SCENES):
            lo, hi = edges[k], edges[k + 1]
            near = [ids for p, ids in reg if lo <= p < hi]
            need = self._exp("ffi", lerp(FFI_LEVEL, hi)) - self._exp("ffi", lerp(FFI_LEVEL, lo))
            n = need / (statistics.mean(sum(self.f[i]["exp"] for i in ids) for ids in near) / 4)
            got = n * statistics.mean(sum(self.out[i]["exp"] for i in ids) for ids in near) / 4
            self.battles[s] = n
            for part in (.5, 1):
                t = total + got * part; L = bisect.bisect_right([self.xp["ffv"][l] for l in range(1, 100)], t)
                self.level.append((lo + (hi - lo) * part, L + (t - self.xp["ffv"][L]) / (self.xp["ffv"][L + 1] - self.xp["ffv"][L])))
            total += got

    def _exp(self, which, L):
        t = self.xp[which]; a = int(L); return t[a] + (t[min(a + 1, 99)] - t[a]) * (L - a)

    def _mp(self):
        """FFV's range, but never less than about 10 turns of casting (30 for bosses): the translated list's MP"""
        for i, o in self.out.items(): o["mp"] = max(o["mp"], int(self.tr[i]["mp"]))

    # ---- checks ----
    def party(self, x):
        _, fw, mw, fa, ma = pm.gear(lerp(FFI_LEVEL, x)); L = max(1, int(lerp(self.level, x))); out = []
        for job, w, a in ((pm.KNIGHT, fw[1], fa[1]),) * 2 + ((pm.V_BLACK_MAGE, mw[1], ma[1]),) * 2:
            hp, st = pm.ffv_char(job, L); out.append((hp, w, 2 + L * st // 128, a))
        return out

    def hurt(self, x, o): return sum(pm.ffv_hit(o["attack"], a) * o["attack_count"] / hp for hp, _, _, a in self.party(x)) / 4
    def rounds(self, x, o):
        return o["hp"] / sum(pm.ffv_hit(w, o["defense"]) * m for _, w, m, _ in self.party(x)) / (1 - min(o["evasion"], 95) / 100)

    def spells(self, gen, i):
        """[(name, damage, hits all, share of an average member's HP)] of monster i's damage skills. FFV: power x (4 + level x magic / 256)"""
        o, out = self.out[i], []
        import gen as G
        name = data.monster_names("ffi")[i]; hp = sum(q[0] for q in self.party(self.pos[i])) / 4
        L = [(gen.fnames.get(a), gen.vab[gen._shell() if G.ABIL[a][0] == G.SHELL else G.ABIL[a][0]], G.ABIL[a][1].get("power"))
             for a, _ in gen.f_acts(gen_row(gen, i)) if a in G.ABIL and a not in G.DROP_ABIL]
        if name in G.BLUE_TEACH: b = gen.vab[G.BLUE_TEACH[name]]; L.append((gen.vnames.get(G.BLUE_TEACH[name]), b, None))
        for n, r, p in {q[0]: q for q in L}.values():
            if r["process_prog"] in ("ELEMENT_DAMAGE", "VIRUS", "FLARE", "EARTHQUAKE"):      # Blaze, Thunderbolt, Cyclone: 1/4 of the target's max HP
                power = p or num(r, "data_b"); d = power * (4 + o["level"] * o["magic"] // 256)
                out.append((n, d, d / hp))
        return sorted(out, key=lambda q: -q[1])

    def cap_spells(self, gen, share=.75):
        """magic goes down, at most to 0, while a damage skill takes more than this share of an average member's HP"""
        self.capped = {}
        for i, o in self.out.items():
            was = o["magic"]
            while o["magic"] > 0 and max((q[2] for q in self.spells(gen, i)), default=0) > share: o["magic"] -= 1
            if o["magic"] != was: self.capped[i] = was

    def battle_sizes(self):
        """per scene, FFI's battles here against FFV's: monsters, total HP, total attack x hits (means)"""
        vp = self.vparties
        out = []
        for (s, _), (lo, hi) in zip(A.FFI_SCENES, A.TO_FFV):
            f = [ids for p, ids in self.reg if lo <= p < hi]; c = (lo + hi) / 2
            v = [ids for p, ids in vp if abs(p - c) <= .5]
            stat = lambda bs, m: [statistics.mean(len(b) for b in bs), statistics.mean(sum(m[i]["hp"] for i in b) for b in bs),
                                  statistics.mean(sum(m[i]["attack"] * m[i]["attack_count"] for i in b) for b in bs)]
            out.append((s, stat(f, self.out), stat(v, self.v.m), len(f), len(v)))
        return out


def gen_row(g, i): return next(m for m in g.fm if num(m, "id") == i)


if __name__ == "__main__":
    M = Match(); names = data.monster_names("ffi")
    print("trend", *[(x, {s: round(M.v.trend(s, x), 1) for s in AMOUNT}) for x in (0, .5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5, 5.5, 6)], sep="\n")
    print("party level", [(round(x, 2), round(l, 1), round(lerp(PARTY_LEVEL, x), 1)) for x, l in M.level], "battles", {k: round(v) for k, v in M.battles.items()})
    for q in M.battle_sizes(): print(q[0], "FFI", [round(x, 1) for x in q[1]], "FFV", [round(x, 1) for x in q[2]], q[3:])
    import gen; G = gen.Gen(); M.cap_spells(G); print('magic capped', {names[i]: v for i, v in M.capped.items()})
    print("fixed", {names[i]: v for i, v in M.fixed.items()})
    for i in sorted(M.out, key=lambda i: M.pos[i]):
        o = M.out[i]
        print(f"{names[i]:16}{M.arch[i]} {M.pos[i]:.2f}", *[f"{s[:3] if s != 'attack_count' else 'x'}{o[s]}" for s in STATS], f"| hurt {100*M.hurt(M.pos[i],o):.0f}% rounds {M.rounds(M.pos[i],o):.1f}", "; ".join(f"{n} {d} ({100*k:.0f}%)" for n, d, k in M.spells(G, i)))
