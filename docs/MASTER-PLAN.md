# Master plan: FFI on the FFV engine

This is the top-level plan: goals, rules, design decisions, status and the id registry. Detail lives in:
- **docs/JOB-PROGRESSION-SPEC.md:** jobs, progression and job sprites; authoritative for those.
- **docs/MAGIC.md:** spells. **docs/MONSTERS.md:** monsters, encounters, battle checks.
- **docs/ENGINE-NOTES.md:** how FFV's engine works (findings, by topic).
- **docs/FFI-ASSETS.md:** what the extractor pulls from FFI.
- **docs/DEVELOPMENT.md:** setup, build, self-test, working rules.

## 1. Goals

**Intermediate goal (this plan):** a complete, playable Final Fantasy I, from New Game to Chaos and the
ending, running on Final Fantasy V's engine:
- FFV's mechanics: ATB, jobs and ABP, FFV formulas.
- FFI's world, story, monsters and look.
- The job design in JOB-PROGRESSION-SPEC.

**Final goal (not worked on now):** all six Pixel Remaster games combined into one game, with characters
able to travel between games. Nothing is built toward it yet, but every decision is checked against the
coexistence rules in section 2.

**The intermediate goal is done when:**
- New Game → party select → all of FFI → Chaos → ending can be played through;
- saving and loading work throughout;
- with every switch Off, FFV itself still runs untouched.

**Design decisions:**
- FFV's engine drives growth: character levels and stats come from FFV's base status row plus the job's
  additive modifiers. FFI and FFIII are sources of content (sprites, maps, monsters, text, layout), not of
  growth mechanics.
- Jobs, job levels, command slots, stat deltas, unlocks and sprites follow JOB-PROGRESSION-SPEC (user decision
  2026-12-09).
- The party is FFV's four corps slots, each pointing at an owned character. Duplicate classes are allowed; each
  owned character has its own job, stats and command.
- FFV's cast stays playable (Roster = FFV) and FFV's own rows and sprites stay untouched.

## 2. Coexistence rules (from the final goal)

1. **Add, never overwrite.** FFI content gets new master-row ids, new asset groups and addresses (`*_ff1`),
   new message keys (`MSG_FF1_*`) and new flags. FFV's rows and assets stay as they are.
   - Any exception is listed here with its reason. Current exceptions:
     - The FFI world map's package keeps the name `Map_10010`: FFV derives world-map behaviour from that
       name and hangs on any other.
     - FFI's world tileset is registered under FFV's tileset *name* (`wmap_chip_001`), inside FFI's own
       group `map_10010_ff1`. FFV's own tileset is untouched.
2. **An id registry per game** (section 5). Each game owns its own block in every table, so combining games
   later means loading several blocks side by side.
3. **Built from the player's own installs.** The extractor reads the installed games into
   `BepInEx/ff1-cache`, and generators (`tools/<domain>/gen.py`) turn a game's data into FFV-format rows.
   Nothing from the games is redistributed. Generators take the source game as an input, so FFII–FFVI can
   plug in later.
4. **FFV's engine is the common engine.** Mechanics stay FFV's. Other games' numbers are scaled into
   FFV's ranges: monsters by rank, and prices, equipment and so on the same way.
5. **Switches.** Every feature sits behind a config switch, Off (stock) by default until it is accepted. Accepted
   features default to the FFI experience (since 2026-12-13).
   With everything Off, the game is plain FFV.
6. **Game-aware data.** Characters, maps, items and flags carry their game of origin, by id block or name
   prefix, so travel between games can be added later without migrating data.

7. **Any number of owned characters.** The goal is dozens of reserve characters, swapped in and out of
   the party with a menu at set times (as in FFVI). Nothing may make that harder later:
   - **Owned is not party.** FFV keeps every recruited character in `OwnedCharacterList` (any length) and
     the four party slots in `corpsList` (slot → character Id). Party members are always found through
     `corpsList` and the character Id, never by position in the owned list. The one exception is the moment
     right after `CreateSpecifyPlayerCharacters`, where the order is known.
   - **No special "fifth" character.** Never write code that uses the owned list's index 4, an owned count
     of 5, or a single "reserve" id. Code that handles characters outside the party loops over "every owned
     character not in `corpsList`".
   - **Per-character state belongs to the character.** Name, job, gear, ABP, sprites and flags live on the
     owned character, or are keyed by its Id. Never use arrays sized 4 or 5. Only the four-slot party UI
     may count to 4.
   - **Say which set a feature touches.** Party-wide effects (starting gear, HP/MP refresh, field sprites,
     battle rewards) state whether they apply to the party or to every owned character. Never assume the
     two are the same.
   - **Every character has its own id** (decided 2026-12-10). Each future character gets its own
     `character_status` row (and its own field / battle asset ids); characters never share a row. Each game's
     character block has room for dozens of characters (section 5).
     - FFI's party follows this too: rows 7–10 are party members 1–4, whatever class each picks (the class
       is only their job); row 11 is the placeholder for FFV's call's fifth id (the character is dropped). Two Knights are two rows (checked in battle).
   - **Saves.** Save/load tests (7.1) include a save with more than five owned characters (done: 8 owned load
     intact, 2026-12-13).

## 3. Status legend

| Status | Meaning |
|---|---|
| **DONE** | built and verified in game |
| **PARTIAL** | some of it is built |
| **NEXT** | being worked on |
| **PLANNED** | not started |
| **OPEN** | a decision is needed first |

## 4. Phases, stages and steps

### Phase 1 — Foundation and tooling (DONE)

**1.1 Mod skeleton**
- BepInEx IL2CPP plugin; the build deploys to the game; config switches. **DONE**
- Recon probes (log-only, Off by default) for input, new game, world map, monsters and more. **DONE**

**1.2 Extractor** (`tools/extractor`)
- Reads the FFI and FFIII installs into ff1-cache: title logo, all job sprites (battle and field), world
  map, minimap and map points, FFI music, monster sprites and data (with gen.py). Linux binary.
  **DONE**
- Everything FFI has that FFV lacks, for the later phases: every map, NPC / object / event / vehicle sprite,
  battle weapon, battle / event / map effect, field sounds, all master data and text, UI, credits, library and
  gallery pictures (docs/FFI-ASSETS.md). **DONE** (2026-12-11)
- Windows build. **DONE** (2026-12-13): `.github/workflows/extractor.yml` builds Linux and Windows executables on
  GitHub Actions; the .exe was checked under Proton's Wine (same 4800 files as the Linux build).

**1.3 Self-test runner** (`tools/autotest.sh`)
- New Game → party → map, unattended, with a one-line result and an optional screenshot. **DONE**
- Options:

  | Option | What it does | Status |
  |---|---|---|
  | `STARTMAP` | start on a given map | **DONE** |
  | `BATTLE` | start a given battle | **DONE** |
  | `ENEMYHP` | set enemy HP, to reach boss phases | **DONE** |
  | `REFILL` | keep the party's HP full | **DONE** |
  | `WALK` | walk the map until a random battle | **DONE** |
  | `MAP` | open the full-screen map | **DONE** |

- Save/load tests, menu-navigation tests, scripted routes. **PLANNED**

**1.4 Docs**
- This plan, the job spec, engine notes, development guide, magic, monsters, FFI assets. **DONE**
- README.md and a player's walkthrough, docs/WALKTHROUGH.txt (GameFAQs style; treasure, shops, bosses and
  teachers taken from the generated data). **DONE** (2026-12-13)
  (merged and pruned 2026-12-11; the milestone trackers live on as git tags m1-* / m2-*)

**1.5 Code cleanup**
- Milestone 1 experiments removed: `AdStub` / `AdvertisementMode` (its default `Stub` would have frozen the boot
  on a fresh config), the startup `Trace` hooks, the scene `Dumper`, `FadeProbe`, `SplashProbe` and
  `Recon/StartMapTest`; the module start list moved from `DeepTrace` into `Plugin.StartModules`. Boot, title
  fades, logo and demo skip checked by the self-test. **DONE** (2026-12-11)

### Phase 2 — New game and party (DONE, small items open)

**2.1 Opening**
- FFI title logo; splash-to-title fades in white and an instant splash fade-out, as in FFI. **DONE**
- FFI's opening (stormy sea, sandstorm, dark sky, crystals) on FFV's interpreter, with a Skip button (`[NewGame] Opening`). **DONE**

**2.2 Party**
- PartyApply data layer: duplicates, jobs, job commands, max HP/MP recomputed. **DONE**
- FFI-style party menu: four slots, class grid, naming, suggested-name pool. **DONE**

**2.3 Six new characters**
- Status rows 7–12, identical base stats, one per starting job. **DONE**
- FFI/FFIII battle, menu and field sprites per job. **DONE**
- `[NewGame] Roster = New` by default, so FFV's cast never joins. **DONE**

**2.4 Starting state**
- Knife and Clothes for everybody and 500 gil, as in FFI (`[NewGame] StartEquipment = FFI`). **DONE**
- Starting items as in FFI: an empty bag; FFV's 3 Potions and Memento removed (`[NewGame] StartItems = FFI`;
  FFV's "Empty"/"None" slot placeholder items are kept). **DONE**

**2.5 Leftovers**
- FFI skin for the party menu: window and popup tints, see-through Name/Class boxes, keycap / pad-button key bar,
  class-screen layout, measured against FFI's own screens. All sprites are FFV's own (FFI's are identical). **DONE**
- Hidden reserve (5th) character created by FFV's party call. It is handled as an ordinary owned character
  outside the party (found through `corpsList`, not by index 4), per rule 7. **DONE**. Dropped again for the
  new roster (user decision 2026-12-13): FFV's call still needs a fifth id (status 11 stays as its placeholder
  row), and PartyApply removes the character it makes from the owned list. FFV's roster keeps Krile.
- Stray commands 39 Reveal / 31 Release removed from the new characters' rows (they came from Bartz's row);
  battle menu checked: Attack, job command, Items. **DONE**

### Phase 3 — The world (PARTIAL)

**3.1 FFI world map as its own map 1001**
- Tiles, collision, buildings with FFI sprites, the Corneria bridge built, far-background water. **DONE**
- FFI's world-map theme. **DONE**

**3.2 Navigation UI**
- Minimap shows FFI's world. **DONE**
- Full-screen map with FFI's 33 town and dungeon icons and names. **DONE**
- Minimap icons: FFI's shop and inn markers on town minimaps (object type 18, kept since 5.2). **DONE** (checked
  in Cornelia 2026-12-13). The world minimap shows the party only, as FFV's does.
- Icons revealed as places are visited, instead of all shown. **DONE** (2026-12-13): a point shows when
  GetGpsPointFlag(map_flag) is set, read from the scenario flag space (ScenarioFlag3 n = index 512 + n, probed).
  FFI's map entry scripts set their place's ScenarioFlag4 133–159, moved to our ScenarioFlag3 (FfiFlags), so
  our points carry map_flag 512 + n. Checked: walking through Castle Cornelia sets it; with Castle Cornelia and
  Cornelia visited the full-screen map lists and shows exactly those two.

**3.3 Entrances**
- Map-change entities from the world map into FFI towns and dungeons, and between their floors: FFI's type-3
  objects with `map_id` + 1000. **DONE** (2026-12-12; tested world ↔ Castle Cornelia, world → Corneria; the
  opening no longer replays on re-entering the world map, `OpeningGate`).

**3.4 Vehicles**
- FFI's ship, canoe and airship on FFV's transportation system. FFI has 4 vehicle layers and FFV has 7.
  **DONE** (FfiVehicles; docs/PLAN-PHASE6.md stage 4)
- Mapping onto FFV vehicle types, and boarding / landing rules. **DONE**: ship 1004 (FFV group 2, sails FFI's
  ship layer, boards and lands only at docks), airship 1003 (group 6, flies everywhere, lands only on plains), canoe
  = FFI's rivers added to the walk layer once FFI's canoe flag is set (on a river cell FieldSprites shows FFI's canoe, mo_ff1_v102_c00). Submarine calls are
  visual only.

**3.5 World encounters**
- FFI's encounter grid → FFI monster sets. **DONE**
- Per-region checks of the encounter mix: every area, set and rate matches FFI's tables (docs/MONSTERS.md). **DONE**

### Phase 4 — Combat (PARTIAL)

**4.1 Monsters** (docs/MONSTERS.md) **DONE**
- All 129 FFI monsters with FFI sprites, names and abilities.
- Stats rank-scaled into FFV's ranges.
- New ATB AI with boss phases.
- 830 battle parties; generator and extractor.

**4.2 Monster gaps**
- Touch-status attacks (FFI on-hit status, 38 monsters). **DONE**. Counters: FFI has none. **N/A**
- In-game checks: element weak / half **DONE**; status hits are level-based (docs/MAGIC.md); drops and steals
  **DONE** (docs/MONSTERS.md).
- Balance pass, done during playthroughs. **PLANNED**

**4.3 Battle presentation**
- FFI battle and victory music. **DONE**
- FFI battle backgrounds per terrain (FFI's 31 bg_ff1 bundles as backgrounds 1001–1031, each party with its FFI
  background) and FFI boss music (Garland / Astos / Vampire, Fiends, Chaos), both following GameContext. **DONE**

**4.4 Jobs** (JOB-PROGRESSION-SPEC) — the largest mechanical stage; recon first.
- FFI progression milestones (Earth, Bahamut, Fire, Water, Wind) as story flags; FFI's story events set them later
  (6.3), tests set them with `MILESTONES=`. **DONE**
- Job changing in the menu from the start; the six starting jobs released, Freelancer withdrawn. **DONE**
- Crystal unlock tree with per-character prerequisites: locked jobs are dimmed and refused in the job window. **DONE**
- Job level 3 cap before Bahamut (ABP and level held at the 3rd ability; no level-up announced). **DONE**. One
  secondary slot and no passive inheritance need no code: FFV's jobs already have one slot, and Freelancer and Mime
  only unlock after Bahamut.
- Knight learns White Magic Lv. 3 as a 7th ability (post-Bahamut perk). **DONE**
- Promoted sprites after Bahamut: Warrior → Knight, Thief → Ninja, Monk → Master, Red / White / Black Mage → Wizards
  (battle, menus, field). **DONE**
- Sprites follow the job for the new characters (FFI / FFIII per job). **DONE**
- Prerequisite text in the job window for locked jobs ("Locked: needs …" above the job's description). **DONE**

**4.5 Magic**
- The magic plan's 31 new White / Black / Time spells as new rows on FFV's six levels (docs/MAGIC.md). **DONE**
- Magic list: 4-7 spells a level, padded rows, labels and scrolling follow. **DONE**
- Each spell's effect checked in battle (test harness `CAST=`); Dia undead-only, Kill / Stun / Temper / Diaja rules
  (FfiSpellRules). **DONE** (Diaja through Shell and the cures tested; Fear's flee DONE, FfiFear)
- Spellblade Dark / Hold / Quake: moved to 5.0 (2026-12-11). Route: the
  touch-status hook (`FfiSpellRules.Touch`) keyed on the attacker's active blade, as FFV picks a blade's status by
  ability id in `CheckMagicSwordForAddCondition`.
- Blue Magic Fear: moved to 4.6, then dropped there (Fear is a spell; Goblins teach Goblin Punch).
- FFI spell effects (GameContext): Fira, Blizzara / ga, Thunder / ara / aga use FFI's ef_ff0 effects. **DONE**.
  FFI's own effects and sounds for the 31 new spells (FfiBattleEffects). **DONE**
- Spells sold in FFI's shops (5.3). **PLANNED**

**4.6 Blue Magic** (after Phase 5; user decision 2026-12-11)
- All 30 of FFV's Blue spells learnable from FFI's monsters in travel order, Mighty Guard (the strongest) from the
  Stone Golems of the Flying Fortress and the final Chaos Shrine; FFI skills of a Blue spell's kind teach through
  type-504 copies linked at runtime (`FfiBlueMagic`, FFI mode only); Control lists for every teacher. Table and
  findings in docs/MAGIC.md "Blue Magic". **DONE** (2026-12-12; tested: Goblin Punch, Blaze -> Flamethrower;
  Control untested). Blue Magic Fear dropped. Phase 4 is complete.

### Phase 5 — Places, items and equipment (DONE 2026-12-12; scripted events wait for 6.3)

**5.0 Items and equipment** (moved from 6.1: chests need the full equipment list; design in docs/ITEMS.md)
- FFI's weapons, armor and items as new rows, stats on FFV's scale by rank, FFI names (`tools/items/gen.py`,
  `FfiItems`, `[Items] Equipment = FFI`). In the bag with names and icons; FFI Knife and Clothes at the start.
  **DONE** (2026-12-11). FFI-only consumables get their effects from `FfiItemEffects` (FFV runs consumables on
  per-item code); all tested in battle and through the menu functions (docs/ITEMS.md).
- Which job equips what: FFI's permissions for the six FFI jobs, FFV's category rules for the others. Monk's
  weapon list checked (nunchaku, staves, Masamune). **DONE**
- FFV items only where a job needs them (spears, bows, harps, bells, whips, rods, Throw, Mix, dancer gear):
  FFV-only ladders in the shops of the towns of their level and in 22 of FFI's gil chests (5.3, 5.4).
  **DONE** (2026-12-12)
- Same-name equipment (docs/PLAN-SAME-NAME-EQUIPMENT.md): common shop pieces merged into FFV's, every armlet
  FFV's accessory, the other same-name FFI pieces named with "Ⅰ"; FFI jobs on FFI's permissions (FFV pieces too),
  Ninja and the other jobs on FFV's; FFV's robe ladder for White / Black Mage. **DONE** (2026-12-12; tested:
  permissions through FFV's equip check, start Knife = FFV's Knife, "Ⅰ" drawn in the equip list). Exception to
  coexistence rule 1, FFI mode only: FFV rows with other permissions or prices are swapped in memory (files
  untouched).
- Prices (user decision 2026-12-12): proportionate to FFI's shops. Merged FFV pieces cost the FFI piece's
  price; FFV-only pieces in shops cost what an FFI piece of their power costs, inside the shop's FFI price
  range, and a special piece (element, status, ability, stat +3) at least the shop's middle plain price.
  Throwing weapons and chest-only pieces keep FFV's. **DONE** (tested: Melmond's weapon shop).
- Spellblade: Dark / Hold / Quake blades (ability 7132–7134, `tools/magic/gen.py`; on-hit blind / 35% paralysis
  in `FfiSpellRules.Blade`, keyed on the active blade). **DONE** (tested: Dark blinds, Hold paralyzes; Quake's earth
  element is the row's attribute, untested against an earth-weak enemy). FFI knives and swords take blades, katanas
  and the rest don't, as in FFV (the Spellblade group follows the weapon's own kind, not its look: 2026-12-13
  fixed Wyrmkiller and Coral Sword Ⅰ, which had lost it with the Rune Blade's look). Blades are not sold: each comes
  with its spell (FFV's spell->blade table; ours linked to Dark / Hold / Quake by `FfiSpellblade`; tested: given
  only spells, the party owns Fire's blade and Dark's / Hold's / Quake's).
- Corneria's fountain (FFI map effect ef_ff1_m_008) drew solid magenta (playthrough 2026-12-13): its particles
  draw only trails, with the bundle's unprepared material. **DONE** (2026-12-13): `FfiEffectShaders` gives such
  trails a copy of the material FFV prepared; tested: the fountain sprays, the shops' torches unchanged.
- Optimal (equip menu): FFV's SetStrongestEquip takes the equippable piece with the highest sort_id, not the
  most defense or attack. Ours were 1000 + FFI's, above every FFV piece, so Optimal never chose a merged or
  FFV-only piece (playthrough note 2026-12-13: Leather Armor ignored). **DONE** (2026-12-13): in FFI mode every
  weapon and armor gets a sort_id by kind, then power (`tools/items/gen.py` resort(); FFV's rows through the
  FFI-mode swap). New pieces also keep FFI's order against the merged pieces of their FFV ladder (Clothes 0 <
  Leather Armor; Mythril Mail 5 < Iron Armor 6). Tested: Optimal puts Bronze Armor on the Knight and Leather
  Armor on the Thief.
  Issue #4 (2026-12-15): weapons all go in one hand slot, so kind-first let a weak hammer outrank Masamune for
  jobs that wield several kinds. Weapons now sort by attack first, kind second (0 inversions over all 22 jobs);
  armor stays slot first, then defense.
- Chest fairness: analysis of what each job finds; FFV-only ladders (plus a Samurai katana ladder) in Melmond /
  Crescent Lake / Gaia shops and in 22 of FFI's 106 gil chests (generated tables in docs/ITEMS.md,
  `FfiItemRows.ChestSwaps`). **DONE**, applied in the chests (5.4).

**5.1 Map import pipeline**
- Recon: how FFV binds map ids, asset groups, entities and scripts for towns and dungeons. **DONE** (ENGINE-NOTES
  section 9: entry event `sc_e_0001` on every arrival, packages load under their own group, names kept).
- Every FFI town / dungeon map loads as map 1000 + FFI map id with its own asset group (`FfiMaps`,
  `tools/maps/gen.py`): tilemap, collision, damage, default entities, tilesets, FFI's map music. **DONE**
  (2026-12-12; tested Castle Cornelia 1002, Corneria 1004, Gurgu Volcano 1082). People, objects, chests and
  events are dropped until 5.2 / 6.3; FFI's map scripts (`sc_map_*`) are not run yet.

**5.2 NPCs and objects**
- People with FFI field sprites: FFI's mo_* bundles loaded whole (`FfiMapObjects`, extractor `mapobject/`) as
  mapobject 1000 + FFI id; plain-message people say FFI's lines (story text as `MSG_FF1_*`). **DONE**
  (2026-12-12; tested in Corneria: sprites walk, a townsperson's line shown). People who talk through a script
  (110) talk since Phase 6. The party's FFI field sprites in towns: seen working (FieldSprites). **DONE**
- Doors (type 8, kept with their tile animations) and chests (5.4): **DONE**. Inspected spots (wells, signs,
  gravestones: 64, type 5 with a plain message): **DONE** (2026-12-12; tested: "It's a gravestone." in Crescent
  Lake). Torches, light shafts, glows (types 10 / 11 without a script): FFI's ef_ff1_m_* bundles as mapobject
  1000 + id (FfiMapObjects, with FfiDeps), the five FFV ships through FFV's rows. **DONE** (2026-12-12; test log:
  the torch effect EF_FF1_M_001 is built with FFV's effect shader, as FFV's own EF_FF1_M_002). FFI's warp tiles
  and forced battles (scripted, type 2): **DONE** in Phase 6 (docs/PLAN-PHASE6.md). Floor damage: **DONE**
  (2026-12-13): FFI's damage floors (Gurgu Volcano's six floors, the Ice Cavern's B3) use FFI's tile_damage row,
  1 HP a step, added as row 1001 (FFV's row 1 is 50 HP a step: the first test took the party from full to 1 HP in
  two steps); tested on both maps by a real step (2 steps = 2 HP each). FFI has no poison floors (its tile_damage
  has the one row). FFI has no save points.

**5.3 Services**
- Shops (lists and prices): FFI's lists with our item and spell ids; FFV-only ladders and Mix
  ingredients added (`tools/items/gen.py` shops(), product groups 1001+; table in docs/ITEMS.md); shopkeepers
  open them (FfiMaps). **DONE** (2026-12-12; tested Corneria's weapon and Black Magic shops). Spellblades are
  not sold (2026-12-13): a blade comes with its spell, as in FFV (`FfiSpellblade`, docs/ITEMS.md decision 5).
- Special sellers (docs/ITEMS.md decision 7): a magus sells Time Magic in the Black Magic shop (groups
  1304–1307), a bard songs in the White Magic shop
  (1504+), an old wizard (FFI's sprite; was a hooded figure) summons in the church (1604+); since 2026-12-19 none before
  Melmond, the last town before their jobs (summon seller tested in Melmond and Crescent Lake); FFV's White / Black spells FFI never sold join the
  town of their level. **DONE** (2026-12-12): tools/items/gen.py writes the lists and sellers.json,
  tools/maps/gen.py places each seller (FfiMapRows.Sellers), FfiMaps.Sellers adds them. Tested in Corneria:
  each of the four opens its list (Time Magic, Spellblade, Songs, Summons). The summon
  seller is FFI's wizard (purple hood, white beard; mapobject 28); his scene with the priest (2026-12-13) was removed
  2026-12-19 (user decision; `FfiSummoner.cs` in git history). Churches: the party can step between
  the candlesticks onto the floor on both sides (2026-12-19, `CHURCH_FLOOR` in tools/maps/gen.py; tested in
  Corneria and Crescent Lake). The Spellblade seller was removed
  2026-12-13. Sellers stood one tile too high, in the wall (y is a tile object's bottom edge); fixed 2026-12-13.
- Inns: FFI's inn scripts (sc_sty_*) run with our ids (`FfiScripts`: price group 1000 + FFI's, maps, tracks,
  sounds as se_asset 1000 + FFI's, text `MSG_FF1_*`); prices through the shop curve (inns 1101–1107 70–1500 gil,
  **DONE** (2026-12-12; tested: Corneria's inn charges 70 gil, the party sleeps and walks out to Corneria).
- Churches (user design 2026-12-12): the priests left the revive business ("We got out of the hospital
  business—can't compete with the Inns! But I can dispense spiritual counsel.") and sell a hint for 10 gil,
  a random one of 116 hints about how this game differs from FFI. They're oblique, in the priest's voice, sometimes
  a question, and true at any point in the game (jobs, crystals, magic, battle, gear; `CHURCH_HINTS` in
  tools/maps/gen.py, one per line). FfiScripts builds the priest's script; a GetMessage hook gives a random hint each visit (never the same twice in a row).
  **DONE** (tested in Corneria: greeting, pay, a hint).
- Tent and Cottage behaviour: they are FFV's own rows (Sleeping Bag a copy of Tent), so FFV's rule applies:
  usable on the world map and at save points. FFI's places have no save points, so it matches FFI's world-map
  rule. **DONE** (no change; Sleeping Bag tested through the menu earlier, ITEMS=menu).

**5.4 Treasure**
- FFI chest contents mapped to items, with new treasure flags. **DONE** (2026-12-12): every chest's contents from
  `FfiItemRows.Chests` (our rows; gil through the shop-price curve; the FFV-only pieces in 22 gil chests),
  treasure flag 300 + FFI's (300–812). Tested: a chest gives "The chest contained Clothes!". FFI's 47 scripted
  chests (guarded or event chests) run their events since Phase 6 (tested: the Marsh Cave's guarded chest).

**5.5 Dungeon encounters**
- Each dungeon's random battles → FFI monster sets: FFI's 47 dungeon maps name a set (1000 + FFI's) and steps
  (`FfiMapRows.Encounters`), applied with `[Monsters] Ffi = On`; towns have none. **DONE** (2026-12-12; tested:
  Marsh Cave, Ghouls and Zombies on FFI's own background).

### Phase 6 — Items, story and progression (DONE 2026-12-13; detailed plan: docs/PLAN-PHASE6.md)

**6.1 Items and equipment** — moved to 5.0.

**6.2 Flags and text**
- An FFI flag block in the registry: ScenarioFlag3 64–255 (FfiFlags; scenario flags share one 1024-bit space, so
  FFV's own use was scanned from its 2630 map scripts). **DONE** (2026-12-12)
- FFI dialogue and system text as `MSG_FF1_*` keys. **DONE** (FfiMaps.Messages, since 5.1)

**6.3 Event scripts**
- Recon: FFI's and FFV's script formats. **DONE**: the formats are the same; FFV ran FFI's opening script with only
  id remaps and FFI's own system calls added (ENGINE-NOTES section 9). This makes event translation much cheaper.
- Translate FFI's events to FFV's instruction set: messages, flags, battles, map changes, key-item gates.
  **DONE** (2026-12-13; PLAN-PHASE6 stages 2–5)
- FFV's own party scripts (JoinButz…JoinKrile, SaveCorps / RestoreCorps) must never run on the FFI party, or
  they may overwrite it (untested). **DONE (not needed)**: none of FFI's scripts name them.

**6.4 Story chain**
- Garland → bridge → ship → canoe → Earth, Fire, Water and Wind crystals → airship → Citadel of Trials
  (Bahamut) → Lufenia → Chaos Shrine 2000 years ago → Chaos. **DONE** (2026-12-13, each scene tested where a
  player would act; a single unbroken playthrough is 7.2)
- Crystal events trigger the job unlocks (4.4). **DONE** (FfiCrystals)
- Summon Lv. 4–5 (Carbuncle, Syldra, Odin, Phoenix, Leviathan) and Bahamut as story rewards (docs/ITEMS.md
  decision 7; the shops sell Lv. 1–3 only). **DONE** for the crystal and Bahamut rewards. **OPEN:** Syldra (the
  Sunken Shrine's mermaids, PLAN-PHASE6 decision 6) is not given by anything yet (found 2026-12-13).

**6.5 Ending and credits** **DONE** (2026-12-13): the epilogue and FFI's staff roll. The steps after the roll
(key wait, save window, back to the title) are FFV's own and not yet watched in a run.

### Phase 7 — Whole game and release (PLANNED)

**7.1 Saves** — recon early, before Phase 5 work piles up.
- Saving after the skipped opening; new ids in save data. **DONE** (2026-12-13). Test harness SaveCheck
  (`SAVECHECK=true`): the game's own Save and Load run, every disk and Steam Cloud write is blocked (the save
  folder's checksums are the same after every run). Checked, all PASS (state = map, gil, every owned character
  with row/job/name, FFI items, key items, vehicles, FFI flags):
  - in game: save, change the state, load back (start map 1004 and the world map with the ship);
  - fresh boot: a real New Game (opening skipped) saved; the next boot loads it through the title's own
    Load Game window (`SAVEKEEP=` / `SAVELOAD=`);
  - a save with 8 owned characters (4 reserves; `tools/saves/widen.py`) loads with all 8 (rule 2.5).
  - **Fixed:** after a restart, saves made with the mod showed "Save data is corrupted" and could not be
    loaded: the new characters' rows (character_status 7–11) were only added by New Game, and the title's slot
    list (SaveSlotData.CreateSlotListData) failed without them. They are added at boot now (NewCharacters.Boot).
- What happens with the mod, or a switch, turned off. **DONE** (2026-12-13, partly inferred)
  - `[Game] Current = FFV`: FFI saves show as "corrupted" on the title's list and cannot be picked (checked; no
    crash). FFV's own saves load with the mod on (an FFV quick save loaded to its map 210 in FFI mode; FFV play in
    FFI mode is not otherwise checked).
  - Mod removed: not run (nothing would block the test's writes). Inferred: FFI saves show as corrupted the same
    way (no rows for characters 7–10, no maps 1001+). Saves belong to the game they were made in.

**7.2 Playthrough checks**
- Self-test scenarios per region and per boss. **PLANNED**

**7.3 UI polish**
- Menu skins, and FFI fonts and colours where they fit. **DONE** (2026-12-13). Checked texture by texture: FFI's
  and FFV's menu and window graphics are the same pictures (236 shared, identical). What differs, now FFI's in FFI
  mode:
  - speaker name plates over story lines: FFI's speaker table (story_cha, 82 lines) goes into FFV's
    speakerDictionary under our keys (FfiSpeakers; checked: Garland's "???" then "Garland");
  - the loading icon: FFI's crystal frames loaded into FFV's UI_FF0_LoadingIcon textures in memory
    (FfiLoadingIcon; the swap is logged, the icon itself not yet caught on screen: short map changes show none).
  FFI's coloured speaker plates (UI_Common_speaker_c01..14) are not used by any line seen so far; FFI's loading
  dots (UI_Common_Loading01) have no place in FFV's loading screen.
- Walking speed in the title's Options and the main menu's Configuration. **DONE** (2026-12-19): a "Walking Speed" row
  (Original / Classic / Fast) sets `[Field] WalkSpeed` and applies at once (WalkSpeedMenu, WalkSpeed). Tested: both
  windows, switching in the main menu, and a timed walk on Fast (1.5 times the original distance). Not tested: vehicles.
- Game choice in the title's Options. **DONE** (2026-12-13): a "Game" row (FINAL FANTASY / FINAL FANTASY V) after
  BGM Type sets `[Game] Current` (GameSwitchMenu; a copy of the BGM Type row with its own command type). User
  decision: it applies after a restart (the row reads "Game (after restart)" until then); a session never mixes the
  games. FFV session checked: FFV's title demo, logo and chocobo loading icon, New Game into FFV's own opening
  (no party screen, no start-map skip, no FFI cast). FFI saves belong to FFI sessions (they list as corrupted in an
  FFV session, 7.1).

**7.4 Packaging**
- Windows extractor, install guide. **PLANNED**
- Config defaults switched to the FFI experience. **DONE** (2026-12-13, user decision): every play switch
  defaults to the FFI experience (Map World FFI, Monsters On, NewGame Flow Menu and StartMap WorldMap, Title
  TitleLogo Swap, Opening DemoJumpTo kEndFade; the rest already were). Recon / Debug / AutoTest stay Off.

**7.5 Large owned roster**
- Dozens of owned characters, with a party selector for swapping reserves in and out at set times (as in FFVI).
  Not needed for FFI; it matters for the final goal's travel between games. Until then, rule 7 keeps the way
  open. **PLANNED**

## 5. Id registry (FFI)

FFI's blocks as built. These are frozen once saves exist, because changing them would break saves.

| Table | FFI block | Notes |
|---|---|---|
| map | 1001 (1000 + FFI map id) | asset groups `map_10010_ff1`, `map_far_world_ff1` |
| gps / gps point group | 1001 | |
| gps point | 1001–1033 | |
| area | 1001+ (1000 + FFI area id) | names `MSG_FF1_AREA_NN` |
| map (towns, dungeons) | 1002–1130 (1000 + FFI map id) | asset groups `<FFI group>_ff1`; map_script 1000 + FFI id |
| mapobject (field sprites, map effects) | 1000 + FFI id; 1900 + FFIII job | FFI's mo_* and ef_ff1_m_* bundles, path groups of their own names; FFI's map effects FFV ships use FFV's rows; 1913 / 1919 / 1920 FFIII's Magus / Bard / Dark Knight (the sellers) |
| product group / product | 1001–1040 (1000 + FFI group), inns 1101–1107, churches 1201–1206, sellers: 1301+ Time Magic, 1401+ Spellblade, 1501+ songs, 1601+ summons; products 1001+ | |
| treasure flag (kTreasureFlag1) | 300–812 (300 + FFI flag) | FFV's chests use 0–260; the category holds 1024 |
| text | `MSG_FF1_` + FFI key without `MSG_` | FFI's story and system text (FfiMaps), names (FfiItems) |
| script / se_asset | 1000 + FFI id | FFI script names (FfiScripts runs inns); FFI's own sounds (ff1_se) |
| character_status | 7–11 | 7–10 FFI party members 1–4, 11 the new-game call's placeholder fifth id; 12 free. Future characters, one row each (rule 7), go in a new roomy block |
| field_character_asset | 1000 + status | |
| character_asset, intermediate_growth_curve | 133+ | |
| monster, monster_asset, monster_ai_script, monster_party, monster_set, encount_area | 1000 + FFI id | |
| encount_area_grid | 6–7 | |
| encounter grid numbers | 600–763 | |
| ability | 3001+ | |
| content | 5001+ | |
| content (FFI items) | 6000 + FFI content id | FFI's weapons, armor, new items, key items (tools/items/gen.py); 6063 Knife, 6134 Clothes |
| weapon / armor / item | 1000 + FFI id | weapon 1001 = FFI bare hand (picture only) -> battle_equipment_asset 1060 |
| job_group | 1001+ | who equips FFI's pieces (docs/ITEMS.md) |
| ability / content (spells cast by equipment) | 7201+ | MP-free copies, as FFV's 913 / 921 |
| function_group | 7201+ | Echo Grass (cure silence) |
| attribute / condition group (items) | groups 7201+, rows 17201+ | armor resistances |
| species group (items) | 201+ (rows 2001+) | weapon slayers |
| battle_equipment_asset | 1000 + FFI id | 1060 `wp_ff1_pu00_c00` (FFI fist) |
| attribute group, condition group | 3001+ (rows 10001+) | |
| species group | 101+ (rows 1001+) | |
| game flag | `[Game] Current = FFI` | GameContext: FFI presentation (music, backgrounds, spell effects, jobs) |
| script rows | 10000–12000 (10000 + FFI script id), 13000–13175 | FFI's scripts by name; FFV's own reach 4029. 13000 on: scripts FFI's table leaves out (after-battle, follow-on), in name order (tools/maps/gen.py) |
| story flags | ScenarioFlag3 64–255 | FFI ScenarioFlag1 n → ScenarioFlag3 64 + n, FFI ScenarioFlag4 n (133–159) → ScenarioFlag3 n, milestones Earth, Bahamut, Fire, Water, Wind → 224–228 (JobSystem; ScenarioFlag4 224–228 before 2026-12-12, moved on load). FFV's scripts use scenario bits 0–448, ScenarioFlag3 0–15, ScenarioFlag4 126–233 (FfiFlags) |
| script treasure flags | kTreasureFlag1 300–812, 960–1000 | FFI's scripted chests keep their chest flag (300 + n); key-item marks 960–971 (FFI TreasureFlag2 244–255), 980–999 (TreasureFlag3), 1000 (TreasureFlag1 0). FFV's engine sets bit 900 itself |
| transportation | 1003 airship, 1004 ship | copies of FFV's 7 / 2 with FFI's landing groups, no takeoff / landing scripts |
| landing_group | 1001 (plains 4), 1002 (dock 1 / 6, 10) | FFI's landing groups 1, 2 |
| vehicle release flags | kTreasureFlag1 922, 923 | FFV's vehicles use 900–919 |
| bgm (vehicles) | 1004 ship, 1076 airship | 1000 + FFI bgm id (FfiMusic) |
| world attribute | 6 = FFI's dock (1) | served FFI world only: 6 is walkable for FFV's group 1, unused on FFI's world |
| learning / exp_table | 1001 | Knight's 7th ability: White Magic Lv. 3 at 990 ABP |
| content (job abilities) | 7001+ | 7001 Knight's White Magic Lv. 3 (copy of 926) |
| ability / content (spells) | 7101–7131, blanks 7181–7200 | FFI spells of the magic plan (docs/MAGIC.md); blank list cells |
| condition / function_group | 7101+ | the new spells' statuses and function groups |
| attribute / condition / parameter group | groups 7101+, rows 17101+ | Nul spells, NulDeath immunity, buffs |
| bgm_asset | 1000 + FFI id | 1070 world, 1077 battle, 1078 victory, 1075 menu/shop, 1018 opening; bosses 1015 / 1016 / 1017 / 1082 (group `ff1_bgm`) |
| battle_effect_asset / se_asset | 7101–7127 | FFI's effects and sounds for the new spells (FfiBattleEffects) |
| battle_background_asset | 1000 + FFI id (1001–1031) | FFI's backgrounds, path groups `bg_ff1_NN` (FfiBattleBg) |
| game_constant_int | 1212 | `BGM_MENU_OPEN` = 1075 (FFV has no such row) |
| se_asset | 1000 + FFI id | 1120–1123, 1145, 1156 opening sounds (FFV's own `ff1_se` bundle) |
| mapobject | 1000 + FFI id | 1184 `ef_ff1_e_015` (opening crystal effect, FFI bundle) |
| map script / entity set on map 1001 | FFI names | `sc_e_0001` (opening; skip block appended), `ev_e_0005` |
| system calls | FFI's names | opening text, sandstorm, stormy/normal sea, dark/normal sky (SystemCallTable) |
| message keys | `MSG_FF1_*` | |

**OPEN (decide before Phase 5):** one scheme for every future game, recorded here.
- Proposal: for each table, each game gets a range above FFV's current maximum, sized for that game.
- FFI keeps its current ranges.
- Characters: one `character_status` row per character, and room for dozens of characters per game (rule 7).

## 6. Open decisions

| Decision | Stage |
|---|---|
| Hidden reserve (5th) character | 2.5 |
| FFI items as new rows (decided: new rows, docs/ITEMS.md) | 5.0 |
| How closely to follow FFI's story text vs FFV-style event pacing | 6.3 / 6.4 |
| Id-registry scheme for future games | section 5 |
| When to switch config defaults to the FFI experience (decided 2026-12-13: now) | 7.4 |

## 7. How we work

- One change per run.
- Recon (log-only) before building.
- Every change verified with the self-test; logs first, screenshots sparingly.
- Feature work on its own branch, merged to main once verified, then pushed.
- Never save during tests.
- Docs say what is confirmed and what is inferred.
