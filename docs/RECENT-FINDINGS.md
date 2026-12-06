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
