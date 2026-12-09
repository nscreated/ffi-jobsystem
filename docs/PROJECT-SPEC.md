# Project specification (design decisions)

This file records decisions about how the mod should behave.
Findings about how the game works live in docs/RECENT-FINDINGS.md.

## Core rule: FFI is adapted to fit FFV's mechanics

- FFV's growth system is used for everything, including the FFI jobs.
  Level-ups, stat growth and job modifiers all come from FFV data.
- FFI is a source of content (sprites, UI layout, classes, monsters),
  not of mechanics. FFI growth curves are not used to drive stats.
- FFI job levels do not exist. Job level in the FFV menu stays at the
  normal FFV starting value of 0. This is expected FFV behavior, not a bug.
- Stats are base (character status row) plus job modifier, additive.
  Confirmed in MO-2 runs G, H0 and H.

## FFI class to FFV job mapping

| FFI class  | FFV job          | Status |
|------------|------------------|--------|
| Warrior    | Knight (7)          | decided |
| Knight     | Mystic Knight (20)  | decided |
| Thief      | Thief (2)           | proposed |
| Monk       | Monk (3)            | proposed |
| Red Mage   | Red Mage (4)        | proposed |
| White Mage | White Mage (5)      | proposed |
| Black Mage | Black Mage (6)      | proposed |

FFV job ids (system_en, docs/CHARACTERS_AND_JOBS.md): Freelancer 1, Thief 2, Monk 3, Red Mage 4,
White Mage 5, Black Mage 6, Knight 7, Mystic Knight 20, Beastmaster 21. All of the mapped ids were applied
in game in MO-7 (commands 7 Knight, 12 Thief, 8 Monk, 76 Red Mage, 56 White Mage, 62 Black Mage).

Note: the FFI promotion jobs (Knight, Ninja, Master and so on) are a later
question. Using Mystic Knight for the FFI Knight class is a starting-class
choice and does not by itself decide promotions.

## Party data layer (MO-2)

- Party is the four corps slots, each pointing at an owned character.
- Duplicate classes are allowed. Each owned character has its own job,
  stats and job command, even when several share a status row.
  Confirmed in run H (three Bartzes with three different jobs).
- The 5th owned character created by CreateSpecifyPlayerCharacters
  (a reserve) is acceptable. It is not to be removed unless it causes
  a visible problem.

## Long-term goal: large owned roster (not in the party)

- Design goal: many owned characters (possibly 30+) who are not in the
  party, with a FFVI-style scrollable party selector.
- Status: UNTESTED. The owned list looks uncapped in the data, but we
  have not tried more than 5. CreateSpecifyPlayerCharacters takes exactly
  five status ids, so extra characters would be added by another route
  (owned-character client), not yet investigated.
- Risks to test before committing to the design: stock status/equip
  screens with a large roster, story scripts (Join*, SaveCorps/RestoreCorps),
  and save/load of extra owned characters.
- The selector is a custom runtime-built screen (same approach as the
  FFI party select), part of the menu work (MO-5 or later).
- Planned cheap test: add a sixth owned character after creation and
  confirm the corps and menu still behave.
