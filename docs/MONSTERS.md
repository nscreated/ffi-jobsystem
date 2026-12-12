# FFI monsters in FFV (branch `monsters`)

FFI's 129 monsters, their battles (monster parties) and FFI's world-map encounters are **added** to FFV
under new ids. None of FFV's monsters, abilities, parties or encounter areas are changed.

Switch: `[Monsters] Ffi = Off | On` (default Off). With it on, the FFI world map (map 1001,
`[Map] World = FFI`) uses FFI's own random encounters. FFV's world map and dungeons keep FFV's.

## Pipeline

1. **The extractor** (`tools/extractor`, the `monsters` step) needs the FFV install as well, because
   monsters are scaled against FFV's. It:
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

## Stat scaling (decision: rank / quantile mapping)

Each stat moves a monster from its rank among FFI monsters to the same rank among FFV monsters.
Regular monsters and bosses are ranked separately.
- The weakest FFI monster lands where FFV's weakest is, and the hardest where FFV's hardest is.
- Order inside FFI is kept, so every monster stays recognisable relative to the others.
- HP, exp and gil interpolate in log space; the other stats interpolate linearly.

FFV pools, and what is left out of them:
- **Regular:** real random encounters (exp > 0). Left out: Magic Pot and Crystelle (gimmicks).
- **Bosses:** attack ≥ 5 (no inert parts).

| FFV stat | from FFI |
|---|---|
| hp | hp |
| lv, mp | HP rank (FFI has neither) |
| attack | attack |
| attack_count (FFV's damage multiplier) | FFI hits × attack ranked against FFV attack × multiplier, then divided by the new attack. FFI's multi-hit becomes a bigger multiplier, since FFV monsters don't hit several times. |
| defense | defense |
| ability_defense | FFI magic defense (`magic_evasion_rate`) |
| evasion_rate, magic_evasion_rate, agility | same-named FFI stat |
| magic | intelligence, ranked among monsters that cast or use skills, mapped onto FFV casters' magic. FFV's top 5 % is left out. Non-casters get 0. |
| exp, gil | same-named FFI stat |
| accuracy 75, critical 0 | FFV's constants |

Anchor results (report.tsv has them all):

| monster | HP | lv | attack × multiplier | note |
|---|---|---|---|---|
| Goblin | 16 | 1 | 5 × 2 | FFV's Goblin is 16 HP, 5 × 1 |
| Garland (first boss) | 250 | 1 | 7 × 2 | like Wing Raptor |
| Warmech (top regular) | 39,393 | 63 | | FFV's top regular is Tonberry, 39,393 |
| Chaos (top boss) | 60,000 | 99 | 175 × 5 | magic 60 |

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
  - Nuke is Atomic Ray, made non-elemental.
  - Cyclone is Breath Wing, made non-elemental.
  - Tsunami is FFV's monster Tsunami.
- **Dropped:** Focus (Water Naga), since FFV has no evasion-down. Its weight goes to her other spells.
- **Normal attack:** FFV's monster attack (381). When confused, FFV's confused attack (721). Flee is
  FFV's 415.

Blue Magic (docs/MAGIC.md "Blue Magic"): `BLUE_FFI` (FFI skills that teach: a type-504 copy each, listed in
`blue.tsv`), `BLUE_TEACH` (monster -> FFV Blue spell, one more action at `BLUE_WEIGHT` 20%, the spell's own id;
`BLUE_TEST_WEIGHT` overrides it for tests), Control groups (group_type 1001+, command 1001+, command_group 1001+).

## AI: ATB patterns (new, `make_ai` in gen.py)

FFI has one weighted action table per monster. FFV scripts are rotations, evaluated each time the
monster's ATB fills.

- **Every monster:**
  - Turns 1 and 2 use FFI's weights.
  - Turn 3 is a "skill turn" with the attack weight halved. A monster with skills shows them about every
    third action, as often as FFI's odds allow.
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
  - AP: FFI party exp ranked against FFV AP.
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

