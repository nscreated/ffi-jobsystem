# FFI magic for FFV

The magic plan: FFV keeps its six spell levels and its formulas. White, Black and Time Magic get FFI's spells
on top of FFV's, 4–7 a level. Spell Power + random × magic multiplier, FFV's status resistances and element
nullification all apply unchanged.

- Rows: `tools/magic/gen.py` copies the nearest FFV spell for each new spell and applies the plan's values.
  Output: `src/FFV.FF1Mod/FfiMagicRows.cs`.
- Loader: `FfiMagic` adds the rows when FFV's master data exists. FFV's own rows are never changed.
- Config: `[Magic] Spells = FFI | Off` (default FFI). Needs `[Game] Current = FFI`.
- Levels: the new spells use FFV's spell levels. FFV's school abilities therefore cover them with no change:
  - White Mage / Black Mage / Time Mage can cast every owned spell of their school.
  - The other jobs' "White Magic Lv. N" abilities cover levels up to N. This includes Red Mage's Lv. 1–3 and the
    Knight's post-Bahamut White Lv. 3.
- Ownership: spells are owned by the party, as in FFV. Shops come with FFI's towns (MASTER-PLAN 5.3).
  - Tests: `MAGIC=all` gives every spell; `MAGIC=new` gives only the new ones.

## The spells

MP and power are on FFV's scale. Prices by level: 150 / 300 / 600 / 3000 / 6000 / 10000. Range: one, all
enemies, party or self, as listed.

| Lv | White | Black | Time |
|---|---|---|---|
| 1 | Dia: holy 30, one or all, MP 4, ignores Reflect<br>Invis: +20 evasion, MP 3 | Dark: Darkness, 90%, MP 3 | |
| 2 | NulShock: party immune to lightning, MP 6<br>Blindna: cures Darkness, MP 2<br>Vox: cures Silence, MP 3 | Focus: −25 evasion, MP 4 | Temper: +15% attack, stacks, MP 6<br>Hold: Paralyze, 80%, MP 6 |
| 3 | Diara: holy 65, MP 10<br>NulBlaze: party immune to fire, MP 9<br>Heal: party cure 25, MP 12 | Sleepra: all enemies Sleep, MP 12 | Slowra: Slow, one or all, MP 6 |
| 4 | NulFrost: party immune to ice, MP 12<br>Stona: cures Petrify, MP 8<br>Protera: party Protect, MP 18 | Focara: all enemies −25 evasion, MP 10<br>Quake: earth 75, all enemies, misses floating foes, MP 20 | Stun: Paralyze, bosses immune, MP 14 |
| 5 | Diaga: holy 110, MP 20<br>Healara: party cure 55, MP 24<br>Invisira: party +20 evasion, MP 15 | Scourge: poison 95 (Bio's formula), all enemies, MP 22<br>Blind: all enemies Darkness, 100%, MP 12 | Saber: self +30% attack, +100 accuracy, MP 20<br>Fear: enemies flee (FFI's Fear function), MP 18 |
| 6 | NulDeath: party immune to KO, Petrify, Old, MP 25<br>Healaga: party cure 105, MP 42<br>NulAll: nullifies all elements but holy, and Poison, MP 35<br>Diaja: holy 175, MP 30<br>Curaja: one ally to full HP and cures Esuna's statuses (Elixir's process, Esuna's function group), MP 40 | Kill: death, 90%, MP 30 | |

## How each effect is built

- Damage: FFV's process programs.
  - Dia–Diaja: Holy's ELEMENT_DAMAGE, holy element.
  - Quake: Titan's EARTHQUAKE, earth element.
  - Scourge: Bio's VIRUS, poison element.
  - Kill: Death's DEATH.
- Heals: Curaga's HEAL_ALL on the party.
- Status cures: Poisona's CURE_STATUS with the status to cure (function 11).
- Status spells: SET_STATUS_B / C with function 9 (add condition). Protera is the existing Protect condition
  (25) on the party.
- New conditions take FFI's own definitions. Both games share the condition enum (`Last.Defaine.ConditionType`)
  and the parameter enum.

  | Spell | Condition type | Grants |
  |---|---|---|
  | Invis | 13 | evasion |
  | Invisira | 104 | evasion |
  | Temper | 18 Brave | attack % |
  | Saber | 101 | attack %, accuracy |
  | NulShock / NulBlaze / NulFrost | 20 / 21 / 22 (Bar*) | their own null-element group |
  | NulDeath | 23 | immunity group KO / Petrify / Old (as Lifeshield) |
  | NulAll | 24 | null on 7 elements, Poison immunity |

- Focus / Focara: FFI's function 6, a parameter change for the rest of the battle.
- Fear: FFI's function 27 (Fear, value 40) only, as FFI. FFV's engine keeps the morale drop (the enemy's
  `TemporaryFear` / `ConfirmedFear`, +40 a cast) but never acts on it; `FfiFear` does (below).

## Magic list (menu)

- FFV draws a school's list 3 to a row, one row per level, with six fixed "Lv. n" labels. `FfiMagic` pads each
  level with blank cells to whole rows, so up / down moves through the grid as drawn.
  - The blank cells are 20 never-owned rows, 7181–7200, in no school.
- The labels follow the scroll, each on the first row of its level.
- The list scrolls to keep the cursor's row on screen; FFV's level view never had to scroll.
- Found on the way: the FFI monster ability copies (3001+) belonged to a spell school, so FFV listed them as blank
  White Magic. `tools/monsters/gen.py` now puts them in no school, as FFV's own monster copies.

## Special rules (`FfiSpellRules`)

FFV's formulas run unchanged; a postfix changes only these spells' per-target results, after FFV computes them
and before it applies them (`SerialBattleUtility.GetSerialCalcResultDic`). Only when the game is FFI.

| Rule | How |
|---|---|
| Dia–Diaja: undead only | Result on a target without FFV race 6 (undead) becomes a miss. |
| Kill: below 25% HP, ignores Death immunity | Result becomes a hit and the target goes to 0 HP; FFV's end-of-act check makes it KO. (Adding KO to the result is dropped by FFV's later immunity check; hiding KO in `ConfirmedResistanceCondtionList` is not consulted.) |
| Stun: only below the caster's level | Result on a target of equal or higher level becomes a miss. |
| Temper: up to +60% | FFV already stacks the condition (overlapped_type 1) without a limit; a 5th cast misses. |
| Diaja: pierces Shell | The target's Shell (condition 24) is set aside while FFV computes Diaja (`ClacExecuteFF5.MainExecution` prefix / postfix). Tested: on a 7000-HP undead (party 1197) with Shell, Diaja 1408 / 1512 against 1456 / 1416 without; Diaga, the control, 456 against 896. |
| Fear: frightened enemies flee, bosses never | `FfiFear`, a prefix on `BattleStatusControlInfo.ActDecision`: a non-boss FFI monster with fear decides an act; it may run instead (its act becomes Flee, 415, the FFI monsters' own). Chance per act: half its fear (one cast 20%, two 40%), +20 if its level is below the party's highest, at most 80%. FFV has no Fear spell; FFI's chance is in its engine and not in its data, so this formula is ours. |

## Blue Magic (MASTER-PLAN 4.6)

The Blue Mage opens at the Earth Crystal (after Lich, Red Mage branch). All 30 of FFV's Blue spells are learnable
from FFI's monsters, in travel order; the strongest (Mighty Guard) comes from the Stone Golems of the Flying Fortress
and the final Chaos Shrine.

How FFV learns (found 2026-12-12): at the end of a won battle `Last.Systems.StatusUpProvider.GetLearningAbility`
looks through the battle's acts for abilities of type 504 (Blue Magic) that hit a party member, for a character who
has Learning (ability 74, the Blue Mage's own). `BlueMagicData.BlueMagicLearningAbilityIds` maps teaching ability
ids to the spell (key = Blue spell 383-412). FFV's monster AI scripts use the Blue spell's own id (Goblin: `Act
381, 400`); the teaching ids in the table (724 for Goblin Punch ...) are the monster-side versions used when
confused, and target the monster's own side. Blue spells are the party's (every character owns them once learned).

How the mod teaches (`tools/monsters/gen.py`, `FfiBlueMagic`):
- FFI skills of a Blue spell's kind keep their FFI power and teach through a copy of their monster ability with
  type 504 (ids 3001+), linked to the spell at runtime from `monsters/blue.tsv` (added in FFI mode, taken out
  otherwise): Blaze -> Flamethrower, Flash / Ink -> Flash, Mind Blast, Poison Darts -> 1000 Needles,
  Chaos's Cyclone -> Aeroga, Tsunami -> Aqua Breath, Warmech's Nuke -> Missile.
- The other spells are added to suitable monsters as one more action (20% of their table), with the spell's own
  id, as FFV's scripts do; their MP is raised to 200 so they can cast.
- Every teaching monster gets a Control list (Beastmaster): Attack and its Blue spells (FFV's Control command
  row copied, new command / command_group rows). Spells that only touch the monster's own side (Mighty Guard,
  White Wind, Transfusion) are learned as in FFV: Control the monster and have it cast on the party.

| Monster | Blue spell | Where |
|---|---|---|
| Goblin, Goblin Guard | Goblin Punch | Chaos Shrine, world map |
| Crawler | Pond's Chorus | Marsh Cave |
| Shadow | Dark Spark | Marsh Cave |
| Gargoyle | Aero | Marsh Cave, Cavern of Earth |
| Werewolf | Moon Flute | Marsh Cave, Cavern of Earth |
| Mummy | Level 2 Old | Cavern of Earth |
| Piscodemon | Lilliputian Lyric | Cavern of Earth |
| Hill Gigas | Off-Guard | Cavern of Earth, Mount Gulg |
| Troll | ??? | Cavern of Earth |
| Earth Elemental | Level 4 Graviga | Cavern of Earth |
| Ogre Mage | Magic Hammer | Mount Gulg |
| Sphinx | Time Slip | Mount Gulg |
| Fire Elemental | Level 3 Flare | Mount Gulg |
| Lava Worm | Self-Destruct | Mount Gulg |
| Hellhound, Fire Hydra, Chimera, Red Dragon, Fire Lizard (Blaze) | Flamethrower | from Mount Gulg on |
| Specter | Doom | Ice Cavern |
| Dark Wizard | Level 5 Death | Ice Cavern |
| Manticore (Poison Darts) | 1000 Needles | from the Ice Cavern on |
| Kraken (Ink), Deepeyes (Flash) | Flash | Sunken Shrine |
| Mindflayer (Mind Blast) | Mind Blast | Sunken Shrine, Flying Fortress |
| Sahagin Prince, Sea Troll | Aqua Breath | Sunken Shrine |
| Water Naga | White Wind (Control) | Sunken Shrine |
| Wyvern | Aera | Mirage Tower |
| Sabertooth | Death Claw | Mirage Tower |
| Guardian, Soldier | Missile | Mirage Tower, Flying Fortress |
| Vampire, Vampire Lord | Vampire | Mirage Tower, Flying Fortress |
| Spirit Naga | Transfusion (Control) | Flying Fortress |
| Death Knight | Roulette | Flying Fortress, Chaos Shrine (past) |
| Air Elemental | Aeroga | Flying Fortress, Chaos Shrine (past) |
| Stone Golem | Mighty Guard (Control) | Flying Fortress, Chaos Shrine (past) |
| Warmech (Nuke) | Missile | Flying Fortress |
| Chaos (Cyclone, Tsunami) | Aeroga, Aqua Breath | the last battle (too late to use) |

Tested (2026-12-12, Blue Mage `FIRSTJOB=19`, `JOBLV=4:2,19:3`): Goblins (party 786) cast Goblin Punch (400) at the
party and the party owns 400 after the battle; a Hellhound's Blaze (copy 3002) teaches Flamethrower (399).
Not tested in game: Control lists (the battle keys race the ATB), the other teachers (same two paths).

## Status

Each item below is either a test result or still to do.

- Rows load, names and descriptions show, and the White list lays out by level (screenshots). **Tested.**
- Battle, through the test harness (`CAST=` in tools/autotest.sh; party state logged when it changes). **Tested:**
  - Invis (eva +20), Invisira (all, eva +20), Protera (Protect 25 on all), NulShock / NulBlaze / NulFrost /
    NulDeath / NulAll (their conditions on all), Saber (atk +30%), Temper (+15% per cast, capped at 4).
  - Dark (Blind 9), Sleepra (Sleep 7), Hold and Stun (Paralyze 8), Slowra (Slow 27, on a low-level target),
    Focus / Focara (evasion down: function 6 works), Fear (Wolves flee: 2 of 4 after two casts, battle over;
    Garland at fear 120 never rolls).
  - Dia 248, Diara / Diaga / Diaja damage; Dia family misses non-undead (Ogre) and hits undead (Mummy,
    Specter); Quake 166, Scourge 384 + its status, Kill (kills below 25% HP through immunity; at full HP immunity
    holds).
  - Status hits are level-based (FFV): Slowra / Stun / Kill miss high-level targets for a level-1 party.
  - Heal / Healara / Healaga bring the whole party from 1 HP back up (`HURT` token).
  - Curaja: from 1 HP to full (49 / 49) and cures the target's Blind (`HURT,ST9`). Blind: Darkness on about
    half of three Goblins a cast for a level-1 party (FFV's level-based hit).
- Cures. **Tested:** Blindna clears Blind and Vox clears Silence (harness `ST9/1,ST6/1`); Stona clears a
  Cockatrice's real Petrify (party 1069). A Petrify put on by the harness (`ST11`) is cured by neither Stona nor
  FFV's own Esuna: FFV keeps petrification somewhere besides the condition list, so stone tests need a real one.
  Petrify erases Blind, Silence and Protect (FFV's erase group), as in FFV.
- Still to do:
  - Spellblade Dark / Hold / Quake (deferred: FFV picks a blade's on-hit status by ability id in its battle code,
    `ClacExecuteFF5.CheckMagicSwordForAddCondition`; new blades need that mapped).
  - Blue Magic Fear: dropped (2026-12-12). Fear is sold as a spell (Black 5 above) and FFV has no Blue Fear;
    Goblins teach Goblin Punch instead (Blue Magic below).
  - The battle list (a plain list, `BattleQuantityAbilityInfomationController.GetAbilityListData`): FfiMagic
    orders it by level, then FFV's order, so new spells sit with their level. Not yet seen on screen: the scripted
    battle keys (`BATTLEKEYS=`) race the ATB, and a job switched by the test helper (`FIRSTJOB=`) shows Guard
    where its magic command should be in battle (the helper does not refresh battle commands).
  - FFI spell effects (GameContext): the six spells where FFV drew its own ef_ff5 effects now use FFI's ef_ff0
    ones in FFI mode (FfiSpellEffects; Thundaga seen in a frame sheet).
  - The 31 new spells use FFI's own animations and sounds (FfiBattleEffects): FFI's 27 effect bundles (ef_ff1_*
    and ef_ff0 blind / hold / fear / scourge / quake / stun / kill) and its two battle SE bundles, from
    ff1-cache/battlefx (extractor; manifest.tsv keeps the asset names' case). Rows: battle_effect_asset and
    se_asset 7101+. Heal / Healara / Healaga / Stona use FFV's own ef_ff0 rows, as FFI does. Dia's beam seen in a
    frame sheet; the sounds are not checked by ear.
