# Current micro-objectives (Milestone 2, sub-milestone 1)

Goal: New Game shows an FFI-style four-slot party select (class + name, duplicates allowed). On confirm,
the game starts immediately on the world map, on foot, with those four characters, at the spot where Bartz
gets control in stock FFV. Sub-milestones 2 (six FFI characters) and 3 (hide FFV characters) come after.

Order and why: the pause makes everything else possible; the party data layer is already proven and is
needed by the menu; the slow-route test shows what the opening does to a custom party; skipping the opening
is the biggest unknown and makes every later test fast; the menu comes last because it only produces the
inputs the earlier pieces already accept (a config file stands in for it until then).

## MO-1. Pause after New Game  (mechanism proven, needs productizing)
- Have: NewGameHold freezes Time.timeScale for a fixed 3 s when the stock controller reaches Select.
- Do: (1) module `NewGameFlow` with Begin()/End(): open-ended hold, explicit release, 10 s failsafe,
  timeScale restored via unscaled time. (2) Input recon: which input system the game uses, TimeFunction
  members, whether the stock list controllers respond under timeScale 0. If not, use our own input
  (UnityEngine.Input is unscaled) or a tiny timeScale instead of 0. (3) Full-screen backdrop canvas
  (high sorting order) to cover the half-darkened title.
- Done when: a 30 s hold with a visible placeholder and working key input, then release, and the opening
  starts exactly as in stock.
- Switch: `[NewGame] Flow = Off | Config | Menu` (new). Existing `Hold` stays for testing.

## MO-2. Apply the party (data layer)  (proven in PartyTest, experimental)
- Do: promote PartyTest into `PartyApply` that takes four (status, job, name) choices and runs:
  CreateSpecifyPlayerCharacters (pad the 5th), corps fix, AddReleaseJob, SwitchJob, Change*, names.
- First runs: (G) options `userrelease,client,corpsfix` with no `change`, to learn which call applies
  stats/commands; (H) duplicates with different jobs and userrelease; (I) try removing the 5th owned
  character; (J) job lock: RemoveReleaseJob after applying, check stats/commands persist.
- Also decide: level/exp (Faris's row is level 3), starting gear and the stray commands 39/31.
- Done when: PartyDump shows the exact party for 3 test configs, including 3 Bartzes + 1 Galuf with
  different jobs, and exactly four owned characters.
- Switch: Flow = Config reads BepInEx/ff1-party.txt (same format as party_test.txt).

## MO-3. Control the party on a map  (slow-route verification, no new code beyond logging)
- Do: run the full stock opening (about 5 min) with the PartyTest party. At the world map check: how many
  characters follow, whether the opening reset the corps (SaveCorps/RestoreCorps/Join* scripts), names/jobs/
  stats in the pause menu, movement. Add a read-only log of the player's world-map position and direction
  at control (needs FieldPlayer members recon). That position is the MO-4 target.
- Done when: we know what the opening does to a custom party and have the exact start coordinates.

## MO-4. Start on the map (skip the opening)  (biggest unknown)
- Do: (a) summarize the mnemonics of sc_e_0001 (map-change, party, flag, chocobo operations) and export
  the scripts of maps 190, 198, 209, 576, 596 the same way; find the final transition to map 1 and what
  flags/state it sets. (b) Understand entry points: entity ids in entity_default.json (10001) and the
  world-map entities. (c) Cheap experiment during the hold: rewrite INT_START_MAP_ID/INT_MAP_POINTIN and
  log CurrentMapId and what happens (expect possible hangs; keep a failsafe). (d) Fallback: let the stock
  load start, then call MapManager.ChangeMap or skip the script. (e) Set any flags the opening sets
  (SystemFlag RidingVehicle etc.). (f) Make sure the party is on foot, not on the chocobo.
- Done when: New Game goes to the world map in about 10 s, on foot, four members, full control, at the
  recorded position.
- Switch: `[NewGame] StartMap = Off | Log | Try` (new).

## MO-5. Character selection menu
- 5a. Placeholder screen built in code (uGUI): four slots, left/right to cycle class, confirm. First roster
  is the five FFV characters with defaults Bartz=Mystic Knight(20), Lenna=White Mage(5), Galuf=Monk(3),
  Faris=Thief(2), Krile=Beastmaster(21).
- 5b. Naming: reuse NameContentListController/KeyboardManager if usable, else a minimal text entry.
- 5c. Duplicates in the menu (data layer already supports them).
- 5d. FFI skin: extractor exports FFI window sprites, cursors and class images (MANIFEST entries); the
  screen is assembled from FFV list classes plus those sprites (Route B).
- 5e. Confirm popup that lists the four chosen characters, like FFI's StartPopup.
- Done when: choose four, name them, confirm, and land on the map via MO-2 and MO-4.
- Switch: Flow = Menu.

## After sub-milestone 1
- Sub-milestone 2: six FFI characters as new character_status / growth_curve / intermediate_growth_curve /
  exp_table / character_asset rows (FFI stats are per-class rows with +1 steps; FFV's curves have none),
  job modifiers zeroed or new job rows, gear and command mapping by name, FFI sprites in the extractor.
- Sub-milestone 3: hide the FFV characters from the menu.
- Then discuss the worldmap and monsters.

## Parking lot
HP/MP formula (Bartz level 1 HP 36 vs curve 20); later story Join* scripts overwriting a custom party;
extractor Windows build; cleanup of AdStub, Trace and AdvertisementMode; TitleLogo default to Swap;
tag the repo (for example m2-party-jobs) after MO-2.

## Rules
Full-file heredocs, modular files, every experiment behind an Off-by-default switch, log-only first,
one change per run, say what is confirmed versus inferred, never save during experiments, never hook the
new-game path, do not touch the working opening.
