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
- job (22 rows): id,mes_id_name,...,strength,vitality,agility,magic (percent-style modifiers).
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
