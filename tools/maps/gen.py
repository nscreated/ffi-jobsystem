"""FFI's towns and dungeons as FFV map rows (Phase 5.1): written to src/FFV.FF1Mod/FfiMapRows.cs, which FfiMaps
adds when FFV's master data loads; FfiMaps also serves each map's files from ff1-cache/map (extractor).
    python3 tools/maps/gen.py
Ids (MASTER-PLAN registry): map 1000 + FFI map id, map_script 1000 + FFI map_script id, area 1000 + FFI area id
(names MSG_FF1_AREA_NN, as WorldMap's);
asset group = FFI's asset group + "_ff1" (the map / package names stay FFI's, which mostly are FFV's names too: FFV
derives map behaviour from the name). The world map (FFI map 1) is WorldMap's.
Field sprites: mapobject 1000 + FFI mapobject id (FFI's mo_* bundles, ff1-cache/mapobject).
Music: 1000 + FFI bgm id (FfiMusic registers FFI's tracks); map titles and area names as MSG_FF1_* keys.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..")
sys.path.insert(0, os.path.join(ROOT, "tools", "monsters"))
from data import table, text  # noqa: E402

OUT = os.path.join(ROOT, "src", "FFV.FF1Mod", "FfiMapRows.cs")
TF = text("ffi")
COLS = list(table("ffv", "map")[0].keys())
assert COLS == list(table("ffi", "map")[0].keys()), "FFI's and FFV's map tables differ"

MESSAGES = {}


def key(k):
    """FFI's text key -> ours (MSG_FF1_*), its English text recorded."""
    if k in ("None", "", None): return "None"
    ours = "MSG_FF1_" + k.removeprefix("MSG_").removeprefix("MSG")
    MESSAGES[ours] = TF.get(k, "")
    return ours


maps, scripts, areas, packages, bgms, encounters = [], [], [], {}, set(), []
fscript = {r["id"]: r for r in table("ffi", "map_script")}
used_areas = set()
for r in table("ffi", "map"):
    if r["id"] == "1": continue                                   # the world map: WorldMap
    row = dict(r)
    row["id"] = 1000 + int(r["id"])
    row["asset_name"] = r["asset_name"] + "_ff1"
    row["map_title"] = key(r["map_title"])
    # FFI's map scripts (sc_map_*) need event translation (Phase 6.3): rows written, not referenced yet
    if r["script_id"] != "0":
        sid = 1000 + int(r["script_id"])
        scripts.append(f'{sid},{fscript[r["script_id"]]["script_name"]}')
    row["script_id"] = 0
    if r["bgm_id"] != "0":
        bgms.add(int(r["bgm_id"])); row["bgm_id"] = 1000 + int(r["bgm_id"])
    if r["area_id"] != "0":
        used_areas.add(r["area_id"]); row["area_id"] = 1000 + int(r["area_id"])
    # random battles: with FFI's monsters on, FfiMaps applies FFI's steps and monster set (1000 + FFI's set,
    # tools/monsters/gen.py); otherwise none
    if r["monster_set_id"] != "0":
        encounters.append((row["id"], int(r["required_steps_min"]), int(r["required_steps_max"]),
                           int(r["subtract_steps"]), 1000 + int(r["monster_set_id"])))
    row["required_steps_min"] = row["required_steps_max"] = 30000
    row["subtract_steps"] = 0
    row["monster_set_id"] = row["encount_area_grid_id"] = 0
    maps.append(",".join(str(row[c]) for c in COLS))
    packages.setdefault(r["asset_name"], r["map_name"].rsplit("_", 1)[0] if r["map_name"].count("_") > 1 else r["map_name"])
for a in table("ffi", "area"):
    if a["id"] in used_areas:
        k = f'MSG_FF1_AREA_{int(a["id"]):02d}'                    # as WorldMap.AddPoints names them
        MESSAGES[k] = TF.get(a["area_name"], "")
        areas.append(f'{1000 + int(a["id"])},{a["map_type"]},{k}')


# event scripts (FfiScripts runs the safe ones): script 1000 + FFI id -> FFI's name; FFI's own sounds (ff1_se)
# as se_asset 1000 + FFI id (FFV ships the ff1_se group; ff0_* sounds have the same ids in both games); the
# tracks the scripts play join the map tracks
script_rows = [f'{1000 + int(r["id"])},{r["script_name"]}' for r in table("ffi", "script")]
se_rows = [f'{1000 + int(r["id"])},{r["se_name"]},{r["asset_name"]},0' for r in table("ffi", "se_asset") if r["se_name"] == "ff1_se"]
import glob as _glob, json as _json
CACHE_MAPS = os.path.expanduser("~/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/ff1-cache/map")
for _f in _glob.glob(os.path.join(CACHE_MAPS, "Map_*", "*", "sc_*.json")):
    for _m in _json.load(open(_f, encoding="utf-8"))["Mnemonics"]:
        if _m["mnemonic"] == "PlayBGM" and _m["operands"]["iValues"][0] > 0: bgms.add(_m["operands"]["iValues"][0])

# secret Time Magic shops (docs/ITEMS.md decision 6): in each magic town's (first) Black Magic shop, an old man
# in the back corner sells group 1301 + i (tools/items/gen.py TOWNS order): the walkable tile of the back row
# farthest from the clerk (collision 0 = walkable; object x, y = tile top-left)
SECRET_TOWNS = [5, 10, 16, 21, 26, 29, 34]      # FFI's Black Magic group of Corneria .. Gaia
def _objects(layers):
    for L in layers:
        yield from _objects(L.get("layers", []))
        yield from L.get("objects", [])
secrets = []
for _f in sorted(_glob.glob(os.path.join(CACHE_MAPS, "Map_*", "*", "entity_default.json"))):
    _mapname = os.path.basename(os.path.dirname(_f))
    for _o in _objects(_json.load(open(_f, encoding="utf-8"))["layers"]):
        _p = {x["name"]: x["value"] for x in _o.get("properties", [])}
        if _p.get("object_type") != 17 or _p.get("product_group_id") not in SECRET_TOWNS: continue
        _col = _json.load(open(os.path.join(os.path.dirname(_f), "collision.json"), encoding="utf-8"))["layers"][0]
        _w, _d = _col["width"], _col["data"]
        _cx, _cy = int(_o["x"]) // 16, int(_o["y"]) // 16
        # tiles reachable from the entrance (flood fill); the clerk's tile and the one below it (to talk from)
        _entry = next(o for o in _objects(_json.load(open(_f, encoding="utf-8"))["layers"])
                      if any(q["name"] == "object_type" and q["value"] == 0 for q in o["properties"]))
        _seen = {(int(_entry["y"]) // 16, int(_entry["x"]) // 16)}; _st = list(_seen)
        while _st:
            _a, _b = _st.pop()
            for _n in ((_a + 1, _b), (_a - 1, _b), (_a, _b + 1), (_a, _b - 1)):
                if 0 <= _n[0] < len(_d) // _w and 0 <= _n[1] < _w and _d[_n[0] * _w + _n[1]] == 0 and _n not in _seen:
                    _seen.add(_n); _st.append(_n)
        _free = [(r, c) for r, c in _seen if (r + 1, c) in _seen and (r, c) != (_cy, _cx) and (r + 1, c) != (_cy + 1, _cx)]
        _top = min(r for r, c in _free)
        _r, _c = max(((r, c) for r, c in _free if r == _top), key=lambda t: (abs(t[1] - _cx), -t[1]))
        secrets.append((_mapname, _p["product_group_id"], _c * 16, _r * 16, 1301 + SECRET_TOWNS.index(_p["product_group_id"])))
assert len(secrets) == len(SECRET_TOWNS), secrets

# churches (5.3): the priests give up healing and sell counsel instead, one hint per visit, in turn (FfiScripts
# builds their script; FfiScripts.Hint hands out the next line). Hints say how this game differs from FFI.
MESSAGES["MSG_FF1_CHURCH_01"] = ("We got out of the hospital business—can't compete with the Inns! "
                                 "But I can dispense spiritual counsel.<P>"
                                 "A word of counsel costs (KINGAKU) gil. Would you like to hear it?")
MESSAGES["MSG_FF1_CHURCH_02"] = "Then go with my blessing."
MESSAGES["MSG_FF1_CHURCH_HINT"] = "(counsel)"   # FfiScripts.Hint answers this key with the next hint
# One hint per line (long lines on purpose: easy to edit). The game wraps the text itself; keep each hint short
# enough for two or three lines in a wider font (about 150 characters at most). Oblique, in the priest's voice,
# and true at any point in the game. "Ⅰ" is the Roman numeral one.
CHURCH_HINTS = [
    # jobs and growth
    "A warrior need not stay a warrior forever. Who says a thief cannot learn to heal?",
    "They say true mastery needs the blessing of the dragon king. Have you sought him out?",
    "When a crystal regains its light, new paths open to those who seek them.",
    "Some paths open only to those who have walked the right roads before. Where have your feet taken you?",
    "Every battle teaches something, even when the lesson is not in gold or experience.",
    "A skill learned in one calling is not forgotten in another. What will you carry with you?",
    "Strength and wisdom shift with the garb you wear. Have you noticed the change?",
    "A knight who prays long enough may find the light answers him too.",
    "I have heard of monks who strike back before the dust settles. Patience has its rewards.",
    "Thieves have light feet and a nose for hidden things. Have yours caught any scent?",
    "A red mage who speaks two spells in one breath... is that only a story?",
    "White and black magic grow deeper with time. Are your mages still learning?",
    "Some warriors leap so high they vanish from sight. Where do they learn such a thing?",
    "There are swordsmen from the far east who fight with coins. Imagine that!",
    "I once met a man whose fury no one could command, not even he himself.",
    "Some can tame a beast with a word, and send it back into battle as a friend.",
    "Shadows, smoke and a blade in each hand. Do such warriors still walk this land?",
    "A ranger can call the wild to aid him. Have you heard the forest answer?",
    "A clever chemist can turn two humble remedies into something wondrous.",
    "Songs have power. A bard's tune can stir the heart, or still it.",
    "Time itself bends for some mages. Faster, slower... or not at all.",
    "Beings of great power answer certain callers. Where might one learn their names?",
    "I have heard of a mage who learns the very tricks the monsters use against her.",
    "A blade wrapped in magic cuts deeper than steel alone. Who could teach such a thing?",
    "The land itself has a voice for those who know how to listen.",
    "A dance can win a battle. Do you doubt me? I did too, once.",
    "The one who wanders free of any calling may yet hold all of them in his heart.",
    "To mimic is not to copy. It is to remember perfectly.",
    "A master of one art brings its gifts to the next. Have you mastered anything yet?",
    "Some say the Earth Crystal holds more than the land's health. It holds new beginnings.",
    "The Fire Crystal warms more than the land. Have you felt its gift?",
    "The waters, once clear, reveal what was hidden. What might they show you?",
    "When the wind returns, they say even the oldest roads open again.",
    "Have you ever tried a calling you thought you would hate? You might be surprised.",
    "Your companions are not bound to one path. Neither are you.",
    "How many commands can one mind hold? More than you think, perhaps, in time.",
    "The strong grow stronger, but the wise grow in ways that cannot be seen.",
    # magic
    "Once a spell is learned, the whole party knows it. A blessing on your purse!",
    "Holy light burns the dead, but the living hardly notice it. Strange, isn't it?",
    "A mage can make you hard to see. Not invisible, mind you. Just harder to hit.",
    "Fire, ice, lightning... there are prayers that make you deaf to them all.",
    "Some spells end a life outright, but only when that life is already flickering.",
    "A frozen foe cannot fight back. But a mighty foe may shrug the cold off.",
    "A warrior's strength can be stoked like a fire. How hot can it burn, I wonder?",
    "The earth can swallow whole armies. Those who fly, though, need not fear it.",
    "Monsters feel fear too. The mighty ones, though, never run.",
    "Some spells are never sold in any shop. Where do mages learn them, then?",
    "Have you ever wondered why Time Magic is so hard to find in the shops?",
    "Have you noticed the old man in the corner of the Black Magic shop? I wonder what he sells.",
    "Why would a Black Magic shop sell spells meant for swords?",
    "A spell that cures can also wound, if the target is already dead.",
    "Haste and slow are two sides of one coin. Spend it wisely.",
    "Some say a mage can step out of a dungeon as easily as you leave this church.",
    "Shields against magic, mirrors against magic... is there no end to a mage's tricks?",
    "Poison does not care how strong your armor is.",
    "A curse that turns you into a frog? Surely only a story to frighten children.",
    "Status ailments linger. Don't let a small problem grow into a large one.",
    "Some magic works better on the weak. Know your enemy's strength before you cast.",
    "A spell that strikes all foes spreads its power thin. Choose your target when it counts.",
    # battle
    "Monsters do not wait politely for your turn. Neither should you.",
    "Watch a monster long enough and you will learn its habits. Many hold their best trick for later.",
    "A confused beast may turn on its own kind. Use that.",
    "Every monster carries something. A quick hand might relieve it of its burden.",
    "Some foes are worth more alive than dead, if you can catch them.",
    "Can you see a monster's weakness before you strike? Some can.",
    "A cowardly foe may run before you finish it. Is that a victory?",
    "Some monsters strike from afar. Others wait for you to come close.",
    "Standing in the back row has saved many a mage's life.",
    "Two weapons are better than one, for those who can wield them.",
    "A weapon held in both hands strikes harder. But what of your shield?",
    "The undead fear holy light more than any blade.",
    "When a fiend's power seems endless, look for what it cannot resist.",
    "Running away is no shame. Living to fight again is wisdom.",
    "A sleeping foe is a harmless foe, for a while.",
    # equipment and items
    "I wonder why some things have a Ⅰ in their names?",
    "Armlets are pretty baubles. Who would wear one as armor?",
    "Robes for mages, mail for knights. Or is it the calling that decides, not the person?",
    "Spears, bows, harps... where do these merchants find such things?",
    "Some towns sell wares you won't find anywhere else. Visit them all!",
    "A treasure chest full of gold is a fine thing. A chest with something stranger inside is finer still.",
    "Not every chest holds what you expect. Some hold what you need.",
    "A katana is a fine blade, if you know how to hold it.",
    "Knives and swords can carry a mage's spell. Have you tried it?",
    "A good harp is worth more than a sword to the right hands.",
    "Whips and bells are not toys, whatever the children say.",
    "A ribbon can turn away more than you think.",
    "Is that shield too heavy for you? Perhaps another calling could carry it.",
    "Some merchants sell familiar things under familiar names. Look closer.",
    "Equipment that one calling cannot use, another may treasure. Keep it until you know.",
    "Prices have gone up since the Fiends came. Everyone says so.",
    "Potions heal the body, ethers the spirit. And elixirs? Everything.",
    "When a friend falls, don't look to me. A Phoenix Down works wonders, I hear.",
    "Tents and cottages are for the open road, not for halls of stone.",
    "A sleeping bag is no feather bed, but it will do in a pinch.",
    "Some remedies cure one ill. Others cure many. Read the label!",
    "Don't sell what you don't understand. It may be worth more than gold.",
    # the world
    "The innkeepers charge more these days, but they look after you better than I ever could.",
    "Every town has its secrets. Have you talked to everyone in this one?",
    "The old roads are the same, but the people walking them have changed. So have you.",
    "Some say this world is not quite the one the old tales describe. What do you think?",
    "The Light Warriors of the prophecy... did they look anything like you?",
    "A crystal's light shows the way, but the walking is up to you.",
    "Do you ever feel you have walked this path before, only differently?",
]

# field sprites (people, objects, vehicles) and map effects (torches, light: ef_ff1_m_*): mapobject 1000 + FFI id,
# FFI's bundle (FfiMapObjects; effects from ff1-cache/effects/map). A map effect FFV ships itself (FFV has five of
# FFI's ef_ff1_m_*) uses FFV's row instead (FfvMapObject: FFI id -> FFV id).
_ffv_mo = {r["asset_name"]: int(r["id"]) for r in table("ffv", "mapobject")}
mapobjects, ffv_mapobjects = [], []
for r in table("ffi", "mapobject"):
    name = r["asset_name"]
    if name.startswith("ef_ff1_m_") and name in _ffv_mo: ffv_mapobjects.append((int(r["id"]), _ffv_mo[name]))
    elif name.startswith("mo_") or name.startswith("ef_ff1_m_"):
        mapobjects.append(f'{1000 + int(r["id"])},{name},{r["shadow_type"]},{r["shadow_name"]}')


def cs_str(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


def cs_list(name, rows):
    body = "\n".join(f"        {cs_str(r)}," for r in rows)
    return f"    public static readonly string[] {name} =\n    {{\n{body}\n    }};\n\n"


with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write("// Generated by tools/maps/gen.py from FFI's master data: do not edit by hand.\n")
    f.write("namespace FFV.FF1Mod;\n\ninternal static class FfiMapRows\n{\n")
    f.write(cs_list("Map", maps))
    f.write(cs_list("MapScript", scripts))
    f.write(cs_list("Area", areas))
    f.write(cs_list("MapObject", mapobjects))
    f.write("    /// <summary>FFI's map effects FFV ships itself: (FFI mapobject id, FFV mapobject id).</summary>\n")
    f.write("    public static readonly (int Ffi, int Ffv)[] FfvMapObject =\n    {\n")
    for e in ffv_mapobjects: f.write(f"        ({e[0]}, {e[1]}),\n")
    f.write("    };\n\n")
    f.write(cs_list("Script", script_rows))
    f.write("    /// <summary>A priest's counsel, one per visit in turn (FfiScripts.Hint).</summary>\n")
    f.write("    public static readonly string[] ChurchHints =\n    {\n")
    for h in CHURCH_HINTS: f.write(f"        {cs_str(h)},\n")
    f.write("    };\n\n")
    f.write("    /// <summary>Secret Time Magic shopkeepers: (map, FFI's Black Magic group there, x, y, our product group).</summary>\n")
    f.write("    public static readonly (string Map, int Clerk, int X, int Y, int Group)[] SecretShops =\n    {\n")
    for e in secrets: f.write(f'        ("{e[0]}", {e[1]}, {e[2]}, {e[3]}, {e[4]}),\n')
    f.write("    };\n\n")
    f.write(cs_list("Se", se_rows))
    f.write("    /// <summary>FFI's random battles per map: (map, steps min, max, subtract, monster set); with [Monsters] Ffi = On.</summary>\n")
    f.write("    public static readonly (int Map, int Min, int Max, int Subtract, int Set)[] Encounters =\n    {\n")
    for e in encounters: f.write(f"        ({e[0]}, {e[1]}, {e[2]}, {e[3]}, {e[4]}),\n")
    f.write("    };\n\n")
    f.write("    /// <summary>(FFI asset group, package folder in ff1-cache/map) of every FFI town / dungeon package.</summary>\n")
    f.write("    public static readonly (string Group, string Package)[] Packages =\n    {\n")
    for g, p in sorted(packages.items()): f.write(f"        ({cs_str(g)}, {cs_str(p)}),\n")
    f.write("    };\n\n")
    track = {int(r["id"]): r["asset_name"].removeprefix("SWAV_BGM_").removesuffix(".mab") for r in table("ffi", "bgm_asset")}
    f.write("    /// <summary>FFI tracks the maps play: (our bgm id = 1000 + FFI's, track); FfiMusic registers them.</summary>\n")
    f.write("    public static readonly (int Id, string Track)[] Bgms =\n    {\n")
    for b in sorted(bgms): f.write(f"        ({1000 + b}, {cs_str(track[b])}),\n")
    f.write("    };\n\n")
    f.write("    public static readonly (string Key, string Text)[] Messages =\n    {\n")
    for k, v in MESSAGES.items(): f.write(f"        ({cs_str(k)}, {cs_str(v)}),\n")
    f.write("    };\n}\n")
print(f"wrote {OUT}: {len(maps)} maps, {len(scripts)} map scripts, {len(areas)} areas, {len(mapobjects)} mapobjects, {len(packages)} packages, "
      f"bgms {sorted(bgms)}, {len(MESSAGES)} messages, {len(encounters)} maps with battles")
