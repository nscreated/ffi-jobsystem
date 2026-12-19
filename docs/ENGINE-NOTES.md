# Engine notes: how FFV PR works (and what that means for the mod)

What we know about FFV Pixel Remaster's engine, by topic. [C] = confirmed (logs, data, screen), [I] = inferred,
[U] = unknown. Spells: docs/MAGIC.md. Monsters and battles: docs/MONSTERS.md. FFI's assets: docs/FFI-ASSETS.md.
How to build and test: docs/DEVELOPMENT.md. History of how each fact was found: git log and tags (m1-*, m2-*).

## 1. Interop and patching

- [C] The interop DLLs (`BepInEx/interop`, decompiled to `extracted/ffv-interop` with ilspycmd) have real
  names and signatures but stub bodies. "No callers found" proves nothing. `_Name_d__31` / `<>c` /
  DisplayClass are compiler artifacts (the method is `Name`).
- [C] Hooks that break the game: mass-patching (205 methods froze it; every method of FieldMap /
  FieldController too); a prefix on `NewGameWindowController.CreateUserData` (fires ~1000×/s, spins the CPU);
  a prefix on `MainCore.Execute` (returns `Nullable<int>`: scripts stop running). An exception escaping a
  prefix unwinds through native code and leaves the game half-initialized. Poll and drive game objects where
  possible; keep hooks to a handful, wrapped in try/catch.
- [C] A hook that never fires proves nothing (native inlining): `CacheGpsData(int ...)` never fires because
  FFV calls the `(IMapAccessor, MapModel)` overload.
- [C] Harmony on IL2CPP: `object __result` fails on void methods (use a prefix); multi-field `ValueTuple`
  returns read as garbage (`ClacExecuteFF5.MainExecution`, `GetPositioningByType`): never read or write them.
  Patches on methods called from native code do take effect (`AudioManager.Play`).
- [C] Protected interop setters (e.g. `InitializeData.Value1`) work through reflection.
- [C] `new OwnedCharacterClient()` / `new UserDataClient()` operate on the live data.

## 2. Master data and assets

- [C] `MasterManager.Instance.GetList<T>()` is the live table. Rows built with `new T(csvLine)` and added are
  seen by `GetData` and the game. Some tables must be filled before FFV builds caches from them (job learning
  rows: added later, the job's maximum level stayed 6), so the mod adds rows as soon as the master data loads.
- [C] Assets resolve through `AssetBundlePathMatch.Instance.originalData[group][key]` → address →
  `ResourceManager.completeAssetDic[address]`. New content = new group + keys + addresses + objects in
  completeAssetDic + master rows. Putting our object at an FFV address before FFV loads it replaces FFV's
  (used only for FFV's world map copy).
- [C] `new TextAsset(string)` works; binary TextAssets (music, SE) cannot be built that way. FFI bundles built
  with the same Unity (2019.4.26f1) open with `AssetBundle.LoadFromFile`, except one whose CAB name FFV
  already has loaded (FFI's `key_newgame`: returns null). Unity refuses to open a bundle twice (`FfiDeps`).
- [C] FFI effect bundles depend on CAB-1180 (shader, also in FFV), FFI's effect meshes and effect textures.
- [C] FFI's materials as loaded draw nothing; a copy (`new Material(m)`) draws (cause unknown).
- [C] Addressables root: `FINAL FANTASY V_Data/StreamingAssets/aa/StandaloneWindows64/` (`<base>_assets_all_<hash>.bundle`).
- [C] Text: `message` bundle, `system_en` etc. (key TAB value). Master: `master` bundle, CSV with header.
- [C] Data keyed by id outside the master rows, so a copied row with a new id lacks it:
  - weapons: battle formula `BattleExtraDesc.weapon_prog_list` (via `CalcMaster.GetWeaponProg`; none = every swing
    misses; `FfiWeaponData`); `weapon_group` master table (1 = can hold a Spellblade, 2 = Two-Handed);
  - consumables: function 23 "Unique" is per-item code keyed by FFV's item; a copy's act is dropped
    (`FfiItemEffects`); FFV never runs Recovery (function 1) for items;
  - Spellblade: the active blade is `MagicSwordConditionFunction.MsAbility` in the unit's
    `BattleUnitDataInfo.BattleConditionFunction`; its status is added by FFV ability id
    (`ClacExecuteFF5.CheckMagicSwordForAddCondition`); a copy of a status blade misses every hit, a copy of Break
    (no element) hits normally.

## 3. Startup, splash and title

- [C] One built-in scene (`level0`); everything else loads additively from bundles: Boot 0.2 s, Splash 1.3 s
  (three logos at 1.7 / 5.7 / 9.8 s), Title in the background, `SceneTitle.CreateInstance` 14.9 s, TitleScreen
  15.0 s (Splash unloads), title window 15.1 s.
- [C] FFV's intro animation is a "demo" in a generic slot: `Last.FF5.Demo.Advertisement`, a state machine
  (`kBoot, kLoop, kIdle, kTitleFadeOut, kStartFade, kLogoAppear, … kRunning, … kEndFade, kTitleFadeIn, kExit`;
  replays after `kIdleDuration` 15 s idle). Skipping `AdvertisementInitializer.Initialize` freezes the boot;
  stubbing the accessor leaves the title black.
- [C] Working route (`Demo.cs`, DemoWatch): let the demo set itself up, then at `kStartFade` (camera off every
  frame) set `current = kEndFade`; at `kIdle` call `StopIdleTimer()`. `DemoJumpTo = None` restores the intro.
- [C] The black between CRIWARE and the title is FadeManager: FadeOut(1, black) → FadeIn(1, black). FFI makes the
  same calls in white. `TitleFadeWhite` recolours them for the boot only; `TitleFadeOutTime = 0` makes the
  first instant. The CRIWARE background is a full-screen white graphic.
- [C] Title logo: swapped in LateUpdate every frame for 10 s after each Title scene load (a 0.5 s poll flashed
  FFV's logo). "Press any button" is state None of `Last.UI.KeyInput.TitleWindowController`;
  `SetEnableStartObject(false)` + `stateMachine.Change(State.Select)` passes it; New Game =
  `commandController.OnKeyAction(TitleCommandId.NewGame)`.
- Known leftover: a barely visible one-frame flicker before the title fade-in.

## 4. New game and party

- [C] Stock controller: `RootObject/sab_canvas/root/ui_root/new_game(Clone)`
  (`Serial.FF5.UI.KeyInput.NewGameWindowController`), inactive from title load. On New Game it reaches state
  Select (owned list already holds 1); MainGame +0.53 s, FieldMap +1.13 s. `Time.timeScale = 0` at Select holds
  the flow as long as wanted; our code runs inside the hold (NewGameFlow). FFI never freezes time; its screen is
  a window in TitleScreen with states None, Select, JobSelect, NameSelect, NameInput, StartPopup, ErrorPopup,
  StartWait.
- [C] Backdrop as in FFI: activate `title(Clone)/backrgound_image`, deactivate content_root, logo and menu.
- [C] `DataInitializeManager.Instance().CreateSpecifyPlayerCharacters(a,b,c,d,e)` (five status ids) at Select
  rebuilds the owned list (ids 1–5 in argument order). Corps slots 1–4 filled; the 5th is an owned reserve.
  Duplicates work, but slots look up the first owned character per status (1 1 1 4); writing owned ids into
  `Corps.CharacterId` fixes it. The party is the corps slots (`GetPartyMemberData()` stays empty).
- [C] Writable: OwnedCharacterData.Name/JobId/Id, Corps.Id/CharacterId, InitializeData.Value1/2, CharacterStatus
  fields (Lv, Exp, Hp), OwnedJobData.Id/Level/CurrentProficiency. Read-only: characterStatusId, CurrentExp, OwnedJob.
- [C] Job apply recipe (PartyApply): `UserDataClient.AddReleaseJob(job)` (global: every character then holds
  every released job), then per character `ReleaseJob`, `SwitchJob`, `ChangeParameter`, `ChangeCommand`. Job
  stats are additive on the status row; job data is per owned character, so duplicates with different jobs
  work. Setting JobId alone, or adding an OwnedJobData by hand, changes nothing.
- [C] Max HP/MP are set once at creation; a job switch does not touch them. PartyApply calls
  `JobInfomationProvider.UpdateMaxHP/UpdateMaxMP` after the switch and fills current HP/MP.
- [C] A character created from a row with one job keeps that job's command after a switch, so each member's row
  gets the picked job before creation (`NewCharacters.SetCreationJob`). One `character_status` row per party
  slot (7–10, reserve 11).
- [U] Story scripts with JoinButz…JoinKrile, SaveCorps / RestoreCorps may overwrite a custom party.

## 5. Characters and jobs data

- [C] `character_status` (49 columns, same schema in FFI): FFV ids 1–5 Bartz, Lenna, Galuf, Faris, Krile, 6 =
  second Bartz; all start at job 1; Faris at lv 3. `growth_curve_group_id` = the row's job-1 entry of
  `intermediate_growth_curve` (6 characters × 22 jobs → growth curve, exp table).
- [C] `job` stat columns are additive (natural stat = job + character base); `parameter_correction` repeats them.
  `growth_curve` group 1: HP 20 → 3950, MP 3 → 296, stat columns 0 (insert_type meaning unknown).
  `exp_table` type 1 = character levels; type 101, group = job id = job levels.
- [C] Job ids: 1 Freelancer, 2 Thief, 3 Monk, 4 Red Mage, 5 White Mage, 6 Black Mage, 7 Knight, 8 Ninja, 9 Ranger,
  10 Geomancer, 11 Dragoon, 12 Bard, 13 Summoner, 14 Berserker, 15 Samurai, 16 Time Mage, 17 Chemist, 18 Dancer,
  19 Blue Mage, 20 Mystic Knight, 21 Beastmaster, 22 Mime. Job commands: 7 Knight, 8 Monk, 12 Thief, 30
  Beastmaster, 50 Mystic Knight, 56 White Mage, 62 Black Mage, 76 Red Mage.
- [C] FFI: character_status 1–6 = Warrior … Black Mage; FFI's `job` modifiers are 0 (stats come from the row and
  a growth curve with +1 steps); casters have `magical_times1` = 2 (spell charges); FFI equipment content ids
  differ from FFV's.
- [C] initialize_data: INIT_GIL 500, INT_START_MAP_ID 71,1, INT_MAP_POINTIN 10001,0 (FFI: map 1, point 2).
  game_constant_int: MAX_LV 99, MAX_HP 9999, MAX_MP 999.

## 6. Job system (JobSystem)

- [C] FFV greys Jobs and Abilities through `SpcialFlagData.IsUsableCommand(MenuCommandId)`, not the crystal
  flags; a postfix allows them in an FFI game. `RemoveReleaseJob(1)` withdraws FFV's initial Freelancer.
- [C] Per-character lock: `JobContentController.SetData(characterStatusId, jobId)` per entry; `SetEnableView(false)`
  makes FFV refuse the entry but looks the same, so the mod dims it. `JobChangeWindowController.UpdateJobInfo`
  fills the description (the mod adds "Locked: needs …").
- [C] `OwnedJobData.Level` = shown level + 1; `CurrentProficiency` = total ABP (menu shows it against the next
  `exp_table` threshold). Learned abilities are stored per character (`AbilityDictionary`). A learnable ability
  needs its own content id (`GetAbilityLearningJob(contentId)`).
- [C] Cap: a postfix on `BattleResultProvider.Genelate` clamps the result; the stored data is clamped too.
- [C] Promoted sprites: rewrite our own `character_asset` rows, then `CharacterAssetNameProvider.Reset()` +
  `SetupAssetNames()`.

## 7. Sprites

- [C] Format is shared by FFI, FFIII and FFV: battle `bc_*` = 12 poses, each its own 32×32 texture; field `mo_*`
  = 16×16 frames in an atlas + anim_info.json; pivot (0.5, 0), 1 pixel per unit. FFI: bc_ff1_pNNN /
  mo_ff1_pNNN_c00 (NNN = FFI job). FFIII: names via job.csv; Onion Knight per character; Ranger and Scholar
  swap their field bundles (as in FFIII's own data).
- [C] Battle sprite chain: `CharacterAssetNameProvider.GetAssetName(mm, status, job)` → group (static table built
  once by `SetupAssetNames`) → `AssetBundlePathMatch.GetPath(group, pose)` → completeAssetDic. FFV preloads every
  bc_ff5 sprite at the title (address `Assets/GameAssets/Serial/Res/Chara/Battle/<BUNDLE>/<Pose>`, plus _O / _Z
  variants). New group: register sprites (point filter), add the path group and `CharacterAssetLoader.SpriteList`
  (base, _o, _z), then rebuild the name provider; without the rebuild, battles hang silently on loading.
- [C] FFI's battle groups have transparent LeftAttack frames (FFI punches once); CacheSprites shows RightAttack.
- [C] Field: the player draws through `SpriteAnimLastFieldEntity`; editing its sprite cache after setup does
  nothing. Working: `SetupSpritesAnim(dict pose → sprite, its animAsset, empty list)` + `UpdateSprite(true)`, in
  LateUpdate (FFV rebuilds on map loads and L1/R1). FFI has 10 field poses; the rest fall back by facing.
  L1/R1 changes the member shown (`fieldController.GetPickupCharacterCorpsId()`); each new character has its own
  `field_character_asset` row (1000 + status).
- [C] During events FFV hides the player and draws a stand-in `ResidentPartyEntity` (script entity −1001) with
  Bartz's sprite; FieldSprites gives it the player's set.
- [C] Weapons: an unarmed character calls `BattleWeapon.Init(1)` for both hands (asset 70, FFV's glove);
  UnarmedFist maps FFI characters to weapon 1001 / asset 1060 (FFI's fist, placement in the pivot).

## 8. Maps

- [C] Maps are Tiled-style JSON TextAssets per map bundle: package.json (entities, scripts), tilemap, attribute,
  collision, encount_grid, entity_default (object layers), transportation (7 layers in FFV, 4 in FFI), plus
  tileset PNGs. Map 1 = Map_10010 (world). Opening maps: 71 Map_20250, 198 Map_30030, 190 Map_30011_1 …
- [C] Start map: write `INT_START_MAP_ID.Value1` and `INT_MAP_POINTIN.Value1` when the TitleScreen scene loads
  (missing at Splash / Title, too late at Select). The point is an object_id on that map (Map_10010: 1000
  post-opening spawn). `CurrentMapId` is state, not a way to start elsewhere. The chocobo belongs to the
  opening, not the map.
- [C] FFI's world is its own map 1001 (path group map_10010_ff1, far group map_far_world_ff1, gps row 1001,
  bgm 1070); FFV's map 1 stays untouched. The package name must stay "Map_10010": any other name hangs on
  "Now Loading", even with FFV's own files.
- [C] Silent hangs: transportation with fewer than 7 layers (pad with empty ones); buildings (object_type 5)
  with FFI mapobject ids 163–168 (use FFV's 244, then put FFI's sprite on the SpriteRenderer; field position =
  (x − 2048 + w/2, 2048 − y)). Tile-animation areas (object_type 1) must stay. Dropped for now: object types 3
  (entrances) and 11.
- [C] FFV caches gps row 1 for map 1001 (`CacheGpsData(IMapAccessor, MapModel)` during setup) and builds the
  field minimap from it; re-caching with `CacheGpsData(1001, w, h, 1001)` must happen right after that call (a
  postfix): re-caching later is timing-dependent and lost the minimap once the start equipment shifted the timing. FieldResourceLoader keeps far-BG sprites per group.
- [C] "Loaded" needs FieldMap + FieldPlayer, an empty MapLoadProcessor task machine,
  `FieldMapInitCompleteWaitTask()` true and no visible "Now Loading" text.
- [C] Walking speed (WalkSpeed.cs): a 16 px cell takes 0.24 / `entityMoveMagnification` seconds. 0.24 is one
  .rdata float, read only by `FieldPlayer.GetMoveSpeed` and the common move-time function (party, followers, NPCs;
  moves with a speed id use constants of their own). The magnifications (walk 1.2, dash 2.4, ship 2.4, airship 4,
  chocobo / low flight 1.8) are immediates in `ChangeEntityMoveMagnificationByCurrentMoveState`; the
  `FieldPlayerConstants` fields of the same names are compiled-in constants, so writing them does nothing.

## 9. Scripts and FFI's opening

- [C] FFV and FFI share the script format and mnemonics. On a new game FFV runs the start map's `sc_e_0001`;
  putting FFI's script (and entity set ev_e_0005) into map 1001's package plays FFI's opening on FFV's
  interpreter. Script vocabulary includes JoinButz…, SaveCorps / RestoreCorps, OpenWorldMap, kFlagOn/Off,
  ReleaseJob<Name>.
- [C] FFV runs a map's `sc_e_0001` as its entry event on every arrival (`EventActionScript.RunScript("")`), not
  only on a new game; then the map row's script (`map_script` row, e.g. `sc_map_10010`). A script name missing
  from the package falls back to `sc_e_0001`. So map 1001 names no map script, and `OpeningGate` lets the
  world's entry event run only as a new game's first one (after `TitleWindowController.InitNewGame`).
- [C] FFI's town / dungeon packages load unchanged under a group of their own (`<group>_ff1`), names kept,
  also names FFV lacks (Map_30051_1): the "name must stay FFV's" rule applies to the world map only. Map
  changes (object type 3) work with `map_id` + 1000 and FFI's point ids; all 669 are plain (no script).
- [C] FFI's field-sprite bundles (`mo_*`) have FFV's layout and no dependencies: `AssetBundle.LoadFromFile`,
  each asset at its own address (key = file name, e.g. `mo_ff5_n011_c00[Default_00]`; frames loaded as `Sprite`),
  a path group of the bundle's name and a `mapobject` row draw FFI's people with FFV's code.
  `GetAllAssetNames` keeps the case for these bundles: compare without case.
- [C] Map effects (object types 10 / 11) name a mapobject row whose asset is an effect bundle (ef_ff1_m_001:
  Prefabs/EffectPrefab, Materials/...). FFV ships five of FFI's (ef_ff1_m_002, 004-007 as its rows 224,
  183-186). FFI's others load with FFI's effects meshes / textures (FfiDeps) and FFV's effect shader.
- [C] Event script Branch operands are (variable index, value, jump target), e.g. `Branch [0, 0, 7]
  MessageSelection` jumps to 7 on the first choice; `Branch [0, 1, 12] MapLocalVariable` after RemoveGil
  jumps when the gil was paid. A talk runs the person's script through EventActionScript.RunScript(name).
- [C] Treasure flags: `DataStorage.Category.kTreasureFlag1..4`, 1024 each (index 1024 throws, and a chest with
  such a flag hangs the map load). FFV's chests use 0–260 of kTreasureFlag1. A product's `coefficient` adds to
  the price (FFV's Spellblade rows cost 0).
- [C] FFI-only system calls are added to `SystemCallTable` (public static Dictionary) under FFI's names; return
  `Core.Blank` to wait (runs again next step), `Core.Next` to move on. Id remaps: PlayBGM 18 → 1018, 70 → 1070;
  PlaySE n → 1000 + n.
- [C] Skip: a program-counter jump from outside is not enough (the current instruction keeps running). Jump,
  `Fetch()`, clear the call stack, between steps, to a skip block appended to the script. `Jump n` continues at n + 1.
- [C] Crystal effect: FFV renders it into a 512×512 texture on a board at (0,0) under the fades; the mod shows
  that texture on its overlay (opaque black clear). Stormy sea: tint and speed up
  `Last/WorldmapFarBgWarterSurfaceShader` (`_SubSolarRadius` 0 = black sea); rescan instances every 0.25 s.
  Dark sky: swap FFI's `_dark` textures into the 23 material slots. Sandstorm: drawn on the overlay (FFV does not
  build NearBGLayer2).
- [C] An exception in a world-map tick disables the FFI world map; ticks need their own try/catch.

## 10. Audio

- [C] BGM is a TextAsset per track (`Res/Audio/<group>/SWAV_BGM_xxx.win.mab`, plus `_original`), via path group
  (`ff5_bgm`) and `bgm_asset` rows. FFI's bundle is loaded whole; rows 1000 + FFI id play fine past FFV's range.
- [C] The fanfare constant (`BGM_BATTLE_WIN`) is not read at battle time; a prefix on `AudioManager.Play`
  swaps BGM 7 for 1078 when an FFI monster is in the battle.
- [C] `BattlePlugManager.MonsterParty` stays null in encounter battles; `BattleStatusControlInfo.BattleEnemyDatasList`
  (`MonsterMaster.Id`) is reliable.

## 11. Input and UI

- [C] Legacy `UnityEngine.Input` reads keyboard and pad at timeScale 0; the new InputSystem does not see a
  DualSense. DualSense (DirectInput): buttons 0 Square, 1 Cross, 2 Circle, 3 Triangle, 4/5 L1/R1, 8 Create,
  9 Options; left stick L_Stick_H/V; d-pad Dualshok_D_Pad_H/V (+1 up). The game's Xbox and DualShock axis layouts
  overlap, so pick by `Input.GetJoystickNames()`. `Input.inputString` works at timeScale 0. FFV's own menus show
  Xbox prompts with a DualSense.
- [C] xdotool key events reach the game but neither input API sees them (and KDE asks for permission): use real
  input or a uinput device. FFI can be driven the same way for reference screenshots.
- [C] UI built in code: ScreenSpaceOverlay canvas (sortingOrder 30000), font copied from the title's copyright
  Text, sprites via `Resources.FindObjectsOfTypeAll<Sprite>`. FFI's and FFV's shared UI sprites are
  pixel-identical; FFI's popup fill = FFV's WindowFrame04 at 97.5 %. Screenshot px → canvas units on a
  2560×1600 display: x = px × 0.75, y = px × 0.75 − 60.
- [C] `Last.UI.CharacterImageController.SetData(statusId, jobId)` draws a job sprite anywhere (party menu).
