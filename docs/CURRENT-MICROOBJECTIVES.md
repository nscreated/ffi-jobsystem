# Current micro-objectives (Milestone 2, sub-milestone 1)

Goal: New Game shows an FFI-style four-slot party select (class + name, duplicates allowed). On confirm,
the game starts immediately on the world map, on foot, with those four characters, at the spot where Bartz
gets control in stock FFV. Sub-milestones 2 (six FFI characters) and 3 (hide FFV characters) come after.

Status: MO-3 and MO-4 are DONE (tags m2-startmap, m2-startmap-v2, m2-mo4). Next: MO-2, then MO-1, then MO-5.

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

## MO-1. Pause after New Game  (mechanism proven, needs productizing)
- Have: NewGameHold freezes Time.timeScale for a fixed 3 s when the stock controller reaches Select.
  OnSelectReached is a multicast Action (PartyTest uses =, StartMapTest uses +=).
- Do: (1) module `NewGameFlow` with Begin()/End(): open-ended hold, explicit release, 10 s failsafe,
  timeScale restored via unscaled time. (2) Input recon: which input system the game uses, TimeFunction
  members, whether the stock list controllers respond under timeScale 0. If not, use our own input
  (UnityEngine.Input is unscaled) or a tiny timeScale instead of 0. (3) Full-screen backdrop canvas
  (high sorting order) to cover the half-darkened title.
- Done when: a 30 s hold with a visible placeholder and working key input, then release, and the game
  continues exactly as in stock (now: to the world map with StartMap=WorldMap).
- Switch: `[NewGame] Flow = Off | Config | Menu` (new). Existing `Hold` stays for testing.

## MO-2. Apply the party (data layer)  (proven in PartyTest, experimental)  <- NEXT
- Do: promote PartyTest into `PartyApply` that takes four (status, job, name) choices and runs:
  CreateSpecifyPlayerCharacters (pad the 5th), corps fix, AddReleaseJob, SwitchJob, Change*, names.
- First runs (use StartMap=WorldMap so each run lands on the map): (G) options `userrelease,client,corpsfix`
  with no `change`, to learn which call applies stats/commands; (H) duplicates with different jobs and
  userrelease; (I) try removing the 5th owned character; (J) job lock: RemoveReleaseJob after applying,
  check stats/commands persist.
- Also decide: level/exp (Faris's row is level 3), starting gear and the stray commands 39/31.
- Done when: PartyDump shows the exact party for 3 test configs, including 3 Bartzes + 1 Galuf with
  different jobs, and exactly four owned characters.
- Switch: Flow = Config reads BepInEx/ff1-party.txt (same format as party_test.txt).

## MO-3. Control the party on a map  (DONE, folded into MO-4)
- Result: the skipped opening does nothing to a custom party (corps stayed 1 2 3 4, four members on the
  map), and the start position is (472,-366). The slow-route run is no longer needed.

## MO-4. Start on the map (skip the opening)  (DONE, tag m2-mo4)
- Done: New Game goes to the world map in about 25 s, on foot, four members, full control, walking, menu
  and battles verified by hand. Switch: `[NewGame] StartMap = Off | Log | WorldMap` (StartMap.cs).
- Untested: saving after a skipped start (story flags are not set); later story scripts (Join*,
  SaveCorps/RestoreCorps) overwriting a custom party.

## MO-5. Character selection menu
- 5a. Placeholder screen built in code (uGUI): four slots, left/right to cycle class, confirm. First roster
  is the five FFV characters with defaults Bartz=Mystic Knight(20), Lenna=White Mage(5), Galuf=Monk(3),
  Faris=Thief(2), Krile=Beastmaster(21).
- 5b. Naming: reuse NameContentListController/KeyboardManager if usable, else a minimal text entry.
- 5c. Duplicates in the menu (data layer already supports them).
- 5d. FFI skin: extractor exports FFI window sprites, cursors and class images (MANIFEST entries); the
  screen is assembled from FFV list classes plus those sprites (Route B).
- 5e. Confirm popup that lists the four chosen characters, like FFI's StartPopup.
- Done when: choose four, name them, confirm, and land on the map via MO-2 (StartMap already handles
  the map).
- Switch: Flow = Menu.

## After sub-milestone 1
- Sub-milestone 2: six FFI characters as new character_status / growth_curve / intermediate_growth_curve /
  exp_table / character_asset rows (FFI stats are per-class rows with +1 steps; FFV's curves have none),
  job modifiers zeroed or new job rows, gear and command mapping by name, FFI sprites in the extractor.
- Sub-milestone 3: hide the FFV characters from the menu.
- Then discuss the worldmap and monsters.

## Parking lot
HP/MP formula (Bartz level 1 HP 36 vs curve 20); later story Join* scripts overwriting a custom party;
save safety after the skip and which of the Magicite mod's 15 story flags matter; DumpParty printed
nothing after the field loaded in the skip run (tag or trigger unknown); relation between spawn pixels
(point 1000 at 2512,2416) and entityPos (472,-366) unresolved; StartMapTest is superseded by StartMap (can be
removed); extractor Windows build; cleanup of AdStub, Trace and AdvertisementMode; TitleLogo default to Swap;
tag the repo (for example m2-party-jobs) after MO-2.

## Rules
Full-file heredocs, modular files, every experiment behind an Off-by-default switch, log-only first,
one change per run, say what is confirmed versus inferred, never save during experiments, never hook the
new-game path, do not touch the working opening.
