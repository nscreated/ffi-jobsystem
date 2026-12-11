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
| 5 | Diaga: holy 110, MP 20<br>Healara: party cure 55, MP 24<br>Invisira: party +20 evasion, MP 15 | Scourge: poison 95 (Bio's formula), all enemies, MP 22 | Saber: self +30% attack, +100 accuracy, MP 20<br>Fear: enemies flee (FFI's Fear function) and −25% attack, MP 18 |
| 6 | NulDeath: party immune to KO, Petrify, Old, MP 25<br>Healaga: party cure 105, MP 42<br>NulAll: nullifies all elements but holy, and Poison, MP 35<br>Diaja: holy 175, MP 30 | Kill: death, 90%, MP 30 | |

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
- Fear: FFI's function 27 (Fear, value 40), plus an attack-down condition.

## Magic list (menu)

- FFV draws a school's list 3 to a row, one row per level, with six fixed "Lv. n" labels. `FfiMagic` pads each
  level with blank cells to whole rows, so up / down moves through the grid as drawn.
  - The blank cells are 20 never-owned rows, 7181–7200, in no school.
- The labels follow the scroll, each on the first row of its level.
- The list scrolls to keep the cursor's row on screen; FFV's level view never had to scroll.
- Found on the way: the FFI monster ability copies (3001+) belonged to a spell school, so FFV listed them as blank
  White Magic. `tools/monsters/gen.py` now puts them in no school, as FFV's own monster copies.

## Status

Each item below is either a test result or still to do.

- Rows load, names and descriptions show, and the White list lays out by level (screenshots). **Tested.**
- Casting in battle, and each effect: **not yet tested.** In particular, FFV's battle code may or may not act
  on:
  - FFI's condition types 13 / 18 / 101 / 104;
  - functions 6 (Focus) and 27 (Fear).
- Still to do:
  - Dia's undead-only rule (FFV has no species filter on spells; needs a damage hook).
  - Kill's "ignores Death immunity below 25% HP".
  - Stun's "only below the caster's level".
  - Temper's four-cast cap.
  - Diaja piercing Shell.
  - Spellblade Dark / Hold / Quake.
  - Blue Magic Fear (Goblins and Imps).
  - The battle list layout.
  - FFI spell effects (GameContext).
