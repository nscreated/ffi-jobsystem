# Project specification (design decisions)

> Big picture (goals, phases, coexistence rules, id registry): docs/MASTER-PLAN.md.

This file records decisions about how the mod should behave.
Findings about how the game works live in docs/RECENT-FINDINGS.md.

## Core rule: FFV engine, job design from docs/JOB-PROGRESSION-SPEC.md

- FFV's growth system drives character levels and stats (base status row plus job modifier, additive;
  confirmed in MO-2 runs G, H0 and H).
- Jobs, job levels (Lv 3 cap before Bahamut), command slots, stat deltas, unlocks and sprites follow
  docs/JOB-PROGRESSION-SPEC.md, which wins over this file where they disagree (user decision 2026-12-09).
- FFI and FFIII are sources of content (sprites, UI layout, monsters), not of growth mechanics.

## Starting jobs (from JOB-PROGRESSION-SPEC)

- Game start: Knight 7, Monk 3, Thief 2, White Mage 5, Black Mage 6, Red Mage 4.
- Mystic Knight 20 and Beastmaster 21 are Earth Crystal (Lich) jobs, not starting jobs.
- Knight uses FFI's Warrior sprite before Bahamut and FFI's Knight sprite after (likewise Monk/Master,
  White/White Wizard, Black/Black Wizard, Red/Red Wizard).

FFV job ids (system_en, docs/CHARACTERS_AND_JOBS.md): Freelancer 1, Thief 2, Monk 3, Red Mage 4,
White Mage 5, Black Mage 6, Knight 7, Mystic Knight 20, Beastmaster 21. All of the mapped ids were applied
in game in MO-7 (commands 7 Knight, 12 Thief, 8 Monk, 76 Red Mage, 56 White Mage, 62 Black Mage).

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
