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
(FfiSysCalls). The sellers take ids from 9000 so the entity sets never meet them. The test log `[FLAGS]` shows FFI's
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
world). On a river cell (FFI attributes 10-12) FieldSprites shows FFI's canoe sprite (mo_ff1_v102_c00); the ship and airship show FFI's sprites too (mo_ff1_v008_c00, mo_ff1_v001_c00: ridden, and parked, matched to the owned-vehicle list by tile), swapped by pose name; the flying shadow is FFV's. Tested: flag set in Crescent Lake, out of town, through the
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
1. Garland (Chaos Shrine) → the princess returns → the king builds the bridge.
2. Pravoka's pirates → ship.
3. Elfheim / Matoya / Western Keep (Crown, Crystal Eye, Jolt Tonic, Mystic Key).
4. Melmond / Sage's Cave / Cavern of Earth → Lich, Earth crystal (milestone Earth, Odin).
5. Nitro Powder → canal; Crescent Lake → canoe; Mount Gulg → Marilith (Fire, Carbuncle).
6. Ice Cavern → Levistone → airship.
7. Citadel of Trials → Rat's Tail → Bahamut's class change (milestone Bahamut, Bahamut).
8. Onrac → Oxyale, submarine → Sunken Shrine (Syldra) → Kraken (Water, Leviathan).
9. Gaia / Waterfall / Lufenia / Mirage Tower / Flying Fortress → Tiamat (Wind, Phoenix).
10. Chaos Shrine 2000 years ago → Chaos.
- Crystal system calls set the milestones (JobSystem), so the job unlocks follow the story.

### Stage 6: ending and credits (6.5)
- FFI's ending and staff-roll system calls, using the extractor's `endroll` cache.
- Back to the title.

### Out of scope here
Saves (7.1), minimap icons revealed by flags (3.2), playthrough checks (7.2).

## Status
| Stage | Status |
|---|---|
| 1 Flag block, translator core | DONE (2026-12-12) |
| 2 Map entry scripts | DONE (2026-12-12) |
| 3 People and plain events | DONE (2026-12-12) |
| 4 Vehicles | DONE (2026-12-12) |
| 5 Story chain | IN PROGRESS (step 0 done) |
| 6 Ending | PLANNED |
