# FFI monsters in FFV (branch `monsters`)

FFI's 129 monsters, their battles (monster parties) and FFI's world-map encounters are **added** to FFV
under new ids. None of FFV's monsters, abilities, parties or encounter areas are changed.

Switch: `[Monsters] Ffi = Off | On` (default Off). With it on, the FFI world map (map 1001,
`[Map] World = FFI`) uses FFI's own random encounters. FFV's world map and dungeons keep FFV's.

## Pipeline

1. **The extractor** (`tools/extractor`, the `monsters` step) needs the FFV install as well, because
   rows and abilities are copied from FFV's. It:
   - copies FFI's 58 monster sprite bundles (`mn_ff1_NNN`, 520 KB) to `ff1-cache/monsters/sprites/` as-is;
   - dumps both games' monster tables, English text and monster AI scripts to `ff1-cache/monsters/src/`;
   - runs `tools/monsters/gen.py` on that dump.

   For development, `python3 tools/monsters/gen.py [out]` does the same from `extracted/`. Both give
   identical rows (checked). gen.py writes:
   - `rows/*.csv`: FFV-format rows.
   - `messages.tsv`: names.
   - `ai/*.json`: AI scripts.
   - `report.tsv`: every monster's FFI stats → FFV stats and its action tables, for review.
2. `src/FFV.FF1Mod/FfiMonsters.cs` adds the rows to `MasterManager` lists, the names to the message
   dictionary, the AI scripts (TextAssets, path group `monster_ai`) and the sprites (path groups
   `mn_ff1_NNN`, keys `MN_FF1_NNN_C00`, loaded with `AssetBundle.LoadFromFile`) to `ResourceManager`. It
   puts the assets back if FFV unloads them.

### Ids

| table | new ids | FFV's max |
|---|---|---|
| monster | 1000 + FFI id (1001–1129) | 517 |
| monster_asset | 1000 + FFI id | 301 |
| monster_ai_script | 1000 + FFI monster id | 384 |
| monster_party | 1000 + FFI id (1001–1830) | 660 |
| monster_set | 1000 + FFI id | 256 |
| encount_area | 1000 + FFI id; area numbers + 500 (600–763) | 412 (number) |
| encount_area_grid | 5 + FFI id (6, 7) | 3 |
| ability (FFI-named copies) | 3001+ | 1175 |
| content (their names) | 5001+ | 1690 |
| attribute / condition group | group 3001+, row 10001+ | |
| species group | 101+ | 14 |

Map 1001's `encount_grid.json` cells and its `unique_grid_number` list get +500 when monsters are on
(WorldMap.cs). Map 1001's row then uses grid 6 and FFI's steps (150–200, −5). With monsters off it
keeps the old values (steps 30000, no random battles).

## Stats (decision: act and archetype, 2026-12-18)

Each FFI monster has the stats FFV gives a monster of the same kind at the same point of the story. Gil, species,
elements, statuses, attacks and AI odds stay FFI's. This replaces the balance sheet of 2026-12-16 (one multiplier
per monster). Workbook: `research/ff1-monster-balance.xlsx` (git-ignored), with a note for every monster.

    python3 tools/monsters/export_csv.py       # once: both games' lists -> extracted/csv
    python3 tools/monsters/translate.py        # once: FFI's list in FFV's terms (MP, % evasion)
    python3 tools/monsters/match.py            # the result and its checks, printed
    python3 tools/monsters/match_sheet.py      # -> the workbook (needs openpyxl). OVERWRITES hand edits in it
    python3 tools/monsters/import_sheet.py     # workbook -> tools/monsters/stats.py (tracked, goes into the extractor)
    python3 tools/monsters/gen.py              # -> the game's ff1-cache/monsters

To change one monster's numbers, edit the workbook and run the last two. To change its archetype, scene or model
boss, edit `archetypes.py` and run from `match.py` on.

- **Scenes:** FFI's nine scenes lie on FFV's Worlds 1 and 2 only (FFI is shorter). World 3 is not used.
- **Ranges:** per archetype and point, the 20th to 80th percentile of FFV's own monsters, nearby ones counting most;
  HP, attack, hits, agility, level and EXP as a multiple of FFV's trend. FFI's rank inside the archetype picks the place.
- **Outside the ranges on purpose:** multi-hitters (an ordinary total in more blows); Green Slime and Black Flan
  (FFI's defense 255: 75% / 90% of the area's best weapon).
- **Bosses** copy a named FFV boss (`BOSS`); Chaos is the Exdeath of World 2's end, the rematches lead up to him.
  They give no EXP, as FFV's.
- **EXP** is FFV's, x3 up to the Marsh Cave and back to x1 by Lich, since FFI has few early battles. The model's
  party is level 34 at Chaos (at 1x EXP, the default; about 40 with the Boost menu's 2x).
- **Magic** is mostly 0, as FFV's. Even so Firaga (Dark Wizard) and Flare (Death Knight) take 90-100% of an average
  member's HP where they are met: left so, since attacks stay FFI's.
- gen.py raises MP where the added Blue spell needs it (two casts).

| monster | L | HP | attack x hits | defense | evasion | EXP | gil |
|---|---|---|---|---|---|---|---|
| Goblin | 2 | 14 | 4 x 2 | 0 | 0 | 23 | 6 |
| Ogre | 16 | 329 | 21 x 5 | 0 | 0 | 463 | 195 |
| Green Slime | 16 | 271 | 20 x 4 | 50 | 0 | 309 | 20 |
| Dark Wizard | 30 | 959 | 33 x 6 | 5 | 0 | 560 | 1,095 |
| Red Dragon | 29 | 3,609 | 45 x 8 | 19 | 8 | 3,137 | 4,000 |
| Garland (boss) | 5 | 250 | 7 x 2 | 0 | 0 | 0 | 250 |
| Lich (boss) | 28 | 8,900 | 39 x 7 | 18 | 10 | 0 | 3,000 |
| Warmech | 29 | 19,999 | 40 x 25 | 40 | 0 | 10,252 | 32,000 |
| Chaos (boss) | 66 | 32,768 | 58 x 20 | 25 | 10 | 0 | 0 |

Tested in battle: Goblins, Chaos (his blows did 1,260-1,280 to unarmored members, the model says 1,160-1,300).
The rest is from the model.

**ABP** (not in the sheet): FFV's own averages by the highest monster level in the battle, which FFV's ABP follows (rank
correlation 0.77; with the number of monsters 0.10). Random battles give 1 to about level 22, then 2, 3 and 4. Bosses: Garland
5, Astos and Vampire 8, the fiends 10-15, their rematches 20, Chaos 0 (as FFV's last boss); Warmech 20. The model expects
about 170 ABP per character by FFI's level 25 and 670 by the end.

Accuracy is 75 and critical 0 (FFV's constants). The model leaves out healing, spells and buffs on the party's side.

## Encounter rate

FFI's monster sets and their rates are copied as they are. FFV's engine draws a party the way FFI's does
(measured: each party's share = its rate / 1000). The steps between battles differ: the counter grows by the
terrain's `foot_information.subtract_steps` each step until it reaches a random target in the map's
[required_steps_min, max]. The map row's own `subtract_steps` is not used (measured). FFI's terrain adds 6 a
step and FFV's 5, so FFI's targets are scaled by 5/6. The world's 150–200 becomes 125–167: 25–33 steps, as in
FFI.

The target is redrawn only after a battle, from the map the battle was on; a map change keeps it and the save
stores it. A story battle in a town (steps 30000) therefore used to switch random battles off everywhere
afterwards. `FfiEncounters` redraws a 30000 target on the first map that has random battles (old saves too).

## Elements, statuses, species

- **Elements:** FFI fire / ice / bolt / earth / poison / Dia map to FFV fire / ice / thunder / earth /
  poison / holy. FFI "weak" becomes FFV weak (type 1). FFI "resist" becomes FFV **half** (type 2).
  - Decision: half is FFI's meaning. FFV monsters normally use null (3) or absorb (4). Not yet
    verified in battle.
- **Status elements** become status immunities:
  - FFI status (5): silence, sleep, paralyze, blind, confuse.
  - FFI poison/stone (6): poison, petrify.
  - FFI time (7): slow, stop.
  - FFI death (8): KO.
  - FFI's own condition-resist groups are translated id by id.
- **Bosses** also get FFV's usual boss immunities (group 537), so Stop or Toad don't trivialise a fiend
  under ATB.
- **Regen:** FFI's initial regen (Vampire, Trolls…) becomes FFV's regen group 601.
- **Species:**
  - undead → undead, dragon → dragon, beast and aquatic → creature, mage and giant → human.
  - FFI "regenerative" and "magical" have no FFV species.

## Abilities

- **Spells:** FFI spells that FFV also has (same name) use FFV's own spell, e.g. Fire, Fira, Firaga,
  Sleep, Slow, Haste, Death, Flare, Stop.
- **Everything else** is a copy of the closest FFV ability, under the FFI name (new id + content row +
  message):
  - status spells: Dark, Hold, Stun, Blind, Kill, Warp;
  - healing: Heal, Healara, Healaga, Curaja;
  - buffs and debuffs: Scourge, Slowra, Protera, Invisira, NulBlaze, NulAll;
  - all monster skills (Icestorm, Gaze, Flash, Stone Gas, Mind Blast, Poison Gas, Thunderbolt, Deadly
    Gas, Snort, Nuke, Ink, Poison Darts, Cyclone…).
- **Status skills** inflict FFI's own status: the FFI function group is read and put on the copy's
  function group.
  - Copies of Demon Eye (SET_STATUS_A).
  - Area range for the FFI "all" ones.
  - Deadly Gas (KO, all) hits 40 % instead of 99 %.
- **Damage skills** use FFV formulas, so the monster's (scaled) level and magic decide their power:
  - Blaze is FFV's Blaze; Icestorm is a copy of Ice Storm.
  - Icestorm and Earthquake have their own power (30 for Winter Wolves, 55, and 60): FFV's Ice Storm (140) took 570 HP
    from everyone in a party with 290.
  - Nuke is Atomic Ray, made non-elemental.
  - Cyclone is Breath Wing, made non-elemental.
  - Tsunami is FFV's monster Tsunami.
- **Dropped:** Focus (Water Naga), since FFV has no evasion-down. Its weight goes to her other spells.
- **Normal attack:** FFV's monster attack (381). When confused, FFV's confused attack (721). Flee is
  FFV's 415, which always works; FFI's fails more often than not, so its odds are FFI's times 0.4 (`FLEE_SUCCESS`).

Blue Magic (docs/MAGIC.md "Blue Magic"): `BLUE_FFI` (FFI skills that teach: a type-504 copy each, listed in
`blue.tsv`), `BLUE_TEACH` (monster -> FFV Blue spell, one more action at `BLUE_WEIGHT` 20%, the spell's own id;
`BLUE_TEST_WEIGHT` overrides it for tests), Control groups (group_type 1001+, command 1001+, command_group 1001+).

## AI: ATB patterns (new, `make_ai` in gen.py)

FFI has one weighted action table per monster. FFV scripts are rotations, evaluated each time the
monster's ATB fills.

- **Every monster:**
  - Turns 1 and 2 use FFI's weights.
  - Turn 3 is a "skill turn" with the attack weight halved. A monster with skills shows them about every
    third action, as often as FFI's odds allow. Flee has the same odds on every turn; a monster with only Attack
    and Flee has no skill turn.
  - When confused, it attacks its allies (as FFV's own scripts do).
- **Bosses:**
  - At ≤ 50 % HP, a second phase: it opens with its strongest ability (tier list: Flare, Nuke,
    -aga spells, Tsunami, Cyclone, Earthquake; then Death / Warp / Stop; then -ara spells and breaths…),
    then uses its skills with plain attacks cut to a third and no fleeing.
  - Chaos also has a third phase at ≤ 25 % HP: opens with Flare and doubles its top-tier spells and
    skills.
- Touch attacks (Ghoul paralysis, Cobra poison, Cockatrice stone…: FFI `attack_plus`, 38 monsters): the generator
  writes FFV's condition id into FFV's `attack_plus` column, which FFV's engine does not read (a Green Slime's hits
  added nothing). `FfiSpellRules.Touch` adds it to the result when an FFI monster's attack (381) does damage, at
  50% (tunable, `TouchChance`); the target's immunities are FFV's. Tested: Green Slime poisons; Ghoul paralyzes
  (condition 8, with the `STRONG=1` test party). Runs with
  `[Magic] Spells = FFI` (the hook is patched there).
- **Not yet built:** counters (FFV's "when hit by magic, counter with X"). FFI's monsters have none in their data
  (FFI has no counters); left out.

## Other fields (decisions)

- **Normal-attack effect:** `battle_effect_asset_id` 0, i.e. FFV's default (FFI's effect ids don't
  match FFV's).
- **Control / Release:** `command_group_type` 12 and `release_ability_random_group_id` 139, FFV's most
  common values (FFV's own lists).
- **Drops:** FFI drops matched to FFV items by name (`drop_rate` 100, first match). Steal: Potion, plus
  the matched drop.
- **Parties:**
  - FFI positions and formation groups copied as-is (they render sensibly: screenshot of 5 Goblins).
  - FFI's `not_escape` copied (same codes).
  - Battle pattern and BGM: FFV's most common for that `not_escape`, i.e. FFV battle and boss themes.
  - Background: FFV 1 for forced battles; random battles use the terrain's.
  - AP: see "ABP" above.
  - FFI's battle backgrounds and boss music: each party keeps FFI's background (row 1000 + FFI id, FfiBattleBg)
    and track (1000 + FFI bgm id, FfiMusic); without them, or when the game is not FFI, FFV's background 1 and
    battle / boss theme (6 / 18).

## Testing (tools/autotest.sh)

| run | what it does |
|---|---|
| `BATTLE=<party id>` | Starts that battle on the map (FFV's encounter call) and logs the enemies (name, monster id, HP, asset, AI, sprite). It then watches 25 s, pressing Confirm for the party, and logs every act (`[BATTLE] act <monster> -> <ability>`). |
| `ENEMYHP=<percent>` | Starts the enemies at that HP %, to reach boss phases. |
| `REFILL=true` | Keeps the party's HP full. |
| `WALK=true` | Walks the map (south, then west / east) until a random battle starts, then watches it. |

Verified:

| case | result |
|---|---|
| party 1001 | 5 FFI Goblins, FFI sprite 32×32, name "Goblin", 16 HP |
| party 1130 | Winter Wolves attack and use Icestorm (copy 3001) |
| party 1346, ENEMYHP=20 | Chaos opens with Flare (phase 3), then Blizzara, Tsunami |
| WALK on map 1001 | random battle of FFI Goblins from monster set 1052 (FFI's Corneria set); the level-1 party wins |

## Checks (2026-12-11)

- Element affinities: Fire 128 / Blizzard 32 on a Mummy (weak fire, half ice) against 60 / 64 on an Ogre (none).
- World encounters: all 128 FFI encounter areas (4096 terrain cells), their monster sets and set rates match FFI's
  own tables under the id offsets, with no set or party missing (a script over ff1-cache/monsters/rows against
  FFI's master data).
- Drops: **work**. Battle results log the spoils (`[JOBS] spoils: … items […]; bag before the spoils …`). With the
  `STRONG=1` party, six Sahagins (Potion drop) dropped a Potion in 2 of 2 fights (FFV gives at most one item a
  battle). The earlier empty results (7 kills) were FFV's random roll; a vanilla party of six Potion droppers (595)
  dropped nothing in 2 fights.
- Steals: **work**. Eight Steals (FFV ability 11) on Sahagins took one Potion (in the bag before the spoils).
  FFI has no Steal, so every FFI monster has Potion plus its matched drop to steal (gen.py `drops`).

