# Phase 6 plan: flags, events, story chain, ending

Detailed plan for MASTER-PLAN Phase 6 (written 2026-12-12). Each stage ends with a build, an autotest and a push.
The status of each stage is kept here and mirrored in MASTER-PLAN.

## What the recon found (2026-12-12)

- **Scripts.** FFI has 556 event scripts in its map packages, and they use FFV's script format.
  - By kind: map 135, e 96 (story events), t 86 (treasure), npc 84, g 50 (gimmicks), enc 32 (forced battles),
    war 29 (warps), hol 20 (holes / teleports), sty 7 (inns), itm 6, chu 6, and five one-offs.
  - The vocabulary is small. The common mnemonics are SetPuppet, PlayAnim, Call, Move, Wait, Msg, Hide, Branch,
    SetPos, SysCall, Show, PlaySE, Fade, SetEntities, Orient, SetFlag, MoveTo, ChangeMap, Encount and TreasureBox.
  - FFV's interpreter is shared across the Pixel Remasters and already runs FFI's opening, inns and churches.
- **Ids inside scripts that must become ours:**
  - Flags:
    - ScenarioFlag1 0–49 (50 flags);
    - ScenarioFlag4 133–159 (27);
    - in SetFlag only: TreasureFlag1 0–20, TreasureFlag2 244–508, TreasureFlag3 1–8.
  - Branch tests ScenarioFlag1, MapLocalVariable or MessageSelection.
  - Items: GetItem, UseItem and TreasureBox name FFI content ids (key items 45–59, Excalibur 92). They become
    ours through FfiItemRows.ContentMap.
  - Battles: Encount and EncountBoss name an FFI monster party, which becomes 1000 + id. The script to continue
    with is named in sValues and keeps FFI's name.
  - Already remapped by FfiScripts: maps, sounds, music, text and gil tags.
- **System calls (SysCall).** FFI-only ones:
  - MapEntryRoofControl (155 uses) and "roof open" (23): FFI's roofs;
  - vehicles: get ship, canoe, airship; submarine dive / rise;
  - the four crystals lighting;
  - class change; the Caravan and Bottled Faerie shops; the observatory view;
  - the opening and ending messages and the staff roll.
- **Who appears is decided by scripts.** Entity properties carry no flag conditions. Each map's `sc_map_*`
  entry script shows, hides or swaps entity sets (SetEntities `ev_e_*`) by flags. FfiMaps drops the `ev_e_*`
  sets and every script except inns and churches today.
- **Text** is done: all of FFI's story and system text loads as `MSG_FF1_*` (FfiMaps.Messages).

## Decisions (from the plan's rules)

1. **FFI's story, events and text as they are**, translated id by id (rule 1: add, never overwrite). FFV's
   pacing is not imposed. This closes the open decision "How closely to follow FFI's story text".
2. **FFI flag block.** FFI's flags move into a block of our own, never FFV's indices. Size and place come from a
   runtime probe (stage 1). The first choice is ScenarioFlag4 above FFV's use. The milestones (224–228) stay
   where they are and are set by the crystal events.
3. **One translator.** `FfiScripts.Remap` handles every id-bearing operand. A script runs once its kind is
   allowed. Kinds are enabled one at a time, each with a test.
4. **FFI-only system calls** are added to FFV's SystemCallTable under FFI's names (as the opening's are). Each one
   does the nearest FFV thing (vehicles through FFV's transportation data, crystals by setting the milestone).
5. **FFV's party scripts** (JoinButz…, SaveCorps / RestoreCorps) never run on the FFI party. FFI's scripts don't
   contain them; a guard logs and skips them if one is reached in FFI mode.
6. **Summon story rewards** (ITEMS.md decision 7), given with the crystal or boss event's message:
   - Lich (Earth) → Odin (Lv4);
   - Marilith (Fire) → Carbuncle (Lv4);
   - the Sunken Shrine's mermaids → Syldra (Lv4);
   - Bahamut's class change → Bahamut;
   - Kraken (Water) → Leviathan (Lv5);
   - Tiamat (Wind) → Phoenix (Lv5).

## Stages

### Stage 1: flag block and translator core (6.2) — DONE
Result: scenario flags are one 1024-bit space (ScenarioFlag1 n = bit n, ScenarioFlag2 n = bit 256 + n ...).
FFV's 2630 map scripts use bits 0–448, ScenarioFlag3 0–15 and ScenarioFlag4 126–233, so the milestones (which
were in ScenarioFlag4 224–228, bits FFV uses) moved to ScenarioFlag3 224–228, and FFI's flags went to
ScenarioFlag3 64–255 (FfiFlags). `TreasureBox` takes the chest's entity id (no remap); EncountBoss takes
(party, cell x, cell y). An offline audit of all 556 scripts finds no unmapped flag; every GetItem / UseItem
content is in ContentMap.

- Probe: the size of each DataStorage category, and which ScenarioFlag indices FFV's own scripts use (scan
  FFV's map packages at runtime, log only).
- Registry: FFI ScenarioFlag1 n and ScenarioFlag4 n each map to a fixed offset in our block. FFI's
  script-set TreasureFlags map into kTreasureFlag2 / 3 above FFV's use, or into our treasure block (300+). The
  mapping goes in MASTER-PLAN section 5.
- `FfiScripts.Remap`:
  - SetFlag / Branch flag categories and indices;
  - GetItem / UseItem / TreasureBox content;
  - Encount / EncountBoss party.
- Test: the Remap of every FFI script runs offline without unknown ids. Run it as a generator-side check
  (python mirror) that lists anything not mapped.

### Stage 2: map entry scripts and entity sets (6.3) — DONE
Result: map rows name map_script 1000 + FFI's (the rows are added by FfiMaps), `sc_map_*` run through Remap, the
entity sets are kept (trimmed like the default entities), MapEntryRoofControl and 屋根(開く) are no-ops
(FfiSysCalls; the roofs themselves are FfiRoofs, by the party's level, since stage 5). The sellers take ids from 9000 so the entity sets never meet them. The test log `[FLAGS]` shows FFI's
flags as they change. Tested: Castle Cornelia (1002, 1003), Corneria (1004, its people from the entity set) and
the Marsh Cave (1073) load; their entry scripts set FFI's visit flags (ScenarioFlag4 143, 144, 153). The
key-item marks moved to treasure bits 960–1000, because FFV's engine sets bit 900 itself.

- Keep the `ev_e_*` entity sets: their people go through PersonEntity, their scripts are remapped.
- Allow `sc_map_*`. MapEntryRoofControl and "roof open" become system calls: the nearest FFV roof behaviour,
  or a no-op that lets the script continue.
- Test: Corneria and Castle Cornelia load, with the right people and no hang.

### Stage 3: people and plain events (6.3) — DONE
Result: every FFI script is served (`sc_*`, remapped), with its row: 10000 + FFI's id, and 13000 on for the
scripts FFI's table leaves out (176 after-battle and follow-on scripts; FFV's interpreter finds a script by name in
the table). Triggers (object type 2), chests, inspect objects and effects keep their scripts. FFV's ReserveScript
refuses FFI's after-battle scripts (cause not known), so a Harmony finalizer sets the reserve itself (FFI's names
only). An FFI system call with no handler yet gets a stand-in that logs once and lets the script go on.
Tests (`RUNSCRIPT`, which runs the script through FFV's own event path, `RUNPRESS`, `CAST=STRONG,WEAK`): the inn's
old man in Corneria talks (Yes / No); the Marsh Cave's guarded chest fights Anacondas, then gives the Silver
Armlet; the Crown event fights the Piscodemons, gives the Crown and sets FFI's ScenarioFlag1 10; an Ice Cavern
hole drops the party to the floor below (1088 → 1091) and that floor's entry script runs. No stand-in was reached.

- Allow `sc_npc_*`, `sc_t_*` (treasure guarded by a battle), `sc_g_*`, `sc_war_*`, `sc_hol_*`, `sc_enc_*`,
  `sc_itm_*`, `sc_dwa_*`, `sc_tp_*`, `sc_telepor_cache`.
- Forced battles (object type 2) and FFI's warp tiles kept.
- Test: a scripted person talks; a guarded chest fights, then gives its item; a warp tile works.

### Stage 4: vehicles (3.4, needed by the story) — DONE
Done so far (FfiVehicles): the world's transportation layers are FFI's in FFV's group order (1 walk, 2 ship,
6 airship; rivers join the walk layer once FFI's canoe flag, ScenarioFlag1 22, is set); FFI's ship and airship
are new rows 1004 / 1003 (copies of FFV's 2 / 7 with FFI's landing groups 1002 / 1001 and release flags 923 /
922); 船の入手 / 飛行船の入手 become SetVehicle at FFI's spots (Pravoka's pier (203, 146); the desert (212, 230));
the canoe and submarine calls are no-ops. Tested: the pirate event in Pravoka places the ship in the pier.
Boarding (fixed): SetVehicle stores a vehicle at the z of the layer the party is on when it runs (z 249 in
Pravoka); on the world map the party walks at z 149, and FFV's interactive-target search only offers vehicles on
the party's layer. A postfix on FFV's SetVehicle instruction moves FFI's vehicles on map 1001 to z 149. The ship
row also had FFV's start_takeoff script 64 (sc_e_0024, an FFV event FFI mode does not serve): boarding hung at
transport -1; FFI's rows have no takeoff / landing scripts, so 1003 / 1004 have none either. FieldSprites stands
aside while the party rides (it painted FFI's walking sprite over the ship). Tested: the pirate event, then the
party walks down Pravoka's dock onto the ship, boards and sails out of the pier (also steered by hand).
Landing: leaving the ship is a step onto a cell FFV's walk group (transportation_group 1) allows, and that group
has no FFI dock attribute (1); boarding likewise needs the party's cell in the ship's landing group. Decision: no
FFV row changes; FFI's world is served with its 54 dock cells as attribute 6 (walkable in group 1, not sailable,
unused on FFI's world, same foot_information as 1 had), and landing group 1002 lists 6. Tested: board at Pravoka's
dock, sail out and back, land on the dock, walk into Pravoka; a plain shore (3) refuses the ship.
Airship: boards with Action while standing on it, flies over everything, lands only on plains (4: CanLand refuses
the dock, shore, sea, forest), re-boards with Action. Vehicles play FFI's music (ship bgm 4, airship 76 as
1004 / 1076, FfiMusic). Tested with VEHICLE=1003:203:144 outside Pravoka.
Canoe: with FFI's ScenarioFlag1 22 the served world layer adds the rivers to walking; the world map in memory
keeps the layer it loaded, which matches the game (the canoe is given in Crescent Lake: walking out reloads the
world). On a river cell (FFI attributes 10-12) FieldSprites shows FFI's canoe sprite (mo_ff1_v102_c00); the ship and airship show FFI's sprites too (mo_ff1_v008_c00, mo_ff1_v001_c00: ridden, and parked, matched to the owned-vehicle list by tile), swapped by pose name, and the flying shadow (BirdView/AirShipShadowSprite) shows FFI's Shadow_00..02. Tested: flag set in Crescent Lake, out of town, through the
river south of it; without the flag the party stops at the bank.
World objects: FFI's vehicle ids in target / talk_target_transportation_ids become ours (2 canoe -> 1,
3 -> 1003, 4 -> 1004): 27 lists in entity_default; Castle Cornelia still enterable.
Found: the world map serves no entity sets except the opening's, and runs no entry script (its map row has
script 0). The sets that name the ship (ev_e_0006 / 0007 / 0015 / 0016 / 0025 / 0026 / 0036: pirate ship,
canal, airship) come with FFI's world entry script: stage 5, step 0. RemapTargets is ready for them.
Result: stage 4 DONE.

### Stage 5: story chain (6.4), in FFI's order, each segment tested with a start-map test
0. The world map's entry script (FFI's sc_map_10010) and entity sets (ev_e_*), served by WorldMap like FfiMaps
   serves the others' (vehicle ids through FfiVehicles.RemapTargets); the world events hang on them. **DONE**:
   map_script 1051 = sc_map_10010 on map 1001's row; its 7 entity sets (the opening keeps its own ev_e_0005) are
   trimmed as entity_default, with their triggers, people / props and effects made as the towns' (FfiMaps.WorldObject:
   ev_e_0025's FFI asset 199 had stopped the world map from loading); its 14 other scripts are remapped.
   Tested: no flags -> ev_e_0005; S1:6, S1:7 -> the bridge puppet, then ev_e_0007; a new game's opening still ends
   outside Corneria. Not shown: ev_e_0025's rising-airship prop and sand clouds (no map-object asset for them).
Recon (2026-12-13): FFI has 96 sc_e_* story scripts. Every sc_* script already runs (FfiScripts.Allowed), so each
segment is played from a start-map test (RUNSCRIPT / PATH_KEYS with FLAGS for the state before it). For each one
the test checks that the flags it sets are set (FfiFlags), the items are given, the battle starts and comes back,
and no "[SCRIPTS] FFI system call ... not done yet" warning or exception appears. A segment is DONE when that holds.
The system calls still missing (stand-ins that log and move on) are built in the segment that first needs them.

1. **Garland → princess → bridge.** **DONE** (2026-12-13): Garland's battle (EncountBoss 1350) -> S1:2, back to the
   castle (S1:3); the Lute (Lute#6045, S1:5); the bridge chain (sc_e_0005 -> world sc_e_0005_1 -> map 1121
   sc_e_0005_2 -> castle sc_e_0005_3: S1:4, S1:6, AutoSave refused under tests); the bridge trigger (world point 101)
   -> the prologue on map 1124 -> S1:7. Fixed on the way: OpeningGate skipped every arrival script on the world
   map, a ChangeMap's reserved script included (now only an arrival with no reserved script, ReserveNextScript);
   FFI's far backgrounds (map_far_map_40001 / 40003, map_far_sc_e_0050, map_far_background) are served as
   <group>_ff1 (map 1124 never finished loading without its backdrop); プロローグメッセージ = FfiPrologue (the six
   paragraphs of MSG_PRL_01, faded like the opening's lines). 水面固定 / 水面固定解除 are no-ops (look not compared).
   Plan as written: Chaos Shrine (Map_30011): sc_e_0003 (battle 350, Garland), sc_e_0003_2
   (S1:2). Castle Cornelia (Map_20011): sc_e_0002 / 0002_1 (princess returns, S1:1), 0003_3 (S1:2, 3),
   0004_1 / 0004_2 (Lute, item 45, S1:5), 0005_3 / 0005_7 (S1:4, 6), 0014 (chest, S1:14). The bridge cutscene:
   Map_20170 sc_e_0005_2 / 0005_6 (991 instructions; new calls 水面固定 / 水面固定解除, water surface lock: no-op
   unless the look needs them), then the world's 0005_1 / 0005_5 and the prologue (Map_40001 sc_e_0006_1,
   プロローグメッセージ: FFI's title crawl after the bridge, built like the opening's messages).
2. **Pravoka's pirates → ship.** Map_20040 sc_e_0009 / 0009_2 (battle 349, S1:9, ship). Already played
   (stage 4); then the world's sc_e_0006 / 0006_3 (S1:7).
3. **Elfheim / Matoya / Western Keep.** DONE. The Marsh Cave (1075) sc_e_0010 (battle 88 -> Crown, S1:10);
   Matoya (1012): sc_e_0007 by a real walk through her door (ToBottom, roofs off, the trigger: S1:8), sc_e_0012
   (Crystal Eye -> Jolt Tonic, S1:12); Elfheim castle (1032) sc_e_0013 (the prince wakes: Jolt Tonic -> Mystic
   Key, S1:13, the set ev_e_0015); all also untraced; the Western Keep (1033) sc_e_0011: the king laughs, Astos shows himself (his transformation effect),
   battle 1348 -> sc_e_0011_2: Crystal Eye, S1:11 (untraced, no exception). Fixes on the way: FFI's event effects
   (ef_ff1_e_*, effects/event) load as map objects (16 rows; the opening's ef_ff1_e_015 stays the opening's);
   one FFI bundle can be several mapobject ids (the "!" mark: 153, 155..159), all kept; a visible inspect
   object (the Earth Cave's tablets) gets its sprite row, an invisible blocker stays; FfiRoofs: FFI's roof layers
   (UpperLayer / CeilLayer hidden in the Tiled data, 24 maps: castles, the keep, shrines, caves) draw only while
   the party is outside a room (z < 200), so the throne room is no longer black inside. Astos's spoils (gil 1,
   exp 1) follow MONSTERS.md's rank mapping: FFV's bosses give next to no exp or gil, so 10 of FFI's 12 bosses do too.
   屋根(開く) stays a no-op: a real entry passes the door's ToBottom first, and FfiRoofs follows the level.
   Plan as written: Map_20031 sc_e_0007 (S1:8), sc_e_0012 (Jolt Tonic -> Mystic Key, S1:12);
   Map_20081 sc_e_0011 (battle 348, Astos), 0011_2 (Crystal Eye, S1:11); Map_30021 sc_e_0010 (battle 88),
   0010_1 (chest, S1:10); Map_20071 sc_e_0013 (S1:13).
4. **Melmond / Earth → Lich.** **DONE** (2026-12-13). Map_30031 sc_e_0016 (battle 347, Vampire), 0016_2 (S1:16), 0017 (chest, S1:17),
   0020 (S1:20), sc_e_0021 (battle 345, Lich), 0021_2 (S1:21, 黄色クリスタル点灯). Map_30041 sc_e_0018 (Sage, S1:18),
   Map_20101 sc_e_0019 (S1:19). **New call:** the crystal lighting calls set the milestone (JobSystem.Milestone)
   and give the summon (decision 6), with FFI's crystal message; Earth -> Odin.
   FfiCrystals does the four crystal calls (Earth -> Odin 439, Fire -> Carbuncle 437,
   Water -> Leviathan 441, Wind -> Phoenix 440) and クラスチェンジ (Bahamut milestone, Bahamut 442): milestone, summon
   (AddOwnedMagic), a "Learned <summon>!" notice (MSG_SYSTEM_057) for 3 s. Tested: Lich sc_e_0021 traced and
   untraced -> S1:21, milestone Earth, Odin, the tier-1 jobs released. Found on the way: B5 keeps its roof copy
   visible (FfiRoofs now also detects a roof copy by its tiles: 60% are a lower layer's tile + 496..528); a scene's
   party stand-ins each get their own member's sprite (they all got the leader's), checked every frame through
   residentPartyEntityList; RUNAT places the party through FieldEntity.Init (cell and level, not just the transform).
   Tested (untraced): Vampire sc_e_0016 -> battle 347 -> sc_e_0016_2 -> S1:16; Star Ruby sc_e_0017 -> S1:17; the
   giant sc_e_0018 (Titan's Tunnel 1081) -> S1:18; Sarda sc_e_0019 (1040) -> Earth Rod, S1:19; the tablet sc_e_0020 by
   talking to it (B3's entry script sets ev_e_0020 at S1:19) -> S1:20; Lich -> S1:21. The Titan's Tunnel's copy
   layer is a dimmed cave with the treasure room drawn in, not a roof with black rooms; its passages are dark in the
   base tiles too, so the roof rule (copy on while the party is on the upper level) is left as it is.
5. **Canal, canoe, Gulg → Marilith.** World sc_e_0015_1 (canal opens), Map_20051 sc_e_0015 / 0015_2 (Nitro Powder,
   S1:15); Map_20110 sc_e_0022 (canoe, S1:22: done in stage 4); Map_30051 sc_e_0023 (battle 344, Marilith),
   0023_2 (S1:23, 赤色クリスタル点灯: Fire, Carbuncle).
   **DONE** (2026-12-13). Tested untraced: Nerrick sc_e_0015 -> the world's canal scene sc_e_0015_1 -> back in the
   Dwarf Cave sc_e_0015_2 -> S1:15; the ship sails through the canal cell (95,157) with S1:15 and stops at it
   without (FFV's own type-19 collision objects: land-only before, sea-only after); Marilith sc_e_0023 -> battle 344
   -> sc_e_0023_2 -> Fire, Carbuncle, S1:23 (screenshot burst: the members look left, raise their hands, walk into
   the leader). Found: FFI's scenes play FFI's party animations (front_stop, right_hand_up, banzai, look_down,
   crystal_revival...; 16 scripts), which FFV's party asset lacks, and a PlayAnim on a missing name stops the scene
   untraced. FieldSprites gives the party and the stand-ins a copy of their animation asset with FFI's animations
   added (from the group's anim_info.json): not as custom anims, which a scene's script replaces with its own list.
6. **Ice Cavern → airship.** Map_30061 sc_e_0024 (battle 312), 0024_2 (Levistone, S1:24); world sc_e_0025_*
   (airship rises, S1:25; 飛行船の入手 is SetVehicle already); Map_20180 sc_e_0025_1 / 0025_3.
   **DONE** (2026-12-13). Tested untraced: Evil Eye sc_e_0024 -> battle 312 -> sc_e_0024_2 -> Levistone, S1:24;
   the desert sc_e_0025 -> Map_20180 sc_e_0025_1 -> world 0025_2 -> Map_20180 0025_3 -> world 0025_4 -> airship
   (1003) parked in the desert, S1:25 (four map changes in one run). The Ice Cavern's pitfalls (sc_hol_*) drop
   the party as in FFI (seen when a test walked onto one).
7. **Citadel of Trials → Bahamut.** Map_30071_1 sc_e_0046 (the old man's warp, S1:44), Map_30071_3 sc_e_0047
   (the Rat's Tail chest, S1:45); Map_20121 sc_e_0048 (S1:46, **new call** クラスチェンジ: sets the Bahamut
   milestone, which promotes the sprites and lifts the job cap (JobSystem, NewCharacters.Promote), and gives
   Bahamut). (sc_e_0026 in Map_30091 is the robot's Warp Cube: segment 9.)
   **DONE** (2026-12-13). Tested untraced, by walking and pressing Action as a player would: the old man (map 1093,
   from 23:22 Upper) warps the party to the statue hall, S1:44; the Rat's Tail chest (map 1095, from 27:30) ->
   Rat's Tail in the bag, S1:45; the class change sc_e_0048 -> Bahamut, summon 442, sprites promoted, S1:46.
   Found: a scene's own animation that ends on a frame of FFV's sheet (sc_e_0046's "\rbow", played once) left
   the player drawn as Bartz; FieldSprites now swaps such a held frame by name when a re-apply doesn't replace
   it. The early finish of a script test also waits for the party stand-ins to go and the player to show (the
   class change handed back the Player state at 1.4 s, mid-scene).
8. **Onrac → Sunken Shrine → Kraken.** Map_20130 sc_e_0030 / 0031 / 0032_1 (submarine, calls already no-ops);
   Map_30081 sc_e_0031_1 (S4:134), 0032, 0033 (chest, S1:31), sc_e_0036 (battle 343, Kraken), 0036_2 (S1:34,
   青色クリスタル点灯: Water, Leviathan); the mermaids' Syldra (Map_30081 people). Map_20141 sc_e_0027 (**new
   calls** 妖精の瓶ショップ / キャラバンショップ: the Caravan as an FFV shop of our own product group, the Bottled
   Faerie sale included).
   Caravan **done** (2026-12-13): FfiCaravan opens FFV's shop through FFV's own helper (SystemCall.Current.
   OpenShopCommon) with groups 1037 (Bottled Faerie, limit 1) and 1038 (the four tonics), generated by
   tools/items/gen.py. Tested by talking across the counter: one bottle bought (12000 gil), a second refused,
   the shop closed, ScenarioFlag1 27 on (set by FFI's native shop, so by ours), T3:2 by the script; with S1:27 the
   next talk opens the tonics. Found: FFV's shop keeps purchase limits against normal items only, and
   OwnedItemClient.HasItem / HasImportantItem said false for our key item: the bag is counted directly.
   Segment 8 **DONE** (2026-12-13). Tested untraced by talking / pressing Action as a player: the Onrac woman
   sc_e_0030 -> S1:30; the barrel submarine sc_e_0031 -> dive -> Sunken Shrine (map 1098) sc_e_0031_1, S4:134;
   back up sc_e_0032 -> Onrac; the Slab chest sc_e_0033 -> Rosetta Stone, S1:31; Kraken's orb sc_e_0036 ->
   battle 343 -> sc_e_0036_2 -> Water, Leviathan, S1:34. Found: the Sunken Shrine's rooms were black with the
   party inside: its tileset has 2048 tiles, so its roof copies sit 1024 on, not 512 (FfiRoofs now takes the
   offsets from half the tileset; the Mirage Tower, Map_30111, also has 2048-tile roofs now: check in segment 9).
9. **Gaia / Waterfall / Lufenia / Mirage Tower / Flying Fortress → Tiamat.** Map_20150 sc_e_0028 / 0029
   (S1:28, 29), Map_20160 sc_e_0035 (S1:33), Map_20090 sc_e_0034 (S1:32), Map_30091 sc_e_0026 (the robot's Warp Cube),
   Map_30111 sc_e_0050 / 0050_2 / 0051 (S1:47), Map_40002 sc_e_0050_1 (**new call** 展望台を覗く, the observatory
   view: the nearest FFV thing is to show the world map), sc_e_0037 (battle 342, Tiamat), 0037_2 (S1:35,
   緑色クリスタル点灯: Wind, Phoenix).
   Progress (2026-12-13), untraced, by talking / walking where a player would: Gaia's spring sc_e_0028 (the
   bottle used, S1:28); the faerie sc_e_0029 (Oxyale, S1:29); Unne sc_e_0034 (the Slab used, S1:32); Lufenia
   sc_e_0035 (Chime, S1:33); the robot sc_e_0026 (Warp Cube, S1:26: RunScript, since the robot wanders); Adamantite
   sc_e_0051 (S1:47); the observatory sc_e_0050 -> Map_40002 sc_e_0050_1 -> back (sc_e_0050_2). Found: Map_40002
   never finished loading: its near layer's scope mask (map_near_sc_e_0050) is now ported with the far groups;
   展望台を覗く (FfiObservatory) waits for a key while the map shows FFI's world through the scope. Tests gained
   GIVE (contents into the bag).
   **DONE** (2026-12-13): Tiamat's orb sc_e_0037 (map 1112, talked to) -> battle 342 -> sc_e_0037_2 -> Wind,
   Phoenix, S1:35; the crystal room draws right (the 2048-tile roof rule, segment 8).
10. **Chaos.** Map_30011 sc_e_0038 (S1:36, into the past); Map_30121 sc_e_0039 (S1:37), the four fiends again
    (sc_e_0040..0043, battles 338..341, S1:38..41), sc_e_0044 (battle 346, Chaos) -> stage 6.
    **DONE** (2026-12-13), all scenes started where a player would act: the black orb sc_e_0038 -> the past
    (map 1113, S1:36); the tablet sc_e_0039 (S1:37); Lich, Marilith, Kraken, Tiamat again (S1:38..41);
    Garland/Chaos sc_e_0044 -> battle 346 -> sc_e_0044_1 -> the ending maps (S1:42, 43). Only the three ending
    system calls (stage 6) are skipped. Tests: a long dialogue scene needs many taps (260 for this one).
- Guard: FFV's party scripts (JoinButz..., SaveCorps / RestoreCorps) are skipped with a log in FFI mode (decision 5),
  built with the first segment that would reach one (none of FFI's scripts name them).

### Stage 6: ending and credits (6.5)
- Map_30121 sc_e_0044_1 -> Map_40003 sc_e_0044_2 (エンディングメッセージ) -> Map_40004 sc_e_0044_3 / 0044_4
  (スタッフロール読み込み / 読み込み待ち / テキスト生成 / メッセージ, エンディング：謝辞, キー入力待ち; S1:42, 43).
- FFI's ending and staff-roll system calls, using the extractor's `endroll` cache.
- Back to the title.
- **DONE** (2026-12-13): Chaos' map -> sc_e_0044_1 -> Map_40003, the epilogue (MSG_EPL_01..19, a paragraph
  at a time, long ones wrapped; watched by the user) -> Map_40004, FFI's staff roll (its 13 parts through
  EndRollManager.GetAsset; FFV's 480 s pace, the same length as FFV's roll; watched by the user, "working
  good"). Not yet seen in a run: what follows the roll (キー入力待ち, the save window, GoToTitle), all FFV's own
  instructions; a test now rolls in 30 s to reach them.

### Out of scope here
Saves (7.1), minimap icons revealed by flags (3.2), playthrough checks (7.2).

## Status
| Stage | Status |
|---|---|
| 1 Flag block, translator core | DONE (2026-12-12) |
| 2 Map entry scripts | DONE (2026-12-12) |
| 3 People and plain events | DONE (2026-12-12) |
| 4 Vehicles | DONE (2026-12-12) |
| 5 Story chain | DONE (2026-12-13) |
| 6 Ending | DONE (2026-12-13; the steps after the roll unwatched) |
