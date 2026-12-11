# Current stage tracker

> Phases and stages: docs/MASTER-PLAN.md. This file tracks the stage being worked on in detail.
> Below: the record of Milestone 2 (now MASTER-PLAN phase 2, DONE).

## Milestone 2 micro-objectives (done)

Goal: New Game shows an FFI-style four-slot party select (class + name, duplicates allowed). On confirm,
the game starts immediately on the world map, on foot, with those four characters, at the spot where Bartz
gets control in stock FFV. Sub-milestones 2 (six FFI characters) and 3 (hide FFV characters) come after.

Design decisions live in docs/PROJECT-SPEC.md (FFV mechanics for everything, FFI class mapping,
large-roster goal). Findings live in docs/RECENT-FINDINGS.md.

Status: sub-milestones 1, 2 and 3 are COMPLETE (2026-12-09).
- Sub-milestone 1: MO-1, MO-2, MO-3, MO-4, MO-5 and MO-7 DONE (tags m2-startmap, m2-startmap-v2, m2-mo4,
  m2-mo2, m2-mo1, m2-mo7, m2-mo5). MO-6 scrapped.
- Sub-milestone 2: six new characters (status 7..12, no canon names, one per starting job, identical base
  stats), FFI/FFIII battle, menu and field sprites per job, FFI's suggested-name pool, max HP/MP recomputed
  after the job switch. Details in RECENT-FINDINGS (stage A, stage B, HP/MP, field sprites).
- Sub-milestone 3: [NewGame] Roster defaults to New, so the party menu offers only the six new characters
  and FFV's cast never joins. Roster = FFV keeps the old Bartz..Krile roster (kept on purpose: FFV
  characters may become playable later).
Next: discuss what follows (see "After sub-milestone 3").

Order and why: the party data layer is needed by the menu; the pause makes the menu possible; the menu comes
last because it only produces inputs the earlier pieces already accept (a config file stands in for it
until then). Skipping the opening is done, so every test now takes about 25 s from launch to the map.

## Findings that changed the plan (details in docs/RECENT-FINDINGS.md)
- The opening is skipped by writing INT_START_MAP_ID.Value1 = 1 and INT_MAP_POINTIN.Value1 = 1000 when the
  TitleScreen scene loads. The rows are missing at Splash/Title and readable from TitleScreen; writing at
  Select is too late. No script edits, no hooks.
- INT_MAP_POINTIN is a point id on the start map (object_id in entity_default.json), not an entity id:
  Map_10010 has 1000 (post-opening spawn), 1001 (black chocobo), 1002 (PointIn); Map_20250 has 10001/10002.
- The chocobo is part of the opening flow, not the world map: the skip starts on foot.
- A custom party injected at Select (PartyTest) survives the skip: 3 Bartzes + Galuf, corps 1 2 3 4,
  Krile as the 5th owned reserve. Nothing in the skipped chain is needed to build the party.
- The start map is constant, so the future menu does not have to write it: it only has to produce the four
  choices, applied during the hold at Select.
- Player spawn: entityPos=(472,-366), transform=(472,-360,149) on map 1 (FieldPlayer is a MonoBehaviour,
  found with FindObjectsOfTypeAll). CurrentMapId is current state (0 until the field loads, then 1); writing
  it is not how to start elsewhere.
- The third-party Magicite skip mod (research/, gitignored, never redistributed) replaces sc_e_0001 with
  15 SetFlag + ChangeMap [1,1000] + Exit. Our skip does NOT set those flags.
- Job apply recipe (MO-2): AddReleaseJob + ReleaseJob + SwitchJob apply job stats (additive on the status
  row); ChangeCommand inserts the job command. Job data is per owned character, so duplicates with
  different jobs work.

## MO-1. Pause after New Game  (DONE, tag m2-mo1)
- `[NewGame] Flow = Off | Menu` (NewGameFlow.cs). Menu: when the stock controller reaches Select, hold with
  timeScale 0 for as long as the player wants (no time limit; `HoldFailsafeSeconds` is debug-only, 0 = none),
  backdrop like FFI (title content_root hidden, the title's own black backrgound_image shown), placeholder
  screen with a 2x2 slot cursor, release on Confirm; the stock flow then continues unchanged.
- Input: MenuInput.cs (legacy UnityEngine.Input only; keyboard + DualSense at timeScale 0; pad layout picked
  by name; d-pad, left stick and arrows with repeat on unscaled time). Keys: Enter/Cross confirm,
  Backspace/Esc/Circle cancel, Tab/Options done, Q/Triangle suggest (Xbox: A/B/Start/Y, not measured).
- Verified 2026-12-09: 37.5 s hold, 70 inputs from stick, d-pad and keyboard, d-pad up/down correct,
  Cross released, world map on foot at (472,-366) with StartMap=WorldMap.
- Config (read a party file) is not in the switch yet; it comes with MO-7.
- Known: OnBegin/OnConfirm hooks exist for MO-7; FFV's own confirm button on a DualSense is not checked.

## MO-2. Apply the party (data layer)  (DONE as findings, tag m2-mo2)
- Runs G, H0, H confirmed:
  - AddReleaseJob/ReleaseJob/SwitchJob apply job stats; ChangeCommand inserts the job command (50 Mystic
    Knight, 56 White Mage, 8 Monk, 12 Thief, 30 Beastmaster). ChangeParameter showed no visible effect
    (tested only while present, so not proven redundant).
  - Duplicates with different jobs work (3 Bartzes + Galuf, all stats and job commands correct).
  - Menu job level 0 at start is normal FFV.
- Not isolated: whether ReleaseJob or SwitchJob alone applies the stats.
- Dropped: Run I (remove the 5th owned character). The reserve is acceptable (see spec).
- Moved: job lock to MO-6; PartyApply module and Flow=Config to MO-7.

## MO-3. Control the party on a map  (DONE, folded into MO-4)
- Result: the skipped opening does nothing to a custom party (corps stayed 1 2 3 4, four members on the
  map), and the start position is (472,-366). The slow-route run is no longer needed.

## MO-4. Start on the map (skip the opening)  (DONE, tag m2-mo4)
- Done: New Game goes to the world map in about 25 s, on foot, four members, full control, walking, menu
  and battles verified by hand. Switch: `[NewGame] StartMap = Off | Log | WorldMap` (StartMap.cs).
- Untested: saving after a skipped start (story flags are not set); later story scripts (Join*,
  SaveCorps/RestoreCorps) overwriting a custom party.

## MO-5. Character selection menu  (DONE, tag m2-mo5)
- Built: src/FFV.FF1Mod/PartyMenu/ (MenuUi, PartyMenu), MenuInput rewrite; layout follows FFI's screens
  (2x2 slots Name/Class, Done, class grid, name popup, Use this name?, error popup, start popup) with FFV
  window/cursor sprites. Naming is keyboard (like FFI on PC); Q/Square = suggested name. Confirmed in game.
- Character sprites through FFV's CharacterImageController (PartyMenu/CharSprites.cs); error and start
  popups use FFI's wording and layout (captured from FFI). 5d (skin) moved to sub-milestone 2.
- 5a. Placeholder screen built in code (uGUI): four slots, left/right to cycle class, confirm. First roster
  is the five FFV characters with defaults Bartz=Mystic Knight(20), Lenna=White Mage(5), Galuf=Monk(3),
  Faris=Thief(2), Krile=Beastmaster(21).
- 5b. Naming: reuse NameContentListController/KeyboardManager if usable, else a minimal text entry.
- 5c. Duplicates in the menu (data layer already supports them).
- 5d. (MOVED to sub-milestone 2, 2026-12-09) FFI skin: extractor exports FFI window sprites, cursors and class images (MANIFEST entries); the
  screen is assembled from FFV list classes plus those sprites (Route B).
- 5e. Confirm popup that lists the four chosen characters, like FFI's StartPopup.
- Done when: choose four, name them, confirm, and land on the map via MO-7 (StartMap already handles
  the map).
- Switch: Flow = Menu.

## MO-6. Job lock  (SCRAPPED 2026-12-09)
- Decision (user): no job lock. The party simply gets no other jobs to choose until later; nothing to
  enforce. Notes below kept for reference.
- Problem: FFI classes should not swap jobs, but in the skip run the Jobs menu is already grayed out at
  game start, so RemoveReleaseJob could not be tested.
- Likely cause (INFERRED, not checked): the skipped opening does not set the story flag that enables the
  Jobs menu.
- Do later: find what grays the menu; test whether RemoveReleaseJob after applying keeps stats and
  commands; decide how the lock survives if story progress unlocks the menu.
- Note: AddReleaseJob is global (every character holds every released job afterwards), which is why a lock
  is needed at all.

## MO-7. PartyApply module  (DONE, tag m2-mo7)
- PartyApply.cs takes four (status, job, name) choices and runs the confirmed recipe:
  CreateSpecifyPlayerCharacters (5th = reserve status 5), corps fix, AddReleaseJob once per distinct job,
  then per character ReleaseJob, SwitchJob, ChangeParameter, ChangeCommand, name.
- `[NewGame] Flow = Config` applies BepInEx/ff1-party.txt at Select (no hold). Format: one line
  `status:job:name,...` (four entries); `#` lines are comments; the file is created with a default party.
- Verified 2026-12-09 (log + party menu on the world map, StartMap=WorldMap):
  A 1:20 Bartz, 2:5 Lenna, 3:3 Galuf, 4:2 Faris; B three Bartzes (20/5/6) + Galuf (2);
  C Lenna Knight 7, Faris Red Mage 4, Krile Monk 3, Lenna White Mage 5. Corps 1 2 3 4 every time.
  Job commands: 50 Mystic Knight, 56 White Mage, 8 Monk, 12 Thief, 62 Black Mage, 7 Knight, 76 Red Mage.
- Open decisions (not done): Faris's row starts at level 3 / exp 50; starting gear; the stray commands
  39/31 (hidden in the menu). MO-5's menu will call PartyApply.Apply directly (Flow = Menu, OnConfirm).

## After sub-milestone 3
- Former MO-5d (FFI skin for the party menu) is still open; it was moved into sub-milestone 2 but not done.
- Gear and command mapping by name (sub-milestone 2 plan) is not done; jobs are not yet changeable in game.
- Large owned roster (30+) and FFVI-style selector: untested goal, see spec.
- Then discuss the worldmap and monsters.

## Parking lot
Field sprites in towns, dungeons and vehicles untested; the hidden 5th (reserve) character is an
unnamed copy of the first new character; later story Join* scripts overwriting a custom party;
save safety after the skip and which of the Magicite mod's 15 story flags matter; DumpParty printed
nothing after the field loaded in the skip run (tag or trigger unknown); relation between spawn pixels
(point 1000 at 2512,2416) and entityPos (472,-366) unresolved; StartMapTest is superseded by StartMap (can be
removed); extractor Windows build; cleanup of AdStub, Trace and AdvertisementMode; TitleLogo default to Swap;
job ids for Knight (7), Red Mage (4), Black Mage (6) confirmed in game (MO-7 test C/B).

## Rules
Full-file heredocs, modular files, every experiment behind an Off-by-default switch, log-only first,
one change per run, say what is confirmed versus inferred. Never save during experiments.
