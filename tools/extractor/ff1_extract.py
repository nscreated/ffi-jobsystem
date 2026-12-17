#!/usr/bin/env python3
"""FFV-Total-Replacement asset extractor (inventory: docs/FFI-ASSETS.md).

Reads assets from YOUR OWN Final Fantasy (FFI) and Final Fantasy III Pixel Remaster
installs and writes them to <FFV folder>/BepInEx/ff1-cache/ for the plugin to use.
Nothing is redistributed; the cache is built on your machine from your own game files.

Output (under the cache folder):
  title_logo_en.png                    single assets (SINGLES below)
  chara/<game>/<bundle>/<Pose>.png     character sprites: battle poses (bc_*, 32x32) and field
                                       frames (mo_*, 16x16), one PNG per Unity Sprite; FFI: also every
                                       NPC, building / object, event character and vehicle (mo_ff1_n/b/e/v*)
                                       and every battle weapon (wp_ff1_*)
  chara/<game>/<bundle>/sprites.json   per sprite: size, pivot (0..1), pixels per unit
  chara/<game>/<bundle>/anim_info.json field animation table (field bundles only)
  chara/<game>/jobs.json               the game's jobs: id, English name, battle and field bundle
  chara/<game>/names.json              the game's suggested-name pool (initialize_name), English
  map/<Res/Map relative path>          every FFI map (world, towns, castles, dungeons, far / near backgrounds,
                                       map_common, map_script): every TextAsset (tilemap, attribute,
                                       collision, encounter grid, entities, scripts, package.json) and texture,
                                       at its in-game path below Res/Map/ (e.g.
                                       map/Map_10010/Map_10010/tilemap.json, map/Map_10010/Map_10010.png)
  gps/World1/gps_screen_N.png, gps_overlay_N.png   FFI world-map minimap images
  gps/World1/points.json               FFI's world-map points (town / dungeon icons: gps_point of point group
                                       1) with their area row and English area name
  audio/ff1_bgm.bundle                 FFI's BGM bundle (copied as is)
  audio/se_ff0_field.bundle            FFI's field sounds (copied as is)
  battlebg/bg_ff1_NN.bundle            FFI's battle backgrounds (copied as is)
  battlefx/                            FFI's battle effects (ef_*.bundle: the new spells' and every other FFI one)
                                       and SE bundles (se_*.bundle), copied as is; manifest.tsv: bundle,
                                       path-table key, address
  effects/event, effects/map/          FFI's event and map effects (ef_ff1_e_* / ef_ff1_m_*), same format
  mapobject/                           FFI's field sprite bundles (mo_*: people, objects, vehicles), same format
  data/                                FFI's data at its game path: Master/*.csv (all 91 tables), Message/* (all
                                       text), Battle/MonsterAI, Battle/BattleScript, BattleExtraData, Misc
  ui/common, ui/message, ui/title, ui/minigame   FFI's menu / window / title / 15-puzzle pictures (PNG)
  endroll/                             FFI's credits (text, PNG)
  extras/library, extras/gallery       library thumbnails and gallery artwork (PNG)
  opening/                             FFI's opening extras: skybox/*.png (dark + normal world sky),
                                       ef_ff1_e_015.bundle (crystal effect), messages.tsv (MSG_OP_*);
                                       the sandstorm image is map/Map_Near/map_near_opening/
  monsters/                            FFI monsters for FFV (tools/monsters/gen.py, docs/MONSTERS.md):
                                       sprites/mn_ff1_NNN.bundle (FFI's own, copied as is), rows/*.csv,
                                       messages.tsv, ai/*.json, report.tsv; src/ = the master tables,
                                       English text and monster AI scripts of FFI and FFV it was built from
  manifest.json                        what was written, with the source game versions' bundle names
"""
import argparse
import csv
import glob
import io
import json
import os
import shutil
import re
import sys

# ---- Games -------------------------------------------------------------------
GAMES = {
    # key: (install folder name, executable name for messages)
    "ff1": ("FINAL FANTASY PR", "FINAL FANTASY.exe"),
    "ff3": ("FINAL FANTASY III PR", "FINAL FANTASY III.exe"),
}
FFV_DIRNAME = "FINAL FANTASY V PR"
AA_REL = os.path.join("StreamingAssets", "aa", "StandaloneWindows64")

# ---- Single assets: (game, bundle base name, Unity type, asset name, output file, expected (w, h)) ----
SINGLES = [
    ("ff1", "common_title", "Texture2D", "TitleLogoImage_EN", "title_logo_en.png", (1728, 530)),
]

# ---- Character sprite bundles (regex on the bundle base name) -----------------------
# Every playable job of both games, battle (bc_) and field (mo_) sprites. The FFV job -> source mapping
# lives in docs/JOB-PROGRESSION-SPEC.md section 4; extracting all jobs keeps its "or FFIII ..." options open.
#   FFI : bc_ff1_p001..p012 / mo_ff1_p001..p012_c00 (pNNN = FFI job id NNN)
#   FFIII: bc_ff3_p001..p021 / mo_ff3_p001..p021_c00 (pNNN = FFIII job id NNN+1),
#          Onion Knight per character: bc_ff3_p022_c00..c03 / mo_ff3_p022_c00..c03
CHARA = {
    # + FFI world-map buildings mo_ff1_b030..b035 (Corneria castle, Temple of Fiends, Elf castle, Castle of
    #   Ordeals, Mirage Tower, Western castle; FFI mapobject 163..168), same format as field sprites
    # + FFI's bare-hand fist wp_ff1_pu00_c00 / _c01 (battle_equipment_asset 60, drawn by the battle's weapon view
    #   when unarmed), same format
    # + every other FFI field sprite: NPCs mo_ff1_nNNN, buildings / objects mo_ff1_bNNN, event characters mo_ff1_eNNN,
    #   vehicles mo_ff1_vNNN (ship, canoe, airship ...), all variants _cNN (Phase 5 NPCs, 3.4 vehicles)
    # + every FFI battle weapon wp_ff1_<kind>NN_cNN (sword, knife, staff, axe, hammer, katana, nunchaku, fist, ...;
    #   Phase 6 equipment)
    "ff1": r"^(bc_ff1_p\d{3}|mo_ff1_[pnbev]\d{3}_c\d{2}|wp_ff1_[a-z]{2}\d{2}_c\d{2})$",
    "ff3": r"^(bc_ff3_p0(0[1-9]|1[0-9]|2[01])|bc_ff3_p022_c0[0-3]|mo_ff3_p0(0[1-9]|1[0-9]|2[01])_c00|mo_ff3_p022_c0[0-3])$",
}
EXPECTED = {"bc": (32, 32), "mo": (16, 16)}

# ---- Maps (bundle base names, FFI) ---------------------------------------------------
# Every FFI map bundle (Phase 5): map_10010 = the world map, map_NNNNN = towns, castles, dungeons and their floors,
# map_far_* / map_near_* = far backgrounds and near overlays (world water, event scenes sc_e_*, the opening),
# map_*_nighteffect, map_common (field-common sprites), map_script (map scripts). Many share their base name
# with an FFV bundle (map_20011 ...) but hold FFI's map.
MAPS_RX = r"^map_(\d{5}|\d{4}(_\d+)?_nighteffect|far_.+|near_.+|common|script)$"
# FFI world-map minimap (GPS): Res/World/Gps/World1/gps_screen_N / gps_overlay_N
GPS = ["world1"]
GPS_ROOT = "Assets/GameAssets/Serial/Res/World/Gps/"
MAP_ROOT = "Assets/GameAssets/Serial/Res/Map/"

MASTER = "Assets/GameAssets/Serial/Data/Master/"
# every table tools/monsters/gen.py reads or writes rows for (its header comes from FFV's)
MONSTER_TABLES = ["ability", "attribute_group", "command", "command_group", "condition_group", "content", "encount_area", "encount_area_grid", "exp_table",
                  "function_group", "monster", "monster_ai_script", "monster_asset", "monster_party", "monster_set",
                  "species_group"]
# tables only one game's side is read of (tools/monsters/party_model.py; FFV has no character_status like FFI's)
MONSTER_TABLES_OF = {"ffi": ["growth_curve", "character_status"], "ffv": ["growth_curve", "job"]}
TEXT = "Assets/GameAssets/Serial/Data/Message/system_en.txt"
# -----------------------------------------------------------------------------


def steam_common_dirs():
    home = os.path.expanduser("~")
    roots = [
        os.path.join(home, ".steam", "root"),
        os.path.join(home, ".local", "share", "Steam"),
        os.path.join(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
        r"C:\Program Files (x86)\Steam",
        r"C:\Program Files\Steam",
    ]
    dirs = [os.path.join(r, "steamapps", "common") for r in roots]
    # other Steam libraries (a second drive): steamapps/libraryfolders.vdf lists them as "path" "<folder>"
    for r in roots:
        vdf = os.path.join(r, "steamapps", "libraryfolders.vdf")
        try:
            with open(vdf, encoding="utf-8", errors="replace") as f:
                for lib in re.findall(r'"path"\s+"([^"]+)"', f.read()):
                    d = os.path.join(lib.replace("\\\\", "\\"), "steamapps", "common")
                    if d not in dirs:
                        dirs.append(d)
        except OSError:
            pass
    return dirs


def detect(dirname):
    for c in steam_common_dirs():
        p = os.path.join(c, dirname)
        if os.path.isdir(p):
            return p
    return ""


def bundle_dir(game):
    hits = glob.glob(os.path.join(game, "*_Data", AA_REL))
    return hits[0] if hits else None


def ask(prompt, default):
    shown = f" [{default}]" if default else ""
    try:
        ans = input(f"{prompt}{shown}: ").strip().strip('"').strip("'")
    except EOFError:
        ans = ""
    return os.path.expanduser(ans) if ans else default


def bundles_by_base(bdir):
    """{base name: [paths]} for '<base>_assets_all_<hash>.bundle' files."""
    out = {}
    for p in glob.glob(os.path.join(bdir, "*.bundle")):
        m = re.match(r"^(.*)_assets_all_[0-9a-f]+\.bundle$", os.path.basename(p))
        if m:
            out.setdefault(m.group(1), []).append(p)
    return out


def save_png(img, dest):
    tmp = dest + ".tmp"
    img.save(tmp, format="PNG")
    os.replace(tmp, dest)


def read_text_asset(UnityPy, paths, wanted):
    """{container path: str} for TextAssets whose container path is in `wanted`."""
    found = {}
    for b in paths:
        env = UnityPy.load(b)
        for key, ref in env.container.items():
            if key in wanted:
                raw = ref.read().m_Script
                data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                found[key] = data.decode("utf-8-sig", "replace")
    return found


def extract_chara(UnityPy, game, base, paths, out_dir, log):
    """One character bundle -> PNG per Sprite + sprites.json (+ anim_info.json)."""
    kind = base[:2]
    dest = os.path.join(out_dir, base)
    os.makedirs(dest, exist_ok=True)
    meta, warn = {}, 0
    for b in paths:
        env = UnityPy.load(b)
        textures = {}
        for obj in env.objects:
            if obj.type.name == "Texture2D":
                t = obj.read()
                textures[t.m_Name] = t
        for obj in env.objects:
            if obj.type.name == "TextAsset":
                t = obj.read()
                if t.m_Name == "anim_info":
                    raw = t.m_Script
                    data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                    with open(os.path.join(dest, "anim_info.json"), "wb") as f:
                        f.write(data)
            if obj.type.name != "Sprite":
                continue
            s = obj.read()
            r = s.m_Rect
            w, h = int(r.width), int(r.height)
            # Battle poses have their own texture (full 32x32 frame, keeps the pivot exact);
            # field frames sit in a packed atlas, cut out by UnityPy at the sprite's rect size.
            tex = textures.get(s.m_Name)
            img = tex.image if tex is not None else s.image
            if img.size != (w, h):
                # Pad a trimmed cut-out back to the rect so the pivot keeps its meaning.
                from PIL import Image
                canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
                canvas.paste(img, ((w - img.size[0]) // 2, h - img.size[1]))
                img = canvas
            # sizes are fixed for the playable jobs only (buildings, vehicles and event characters vary)
            if EXPECTED.get(kind) and (w, h) != EXPECTED[kind] and re.search(r"_p\d{3}", base):
                warn += 1
                log(f"    WARNING: {base}/{s.m_Name} is {w}x{h}, expected {EXPECTED[kind][0]}x{EXPECTED[kind][1]}")
            save_png(img, os.path.join(dest, f"{s.m_Name}.png"))
            meta[s.m_Name] = {"w": w, "h": h,
                              "pivot": [round(s.m_Pivot.x, 4), round(s.m_Pivot.y, 4)],
                              "ppu": s.m_PixelsToUnits}
    with open(os.path.join(dest, "sprites.json"), "w") as f:
        json.dump({"game": game, "bundle": base, "kind": {"bc": "battle", "wp": "weapon"}.get(kind, "field"),
                   "sprites": dict(sorted(meta.items()))}, f, indent=1)
    return len(meta), warn


def extract_map(UnityPy, paths, out_dir):
    """One map bundle -> each TextAsset / Texture2D at its path below Res/Map/. Returns written paths."""
    written = []
    for b in paths:
        env = UnityPy.load(b)
        for key, ref in env.container.items():
            if not key.startswith(MAP_ROOT) or ref.type.name not in ("TextAsset", "Texture2D"):
                continue
            rel = key[len(MAP_ROOT):]
            dest = os.path.join(out_dir, *rel.split("/"))
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            o = ref.read()
            if ref.type.name == "TextAsset":
                raw = o.m_Script
                data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                with open(dest + ".tmp", "wb") as f:
                    f.write(data)
                os.replace(dest + ".tmp", dest)
            else:
                save_png(o.image, dest if dest.lower().endswith(".png") else dest + ".png")
            written.append(rel)
    return written


def tree_path(key):
    """an asset's path below .../Res/ (or below Assets/GameAssets/ when it has no Res folder)."""
    if "/Res/" in key:
        return key.split("/Res/", 1)[1]
    return key.split("Assets/GameAssets/", 1)[-1]


def extract_tree(UnityPy, paths, out_dir, strip=""):
    """Every TextAsset and Texture2D of the bundles at its own path (tree_path, minus `strip`) below out_dir:
    text as is, textures as PNG. Returns the number written."""
    n = 0
    for b in paths:
        env = UnityPy.load(b)
        for key, ref in env.container.items():
            if ref.type.name not in ("TextAsset", "Texture2D"):
                continue
            rel = tree_path(key)
            if strip and rel.startswith(strip):
                rel = rel[len(strip):]
            dest = os.path.join(out_dir, *rel.split("/"))
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            o = ref.read()
            if ref.type.name == "TextAsset":
                raw = o.m_Script
                data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                with open(dest + ".tmp", "wb") as f:
                    f.write(data)
                os.replace(dest + ".tmp", dest)
            else:
                save_png(o.image, dest if dest.lower().endswith(".png") else dest + ".png")
            n += 1
    return n


# FFI's data, whole (the generators' input for Phase 5 / 6: items, shops, maps, events, flags, text):
# each file at its game path: data/Master/*.csv, data/Message/*, data/Misc, data/BattleExtraData,
# data/Battle/MonsterAI/*.json, data/Battle/BattleScript
DATA = ["master", "message", "misc", "battleextradata", "monster_ai", "battle_script"]
# FFI's pictures that are not maps, sprites or effects: bundle (or regex) -> folder below the cache
PICTURES = [
    ("common", "ui/common"),               # FFI's menu and window graphics (7.3 menu skins)
    ("common_message", "ui/message"),      # message window parts
    ("common_title", "ui/title"),          # the whole title screen (the logo is also title_logo_en.png)
    ("common_minigame", "ui/minigame"),    # FFI's 15-puzzle (the ship's minigame)
    ("end_roll", "endroll"),               # credits text and images (6.5)
    (r"^mt_ff1_\d{3}_c\d{2}$", "extras/library"),   # bestiary / library thumbnails of FFI's monsters
    (r"^gl_ff1_c\d{3}_c\d{2}$", "extras/gallery"),  # gallery artwork
]
# FFI's field sounds (doors, chests, footsteps ...; FFV's ff0_field differs): copied as is
AUDIO = [("ff1_bgm", "ff1_bgm"), ("ff0_field", "se_ff0_field")]


def jobs_table(UnityPy, game, bmap):
    """The game's jobs from its own master data: id, English name, battle and field bundle."""
    master_paths = bmap.get("master", [])
    text_paths = bmap.get("message", [])
    files = read_text_asset(UnityPy, master_paths, {MASTER + n for n in
                            ("job.csv", "character_asset.csv", "field_character_asset.csv", "initialize_name.csv")})
    text = read_text_asset(UnityPy, text_paths, {TEXT}).get(TEXT, "")
    names = dict(line.split("\t", 1) for line in text.splitlines() if "\t" in line)
    rows = lambda n: list(csv.DictReader(io.StringIO(files.get(MASTER + n, ""))))
    field = {r["id"]: r["asset_name"] for r in rows("field_character_asset.csv")}
    battle = {}
    for r in rows("character_asset.csv"):
        battle.setdefault(r["job_id"], {})[r["character_id"]] = (r["asset_name"], field.get(r["field_character_asset_id"]))
    jobs = []
    for r in rows("job.csv"):
        per_char = battle.get(r["id"], {})
        assets = sorted({v for v in per_char.values()})
        jobs.append({"job_id": int(r["id"]), "name": names.get(r["mes_id_name"], r["mes_id_name"]).strip(),
                     "battle": sorted({a for a, _ in assets}), "field": sorted({f for _, f in assets if f})})
    pool = [names.get(r["mes_id_name"], "").strip() for r in rows("initialize_name.csv")]
    return jobs, [n for n in pool if n]


def extract_monsters(UnityPy, bmap_ffi, bmap_ffv, out):
    """FFI monsters for FFV: copy FFI's monster sprite bundles, dump both games' monster data to
    monsters/src, then run tools/monsters/gen.py on it (rows, names, AI scripts)."""
    dest = os.path.join(out, "monsters")
    sprites = os.path.join(dest, "sprites")
    os.makedirs(sprites, exist_ok=True)
    n = 0
    for base, paths in sorted(bmap_ffi.items()):
        if re.match(r"^mn_ff1_\d+$", base) and len(paths) == 1:
            shutil.copyfile(paths[0], os.path.join(sprites, base + ".bundle"))
            n += 1
    src = os.path.join(dest, "src")
    for game, bmap in (("ffi", bmap_ffi), ("ffv", bmap_ffv)):
        tables = MONSTER_TABLES + MONSTER_TABLES_OF[game]
        files = read_text_asset(UnityPy, bmap.get("master", []), {MASTER + t + ".csv" for t in tables})
        os.makedirs(os.path.join(src, game + "-master"), exist_ok=True)
        for t in tables:
            if MASTER + t + ".csv" not in files:
                raise RuntimeError(f"{game}: master table {t} not found")
            with open(os.path.join(src, game + "-master", t), "w", encoding="utf-8", newline="") as f:
                f.write(files[MASTER + t + ".csv"])
        text = read_text_asset(UnityPy, bmap.get("message", []), {TEXT}).get(TEXT, "")
        os.makedirs(os.path.join(src, game + "-text"), exist_ok=True)
        with open(os.path.join(src, game + "-text", "system_en"), "w", encoding="utf-8", newline="") as f:
            f.write(text)
        ai_dir = os.path.join(src, game + "-ai")
        os.makedirs(ai_dir, exist_ok=True)
        for b in bmap.get("monster_ai", []):
            env = UnityPy.load(b)
            for key, ref in env.container.items():
                if ref.type.name == "TextAsset" and key.endswith(".json"):
                    raw = ref.read().m_Script
                    data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                    with open(os.path.join(ai_dir, os.path.basename(key)), "wb") as f:
                        f.write(data)
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "monsters"))
    import data as mdata  # tools/monsters (bundled into the executable by PyInstaller)
    import gen as mgen
    mdata.set_root(src)
    mgen.Gen().run(dest)
    return n


def gps_points(UnityPy, bmap):
    """FFI's world-map points (gps point group 1) with their area (id, map type, English name)."""
    files = read_text_asset(UnityPy, bmap.get("master", []), {MASTER + n for n in
                            ("gps.csv", "gps_point.csv", "gps_point_group.csv", "area.csv")})
    text = read_text_asset(UnityPy, bmap.get("message", []), {TEXT}).get(TEXT, "")
    names = dict(line.rstrip("\r").split("\t", 1) for line in text.splitlines() if "\t" in line)
    rows = lambda n: list(csv.DictReader(io.StringIO(files.get(MASTER + n, ""))))
    world = next(r for r in rows("gps.csv") if r["map_id"] == "1")
    group = next(r for r in rows("gps_point_group.csv") if r["id"] == world["gps_point_group_id"])
    base, count = int(group["base_id"]), int(group["point_max"])
    areas = {r["id"]: r for r in rows("area.csv")}
    out = []
    for r in rows("gps_point.csv"):
        if not base <= int(r["id"]) < base + count:
            continue
        p = {k: int(v) for k, v in r.items()}
        a = areas.get(r["area_id"]) or areas.get(r["parent_area_id"])
        if a:
            p["area"] = {"id": int(a["id"]), "map_type": int(a["map_type"]),
                         "name": names.get(a["area_name"], a["area_name"]).strip()}
        out.append(p)
    return out


# FFI's battle effects for the new spells (FfiBattleEffects): FFV has none of these effects, and FFI's own sounds
# for them are in FFI's SE bundles (whose ff0 group differs from FFV's)
BATTLEFX = ["ef_ff1_dia", "ef_ff1_diara", "ef_ff1_diaga", "ef_ff1_diaja", "ef_ff1_invis", "ef_ff1_invisira",
            "ef_ff1_blindna", "ef_ff1_vox", "ef_ff1_nulshock", "ef_ff1_nulblaze", "ef_ff1_nulfrost", "ef_ff1_nuldeath",
            "ef_ff1_nulall", "ef_ff1_protera", "ef_ff1_focus", "ef_ff1_focara", "ef_ff1_sleepra", "ef_ff1_slowra",
            "ef_ff1_temper", "ef_ff1_saber", "ef_ff0_blind", "ef_ff0_hold", "ef_ff0_fear", "ef_ff0_scourge",
            "ef_ff0_quake", "ef_ff0_stun", "ef_ff0_kill"]
BATTLEFX_SE = ["ff0_battle_effect", "ff1_battle_effect"]
# Every other FFI battle effect goes to battlefx/ too: all ef_ff1_* (monster skills: gazes, breaths, Nuke, Ink ...,
# weapon hit sparks, Chaos's end) and FFI's ef_ff0_* that FFV lacks (Cureda, Flare / Holy on all, gazes)
EFFECT_RX = r"^ef_ff[01]_[a-z]+$"
# FFI's event effects (ef_ff1_e_NNN, screen effects of story scenes) and map effects (ef_ff1_m_NNN) -> effects/
SCENE_EFFECT_RX = r"^ef_ff1_[em]_\d{3}$"


def effect_key(address):
    """the path-table key of an effect or SE asset: SE = its file name; effect = the path below
    Effects/<Kind>/<Name>/ (e.g. Prefabs/EffectPrefab)."""
    if address.endswith(".sab"):          # SE: ...ff1_battle_effect/SWAV_ff1_se015_dia.sab.bytes
        return os.path.basename(address)
    parts = address.split("/")
    return "/".join(parts[parts.index("Effects") + 3:])


def copy_bundles(UnityPy, bmap, bases, dest, rename=lambda b: b, key=effect_key):
    """copies each bundle to dest/<name>.bundle; rows (bundle, key, address) for manifest.tsv (case kept:
    AssetBundle.GetAllAssetNames gives lower case only)."""
    os.makedirs(dest, exist_ok=True)
    rows, n = [], 0
    for base in bases:
        paths = bmap.get(base, [])
        if len(paths) != 1:
            print(f"  missing: {base}")
            continue
        name = rename(base)
        shutil.copyfile(paths[0], os.path.join(dest, name + ".bundle"))
        n += 1
        env = UnityPy.load(paths[0])
        for o in env.objects:
            if o.type.name != "AssetBundle":
                continue
            for path, _ in o.read().m_Container:
                address = os.path.splitext(path)[0]
                rows.append((name, key(address), address))
    return n, rows


def write_manifest(dest, rows):
    with open(os.path.join(dest, "manifest.tsv"), "w", encoding="utf-8", newline="\n") as f:
        for r in sorted(set(rows)):
            f.write("\t".join(r) + "\n")


def extract_battlefx(UnityPy, bmap_ffi, bmap_ffv, out):
    """Copies FFI's battle effects and SE bundles to battlefx/ (manifest.tsv: bundle, path-table key, address):
    the new spells' (BATTLEFX, required) and every other FFI battle effect FFV does not have."""
    dest = os.path.join(out, "battlefx")
    extra = sorted(b for b in bmap_ffi if re.match(EFFECT_RX, b) and b not in BATTLEFX
                   and (b.startswith("ef_ff1_") or b not in bmap_ffv))
    n, rows = copy_bundles(UnityPy, bmap_ffi, BATTLEFX + BATTLEFX_SE, dest,
                           lambda b: b if b.startswith("ef_") else "se_" + b)
    m, more = copy_bundles(UnityPy, bmap_ffi, extra, dest)
    write_manifest(dest, rows + more)
    return n, len(BATTLEFX) + len(BATTLEFX_SE), m


def extract_scene_effects(UnityPy, bmap_ffi, out):
    """FFI's event and map effects -> effects/event, effects/map (each with manifest.tsv)."""
    total = 0
    for kind, tag in (("event", "_e_"), ("map", "_m_")):
        bases = sorted(b for b in bmap_ffi if re.match(SCENE_EFFECT_RX, b) and tag in b)
        dest = os.path.join(out, "effects", kind)
        n, rows = copy_bundles(UnityPy, bmap_ffi, bases, dest)
        write_manifest(dest, rows)
        total += n
    return total


# FFIII job field sprites for the special sellers in FFI's towns (FfiMaps sellers): Magus (Time Magic), Bard
# (songs), Dark Knight (Spellblade); the mod's mapobject rows 1900 + FFIII job id (tools/maps/gen.py)
FF3_SELLERS = ["mo_ff3_p012_c00", "mo_ff3_p018_c00", "mo_ff3_p019_c00"]


def extract_mapobjects(UnityPy, bmap_ffi, out, bmap_ff3=None):
    """FFI's field sprites (people, objects, event characters, vehicles: every mo_* bundle FFI has) -> mapobject/
    with manifest.tsv; path-table key = the asset's file name (FFV: mo_ff5_n011_c00[Default_00]); the mod loads
    them as mapobject rows 1000 + FFI id (FfiMapObjects). With FFIII's install, also FF3_SELLERS."""
    bases = sorted(b for b in bmap_ffi if re.match(r"^mo_ff\d_[a-z]\d{3}_c\d{2}$", b))
    dest = os.path.join(out, "mapobject")
    n, rows = copy_bundles(UnityPy, bmap_ffi, bases, dest, key=os.path.basename)
    if bmap_ff3:
        m, more = copy_bundles(UnityPy, bmap_ff3, FF3_SELLERS, dest, key=os.path.basename)
        n += m; rows += more
    write_manifest(dest, rows)
    return n


def main():
    ap = argparse.ArgumentParser(description=__doc__,
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--ffi", help="Final Fantasy (FFI) Pixel Remaster install folder")
    ap.add_argument("--ff3", help="Final Fantasy III Pixel Remaster install folder")
    ap.add_argument("--ffv", help="Final Fantasy V Pixel Remaster install folder")
    ap.add_argument("--out", help="override output folder (default: <ffv>/BepInEx/ff1-cache)")
    args = ap.parse_args()

    print("FFV Total Replacement - FFI / FFIII asset extractor\n")

    installs = {}
    for key, given in (("ff1", args.ffi), ("ff3", args.ff3)):
        folder, exe = GAMES[key]
        path = given or ask(f"Path to your {folder} folder", detect(folder))
        if not path or not bundle_dir(path):
            sys.exit(f"ERROR: no Unity bundles found under '{path}'. Point me at the folder containing '{exe}'.")
        installs[key] = path

    # FFV's own install: the output folder, and FFV's monster data (monsters are scaled against it)
    ffv = args.ffv or (detect(FFV_DIRNAME) if args.out else None) or \
        ask("Path to your FINAL FANTASY V Pixel Remaster folder", detect(FFV_DIRNAME))
    if not args.out and (not ffv or not os.path.isdir(ffv)):
        sys.exit(f"ERROR: FFV folder '{ffv}' not found.")
    out = args.out or os.path.join(ffv, "BepInEx", "ff1-cache")
    os.makedirs(out, exist_ok=True)

    print("\nLoading UnityPy (first run can take a few seconds)...")
    import UnityPy

    bmaps = {k: bundles_by_base(bundle_dir(p)) for k, p in installs.items()}
    failures, warnings = 0, 0
    manifest = {"singles": [], "chara": {}}

    # Single assets
    for game, prefix, utype, name, outfile, size in SINGLES:
        print(f"\n- {outfile}  <-  {game} {prefix} / {utype} / {name}")
        done = False
        for b in sorted(bmaps[game].get(prefix, [])):
            env = UnityPy.load(b)
            for obj in env.objects:
                if obj.type.name != utype:
                    continue
                data = obj.read()
                if data.m_Name != name:
                    continue
                img = data.image
                if size and (img.width, img.height) != size:
                    print(f"  WARNING: size {img.width}x{img.height}, expected {size[0]}x{size[1]}")
                    warnings += 1
                save_png(img, os.path.join(out, outfile))
                print(f"  OK: {img.width}x{img.height}")
                manifest["singles"].append(outfile)
                done = True
                break
            if done:
                break
        if not done:
            print("  FAILED: asset not found")
            failures += 1

    # Character sprites + job tables
    for game, pattern in CHARA.items():
        rx = re.compile(pattern)
        bases = sorted(b for b in bmaps[game] if rx.match(b))
        game_dir = os.path.join(out, "chara", game)
        os.makedirs(game_dir, exist_ok=True)
        print(f"\n- chara/{game}: {len(bases)} bundles")
        if not bases:
            print("  FAILED: no character bundles found")
            failures += 1
            continue
        manifest["chara"][game] = {}
        for base in bases:
            try:
                n, w = extract_chara(UnityPy, game, base, bmaps[game][base], game_dir, print)
                warnings += w
                manifest["chara"][game][base] = n
                if n == 0:
                    print(f"  FAILED: {base} has no sprites")
                    failures += 1
            except Exception as e:  # keep going; report at the end
                print(f"  FAILED: {base}: {type(e).__name__}: {e}")
                failures += 1
        total = sum(manifest["chara"][game].values())
        print(f"  OK: {total} sprites")
        try:
            jobs, pool = jobs_table(UnityPy, game, bmaps[game])
            with open(os.path.join(game_dir, "jobs.json"), "w") as f:
                json.dump(jobs, f, indent=1)
            with open(os.path.join(game_dir, "names.json"), "w") as f:
                json.dump(pool, f, indent=1)
            print(f"  jobs.json: {len(jobs)} jobs, names.json: {len(pool)} names")
            if not jobs:
                failures += 1
        except Exception as e:
            print(f"  FAILED: jobs.json: {type(e).__name__}: {e}")
            failures += 1

    # FFI world map
    manifest["map"] = {}
    maps = sorted(b for b in bmaps["ff1"] if re.match(MAPS_RX, b))
    print(f"\n- map: ff1 {len(maps)} map bundles")
    nfiles = 0
    for base in maps:
        try:
            files = extract_map(UnityPy, bmaps["ff1"][base], os.path.join(out, "map"))
            manifest["map"][base] = sorted(files)
            nfiles += len(files)
        except Exception as e:
            print(f"  FAILED: {base}: {type(e).__name__}: {e}")
            failures += 1
    if "map_10010" not in manifest["map"] or not manifest["map"]["map_10010"]:
        print("  FAILED: world map map_10010 missing")
        failures += 1
    print(f"  OK: {len(maps)} bundles, {nfiles} files")

    # FFI world-map minimap
    for base in GPS:
        print(f"\n- gps: ff1 {base}")
        paths = bmaps["ff1"].get(base, [])
        n = 0
        try:
            for b in paths:
                env = UnityPy.load(b)
                for key, ref in env.container.items():
                    if key.startswith(GPS_ROOT) and ref.type.name == "Texture2D":
                        dest = os.path.join(out, "gps", *key[len(GPS_ROOT):].split("/"))
                        os.makedirs(os.path.dirname(dest), exist_ok=True)
                        save_png(ref.read().image, dest)
                        manifest["map"].setdefault(base, []).append(key[len(GPS_ROOT):])
                        n += 1
            print(f"  OK: {n} files" if n else "  FAILED: no textures")
            if not n:
                failures += 1
            pts = gps_points(UnityPy, bmaps["ff1"])
            dest = os.path.join(out, "gps", "World1", "points.json")
            with open(dest, "w", encoding="utf-8") as f:
                json.dump(pts, f, indent=1, ensure_ascii=False)
            manifest["map"].setdefault(base, []).append("World1/points.json")
            print(f"  points.json: {len(pts)} points")
            if not pts:
                failures += 1
        except Exception as e:
            print(f"  FAILED: {base}: {type(e).__name__}: {e}")
            failures += 1

    # FFI music and field sounds: copied as is (same Unity version as FFV; the mod opens a bundle with
    # AssetBundle.LoadFromFile and adds its tracks next to FFV's)
    manifest["audio"] = []
    for base, name in AUDIO:
        print(f"\n- audio: ff1 {base}")
        paths = bmaps["ff1"].get(base, [])
        if len(paths) == 1:
            dest = os.path.join(out, "audio", name + ".bundle")
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            shutil.copyfile(paths[0], dest)
            manifest["audio"].append(name + ".bundle")
            print(f"  OK: {os.path.getsize(dest) // 1024} KiB")
        else:
            print(f"  FAILED: expected 1 {base} bundle, found {len(paths)}")
            failures += 1

    # FFI's data: every master table, every text file, the monster AI and battle scripts
    print("\n- data: ff1 master tables, text, scripts")
    manifest["data"] = {}
    for base in DATA:
        try:
            n = extract_tree(UnityPy, bmaps["ff1"].get(base, []), os.path.join(out, "data"), "Serial/Data/")
            manifest["data"][base] = n
            if not n:
                print(f"  FAILED: {base}: nothing found")
                failures += 1
        except Exception as e:
            print(f"  FAILED: {base}: {type(e).__name__}: {e}")
            failures += 1
    print(f"  OK: {sum(manifest['data'].values())} files ({', '.join(f'{k} {v}' for k, v in manifest['data'].items())})")

    # FFI's other pictures: UI, title, minigame, credits, library thumbnails, gallery
    print("\n- pictures: ff1 UI, title, minigame, credits, library, gallery")
    manifest["pictures"] = {}
    for pat, folder in PICTURES:
        bases = sorted(b for b in bmaps["ff1"] if re.match(pat, b)) if pat.startswith("^") else [pat]
        n = 0
        try:
            for b in bases:
                n += extract_tree(UnityPy, bmaps["ff1"].get(b, []), os.path.join(out, folder))
        except Exception as e:
            print(f"  FAILED: {folder}: {type(e).__name__}: {e}")
            failures += 1
        manifest["pictures"][folder] = n
        if not n:
            print(f"  FAILED: {folder}: nothing found")
            failures += 1
    print("  OK: " + ", ".join(f"{k} {v}" for k, v in manifest["pictures"].items()))

    # FFI battle backgrounds: FFI's bg_ff1_NN bundles, copied as is (FFV's own layout and dependency; the mod
    # registers them as backgrounds 1000 + NN, FfiBattleBg)
    print("\n- battlebg: ff1 bg_ff1_*")
    bgs = sorted(b for b in bmaps["ff1"] if re.match(r"^bg_ff1_\d+$", b) and len(bmaps["ff1"][b]) == 1)
    if bgs:
        os.makedirs(os.path.join(out, "battlebg"), exist_ok=True)
        for b in bgs:
            shutil.copyfile(bmaps["ff1"][b][0], os.path.join(out, "battlebg", b + ".bundle"))
        manifest["battlebg"] = [b + ".bundle" for b in bgs]
        print(f"  OK: {len(bgs)} backgrounds")
    else:
        print("  FAILED: no bg_ff1 bundles found")
        failures += 1

    print("\n- battlefx: ff1 battle effects and their sounds")
    ffv_bmap = bundles_by_base(bundle_dir(ffv)) if ffv and bundle_dir(ffv) else {}
    got, want, extra = extract_battlefx(UnityPy, bmaps["ff1"], ffv_bmap, out)
    print(f"  {'OK' if got == want else 'FAILED'}: {got}/{want} spell bundles, {extra} more FFI battle effects")
    if got != want:
        failures += 1
    manifest["battlefx"] = got + extra

    print("\n- effects: ff1 event and map effects")
    try:
        n = extract_scene_effects(UnityPy, bmaps["ff1"], out)
        manifest["effects"] = n
        print(f"  OK: {n} bundles" if n else "  FAILED: none found")
        if not n:
            failures += 1
    except Exception as e:
        print(f"  FAILED: effects: {type(e).__name__}: {e}")
        failures += 1

    print("\n- mapobject: ff1 field sprites as bundles (people, objects, event characters, vehicles)")
    try:
        n = extract_mapobjects(UnityPy, bmaps["ff1"], out, bmaps.get("ff3"))
        manifest["mapobject"] = n
        print(f"  OK: {n} bundles" if n else "  FAILED: none found")
        if not n:
            failures += 1
    except Exception as e:
        print(f"  FAILED: mapobject: {type(e).__name__}: {e}")
        failures += 1

    # FFI opening (sc_e_0001 is in the world map's files): what its system calls show
    #   map/Map_Near/map_near_opening/bg_near_sandstorm.png   sandstorm overlay
    #   opening/skybox/*.png       FFI's world skybox textures (dark + normal; FFV's world_skybox bundle has the
    #                              same internal name, so the textures are exported, not the bundle)
    #   opening/ef_ff1_e_015.bundle  the crystal effect (screen effect entity 144; FFV has no such bundle)
    #   opening/ffi_effects_{meshes,textures}.bundle  what the effect bundle depends on
    #   opening/messages.tsv       MSG_OP_01..08 (English)
    print("\n- opening: ff1 sandstorm, skybox, crystal effect, text")
    try:
        n = 0
        n += len(extract_map(UnityPy, bmaps["ff1"].get("map_near_opening", []), os.path.join(out, "map")))
        sky = os.path.join(out, "opening", "skybox")
        os.makedirs(sky, exist_ok=True)
        for b in bmaps["ff1"].get("world_skybox", []):
            env = UnityPy.load(b)
            for key, ref in env.container.items():
                if ref.type.name == "Texture2D" and "Map_10010" in key:
                    save_png(ref.read().image, os.path.join(sky, key.rsplit("/", 1)[-1].split(".")[0] + ".png"))
                    n += 1
        eff = bmaps["ff1"].get("ef_ff1_e_015", [])
        if len(eff) == 1:
            shutil.copyfile(eff[0], os.path.join(out, "opening", "ef_ff1_e_015.bundle"))
            n += 1
        # its meshes and textures live in FFI's shared effect bundles (CABs FFV does not have; the shader CAB
        # is the same in both games): copied whole, loaded before the effect bundle
        for base in ("effects_meshes", "effects_textures"):
            src = bmaps["ff1"].get(base, [])
            if len(src) == 1:
                shutil.copyfile(src[0], os.path.join(out, "opening", "ffi_" + base + ".bundle"))
                n += 1
            else:
                print(f"  WARN: ff1 {base}: {len(src)} bundles")
        msgs = {}
        for b in bmaps["ff1"].get("message", []):
            env = UnityPy.load(b)
            for key, ref in env.container.items():
                if key.endswith("story_mes_en.txt") or key.endswith("story_mes_en"):
                    raw = ref.read().m_Script
                    data = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                    for line in data.decode("utf-8-sig", "replace").splitlines():
                        k, _, v = line.partition("\t")
                        if k.startswith("MSG_OP_"):
                            msgs[k] = v
        with open(os.path.join(out, "opening", "messages.tsv"), "w", encoding="utf-8") as f:
            for k in sorted(msgs):
                f.write(f"{k}\t{msgs[k]}\n")
        manifest["opening"] = n + len(msgs)
        print(f"  OK: {n} files, {len(msgs)} messages" if n >= 3 and len(msgs) == 8 else f"  FAILED: {n} files, {len(msgs)} messages")
        if n < 3 or len(msgs) != 8:
            failures += 1
    except Exception as e:
        print(f"  FAILED: opening: {type(e).__name__}: {e}")
        failures += 1

    # FFI monsters (scaled against FFV's own monsters)
    print("\n- monsters: ff1 mn_ff1_* + FFI / FFV monster data -> rows, names, AI")
    if ffv and bundle_dir(ffv):
        try:
            n = extract_monsters(UnityPy, bmaps["ff1"], bundles_by_base(bundle_dir(ffv)), out)
            manifest["monsters"] = {"sprite_bundles": n}
            print(f"  OK: {n} sprite bundles")
        except Exception as e:
            print(f"  FAILED: monsters: {type(e).__name__}: {e}")
            failures += 1
    else:
        print("  FAILED: FFV install not found (needed to scale the monsters); pass --ffv")
        failures += 1

    with open(os.path.join(out, "manifest.json"), "w") as f:
        json.dump(manifest, f, indent=1)

    print(f"\nOutput: {out}")
    if failures:
        print(f"Finished with {failures} failure(s), {warnings} warning(s).")
    else:
        print("Done." if not warnings else f"Done with {warnings} warning(s).")
    sys.exit(1 if failures else 0)


if __name__ == "__main__":
    main()
