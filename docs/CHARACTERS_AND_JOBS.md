# FFV PR: characters, jobs, growth (recon notes)

Source: `master_assets_all_*` bundle TextAssets (CSV, header row). Export with
`tools/recon/dump_text.py GAME --bundles "^master_assets" --export extracted/ffv-master`.
English text: `message_assets_all_*` -> `system_en`, `story_cha_en` (key<TAB>value).

## Tables (CONFIRMED = read from data)
- character_status (6 rows, CONFIRMED): ids 1-5 = Bartz, Lenna, Galuf, Faris, Krile; id 6 = second Bartz row.
  Columns: id,gender,dominant_arm,lv,exp,growth_curve_group_id,job_id,mes_id_name,in_type_id,hp,mp,
  magical_times1-8,strength,vitality,agility,intelligence,spirit,magic,luck,attack,defense,accuracy_rate,
  dodge_times,evasion_rate,ability_defense,magic_evasion_rate,corps,command_id1-6,content_id1-6,
  ability_random_group_id,initial_condition_group,character_asset_id.
  All start at job 1. Faris starts lv3/exp50. growth_curve_group_id values (1,23,45,67,89,111) are the
  intermediate_growth_curve row ids of each character's job-1 entry (CONFIRMED by data).
- job (22 rows): id,mes_id_name,...,strength,vitality,agility,magic (ADDITIVE base values: natural stat = job + character base, CONFIRMED by PartyDump).
  parameter_correction repeats them (type_id 1, type_value = job id).
- intermediate_growth_curve (132 rows = 6 chars x 22 jobs, CONFIRMED): (character_id, job_id) ->
  growth_curve_group_id, exp_table_group_id. Every row is (1,1) in stock data.
- growth_curve: one group (1), 99 rows. HP 20->3950, MP 3->296 (lv1->lv99). Stat columns all 0,
  insert_type_1=3, insert_type_2=1, insert_type_3=1. Meaning of insert_type: UNKNOWN.
- exp_table: type 1 group 1 = 99 level rows (CONFIRMED). type 101 groups 2-22 = probably job levels (INFERRED).
- character_asset: one battle sprite per (character_id, job_id), e.g. bc_ff5_p001_j00. field_character_asset:
  one field sprite per character, e.g. mo_ff5_p001_c00.
- initialize_data (CONFIRMED): INIT_PARTY_1=1, INT_JOB_1=1, INIT_CORPS_1..4=1, INIT_GIL=500,
  INT_START_MAP_ID=71, INT_MAP_POINTIN=10001, INIT_ITEM_1/2.
- game_constant_int: MAX_LV 99, MAX_HP 9999, MAX_MP 999, stats 99, attack/defense 255.

## Job IDs (CONFIRMED via system_en)
1 Freelancer, 2 Thief, 3 Monk, 4 Red Mage, 5 White Mage, 6 Black Mage, 7 Knight, 8 Ninja, 9 Ranger,
10 Geomancer, 11 Dragoon, 12 Bard, 13 Summoner, 14 Berserker, 15 Samurai, 16 Time Mage, 17 Chemist,
18 Dancer, 19 Blue Mage, 20 Mystic Knight, 21 Beastmaster, 22 Mime.
FFI mapping: Warrior=7, Thief=2, Monk=3, Red Mage=4, White Mage=5, Black Mage=6.

## Runtime classes (interop signatures only, no bodies)
- Last.Management.UserDataManager: OwnedCharacterList, corpsList, corpsSlots, GetPartyMemberData(),
  InitializeOwnedCharacter(), InitializeCorps(), ReleasedJobs.
- Last.Data.User.OwnedCharacterData: Id, characterStatusId, JobId, Name, Parameter, OwnedJobDataList,
  EquipmentData; ctor(OwnedCharacterSaveData); SetCharacterStatus(master,isInit); Clone().
- Last.Data.NewGameSelectData: CharacterStatusId, CharacterName.
- Serial.FF5.UI.KeyInput.NewGameWindowController: InitSelect/UpdateSelect/ExitSelect,
  InitializeUserData/CreateUserData/CreateCorps.
- Last.Data.Master.<Table>: static templateList/KeysTable, ctor(string masterLine), MasterBase.Parse<T>(string).
- Last.Data.Master.MasterManager holds the parsed tables.

## Open questions
- How insert_type_1/2/3 and value1/value2 turn into HP/MP/stat gains.
- Final stat formula (character base x job modifier?).
- What CreateUserData reads from initialize_data (only PARTY_1 exists; are PARTY_2..4 honored?).
- Whether duplicate characters (same character_id, different Id) work for sprites/equipment.

## FFI PR comparison (CONFIRMED from extracted/ffi-master and extracted/ff1-interop)
- FFI character_status ids 1-6 = Warrior, Thief, Monk, Red Mage, White Mage, Black Mage (job_id = id;
  names from FFI system_en). Same 49-column schema as FFV.
- FFI `job` rows have all four modifiers = 0. FFI stats live in the character row plus growth_curve.
  FFI growth_curve: 12 groups x 98 rows (levels 2-99); stat columns hold small +1 values (FFV's are all 0).
  FFI exp_table: one shared group (99 rows).
- FFI initialize_data: INIT_PARTY_1..4 = 1,2,5,6; INT_JOB_1..6; start map 1 / point 2; INIT_CORPS_1..4.
- Sprites: battle bc_ff1_p001..p006, field mo_ff1_p001_c00..p006_c00. White/Black Mage use
  character_asset_id 9/10.
- Casters have magical_times1 = 2 (spell charges, FF1 style). FFV battle/menu use of charges: UNKNOWN.
- FFI default names table is empty; the player always names characters.
- Equipment content ids (63, 118, 130, 132-134) are FFI-specific; they must be mapped to FFV content ids.

## FFI new-game screen (CONFIRMED)
- FFI prefab new_game is a full layout (select/name/job windows, party-confirm popup). FFV's bundle has
  the same five prefab names but new_game is an empty root plus stripped content prefabs.
- Serial.FF1.UI.KeyInput.NewGameWindowController states: None, Select, JobSelect, NameSelect, NameInput,
  StartPopup, ErrorPopup, StartWait. It keeps List<NewGameSelectData> SelectedDataList.
- Shared Last.UI.KeyInput list controllers/views exist in FFV (Character/Job/NameContentList*,
  CharacterContentController, KeyHelp*, KeyIcon*, TenKeyIcon*). FF1-only: the controller and NewGamePopup.
- key_newgame bundle has the SAME CAB name and internal name in FFI and FFV (other bundles differ).
  FFI's copy fails to load via AssetBundle.LoadFromFile while FFV's is in memory (cause: INFERRED).
- DataInitializeManager.CreateSpecifyPlayerCharacters(5 x int) exists in both games; callers unknown
  (interop dumps have no method bodies).

## Party creation experiment (CONFIRMED from logs)
- Stock new game: owned=1 (Bartz) exists when the stock controller first reports state Select (fade=True).
  Time.timeScale=0 for 3 s from that moment delays the whole flow (MainGame/TitleScreen unload/FieldMap
  load) by the same 3 s; our code can run inside that window.
- DataInitializeManager.Instance().CreateSpecifyPlayerCharacters(1,2,3,4,5), called at that moment:
  owned 1 -> 5 (status ids 1..5), corps slots 1..4 = characters 1,2,3,4 (before: 1,0,0,0), 5th owned but
  not in a slot. All come out as job 1 (Freelancer) because every character_status row has job_id 1.
  Names Lenna/Galuf/Faris/Krile come from the status rows; Bartz shows '???' (row 1 -> MSG_CHAR_NAME_06).
  The opening cutscene still started normally afterwards.
- Opening map timeline (CurrentMapId): 0, 71, 198, 190, 71, 209, 576, 596, 2, 576, 1. The player controls
  a chocobo on the world map at the end; the last map (1) is the world map (screenshot + timeline).
  Map 71 = Map_20250 (area 17, no bgm); 198 = Map_30030 (MSG_MAP_NAME_28); 190 = Map_30011_1.
- Stock flow never changes corps during the opening (only slot 1 filled), so other characters join by events.
- UNKNOWN: duplicates via this function, argument order vs slot order, how to set job/name after creation.

## Job change after creation, attempt 1 (CONFIRMED from logs)
- Setting OwnedCharacterData.JobId (and Name) after CreateSpecifyPlayerCharacters takes effect on the field,
  but OwnedJob becomes NULL (each character only has OwnedJobDataList = [1:L1]); natural stats and
  CommandList (39,31,2,4,5,1,3) do NOT change, even after UpdateParameter().
- Next: add an OwnedJobData entry for the new job id (PartyTest does this); commands are probably rebuilt
  elsewhere (INFERRED; job table change_command_2 holds each job's command, e.g. Thief 12).

## Job change after creation, attempt 2 (CONFIRMED from logs)
- Adding an OwnedJobData (default ctor; Id/Level/CurrentProficiency are writable) to OwnedJobDataList and
  setting JobId makes OwnedJob non-null, but natural stats and CommandList are still unchanged
  (UpdateParameter() does not apply the job).
- Candidate APIs (names only, bodies not visible): OwnedCharacterClient.SwitchJob/ChangeParameter/
  ChangeCommand/AddJobCommand(characterId, jobId), ReleaseJob; UserDataClient.AddReleaseJob(jobId);
  nested JobNotFoundException. How to obtain the client instances: UNKNOWN (next recon).
- Player-visible timeline: clicking New Game darkens the title slightly (stock fade, state Select) and
  holds there while Time.timeScale=0; afterwards a "Loading..." screen with a running chocobo, then the
  castle fade-in. Our screen must cover the half-faded title or start before the fade.
- CharacterStatus.Lv/Exp/Hp are writable master-row fields (can be set before creation).

## Corps, scripts, job API (from interop + logs)
- Corps.Id / Corps.CharacterId are writable. Corps slot values are OWNED ids (logs: duplicates run gave
  corps 1 1 1 4 for owned [1:s1][2:s1][3:s1][4:s3][5:s5]); CreateSpecifyPlayerCharacters fills each slot by
  looking up the first owned character with that status id (INFERRED). Rewriting slots from owned ids fixes it.
- Story scripts (Last.Interpreter.Instructions.SystemCall) contain JoinButz/JoinLenna/JoinGaluf/JoinFaris/
  JoinKrile, SaveCorps/RestoreCorps, OpenWorldMap, GetOnChocobo/RepositionChocobo, ReleaseJob<Name>. These
  will run later in the story and may duplicate or overwrite a custom party (UNTESTED).
- OwnedCharacterClient (Last.Management): SwitchJob(id,jobId), ReleaseJob(id,jobId), AddFromMaster(
  CharacterStatus, name), ChangeChracterStatusId(id,statusId), UpdateParameter(), AddCommand/RemoveCommand,
  SetEquip variants. How to get an instance: UNKNOWN (PartyTest tries a parameterless ctor by reflection).
- Map change: MapManager.ChangeMap(string mapName); entry-point semantics UNKNOWN.

## Job change via the game's own client (CONFIRMED from logs)
- `new OwnedCharacterClient()` (only ctors: () and (IntPtr)) operates on the live owned characters:
  ReleaseJob(ownedId, job) adds an OwnedJobData entry (jobs=1:L1,20:L1) without any manual code.
- SwitchJob(ownedId, job) alone leaves JobId=1 and stats/commands unchanged (no exception).
- Corps fix CONFIRMED: after CreateSpecifyPlayerCharacters(1,1,1,3,5) corps was 1 1 1 4; writing owned ids
  into Corps.CharacterId gives 1 2 3 4. Duplicates (3 owned Bartz with separate names/jobs) work.
- MasterManager.Instance.GetList<InitializeData>() works at runtime: INT_START_MAP_ID = 71,1;
  INT_MAP_POINTIN = 10001,0 (Value1/Value2 writable).
- Map bundles: map_10010 (world map): attribute/collision/encount_grid/entity_default/tilemap/
  transportation.json; map_20250 (first event map): ev_e_*/sc_e_* script JSONs, entity_default.json.
