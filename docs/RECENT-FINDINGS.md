# Recent findings: Milestone 2 recon (FFV PR, BepInEx IL2CPP)

Last updated 2026-12-05. Tags: [C] confirmed from logs/data, [I] inferred (reasoned, not tested), [U] unknown.
Table schemas and the FFI comparison are in docs/CHARACTERS_AND_JOBS.md.

## 1. Stock new-game flow and timing
- [C] The stock controller is `RootObject/sab_canvas/root/ui_root/new_game(Clone)`
  (`Serial.FF5.UI.KeyInput.NewGameWindowController`). It exists from title load, inactive, state None.
  The other `new_game` object is the prefab asset; ignore it.
- [C] On New Game it goes to state Select with fade=True. The owned list already holds 1 character then.
- [C] Baseline timing after Select: MainGame +0.53 s, TitleScreen/Title unload +1.10 s, FieldMap +1.13 s.
- [C] Freeze test: Time.timeScale = 0 for 3 s starting at Select delays the whole sequence by 3 s; spacing
  after release is unchanged. Our code can run inside the freeze (PartyTest did).
- [C] What the player sees: the title menu darkens slightly during the freeze (stock fade stalled). After
  release a "Loading..." screen with a running chocobo, then the castle fade-in.
- [C] The opening is unskippable, about 5 minutes. CurrentMapId timeline: 0, 71, 198, 190, 71, 209, 576,
  596, 2, 576, 1. It ends with the player controlling a chocobo on the world map (map 1).
  Corps stays [1,0,0,0] the whole time (only Bartz).
- [C] A Harmony prefix on NewGameWindowController.CreateUserData fires ~1000 times/s as soon as it is
  installed (CPU spin, black splash, slow load). Never hook the new-game path; poll instead.
- [U] Whether FFV's own UI input still works while timeScale = 0 (its list controllers use TimeFunction).
  Our own code CAN read keyboard and pad at timeScale 0: see "MO-1 input recon" below.

## 2. Party creation
- [C] `DataInitializeManager.Instance().CreateSpecifyPlayerCharacters(a,b,c,d,e)` (five status ids), called
  when the controller reaches Select, rebuilds the owned list: owned ids 1..5 follow argument order and the
  stock Bartz is replaced. Corps slots 1..4 are filled; the 5th owned character is not in a slot. Gil is
  unchanged and the opening still starts normally.
- [C] Duplicates work. (1,1,1,3,5) gives three owned status-1 characters. Corps then reads 1 1 1 4 (slots
  look up the first owned character per status, INFERRED). Rewriting `Corps.CharacterId` with owned ids
  fixes it (1 2 3 4).
- [C] Writable: OwnedCharacterData.Name/JobId/Id, Corps.Id/CharacterId, InitializeData.Value1/Value2,
  CharacterStatus fields, OwnedJobData.Id/Level/CurrentProficiency. Read-only: characterStatusId,
  CurrentExp, OwnedJob.
- [C] The party is the corps slots. `GetPartyMemberData()` stays empty.
- [C] Characters keep their status-row names, gear and commands (39 Reveal, 31 Release). Bartz's row shows
  '???'. Faris's row starts at level 3 / exp 50.
- [I] The 5th (reserve) owned character could be removed from OwnedCharacterList. Untested.

## 3. Jobs after creation
- [C] Run F (options userrelease,client,change,corpsfix; jobs 20/5/3/2/21) produced the exact expected stats
  and commands. HP/MP do not change with the job.
- [C] Earlier attempts: setting JobId alone leaves OwnedJob null and nothing changes; adding an OwnedJobData by
  hand makes OwnedJob non-null but stats/commands stay; ReleaseJob + SwitchJob without AddReleaseJob adds the
  entry but JobId stays 1.
- [C] `new OwnedCharacterClient()` and `new UserDataClient()` (parameterless ctors) operate on the live data.
- [C] `UserDataClient.AddReleaseJob(job)` appends to ReleasedJobs ([1] becomes [1 20 5 3 2 21]). After it,
  SwitchJob sets JobId, and every character's OwnedJobDataList holds all released jobs (contrast with Run D).
- [U] Which call applies stats/commands: SwitchJob, ChangeParameter/ChangeCommand, or both. Run F used all.
- [U] How to lock jobs (FFI has no job change); every character can now change among the released jobs.
- [U] Duplicates with different jobs plus userrelease (Run E config was run without userrelease).

## 4. Maps and the opening
- [C] Map 1 = Map_10010 (world map, loop_type 3, gps "world1", bgm 2). Map 2 = Map_10010_1 (same asset).
  71 = Map_20250 (64x64, area 17, loop_type 0). 190 = Map_30011_1, 198 = Map_30030 (MSG_MAP_NAME_28),
  209 = Map_30041_8, 576 = Map_40000, 596 = Map_40020 (area 101).
- [C] initialize_data via MasterManager.Instance.GetList<InitializeData>(): INT_START_MAP_ID = 71,1 and
  INT_MAP_POINTIN = 10001,0 (both writable). `10001` appears only in Map_20250 entity_default.json and
  sc_e_0001.json.
- [C] Map assets are Tiled-style JSON TextAssets in bundles (exported to extracted/ffv-maps). sc_e_0001.json
  is "Opening": SystemFlag {SkipInitialize, KeepPlayerPuppet, KeepBadStatusVisual, RidingVehicle},
  28 Segments, 436 Mnemonics (label/mnemonic/operands), 21 Animations.
- [C] map_10010 package.json lists 16 entities and 72 scripts; entity_default.json has object layers;
  transportation.json is 7 tile layers of 256x256; plus attribute/collision/encount_grid/tilemap.
- [C] Script vocabulary (SystemCall) includes ChangeStateToEvent, OpenWorldMap, GetOnChocobo/
  GetOffTransportation, RepositionChocobo, JoinButz/JoinLenna/JoinGaluf/JoinFaris/JoinKrile, SaveCorps/
  RestoreCorps, OpenTutorialCorps, kFlagOn/kFlagOff, ReleaseJob<Name>.
- [C] Map-change functions exist: MapManager.ChangeMap(string mapName), SceneManager.ChangeScene,
  FieldController.PreMapChange.
- [I] 10001 is an entity/point id on map 71, not a world-map entry point.
- [U] Entry-point semantics, the flags the opening sets, how script ids map to the script table, where the
  player's world-map position/direction at the end of the opening is defined.

## 5. FFI new-game UI (details in CHARACTERS_AND_JOBS.md)
- [C] FFI's key_newgame bundle has the same CAB/internal name as FFV's, which is already loaded at the title;
  AssetBundle.LoadFromFile of FFI's copy returns null. Never load FFI bundles into the FFV process.
- [C] FFI's new_game prefab is the full screen; FFV's is an empty root. The FFI controller and popup
  (Serial.FF1.UI.KeyInput) do not exist in FFV; the Last.UI.KeyInput list/content controllers do.
- Decision: Route B. Build the screen at runtime from FFV classes and FFI sprites exported by the extractor.

## 6. Tools and files added this milestone
- Plugin modules (src/FFV.FF1Mod/Recon/): PartyDump, NewGameWatch, NewGameTrace (dangerous), CharacterSelect
  (FFI bundle probe), NewGameHold (freeze + OnSelectReached), PartyTest (party experiment).
- Game-folder files: BepInEx/party_test.txt (line 1: five "status[:job[:name]]"; line 2: options
  userrelease,client,setjob,change,manual,update,base,corpsfix), BepInEx/ff1-cache/probe.now.
- tools/setcfg.py; tools/recon/: dump_text, members, has_setter, list_container, dump_prefab, bundle_ids,
  export_assets (plus scan_bundles).
- extracted/ (gitignored): ffv-interop, ff1-interop, ffv-master, ffi-master, ffv-text, ffi-text, ffv-maps.

## 7. Lessons
- Poll, do not hook, on the new-game path. Cache object references; avoid FindObjectsOfTypeAll per frame.
- Interop dumps have signatures only: "no callers found" proves nothing.
- Change one thing per run, log before and after, and keep every experiment behind an Off-by-default switch.
- Do not save the game during experiments.

## MO-4: skipping the opening (confirmed)

- `INT_START_MAP_ID` (71,1) and `INT_MAP_POINTIN` (10001,0) in initialize_data decide the opening map. Writing Value1 = 1 and 1000 skips the opening: new games start on the world map (Map_10010), on foot.
- Timing: the rows are only readable from the TitleScreen scene load on (missing at Splash/Title). A write at Select (user data already created, owned=1) has no effect; a write at the TitleScreen load works. So the game reads them between those two moments.
- The setters on InitializeData.Value1/Value2 are protected in the interop; reflection works (read back confirms).
- `INT_MAP_POINTIN` is a point id on the start map: Map_10010 has object_id 1000 "post-OP spawn" (1001 black chocobo, 1002 PointIn), Map_20250 has 10001/10002. The opening script's final ChangeMap goes to map 198; the world map is reached later in the chain.
- The chocobo is not part of the world map; skipping the opening skips the mount.
- Third-party cutscene-skip mod (Magicite, Nexus FF5 mod 68) replaces sc_e_0001 with 15 SetFlag + ChangeMap [1,1000] + Exit. We do not use or redistribute it (research/ is gitignored); the flags are NOT set by our skip.
- CurrentMapId (UserDataManager, public setter) is current state: 0 until the field loads, then 1. Writing it is not how to start elsewhere.
- Player: FieldPlayer is a MonoBehaviour (found with FindObjectsOfTypeAll). Observed start entityPos=(472,-366), transform=(472,-360,149).
- Config: [NewGame] StartMap = Off | Log | WorldMap (StartMap.cs). Tags: m2-startmap, m2-startmap-v2.
- Untested: StartMap together with PartyTest/Hold; saving after a skipped start.

## MO-4 closed: skip + custom party (confirmed)

- StartMap=WorldMap (write at TitleScreen load) plus PartyTest=Try with status ids 1,1,1,3,5 (options client,corpsfix) and the 3 s Select hold work together.
- Log: after create owned=5 corps=1 1 1 4; after corpsfix corps=1 2 3 4. On the world map (on foot, spawn entityPos=(472,-366)) the party is three Bartzes named '???' plus Galuf, all job 1; Krile is the reserve (5th owned). Menu and walking verified by hand.
- So no script in the skipped opening chain (sc_e_0001 and later maps) is needed to build the party; nothing there reset the corps in this test.
- DumpParty=Log produced no extra lines after the field loaded in this run (it did not show up under the PARTYTEST/STARTMAP/HOLD tags); not investigated.
- Still untested: saving after a skipped start (story flags the opening normally sets are not set); job changes together with the skip (MO-2 runs G to J); later story scripts (Join*, SaveCorps/RestoreCorps) overwriting a custom party.

## MO-2 closed (party data layer)

Runs G, H0 and H (skip on, options userrelease,client[,change],corpsfix).

- Run G (no change): AddReleaseJob/ReleaseJob/SwitchJob apply job stats
  (additive on the status row). Commands stay 39,31,2,4,5,1,3.
- Run H0 (with change): ChangeCommand inserts the job command
  (50 Mystic Knight, 56 White Mage, 8 Monk, 12 Thief, 30 Beastmaster).
  Stats identical to G. ChangeParameter showed no visible effect
  (tested only while present, so not proven redundant).
- Not isolated: whether ReleaseJob or SwitchJob is what applies stats
  (both always called).
- Run H (status 1,1,1,3,5): three Bartzes with three different jobs plus
  Galuf as Thief all got correct per-character stats and job commands.
  Job data is per owned character, not per status row.
  Predicted stats matched the log exactly.
- Menu job level shows 0 at start. This is normal FFV, not a bug.
- Jobs menu is grayed out at game start in the skip run, so the job lock
  (RemoveReleaseJob) could not be tested. Moved to MO-6. Likely cause
  (inferred): the skipped opening does not set the story flag that
  enables the menu.
- Not done: Run I (remove the 5th owned character) dropped, reserve is
  acceptable. PartyApply module and Flow=Config moved to MO-7.

## M1 cleanup closed (tags m1-logo-fast, m1-fade-white, m1-fade-instant)

- Title logo flash fixed: [Title] TitleLogoFast=On (default). The old 0.5 s poll could leave the FFV logo visible for up to 0.5 s; the swap now runs in LateUpdate every frame for 10 s after each *Title* scene load.
- The black between CRIWARE and the title is the game's own FadeManager bracket, not the demo: FadeOut(1, black) -> hold -> FadeIn(1, black), the FadeIn issued at the Advertisement boot. FFI makes the same two calls in WHITE (FadeOut(0, white), FadeIn(2, white)) over the white splash, so nothing dark shows.
- Fix: [Opening] TitleFadeWhite=On recolours the two black (float, Color) fades to white for the boot only; TitleFadeOutTime=0 makes the first fade-out instant (it ran over an empty white splash). Gap CRIWARE -> FadeIn is now ~0.5 s, as in FFI.
- The CRIWARE background is a full-screen white graphic (splash(Clone)/GameObject); the logos fade in and out over it.
- Dead ends: DemoJumpTo=kTitleFadeIn (same ~0.9 s; the demo only waits for the fader, inferred); scaling fade durations (shorter black, still black); hiding the fader (cut to black, because the Splash scene unloads ~0.4 s before the title cameras exist).
- Known leftover: a barely visible one-frame flicker just before the title fade-in (cause unknown; a 60 fps screen capture would show it).

## FFI recon: startup and New Game (FFI.Recon plugin; research/ffi-recon-run2-newgame.log)

Party-creation screen (confirmed unless marked):
- It is a window inside the TitleScreen scene (no scene change), driven by Serial.FF1.UI.KeyInput.NewGameWindowController (PC uses the KeyInput variant). The controller exists, inactive, by ~15.1 s, state None, party list [1:,2:,5:,6:] (four NewGameSelectData: CharacterStatusId + empty name).
- States seen: None -> Select -> (NameInput | JobSelect) -> Select ... -> ErrorPopup -> Select ... -> StartPopup -> StartWait. NameSelect (suggested names, Q key) was not exercised.
- selectedIndex 0..3 follows the cursor in Select. A class pick (JobSelect) and a name pick (NameInput) are written into the slot in the same frame the state returns to Select. 1=Warrior, 2=Thief, 6=Black Mage; two Warriors (duplicates) accepted. 3/4/5 are presumably Monk/Red Mage/White Mage (inferred from the on-screen order).
- ErrorPopup appeared after Done (Tab) with names missing (inferred).
- No fade and no time freeze: timeScale stayed 1 for the whole screen; no FadeManager call between the title FadeIn and the final confirm. Title music keeps playing (user observation).
- Backdrop: when the window opens, the title's logo, content_root and menu are deactivated and title(Clone)/backrgound_image (full-screen, black, inactive until then) is activated; the party windows draw over it. The same object exists, inactive, in FFV's title(Clone).
- End: StartPopup (Yes) -> FadeOut(0.5, black) and state StartWait in the same moment -> MainGame loads +0.54 s -> SceneTitle.DestroyInstance +0.68 s -> TitleScreen and Title unload +0.90 s -> FieldMap +0.93 s. (FFV stock: MainGame +0.53 s, FieldMap +1.13 s after Select.)
- After FieldMap, FFI preloads CampMenu/SecondMenu/MessageWindow/Battle/... and plays a long opening cutscene (fades FadeOut(0.1)/FadeIn(0.1), FadeOut(2), FadeIn(0), FadeOut(1.05)/FadeIn(1.05) x3, ...). To replicate later, together with asset import.
- Not captured: owned-character count and CreateUserData/CreateCorps timing.

UI layout reference (screenshots), for MO-5:
- Slot screen: "New Game" box top-left, instruction box top-right; main panel with a 2x2 grid of slots (sprite, Name field, Class field); "Done" at the bottom centre; a hint line ("Select names."); a key-help bar (Q Suggested Names, Tab Done, Enter Confirm, Backspace Back).
- Class screen: current sprite and class name on top; 2x3 grid (Warrior, Thief, Monk / Red Mage, White Mage, Black Mage); a one-line description per class; key help Enter Confirm, Backspace Back.
- Name screen: popup with a text field and the note "Up to 6 full-width or 12 half-width characters"; a second popup "Use this name? Yes / No".

Implications for MO-1 / MO-5 (proposal, untested):
- FFV's stock controller passes through Select instantly; FFI's Select waits for input. Flow=Menu = hold FFV's flow there, run our own screen that mirrors FFI's state machine, release on confirm.
- FFI never freezes time; a timeScale=0 hold is only needed to stop FFV's stock controller advancing (open question).
- Backdrop: reuse title(Clone)/backrgound_image and hide logo/content_root/menu like FFI; no custom canvas.
- No time limit on selection; no failsafe by default.

## MO-1 input recon (InputProbe, 2026-12-09; two runs, 30 s timeScale=0 hold at Select)

Setup: [NewGame] Hold=Test (temporary 30 s), [Recon] InputProbe=Log. The user's pad is a DualSense Edge over
Bluetooth; Unity's legacy API names it "Wireless Controller".
- [C] Keyboard: legacy UnityEngine.Input AND the new Unity.InputSystem both see every key while timeScale=0
  (Return, Tab, Backspace, Q, Escape, arrows), on the same frame.
- [C] DualSense: ONLY legacy Input sees it. The new InputSystem lists no gamepad (Gamepad.current is null with
  only the DualSense connected). So the new InputSystem is not an option for the pad.
- [C] Legacy reads the DualSense at timeScale=0 (DirectInput layout, matches Unity's usual DS4 numbering):
  - Buttons: 0 = Square, 1 = Cross, 2 = Circle, 3 = Triangle (pressed X O Sq Tri in order, logged 1 2 0 3),
    4/5 = L1/R1, 6/7 = L2/R2 (digital), 8 = Create, 9 = Options, 11 = a stick click (L3 or R3, one press).
    Touchpad and PS were pressed but not logged (Steam probably keeps them).
  - Left stick: L_Stick_H / L_Stick_V (axes 0/1).
  - D-pad: Dualshok_D_Pad_H / Dualshok_D_Pad_V (axes 6/7). Which sign is up was not checked.
  - Right stick: Dualshok_R_H_Stick / Dualshok_R_V_Stick (axes 2/5).
- [C] The game's InputManager (globalgamemanagers) defines two pad layouts: Xbox-style (L_Stick_*, R_Stick_* on
  axes 3/4, D_Pad_H/V on axes 5/6, L_Trigger/R_Trigger) and DualShock-style (Dualshok_*). The layouts overlap
  on a DualSense: R_Stick_H/V read +1 at rest (they are the analog triggers), D_Pad_H is the right stick,
  D_Pad_V is the d-pad horizontal. So the layout MUST be chosen by pad name, not read both at once.
- [C] With the virtual Xbox 360 pad (uinput test device) legacy reported "Controller (XBOX 360 For Windows)"
  and the new InputSystem an XInput "Xbox Controller". Its d-pad/stick on legacy were not measured.
- [C] In run 1 the user's pad press that opened New Game was JoyBtn2 (Circle). Which button FFV itself uses for
  confirm/cancel on a DualSense is not checked (it may follow a Japanese O-confirm or a config option).
- [U] An xdotool (XTEST) Enter reached the game but neither API logged it; real keys log fine. Do not use
  xdotool for input tests (it also triggers a KDE remote-control prompt); use real input or a uinput device.

Implication for NewGameFlow (proposal): read input with legacy UnityEngine.Input only. Keyboard via GetKeyDown;
pad buttons via KeyCode.JoystickButtonN; move via L_Stick_* plus the d-pad axes of the layout picked from
Input.GetJoystickNames() ("Wireless Controller"/DualSense -> Dualshok_D_Pad_*, otherwise D_Pad_*), with our
own edge detection and repeat on unscaled time.

## MO-1 closed: NewGameFlow (2026-12-09, tag m2-mo1)
- [C] Flow=Menu holds at Select with timeScale 0 for as long as wanted; release on Confirm continues the stock
  flow unchanged (MainGame +0.53 s, FieldMap +1.1 s after release; StartMap=WorldMap lands at (472,-366), map 1).
- [C] Backdrop: activating title(Clone)/backrgound_image and deactivating content_root works in FFV as in FFI.
- [C] MenuInput (legacy Input) works at timeScale 0 for keyboard, DualSense d-pad (Dualshok_D_Pad_V +1 = up),
  left stick and buttons. A ScreenSpaceOverlay canvas (sortingOrder 30000) built in code draws fine with the
  game's own font (copied from the copyright Text).
- [C] Pressing Enter/Escape/pad buttons during the hold did not disturb the stock flow after release.

## MO-7 closed: PartyApply (2026-12-09, tag m2-mo7)
- [C] Flow=Config applies four choices at Select; three configs (A default, B 3 Bartzes 20/5/6 + Galuf,
  C Lenna Knight / Faris Red Mage / Krile Monk / Lenna White Mage) match in the log and in the party menu
  on the world map. Corps 1 2 3 4; the reserve is Krile (status 5) even when Krile is also in the party.
- [C] New job commands: 62 Black Mage, 7 Knight, 76 Red Mage.
- [C] Job sprites follow the job (Lenna in Knight armour, Faris as Red Mage).
- [C] AddReleaseJob only for jobs not yet released (released list stays without duplicates).
- [C] FFV's own menus show Xbox button prompts (Y/A/B) with the DualSense connected.
- Still open: Faris's row starts at level 3 / exp 50 (shows as Lv 3 Red Mage, HP 54); gear; commands 39/31.

## MO-5 closed: party menu (2026-12-09, tag m2-mo5)
- [C] Flow=Menu opens our uGUI party screen at Select (timeScale 0); sprites UI_Common_WindowFrame04/01,
  Frame01, Cursor01, WhiteLine01 found via Resources.FindObjectsOfTypeAll<Sprite>; font from the title's
  copyright Text.
- [C] Keyboard and DualSense navigation, class change (duplicates), keyboard naming (Input.inputString
  works at timeScale 0), suggested names, error popup on empty names, start popup No/Yes; Yes applies
  the party via PartyApply and lands on the world map with the chosen names and jobs (user-confirmed).
- [C] Key bar follows the last-used device (Enter/Backspace/Tab/Q or Cross/Circle/Triangle/Square).
- [C] Character sprites: Last.UI.CharacterImageController on our own GameObject (with CharacterImageView,
  mainImage = our Image), SetData(statusId, jobId) fills spriteList (Default_00, Dying_00, Down_00, win,
  move) at the title, although no bc_ff5 sprite is in memory before the call. Job outfits follow the job.
- [C] FFI popup texts: error "You must name all characters." + Close; start popup = 2x2 party (sprite,
  name, class), "Begin the game with this party?", Yes / No with the cursor on No; the screen behind is
  dimmed; the hint stays "Select names.". Popup window (410,198,1094,579) in 1920x1080 units.
- [C] Screenshot to canvas units on this 2560x1600 display: x = px*0.75, y = px*0.75 - 60 (Expand scaler,
  1080-unit canvas letterboxed 80 px).
- Open: FFI skin (5d).

## Extractor: FFI + FFIII job sprites (2026-12-09)
- [C] tools/extractor/ff1_extract.py now reads FFI and FFIII (both required, auto-detected) and writes to
  <FFV>/BepInEx/ff1-cache/: chara/<ff1|ff3>/<bundle>/<Pose>.png + sprites.json (+ anim_info.json for
  field bundles), chara/<game>/jobs.json (job id, name, battle and field bundles from the game's own
  job / character_asset / field_character_asset tables), manifest.json. 74 bundles, 826 sprites, ~3 s.
- [C] Same format in FFI, FFIII and FFV: battle bc_* = 12 poses (Default_00, Ready_00, Win_00, Damage_00,
  Down_00, Dying_00, LeftAttack_00/01, RightAttack_00/01, SkillReady_00/01), each its own 32x32 Texture2D;
  field mo_* = 16x16 frames in a SpriteAtlas + anim_info.json. Pivot (0.5, 0), 1 pixel per unit everywhere.
- [C] FFI: bc_ff1_pNNN / mo_ff1_pNNN_c00, NNN = FFI job id (1 Warrior .. 12 Black Wizard).
- [C] FFIII: job ids do not follow MSG_JOB_NAME order; jobs.json resolves names through job.csv. Every
  character shares one sprite per job, except Onion Knight (bc/mo_ff3_p022_c00..c03, one per character).
  Ranger is bc_ff3_p013 with field mo_ff3_p014_c00, Scholar bc_ff3_p014 with mo_ff3_p013_c00 (as in the
  game's own data; checked visually).
- FFV job -> source bundle (JOB-PROGRESSION-SPEC section 4; pre / post Bahamut):
  Knight ff1 p001 / p007; Monk ff1 p003 / p009; Thief ff1 p002; White Mage ff1 p005 / p011;
  Black Mage ff1 p006 / p012; Red Mage ff1 p004 / p010; Ninja ff1 p008; Dragoon ff3 p016;
  Berserker + Beastmaster ff3 p017 (Viking); Ranger ff3 p013; Chemist ff3 p014 (Scholar); Bard ff3 p018;
  Time Mage ff3 p012 (Magus); Summoner ff3 p020 (Evoker) or p021 (Summoner); Blue Mage ff3 p011 (Devout,
  recolor later); Mystic Knight ff3 p019 (Dark Knight); Geomancer ff3 p015; Freelancer ff3 p022_c00..c03
  (Onion Knight). Samurai, Dancer, Mime: FFV's own sprites (no extraction).

## Sub-milestone 2, stage A: a new character with an FFI sprite (2026-12-09, NewCharsProbe)
- [C] New master rows at runtime work: MasterManager.GetList<T>() is the live table; rows built with
  `new CharacterStatus(csvLine)` (likewise IntermediateGrowthCurve, CharacterAsset) and `Add`ed are seen by
  GetData and by CreateSpecifyPlayerCharacters. Status 7 (Bartz's row cloned, job 7) joined the party as a
  Knight with Guard, own name, normal menus.
- [C] HP 21 / MP 3 for the clone (Bartz-based Knight) vs ~35 for FFV's cast: the known HP open question;
  the extra HP is tied to FFV's own status rows, not yet found.
- [C] Battle sprites: FFV preloads every bc_ff5 sprite at the title into ResourceManager.completeAssetDic,
  key `Assets/GameAssets/Serial/Res/Chara/Battle/<BUNDLE UPPER>/<Pose>` (Sprite). Each group also has _O
  and _Z variants (subsets of poses).
- [C] The lookup chain for a character sprite: CharacterAssetNameProvider.GetAssetName(mm, status, job)
  -> group name (static table s_asset_names, built ONCE by SetupAssetNames) -> AssetBundlePathMatch
  .GetPath(group, pose) (table from AssetsPath.json, `originalData`) -> ResourceManager
  .IsLoadAssetCompleted(path) / completeAssetDic[path].
- [C] Recipe for a new sprite group (e.g. bc_ff1_p001): register Sprites (point filter, pivot (0.5, 0),
  1 ppu) in completeAssetDic under the address format, add the group to AssetBundlePathMatch.originalData
  and CharacterAssetLoader.SpriteList (base, _o, _z), then CharacterAssetNameProvider.Reset() +
  SetupAssetNames() after the master rows exist. Without the rebuild the group name is '' and battles hang
  while loading (no error logged); with it, the menu and battle show the FFI Warrior.
- [C] Replacing a completeAssetDic entry swaps the sprite of an existing group (not used: FFV's own sprites
  stay untouched, user decision, to keep FFV characters playable and allow many new characters).
- Not yet checked: field sprite (status 7 used Bartz's field asset id 1); per-job field sprites for the
  new characters; HP formula.
- Tool note: Harmony postfixes with `object __result` fail on void interop methods ("Cannot get result");
  use a prefix only there.

## Sub-milestone 2, stage B: six new characters ([NewGame] Roster = New) (2026-12-09)
- [C] NewCharacters.cs adds status 7..12 (Bartz's base row, one starting job each: Knight, Thief, Monk,
  Red Mage, White Mage, Black Mage), intermediate_growth_curve and character_asset rows 133..264 (22 per
  character), then rebuilds CharacterAssetNameProvider. CacheSprites.cs registers 18 FFI/FFIII battle
  groups (spec section 4 map; Samurai, Dancer, Mime keep FFV sprites).
- [C] Party menu with Roster = New: six classes, defaults Knight/Thief/White/Black, no character label,
  Suggested Names from FFI's pool (extractor: chara/ff1/names.json, 20 names). Party applied, menu and
  battle (incl. victory poses) show FFI sprites; stats differ by job (str/agi/mag), job commands right.
- [C] Open: HP 21 / MP 3 for every new character regardless of job (FFV cast gets ~35 HP and job MP);
  field sprite is still Bartz's; the reserve (5th) character is a raw copy of status 7.
- [C] HP/MP fixed (PartyApply.UpdateHpMp): FFV sets max HP/MP once at creation from the stats of that
  moment; ChangeParameter (job switch) does not touch them, so new characters (raw vit 3 at creation)
  got 21/3 and FFV's cast kept their Freelancer-era values. After the job switch, PartyApply calls
  ProviderManager.instance.JobInfomationProvider.UpdateMaxHP/UpdateMaxMP(ref c) for all five owned
  characters (the reserve also gets ChangeParameter for its job), then sets CurrentHP/CurrentMP to the max
  directly (PlayerCharacterParameter.RestoreCurrentHpAndMp left them at 0). Lv 1 results: Knight 49/4,
  Black Mage 35/8, Lenna WM 35/7, Galuf Monk 53/3.

## Sub-milestone 2: field (walking) sprites for the new characters (2026-12-09, FieldCharsProbe + FieldSprites)
- [C] The field player (Last.Entity.Field.FieldPlayer) draws through SpriteAnimLastFieldEntity
  (FieldSpriteEntity.SpriteAnimLastField): its spriteModel wraps FFV's SpriteAtlas (e.g. MO_FF5_P001_C00,
  31 poses) with a name -> Sprite cache (cashSpriteList, keys = pose names like WalkL_00). Editing that cache
  after setup changes nothing (frames are resolved at setup).
- [C] Working route: SpriteAnimLastFieldEntity.SetupSpritesAnim(Dictionary<string, Sprite>, its animAsset,
  empty custom-anim list) with every FFV pose name mapped to a cache PNG sprite (pivot bottom-centre, 1 ppu),
  then FieldPlayer.UpdateSprite(true). FFI has 10 field poses (FFIII: HandUp instead of RightHandUp); the
  rest fall back to a pose facing the same way, else Default_00.
- [C] FFV rebuilds the player's sprite on map loads and on L1/R1; applying in LateUpdate (after FFV's Update,
  same frame) avoids a one-frame flash of FFV's sprite.
- [C] L1/R1 changes the member shown on the field, not the leader: FieldController
  (FindObjectOfType<FieldMap>().fieldController).GetPickupCharacterCorpsId() = party slot index;
  GetPickupCharacter() / GetPartyAssetMaster(i) return field_character_asset rows. The player's
  AssetStructure.AssetId stays at the first member's id.
- [C] Each new character has its own field_character_asset row (id 1000 + status, Bartz's atlas, as FFV does
  for its status 6) and its character_asset rows point at it; FFV's pickup then reports the right member.
- [C] Result (FieldSprites.cs, Roster = New): shown member's job sprite on the world map, follows L1/R1,
  no flicker. FFV's cast keeps FFV's sprites. Duplicate classes in the party also tested (two Thieves).


## Milestone 2: FFI world map ([Map] World = FFI, default FFV) (2026-12-09, WorldMapProbe + WorldMap)
- [C] Extractor pulls map_10010 + map_far_world (ff1-cache/map/), FFI world buildings mo_ff1_b030..b035
  (chara/ff1/) and the minimap world1 gps_screen/gps_overlay (gps/World1/).
- [C] FFV's world map (Map_10010) is served from ResourceManager.completeAssetDic: pre-adding our
  TextAssets/Textures at FFV's addresses before FFV loads them makes FFV use ours (new TextAsset(string)
  works in interop). Replaced: package, tilemap, entity_default, attribute, collision, transportation,
  encount_grid, tileset wmap_chip_001 (FFI's Map_10010.png), water controller + ripples (Repeat wrap),
  minimap gps_screen_1 / gps_overlay_1.
- [C] Silent hang on the loading chocobo if transportation has fewer layers than FFV's 7 (FFI has 4):
  pad with empty layers.
- [C] Silent hang if a building (object_type 5) uses FFI's mapobject asset ids 163..168 in FFV. Fix: set
  them to FFV's world-castle id 244, then put FFI's sprite on the FieldMapObjectDefault's SpriteRenderer
  (matched by position: field = (x - 2048 + w/2, 2048 - y)).
- [C] Start point: FFI point-in 2 (outside Corneria) on map 1 via StartMap.
- [C] No encounters: map row 1 replaced with steps 30000 (FFV's world monsters would appear otherwise).
- [C] Tile-animation areas (object_type 1, e.g. 橋（tileanim）) must stay, or their tiles cycle every
  frame. The Corneria bridge is shown built by setting its 9 tiles to their last animation frame.
- [C] Dropped for now: object types 3 (town/dungeon entrances) and 11 (FFI screen/effect ids).

## Milestone 2: FFI world-map music (2026-12-10, FfiMusic)
- [C] BGM is a TextAsset per track (`Res/Audio/<group>/SWAV_BGM_xxx.win.mab`, plus `_original.win.mab` for
  the original-soundtrack setting), found through path-table group `ff5_bgm` and bgm_asset rows
  (id, bgm_name = group, asset_name `SWAV_BGM_FF5_03.mab`). FFV world = bgm 2; FFI world = FFI bgm 70
  (`SWAV_BGM_FF1_04`).
- [C] Binary TextAssets can't be made with `new TextAsset(string)`; FFI's own BGM bundle (same Unity
  2019.4.26f1) opens in FFV with AssetBundle.LoadFromFile. The extractor copies it to
  ff1-cache/audio/ff1_bgm.bundle (98 MiB).
- [C] Added next to FFV's (nothing replaced): path group `ff1_bgm`, both FFI TextAssets in
  completeAssetDic, bgm row 1070 (1000 + FFI id). A bgm id past FFV's range (1..69) plays fine. Map row 1
  bgm = 1070 with [Map] World = FFI; FFV's track 2 is untouched.

## Self-test runner (2026-12-10, AutoTest + tools/autotest.sh)
- `tools/autotest.sh [limit] [log tags]` kills / starts FFV with `[AutoTest] Run = NewGame`, waits for the
  mod's `[AUTOTEST] RESULT` line, prints steps, errors, tagged log lines and the result, closes the game and
  sets Run back to Off. `SHOT=1` saves a screenshot at the result; `STARTMAP=<id>` starts on another map.
  One run takes about 2.5 minutes, no person needed.
- [C] Title: "press any button" is state None of `Last.UI.KeyInput.TitleWindowController`; FFV's input
  auto mode (`InputListener.IsAutoMode` + `autoInputKey`) does not count as a press there, but
  `SetEnableStartObject(false)` + `stateMachine.Change(State.Select)` works; New Game =
  `commandController.OnKeyAction(TitleCommandId.NewGame)`.
- [C] Party screen: keys injected through `MenuInput.Inject` (Done, Confirm, Suggest, Done, Left, Confirm;
  the start prompt's cursor starts on No as in FFI).
- [C] "Loaded" needs all of: FieldMap + FieldPlayer exist, MapLoadProcessor task machine empty or gone,
  `FieldMap.mapManager.FieldMapInitCompleteWaitTask()` true, and no visible UI Text "Now Loading"
  (`key_text(Clone)`). The first three alone report a hung entry as loaded (player at the unplaced
  default (0, -6)).
- Recon helpers: WorldMapProbe W4 (open loads), W5 (map-load task machine with handler method names),
  W6 (FieldResourceLoader resident lists), MethodTrace (first calls of named methods; patching every
  method of FieldMap / FieldController freezes the game).

## Milestone 2: FFI world map as its own map 1001 (2026-12-10)
- [C] FFV's world map (map 1, group map_10010, its far-BG, minimap and music) is untouched; tested: with
  the FFI map active, a new game started on map 1 loads FFV's world (gps row 1).
- [C] The FFI map: map row 1001, path-table group map_10010_ff1 with files at Res/Map/Map_10010_ff1/,
  far group map_far_world_ff1 (FFI's water_controller + ripples; FFV's sea / river / noise shared by key),
  gps row 1001 + group world1_ff1 (FFI's minimap images), bgm 1070.
- [C] The map / package name must stay "Map_10010". With any other name (Map_11010, Map_10010_ff1) the
  entry hangs on "Now Loading": with Map_11010 the map-load tasks never finish; with Map_10010_ff1 all load
  tasks finish but FieldMap stops after StartFadeIn (no CampMenu / SecondMenu sub-scenes, no MapShowTitle),
  the player stays unplaced. Same with FFV's own files under the new name, so it is the name, not FFI data.
- [C] FFV caches gps row 1 for map 1001 (`MapUIManager.GetGpsCommonData().GpsId`); calling
  `MapUIManager.CacheGpsData(1001, w, h, 1001)` after the map loads switches the minimap to FFI's images.
  (A Harmony prefix on the int overload never fires; FFV uses the (IMapAccessor, MapModel) overload.)
- [C] FFV's resident lists (FieldResourceLoader) keep far-BG sprites per group: map_far_world_ff1 gets the
  same names. Not needed (removed after testing): a resident package entry, Map_* name aliases, an empty
  map script.

## Party-menu skin (2026-12-10)
- [C] FFI's and FFV's shared UI sprites (UI_Common_WindowFrame01/02/04, Frame01/04, Cursor01, WhiteLine01,
  ScrollArrow01) are pixel-identical. FFI's party screen needs no FFI asset; only its own popup fill
  UI_Common_WindowFrame03 (in FFI's key_newgame) is FFI-only, and the same look comes from FFV's
  WindowFrame04 at 97.5 % brightness.
- [C] Measured on FFI's screens: windows = WindowFrame04 gradient at 90 % (40,40,158 top); popups 97.5 %;
  screen behind a popup dimmed to ~75 %; Name/Class boxes = UI_Common_Frame04 at 240x61; labels 28 pt;
  key bar = UI_Common_kye_s / kye_l keycaps with the key name, or pad buttons UI_Common_<X>button01.
- [C] FFI can be driven for reference screenshots with a uinput keyboard (python evdev, /dev/uinput):
  key presses reach FFI under Proton. With a pad connected FFI shows Xbox-style A/B/X/Y icons.
- Self-test: MENU=<n> stops on the party screen after n scripted keys; MENUKEYS=Down,Confirm presses
  given keys and stops there (screenshots of any party-screen state).
- Untested: our key bar in pad mode (the self-test drives the keyboard path).

## One character_status row per character (2026-12-10)
- [C] FFI party members now use rows 7–10 by party slot (the picked class only sets the job), the hidden
  5th uses 11. Two Knights = rows 7 and 8, both with Knight sprites and commands in battle.
- [C] A character created from a row with one job and then switched (SwitchJob + ChangeCommand) keeps a
  command of the creation job (White Mage from a Monk row: cmds 2,4,5,8,1,56,3). So each member's row is
  set to the picked job just before CreateSpecifyPlayerCharacters (NewCharacters.SetCreationJob).
- Not re-run this time: Roster = FFV (its code path is unchanged).

## Battle weapon views and starting gear (2026-12-10)
- [C] Every unarmed battle character calls `BattleWeapon.Init(1)` (bare hand) for both its right and left
  weapon views. Weapon 1 -> battle_equipment_asset 70 `wp_ff5_pu00_c00` (8x8 gray glove), type 3, motion 2.
  `LoadWeaponAsset.LoadAsset` gets the asset id (70), not the weapon id.
- [C] All 12 FFI battle groups (`bc_ff1_p001..p012`) have fully transparent `LeftAttack_00/01` frames
  (p003 and p010 also `_02/_03`), because FFI shows one punch only. FFV's second (left) hit then showed a
  blank or half sprite. CacheSprites now shows RightAttack in place of empty frames.
- [C] UnarmedFist: Init(1) for FFI characters becomes Init(1001), and weapon 1001 uses asset 1060
  `wp_ff1_pu00_c00` (FFI's 16x16 skin-tone fist). FFI's fist placement (+5,+4 px against FFV's
  equipment_asset_posture) is built into the sprite pivot. Seen in a 60 fps recording.
- [C] FFI PR start: Knife + Clothes for each character. StartEquipment = FFI uses FFV's Knife (content 60)
  and adds FFI's Clothes (armor 1005 / content 6134). It runs after StartItems, which empties the bag.
  The user confirmed it in game. Slot1 = right hand, Slot3 = body.
- [I] Knife equip groups are FFV's (group 5). A job that FFV forbids knives still wears one, because SetEquip
  does not check; the equipment menu may then refuse to put it back on.
- [C] `GetPositioningByType` postfix values are garbage (ValueTuple marshaling); not usable.

## FFI opening ([NewGame] Opening = FFI | Skip, default FFI) (2026-12-11, Opening + OpeningEffects)

Confirmed in tests (self-test runs with 30 fps recordings compared against a recording of FFI's own opening):

- **FFV's engine already looks for the opening.** On a new game it runs the start map's `sc_e_0001`
  (`EventActionScript.RunScript("")` -> `MapModel.GetScript("sc_e_0001")`). On map 1001 that script was
  missing. Putting FFI's `sc_e_0001` (and the entity set `ev_e_0005` it switches to) into map 1001's
  package, with path keys of their own in `map_10010_ff1`, is enough: FFV's interpreter plays FFI's script.
  The script format and all its mnemonics are shared.
- **FFI's own system calls** (opening text, sandstorm, stormy/normal sea, dark/normal sky) are FFI code, not
  in FFV. They are added to `SystemCallTable` (a public static `Dictionary<string, External.Instruction>`)
  under FFI's Japanese names. A call that must wait returns `Core.Blank` (the instruction runs again next
  step); `Core.Next` moves on.
- **Ids:** `PlayBGM` 18 -> 1018 and 70 -> 1070. `PlaySE` n -> 1000 + n, rows naming FFI's sounds in FFV's own
  `ff1_se` bundle.
- **Self-tests:** `AutoSave` and `ShowHelpAndExit` become `Nop` (tests never save; a test cannot close the
  help window: `GameInput` key holds do not reach it).
- **Crystal effect** (entity 144, screen effect, FFI mapobject 184 = `ef_ff1_e_015`):
  - FFI's bundle depends on three CABs. FFV has the shader CAB too. The effect-meshes and effect-textures CABs
    are FFI's only, so the extractor copies those two FFI bundles (0.5 + 16.5 MB) and they are loaded first.
  - FFV builds a `FieldEffectParticleEntity` that renders into a 512x512 texture, shown on a board on the map
    at (0,0), under the fades. So the mod shows that texture on its overlay instead: square texture across
    the screen width, top and bottom cropped, which gives FFI's crystal size.
  - FFI's materials as loaded draw nothing. A copy (`new Material(m)`) draws correctly. Found with a
    render-texture dump: same shader, same keywords; the cause is unknown.
  - The effect camera clears to transparent. The overlay needs opaque black, or the premultiplied crystals
    vanish.
- **Stormy sea:** the world water is `Last/WorldmapFarBgWarterSurfaceShader` in both games. The ocean and
  fresh-water colours are tinted (0.14, 0.24, 0.26); scroll, displacement and wave speeds x3;
  `_SubSolarRadius` x6 (0 makes the sea black). Values matched to FFI's frame. Bird view has its own
  material instance, so all instances are rescanned every 0.25 s.
- **Dark sky:** FFV's bird view uses FFI-named textures (`bird_view_skybox/skyfog/fogtex_Map_10010_normal`).
  Every material slot holding one gets FFI's `_dark` PNG; restored afterwards. 23 slots, including
  per-entity `_FogTex`.
- **Sandstorm:** FFI shows it as `NearBGLayer2`, which FFV does not build. It is drawn on the overlay instead
  (sand haze plus FFI's grain texture magnified, drifting), matched by eye.
- **Skip** (Done key: Tab / Triangle / Y; key bar "Skip"):
  - A program-counter jump from outside is not enough: the core keeps running its current instruction (a
    Wait, a Call waiting on puppets) and then moves on from the new address.
  - The mod jumps, calls `Fetch()` and clears the call stack, between interpreter steps.
  - The target is a skip block appended to the script: white fade-out, `FinishPuppet`, stop SE 22/23,
    `ChangeView 0`, normal sky, no sandstorm, normal sea, `Jump` to FFI's ending.
  - `Jump n` continues at n + 1, so the normal-sea call is in the block itself.
- **Not working / not used:**
  - A Harmony prefix on `MainCore.Execute` (returns `Nullable<int>`) stopped the script from running at all.
  - `Effects` errors must not escape: an exception in WorldMap's tick disables the whole FFI world map. The
    opening's tick has its own try/catch.
- **Self-test switches:** `SKIPAT=<s>` presses Skip; `OPFROM=<n>` jumps the script to instruction n
  (scenes: 12 sandstorm, 23 Onrac, 42 dark sky, 58 crystals).

## FFI victory fanfare ([Music] Victory = FFI | FFV, default FFI) (2026-12-11)

- Both games list the fanfare as game_constant_int `BGM_BATTLE_WIN` (FFV 7, FFI 78). Changing FFV's row (even
  before the battle) has no effect: FFV's battle does not read it at that point.
- `BattlePlugManager.MonsterParty` stays null in battles started by encounters; the enemy list
  (`BattleStatusControlInfo.BattleEnemyDatasList`, `MonsterMaster.Id`) is reliable.
- Working: a Harmony prefix on `AudioManager.Play(AudioType, int id, ...)` turns BGM 7 into 1078 while an
  FFI monster (1000+) is in the battle. Patches on native-called methods do take effect here.

## Event stand-in for the player (2026-12-11, FieldSprites)

- While an event script runs, FFV hides the player and draws a stand-in: a `FieldNonPlayer` named
  `ResidentPartyEntity` at the player's position (script entity -1001), built from FFV's default field sprite
  (Bartz). At the end of FFI's opening it was visible from the fade-in until the script exits (~1 s), before
  the real player (already the FFI sprite) took over.
- FieldSprites gives any visible `ResidentPartyEntity` the player's FFI sprite set as well
  (`SetupSpritesAnim` works on any `FieldCharaEntity`).
- The minimap appearing only after the script exits is FFV's normal event behaviour, and FFI's opening does
  the same (checked on FFI's recording).

## FFI job progression (2026-12-11, JobSystem, GameContext)

- **Which game:** `[Game] Current = FFI` (GameContext). FFI presentation features check it: FFI world, menu,
  battle and victory music now do; battle backgrounds and spell effects will.
- **Jobs menu:** FFV greys Jobs and Abilities through `Serial.FF5.Management.SpcialFlagData.IsUsableCommand
  (MenuCommandId)`. It is not the crystal flags: `UserDataManager.OwendCrystalFlags` 0–3 all set changed nothing.
  A postfix returns true for Job and Ability in an FFI game.
- **Release:** `UserDataClient.AddReleaseJob` (global) plus `OwnedCharacterClient.ReleaseJob` per character;
  `RemoveReleaseJob(1)` withdraws FFV's initial Freelancer.
- **Per-character lock:** `Serial.FF5.UI.KeyInput.JobContentController.SetData(characterStatusId, jobId)` sets
  up each entry. `SetEnableView(false)` makes FFV refuse it (Confirm does nothing) but does not look different,
  so the mod dims the entry's graphics as well.
- **Levels:**
  - `OwnedJobData.Level` = displayed job level + 1 (1 = nothing learned).
  - `CurrentProficiency` = total ABP; the menu shows ABP relative to the next `exp_table` threshold (type 101,
    group = job).
  - Learned abilities are stored per character (`OwnedCharacterData.AbilityDictionary`), not derived from the level.
- **Cap:** a postfix on `BattleResultProvider.Genelate` clamps the result data. The stored data still received the
  ABP (91), so the job system clamps the stored data too (every 0.5 s outside battle) and removes abilities above
  the 3rd. Tested: a Knight at 90 ABP stays at 90, other jobs gain normally. Untested: one battle that crosses a
  level threshold while capped.
- **New learning rows:** they must exist before FFV builds its job tables (added as soon as the master data
  loads; added later, the job's maximum level stayed at 6). A learnable ability needs its own content id: FFV
  maps content to job (`GetAbilityLearningJob(contentId)`).
- **Promoted sprites:** the new characters' `character_asset` rows for the six starting jobs are rewritten
  in place (our own rows), then `CharacterAssetNameProvider.Reset()` and `SetupAssetNames()`. The field sprite
  follows `NewCharacters.Promoted`.
- **Self-test switches:**
  - `MMKEYS=Job,Confirm,...` opens main-menu commands by name (never Save/Load) and presses keys.
  - `MILESTONES=Earth,Bahamut`, `JOBLV=7:3`.
  - Tests can never save: `SaveSlotManager.Save`/`SaveSlot` are refused under AutoTest. Added after a key
    sequence landed on Save (no file was written).
