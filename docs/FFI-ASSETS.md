# FFI assets: what the extractor pulls (2026-12-11)

FFI has 821 asset bundles. 560 exist only in FFI, and 223 more share an FFV name but hold different content. That
leaves 38 identical in both games, mostly engine bundles. Everything FFI has that FFV lacks is listed here.
`tools/extractor/ff1_extract.py` writes it to `BepInEx/ff1-cache/`. A full run takes about 40 s and writes
about 210 MB.

## Extracted

| What | FFI bundles | Cache folder | Format | Used by / for |
|---|---|---|---|---|
| Title logo, whole title screen | common_title | `title_logo_en.png`, `ui/title/` | PNG | title (in use); title skin |
| Party job sprites, battle + field | bc_ff1_p001–012, mo_ff1_p0NN_c00 | `chara/ff1/` | PNG + sprites.json + anim_info.json | job sprites (in use) |
| NPC field sprites | mo_ff1_nNNN_cNN (54) | `chara/ff1/` | same | 5.2 NPCs |
| Buildings and map objects | mo_ff1_bNNN_cNN (54) | `chara/ff1/` | same | world buildings (b030–035 in use); 5.2 doors, chests ... |
| Event characters | mo_ff1_eNNN_cNN (8) | `chara/ff1/` | same | 6.3 events |
| Vehicles | mo_ff1_vNNN_cNN (4: ship, canoe, airship ...) | `chara/ff1/` | same | 3.4 vehicles |
| Battle weapons | wp_ff1_*_cNN (40: swords, knives, staves, axes, hammers, katanas, nunchaku, fist ...) | `chara/ff1/` | same | fist (in use); 6.1 equipment |
| FFIII job sprites | bc_ff3_* / mo_ff3_* | `chara/ff3/` | same | job sprites (in use) |
| Job and name tables | master | `chara/<game>/jobs.json`, `names.json` | JSON | new game (in use) |
| Every map | map_NNNNN (46: world, towns, castles, dungeons, floors), map_far_* / map_near_* (event backgrounds, opening), nighteffect, map_common, map_script | `map/` (path below Res/Map/) | tilemap / attribute / collision / entity / script JSON, PNG | world (in use); 5.1 map import, 6.3 events |
| World minimap and points | world1, master | `gps/World1/` | PNG, points.json | minimap (in use) |
| Music | ff1_bgm | `audio/ff1_bgm.bundle` | bundle as is | music (in use) |
| Field sounds (doors, chests, footsteps ...) | ff0_field (FFV's differs) | `audio/se_ff0_field.bundle` | bundle as is | 5.2 / 6.3 |
| Battle backgrounds | bg_ff1_01–31 | `battlebg/` | bundles as is | backgrounds (in use) |
| Spell effects + battle sounds | 27 effects, ff0 / ff1_battle_effect | `battlefx/` + manifest.tsv | bundles as is | new spells (in use) |
| Every other battle effect | all ef_ff1_* (monster skills: gazes, breaths, Nuke, Ink, Snort ...; weapon hit sparks; Chaos's end), FFI-only ef_ff0_* (Cureda, Flare / Holy on all, gazes) — 44 | `battlefx/` (same manifest) | bundles as is | monster skill effects, 6.1 weapon hits, 6.5 |
| Event and map effects | ef_ff1_e_NNN (17), ef_ff1_m_NNN (9) | `effects/event/`, `effects/map/` + manifest.tsv | bundles as is | 6.3 events, 5.2 |
| Opening extras | map_near_opening, world_skybox, ef_ff1_e_015, effects_meshes / textures | `opening/` | PNG, bundles, messages.tsv | opening (in use) |
| Monsters | mn_ff1_NNN (58) + master + AI | `monsters/` | bundles, generated rows / AI | monsters (in use) |
| All master data | master (91 tables: items, weapons, armor, shops, maps, events, flags ...) | `data/Master/` | CSV | 5.3 shops, 5.4 treasure, 6.1 items, 6.2 flags |
| All text | message (48 files: system, story, every language) | `data/Message/` | TSV text | 6.2 dialogue and system text |
| Monster AI, battle script, extra data | monster_ai, battle_script, battleextradata, misc | `data/Battle/...`, `data/BattleExtraData/`, `data/Misc/` | JSON / text | monsters (copy in monsters/src), reference |
| Menu and window graphics | common (220), common_message (15) | `ui/common/`, `ui/message/` | PNG | 7.3 menu skins |
| 15-puzzle minigame | common_minigame | `ui/minigame/` | PNG | the ship's minigame (not planned yet) |
| Credits | end_roll (14 text files, 2 images) | `endroll/` | text, PNG | 6.5 ending and credits |
| Library thumbnails | mt_ff1_NNN_cNN (124) | `extras/library/` | PNG | bestiary entries for FFI monsters (not planned yet) |
| Gallery artwork | gl_ff1_cNNN_cNN (59) | `extras/gallery/` | PNG | extras (not planned yet) |

## Not extracted, and why

- Engine and UI prefabs that differ only as builds of the same engine: key_* / touch_* (UI layouts), scene_*,
  chara_field, chara_battle, map_world, map_ui, map_filter_shader, effect_prefabs, shaders, vfx, pad, option,
  soundplayer, script_editor_*, sandbox, assetspath, the built-in shader bundle. FFV's own copies run the game.
- ef_ff0_* that both games have, and ff1–ff3_se: same names, and FFV's copies work (e.g. Fira, Thundaga in use).
  ff1_battle_effect is copied anyway, for FFI's spell sounds.
- ui_icons: FFV's set covers it (the icon tags in text are the same).
- key_minigame / touch_minigame: the minigame's UI prefabs; its pictures are in `ui/minigame/`.

## Notes

- 1740 files the mod already used came out byte-identical after the change; the battlefx manifest keeps its 413
  rows, plus 335 rows for the extra effects.
- Bundles copied "as is" are loaded with `AssetBundle.LoadFromFile`. Two copies of one bundle cannot be open at
  once, so `FfiDeps` opens FFI's shared effect meshes and textures once for every effect.
- The executable (`tools/extractor/build.sh` → `dist/ff1-extract`) produces the same output as the script.
