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
import collections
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
    # FFI's map entry scripts (sc_map_*): map_script 1000 + FFI's, run with our ids (FfiScripts, Phase 6 stage 2)
    if r["script_id"] != "0":
        sid = 1000 + int(r["script_id"])
        scripts.append(f'{sid},{fscript[r["script_id"]]["script_name"]}')
        row["script_id"] = sid
    if r["bgm_id"] != "0":
        bgms.add(int(r["bgm_id"])); row["bgm_id"] = 1000 + int(r["bgm_id"])
    if r["area_id"] != "0":
        used_areas.add(r["area_id"]); row["area_id"] = 1000 + int(r["area_id"])
    # random battles: with FFI's monsters on, FfiMaps applies FFI's steps and monster set (1000 + FFI's set,
    # tools/monsters/gen.py); otherwise none
    # The counter grows by the terrain's foot_information.subtract_steps a step (measured: the map row's value is
    # not used) until it reaches a random target in [min, max]: FFI's terrain adds 6, FFV's 5, so FFI's targets
    # are scaled by 5/6 to keep FFI's steps between battles (issue #14b, 2026-12-14)
    if r["monster_set_id"] != "0":
        encounters.append((row["id"], round(int(r["required_steps_min"]) * 5 / 6), round(int(r["required_steps_max"]) * 5 / 6),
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
# script rows (a person's / object's script_id): 10000 + FFI's id; FFV's own reach 4029, so 1000 + id would clash
script_rows = [f'{10000 + int(r["id"])},{r["script_name"]}' for r in table("ffi", "script")]
_script_name = {int(r["id"]): r["script_name"] for r in table("ffi", "script")}
se_rows = [f'{1000 + int(r["id"])},{r["se_name"]},{r["asset_name"]},0' for r in table("ffi", "se_asset") if r["se_name"] == "ff1_se"]
import glob as _glob, json as _json
# scripts a script names (an Encount's after-battle script, ChangeScript, ...) that FFI's table leaves out:
# FFV's interpreter finds a script by name in this table, so each gets a row, 13000 on (FFI's own ids reach 2000 -> 12000), in name order
_named = {l.split(",", 1)[1] for l in script_rows}
_extra = sorted({os.path.basename(_f)[:-5] for _f in _glob.glob(os.path.join(
    os.path.expanduser("~/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/ff1-cache/map"), "Map_*", "*", "sc_*.json"))} - _named)
assert len(_extra) < 3000
script_rows += [f"{13000 + i},{n}" for i, n in enumerate(_extra)]
CACHE_MAPS = os.path.expanduser("~/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/ff1-cache/map")
for _f in _glob.glob(os.path.join(CACHE_MAPS, "Map_*", "*", "sc_*.json")):
    for _m in _json.load(open(_f, encoding="utf-8"))["Mnemonics"]:
        if _m["mnemonic"] == "PlayBGM" and _m["operands"]["iValues"][0] > 0: bgms.add(_m["operands"]["iValues"][0])

# special sellers (docs/ITEMS.md decision 6, user design 2026-12-12): a magus sells Time Magic in the Black Magic
# shop, a dark knight Spellblades in the weapon shop, a bard songs in the White Magic shop, a hooded figure summons
# in the church, or the White Magic shop where there is none (tools/items/sellers.json: kind, where, FFI's group there, our product group). Each stands on the
# reachable back-row tile farthest from the shop's clerk (or the priest), with a free tile below to talk from
# (collision 0 = walkable; a tile object's x is its left edge, y its bottom edge). The seller is a copy of a shopkeeper (Corneria's Black
# Magic clerk) with its sprite, group and position; FfiMaps adds it with new object / entity ids.
SELLER_SPRITE = {"time": 1913, "song": 1919, "summon": 1028}   # FFIII Magus / Bard (1900 + FFIII job); FFI's wizard 28 (purple hood, white beard; user's pick 2026-12-13)
SELLER_NAME = {"time": "Time Magic seller", "blade": "Spellblade seller", "song": "song seller", "summon": "summon seller"}
FF3_SPRITES = [(1913, "mo_ff3_p012_c00"), (1919, "mo_ff3_p018_c00"), (1920, "mo_ff3_p019_c00")]
# FFI's churches (one layout, 25 x 19) can be walked in only along the aisle (column 12). The party may also step
# between the candlesticks beside it (rows 9 and 11, the gaps between their feet) onto the floor on both sides (user
# decision 2026-12-19). The altar, the organ and the candlesticks stay solid. FfiMaps opens these cells (FfiMapRows.OpenCells).
CHURCH_W = 25
CHURCH_FLOOR = {r * CHURCH_W + c for r, c in
                [(r, c) for r in range(6, 13) for c in (9, 10)] + [(r, c) for r in range(7, 13) for c in (14, 15)]
                + [(6, 11)] + [(r, c) for r in (9, 11) for c in (11, 13)]}
SUMMONER_TILE = (10, 15)
def _objects(layers):
    for L in layers:
        yield from _objects(L.get("layers", []))
        yield from L.get("objects", [])
def _props(o): return {x["name"]: x["value"] for x in o.get("properties", [])}
_sellers_in = _json.load(open(os.path.join(HERE, "..", "items", "sellers.json"), encoding="utf-8"))
_template = None
_anchors = {}                                    # (where, FFI group) -> (map, map dir, anchor object, objects)
for _f in sorted(_glob.glob(os.path.join(CACHE_MAPS, "Map_*", "*", "entity_default.json"))):
    _dir = os.path.dirname(_f); _mapname = os.path.basename(_dir)
    _objs = list(_objects(_json.load(open(_f, encoding="utf-8"))["layers"]))
    for _o in _objs:
        _p = _props(_o)
        if _p.get("object_type") == 17:
            if _p.get("product_group_id") == 5 and _mapname == "Map_20021_6": _template = _o
            for _w in ("weapon", "black", "white"): _anchors.setdefault((_w, _p["product_group_id"]), (_mapname, _dir, _o, _objs))
        elif _p.get("object_type") == 6 and _p.get("script_id", 0) > 0:
            _sc = os.path.join(_dir, f'{_script_name.get(_p["script_id"], "")}.json')
            if os.path.basename(_sc).startswith("sc_chu_") and os.path.exists(_sc):
                for _m in _json.load(open(_sc, encoding="utf-8"))["Mnemonics"]:
                    if _m["mnemonic"] == "SetGilTag": _anchors[("church", _m["operands"]["iValues"][0])] = (_mapname, _dir, _o, _objs)
# every church has the one layout: the cells opened are solid in FFI, and inside the map
church_maps = sorted((m, d) for (w, _), (m, d, _, _) in _anchors.items() if w == "church")
assert len(church_maps) == 6
for _m, _dir in church_maps:
    _col = _json.load(open(os.path.join(_dir, "collision.json"), encoding="utf-8"))["layers"]
    assert len(_col) == 1 and _col[0]["width"] == CHURCH_W and all(_col[0]["data"][i] == 1 for i in CHURCH_FLOOR), _m
sellers = []
_taken = collections.defaultdict(set)            # map -> tiles given to sellers (and the tiles below them)
for _s in _sellers_in:
    _mapname, _dir, _o, _objs = _anchors[(_s["where"], _s["ffi_group"])]
    _col = _json.load(open(os.path.join(_dir, "collision.json"), encoding="utf-8"))["layers"][0]
    _w, _d = _col["width"], _col["data"]
    if _s["where"] == "church": _d = [0 if i in CHURCH_FLOOR else v for i, v in enumerate(_d)]
    # a tile object's y is its bottom edge: its cell's row is y/16 - 1
    _cx, _cy = int(_o["x"]) // 16, int(_o["y"]) // 16 - 1
    _tile = lambda o: (int(o["y"]) // 16 - 1, int(o["x"]) // 16)
    _busy = {_tile(o) for o in _objs if _props(o).get("object_type") in (3, 5, 6, 7, 16, 17)}
    _talk = {(_tile(o)[0] + 1, _tile(o)[1]) for o in _objs if _props(o).get("object_type") in (6, 16, 17)}
    _exits = {_tile(o) for o in _objs if _props(o).get("object_type") == 3}
    _busy |= _talk | _taken[_mapname]
    _entry = _tile(next(o for o in _objs if _props(o).get("object_type") == 0))
    _H = len(_d) // _w
    def _reach(blocked):
        """tiles reachable from the entrance (flood fill) with these tiles blocked"""
        seen = {_entry}; st = [_entry]
        while st:
            a_, b_ = st.pop()
            for n in ((a_ + 1, b_), (a_ - 1, b_), (a_, b_ + 1), (a_, b_ - 1)):
                if 0 <= n[0] < _H and 0 <= n[1] < _w and _d[n[0] * _w + n[1]] == 0 and n not in seen and n not in blocked:
                    seen.add(n); st.append(n)
        return seen
    _seen = _reach(set())
    _needed = (_talk | _exits | {_entry}) & _seen
    _blocked = _taken[_mapname] - {t for t in _taken[_mapname] if t in _talk}
    _free = [(r, c) for r, c in _seen if (r + 1, c) in _seen and (r, c) not in _busy and (r + 1, c) not in _busy]
    # a seller must not cut anyone off: everything needed stays reachable, and its own talk tile too
    _ok = []
    for r, c in sorted(_free, key=lambda t: (t[0], -abs(t[1] - _cx), t[1])):
        reach = _reach(_blocked | {(r, c)})
        if (_needed - {(r, c)}) <= reach and (r + 1, c) in reach: _ok.append((r, c)); break
    if _s["where"] == "church":
        # on the open floor right of the candlesticks (CHURCH_FLOOR), near the wall, off the way in through the gaps
        _ok = [SUMMONER_TILE] if SUMMONER_TILE in _free else []
    if not _ok: raise SystemExit(f"no place for the {_s['kind']} seller in {_mapname}")
    _r, _c = _ok[0]
    _taken[_mapname] |= {(_r, _c), (_r + 1, _c)}
    _obj = _json.loads(_json.dumps(_template))
    _obj["name"] = SELLER_NAME[_s["kind"]]; _obj["x"] = _c * 16; _obj["y"] = (_r + 1) * 16
    for _q in _obj["properties"]:
        if _q["name"] == "asset_id": _q["value"] = SELLER_SPRITE[_s["kind"]]
        elif _q["name"] == "product_group_id": _q["value"] = _s["group"]
        elif _q["name"] in ("message_key", "close_message_key") and _q["value"]: _q["value"] = "MSG_FF1_" + _q["value"][4:]
        elif _q["name"] in ("link_object_id", "script_id"): _q["value"] = 0
    sellers.append((_mapname, _s["kind"], _c * 16, (_r + 1) * 16, _json.dumps(_obj, ensure_ascii=False, separators=(",", ":"))))
assert len(sellers) == len(_sellers_in)

# churches (5.3): the priests give up healing and sell counsel instead, one random hint per visit (FfiScripts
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
    "A blue mage learns by being struck. Even a goblin's fist has something to teach.",
    "Some beasts keep their gentlest tricks for their own kind. Only one who tames them can make them share.",
    "They say the stone giants of the sky fortress know a ward against every harm. Could such a thing be learned?",
    "Fire breathed by a hound is fire all the same. A blue mage who survives it may breathe it back.",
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
    "In Melmond, a mage keeps to the corner of the Black Magic shop. I wonder what they sell.",
    "A mystic knight's blade drinks the spells the party knows. Learn a spell, and the blade learns it too.",
    "A bard keeps company with the White Magic shop in Melmond. Do they sing for coin, or teach?",
    "An old wizard wanders between Melmond and Crescent Lake. He does not, I think, pray to any god of mine.",
    "The old wizard sells only the gentler names. The mighty ones must be earned, not bought.",
    "There is a prayer that mends every wound and every ailment at once, though only for one soul at a time.",
    "Darken a foe's eyes and its blows go astray. Some black mages can darken a whole crowd at once.",
    "Before you climb to the dragons, ask the mages of Crescent Lake about a trick of shadows.",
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
    "Armlets are pretty baubles. Wear one beside your armor, not instead of it.",
    "Thieves and monks need not go bare-chested. The armorers have learned to cut a lighter coat.",
    "A dragoon need not wait long for a spear. The elves forge them too.",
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
    "Ethers cost less than they once did. A mage's spirit is worth the coin.",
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
    # spiritual counsel (the user's own, word for word)
    "Is everything that we see around us all that there is? Wouldn't that be terrible!",
    "Ah, adventurers! You have the right idea. Don't cling to comfort and safety! Put everything on the line, when it's worth it.",
    "Love something so much that you would pay any price for it. Oh, and make sure what you love is worthy of you!",
    "We are not rational creatures! We are strange silly mammals who follow invisible laws we did not write. If only someone could give us the key to unlock this mystery.",
    'I had a dream! I asked the Almighty, "What is my purpose?" He said to me: "You pass the game tips." Oh, my God.',
    "What are monsters? Are they simply misbehaved animals? Are they their own genus and species? Can you eat them?",
    "Pray. Follow the golden rule. Own up when you don't. Be generous. See people, value them, work for them. Not complicated. Hard as hell though.",
]

# field sprites (people, objects, vehicles), map effects (torches, light: ef_ff1_m_*) and event effects (story
# scenes: ef_ff1_e_*, ff1-cache/effects/event; not e_015, the opening's own): mapobject 1000 + FFI id,
# FFI's bundle (FfiMapObjects; effects from ff1-cache/effects/map). A map effect FFV ships itself (FFV has five of
# FFI's ef_ff1_m_*) uses FFV's row instead (FfvMapObject: FFI id -> FFV id).
_ffv_mo = {r["asset_name"]: int(r["id"]) for r in table("ffv", "mapobject")}
mapobjects, ffv_mapobjects = [], []
for r in table("ffi", "mapobject"):
    name = r["asset_name"]
    if name.startswith("ef_ff1_") and name in _ffv_mo: ffv_mapobjects.append((int(r["id"]), _ffv_mo[name]))
    elif name == "ef_ff1_e_015": continue                     # the opening's crystal effect: Opening's own row
    elif name.startswith("mo_") or name.startswith("ef_ff1_m_") or name.startswith("ef_ff1_e_"):
        mapobjects.append(f'{1000 + int(r["id"])},{name},{r["shadow_type"]},{r["shadow_name"]}')
_person = next(r for r in table("ffi", "mapobject") if r["id"] == "28")       # a person's shadow
for _id, _name in FF3_SPRITES: mapobjects.append(f'{_id},{_name},{_person["shadow_type"]},{_person["shadow_name"]}')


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
    f.write("    /// <summary>A priest's counsel, a random one per visit (FfiScripts.Hint).</summary>\n")
    f.write("    public static readonly string[] ChurchHints =\n    {\n")
    for h in CHURCH_HINTS: f.write(f"        {cs_str(h)},\n")
    f.write("    };\n\n")
    f.write("    /// <summary>The churches, and the cells of their collision layer the party may walk on besides FFI's.</summary>\n")
    f.write("    public static readonly string[] Churches = { " + ", ".join(cs_str(m) for m, _ in church_maps) + " };\n")
    f.write("    public static readonly int[] ChurchFloor = { " + ", ".join(map(str, sorted(CHURCH_FLOOR))) + " };\n\n")
    f.write("    /// <summary>Special sellers: (map, kind, x, y, the seller's object as JSON).</summary>\n")
    f.write("    public static readonly (string Map, string Kind, int X, int Y, string Json)[] Sellers =\n    {\n")
    for e in sellers: f.write(f'        ("{e[0]}", "{e[1]}", {e[2]}, {e[3]}, {cs_str(e[4])}),\n')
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
