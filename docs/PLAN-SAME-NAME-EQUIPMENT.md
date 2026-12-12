# Plan: FFI/FFV same-name equipment (merge or "Ⅰ"), armlets, FFI-aligned job permissions

## Context
Phase 5.0 added every FFI weapon and armor piece as a new row. Many share a name with an FFV piece. Your
decisions (2026-12-12):
- **Merge.** A common, shop-buyable piece that differs only a little in power is removed from the FFI rows.
  FFV's piece is used instead, with no numeral.
- **Keep both with "Ⅰ".** A same-name piece that differs greatly in power or by ability keeps its FFI row and
  gets "Ⅰ" (U+2160; a plain "I" if the font lacks it). Only Ⅰ versions appear in this mod. Other games'
  duplicate names get numerals later, beyond the intermediate goal.
- **Armlets.** Every armlet in the game is FFV's accessory. FFI's body-armor armlets are removed.
- **Permissions.**
  - The 6 FFI jobs (Knight, Thief, Monk, Red Mage, White Mage, Black Mage) get FFI-aligned permissions, FFV
    pieces included.
  - Ninja and the 15 non-FFI jobs follow FFV conventions.
  - A Ⅰ piece and its V namesake allow the same jobs.
- Sprites and animations of merged pieces: undecided, so they stay FFV's for now.
- Excalibur and Masamune stay separate, per your idea of keeping each game's unique swords apart.

There is also a bug in the earlier weapon fix. An FFI weapon inherits the battle formula of the FFV weapon it
looks like, and some looks carry special formulas:
- Excalibur gets Brave Blade's "weaker after fleeing".
- Power Staff, Mage's Staff and Crosier get Sage's Staff's AQ_BREATH.
- Wizard's Staff gets Judgment Staff's ELEMENT_DAMAGE.
- Wyrmkiller and Coral Sword get Rune Blade's MP-burning critical.

## Decided lists

**Merge into FFV's piece** (FFI content → FFV content in `ContentMap`, FFI row dropped):
- Weapons: Knife, Dagger, Mythril Knife, Mythril Hammer, Staff.
- Armor: Leather Armor, Iron Armor, Leather Shield, Iron Shield, Mythril Shield, Leather Cap.
- Armlets, by rank:
  - FFI Copper Armlet → FFV Silver Armlet;
  - Silver Armlet → Silver Armlet;
  - Ruby Armlet → Power Armlet;
  - Diamond Armlet → Diamond Armlet.
  - Two FFI armlets map to Silver Armlet, so shop lists drop the duplicate entry.

**Keep with "Ⅰ":**
- Weapons: Broadsword, Longsword (FFV: Long Sword), Mythril Sword, Battle Axe, Rune Blade, Coral Sword, Great Sword,
  Defender, Excalibur, Masamune, Thor's Hammer, Healing Staff, Power Staff, Ice Brand (FFV: Icebrand).
- Armor: White Robe, Black Robe, Diamond Armor, Mythril Helm, Diamond Helm, Ribbon, Ice Shield, Flame Shield,
  Diamond Shield, Aegis Shield, Mythril Gloves, Gauntlets, Protect Ring.

**No numeral (different names):** Flame Sword (FFV: Flametongue), Sasuke's Blade (FFV: Sasuke's Katana).

**Check in the generator:** no FFV namesake of a Ⅰ piece may be placed in FFI-mode shops, chests or ladders.

## Consequence to confirm: the body slot of FFI's light-armor classes
FFI's Thief, Monk and mages wore armlets as body armor. Without them, Black Mage's body slot is Clothes, then
Black Robe Ⅰ (a chest), and nothing in between.
- **Recommendation:** where FFI's shops sold armlets, also sell FFV's robe ladder (Cotton Robe, Silk Robe,
  Sage's Surplice, Gaia Gear, Luminous Robe) at matching ranks.
- Give the robe kind to the FFI classes whose FFI body options were armlets.
- These are FFV-only pieces, but they're the kind you allowed: "needed to make the jobs make sense".
- The chest-fairness tables are re-run for armor to confirm no job's body slot stalls.

## Permission model (`tools/items/gen.py`)
1. **Kinds.** Every weapon and armor piece, FFI or FFV, gets one FFV kind:
   - weapons: knife, sword, knight sword, katana, spear, axe/hammer, staff, rod, bow, boomerang, throw, harp,
     bell, whip, flail;
   - armor: shield, helm, hat, heavy, light, robe, gauntlet, accessory.
   - FFI's hammer (category 9) is treated as FFV's axe/hammer (8), and FFI's nunchaku as a flail.
2. **Pairs.** Each Ⅰ piece is paired with its V namesake.
3. **Jobs per piece:**
   - The 6 FFI jobs: allowed if the FFI class (promoted class folded in) can equip the FFI member of the pair.
     For an FFV piece with no FFI namesake, the rule is per kind:
     - If FFI has the kind, the job gets it when it can equip most of FFI's shop pieces of that kind. For
       example, White Mage gets FFV's hammers and staves.
     - If FFI lacks the kind, FFV's own convention for that job applies.
   - Ninja and the other 15 jobs: FFV's convention, which is the FFV member's job group, or the FFV kind
     ladder's (today's `W_RULE` / `A_RULE`).
   - Freelancer: everything.
4. **Output:**
   - FFI rows get the resulting job groups (rows 1001+).
   - FFV pieces whose permission changes get a full row copy with the new group, in `FfiItemRows.FfvPermissionRows`.

## Runtime
- **`src/FFV.FF1Mod/FfiItems.cs`:**
  - In FFI mode (`GameContext.Ffi`), each FFV row in `FfvPermissionRows` is replaced in `MasterManager`'s dictionary
    by `new Weapon(line)` / `new Armor(line)`. The original object is kept and restored outside FFI mode.
  - Master files are never written. This is a deliberate FFI-mode exception to "never overwrite FFV rows" and
    gets a note in `docs/MASTER-PLAN.md`.
- **Ⅰ names:** added to the FFI piece's own `MSG_FF1_*` name in the generator.
- **`src/FFV.FF1Mod/FfiWeaponData.cs`:** the battle formula comes from a plain FFV weapon of the same kind, not
  the look weapon:
  - knife 2 (DAGGER), sword 19 (SWORD), knight sword 30 (SWORD), katana 60 (BLADE), axe/hammer 49 (AXE),
    staff 78 (AXE), flail 85 (FRAIL);
  - the generator emits `WeaponFormula` (ours → FFV id).

## Steps (one change per run; commit and push each)
1. Formula fix. Test: Excalibur and Power Staff hit for normal damage in an `ITEMS=all` battle.
2. Merges and armlets (generator `SAME` table, `ContentMap`, rows dropped). Test: the start Knife is FFV's
   Knife (content 60), and the `ITEMS=all` bag has no duplicate names and no FFI armlets.
3. Ⅰ names, plus a font check by screenshot of the Items list.
4. Permission model, `FfvPermissionRows` and the FFI-mode swap. Tests:
   - the equip "who can equip" view shows FFV's Mythril Hammer open to White Mage;
   - Broadsword Ⅰ and FFV's Broadsword list the same jobs;
   - FFV's own game (`[Game]` FFV) is unchanged.
5. Robe ladder for the light-armor classes (if confirmed), plus re-running the armor fairness tables.
6. Docs: ITEMS.md decisions 1, 3 and 4 and the tables (a "same name" column); the MASTER-PLAN 5.0 entry and the
   rule note.

## Verification
- `python3 tools/items/gen.py` runs clean, including the namesake check. `dotnet build src/FFV.FF1Mod`.
- `ITEMS=all BATTLE=1001 STRONG=1`: every FFI weapon kind hits (`[ITEMS]` / `[SPELLRULE]` logs).
- Screenshots: the Items list (Ⅰ glyph), the equip screens for White Mage (Mythril Hammer) and Black Mage (Staff),
  and FFV mode's equip screen unchanged.
