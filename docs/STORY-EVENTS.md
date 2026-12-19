# Story events: how FFI's scripts, flags, vehicles and ending run on FFV

Reference for MASTER-PLAN Phase 6 (done 2026-12-13). The stage-by-stage plan and its test log are in git history
(`docs/PLAN-PHASE6.md`, last in commit 88c75cc). Engine facts in general: docs/ENGINE-NOTES.md sections 8 and 9.

## 1. Decisions

1. **FFI's story, events and text as they are**, translated id by id; FFV's pacing is not imposed.
2. **FFI's flags have a block of their own** (FfiFlags; MASTER-PLAN section 5).
3. **One translator:** `FfiScripts` remaps every id-bearing operand: flags, items (`FfiItemRows.ContentMap`), battles
   (1000 + id), maps, sounds, music, text, gil tags.
4. **FFI-only system calls** are added to FFV's SystemCallTable under FFI's names and do the nearest FFV thing
   (FfiSysCalls). One without a handler gets a stand-in that logs once and lets the script go on.
5. **FFV's party scripts** (JoinButz…, SaveCorps / RestoreCorps) must never run on the FFI party. None of FFI's scripts
   name them.
6. **Summon rewards,** given with the event's message: Earth (Lich) → Odin, Fire (Marilith) → Carbuncle, Water
   (Kraken) → Leviathan, Wind (Tiamat) → Phoenix, Bahamut's class change → Bahamut (FfiCrystals). The Sunken Shrine's
   mermaids → Syldra: **not built yet**.

## 2. Scripts and flags

- FFI has 556 event scripts in FFV's format. By kind: map 135, e (story) 96, t (treasure) 86, npc 84, g 50, enc 32, war 29,
  hol 20, sty (inns) 7, itm 6, chu (churches) 6, five one-offs. All are served, with rows 10000 + FFI's id, and 13000
  on for the 176 after-battle and follow-on scripts FFI's table leaves out (FFV finds a script by name in the table).
- Scenario flags are one 1024-bit space: ScenarioFlag1 n = bit n, ScenarioFlag2 n = bit 256 + n, and so on. FFV's own
  2630 map scripts use bits 0–448, ScenarioFlag3 0–15 and ScenarioFlag4 126–233. FFV's engine sets treasure bit 900 itself.
- `TreasureBox` takes the chest's entity id (no remap); `EncountBoss` takes (party, cell x, cell y).
- Who appears is decided by scripts: each map's `sc_map_*` entry script shows, hides or swaps entity sets (`ev_e_*`)
  by flags. Entity properties carry no flag conditions. Sellers take entity ids from 9000, so the sets never meet them.
- FFV's ReserveScript refuses FFI's after-battle scripts (cause not known): a Harmony finalizer sets the reserve.
- The world map's entry script is FFI's sc_map_10010 (map_script 1051); its 7 entity sets are served by WorldMap.
  Not shown: ev_e_0025's rising-airship prop and sand clouds (no map-object asset for them).
- OpeningGate skips an arrival script on the world map only when no script is reserved (a ChangeMap's counts).
- FFI's far backgrounds (map_far_map_40001 / 40003, map_far_sc_e_0050, map_far_background) and the observatory's near
  mask (map_near_sc_e_0050) are served as `<group>_ff1`: maps 1124 and Map_40002 never finish loading without them.

## 3. Sprites and roofs in scenes

- FFI's scenes play FFI's party animations (front_stop, right_hand_up, banzai, look_down, crystal_revival...). FFV's party
  asset lacks them, and a PlayAnim on a missing name stops the scene untraced. FieldSprites gives the party and its
  stand-ins a copy of their animation asset with FFI's added (not as custom anims: a script replaces those).
- Party stand-ins are in `residentPartyEntityList`, in party order; each gets its own member's sprite, every frame.
- Event effects (ef_ff1_e_*) load as map objects; one FFI bundle can be several mapobject ids (the "!" mark: 153, 155–159).
- Roofs (FfiRoofs): FFI's roof layers (UpperLayer / CeilLayer hidden in the Tiled data, 24 maps) draw only while the
  party is outside a room (z < 200). A roof copy is also detected by its tiles: 60% are a lower layer's tile plus half the
  tileset (512, or 1024 in the 2048-tile sets of the Sunken Shrine and the Mirage Tower). The Titan's Tunnel's copy
  layer is a dimmed cave, not a roof, and is left as it is.

## 4. Vehicles (FfiVehicles)

- The world's transportation layers are FFI's in FFV's group order: 1 walk, 2 ship, 6 airship. Rivers join the walk
  layer once the canoe flag (ScenarioFlag1 22) is set. On a river cell (FFI attributes 10–12) the party shows the canoe.
- Ship 1004 and airship 1003 are copies of FFV's rows 2 / 7 with FFI's landing groups 1002 / 1001, release flags 923 / 922,
  and no takeoff / landing scripts (FFV's script 64 hangs the boarding).
- 船の入手 / 飛行船の入手 (get ship / airship) become SetVehicle at FFI's spots: Pravoka's pier (203, 146), the desert (212, 230). Canoe and submarine
  calls are no-ops.
- SetVehicle stores a vehicle at the z of the layer the party is on (249 in Pravoka), but on the world map the party walks at
  z 149 and boarding needs the same layer: a postfix moves FFI's vehicles on map 1001 to z 149.
- Docks: leaving the ship needs a cell FFV's walk group 1 allows, which lacks FFI's dock attribute 1. FFI's world is served with
  its 54 dock cells as attribute 6 (walkable, not sailable, otherwise unused there), and landing group 1002 lists 6.
- The airship lands only on plains (attribute 4) and is boarded with Action while standing on it.
- FFI's vehicle ids in entity target lists become ours (`RemapTargets`: 2 canoe → 1, 3 → 1003, 4 → 1004).

## 5. The story chain

Every scene was run from a start-map test where a player would act, untraced too (a trace hides exceptions). Flags are
FFI's ScenarioFlag1 (`FLAGS=S1:n`).

| Part | Scripts and what they set |
|---|---|
| Garland, princess, bridge | battle 1350 → S1:2, 3; Lute S1:5; bridge S1:4, 6; prologue (FfiPrologue, map 1124) S1:7 |
| Pravoka's pirates | sc_e_0009 → ship, S1:9 |
| Matoya, Marsh Cave, Astos, Elfheim | 0007 S1:8; 0010 Crown S1:10; 0012 Jolt Tonic S1:12; 0011 Crystal Eye S1:11; 0013 Mystic Key S1:13 |
| Earth | Vampire 0016 S1:16; Star Ruby 0017; giant 0018; Sarda 0019 (Earth Rod); tablet 0020; Lich 0021 S1:21 |
| Canal, canoe, Fire | Nerrick 0015 S1:15 (the ship passes cell (95, 157)); canoe 0022 S1:22; Marilith 0023 S1:23 |
| Airship | Evil Eye 0024 Levistone S1:24; desert 0025, four map changes, S1:25 |
| Citadel of Trials, Bahamut | old man 0046 S1:44; Rat's Tail 0047 S1:45; class change 0048 S1:46 |
| Caravan, Sunken Shrine, Water | Caravan 0027 (FfiCaravan, groups 1037 / 1038) S1:27; submarine 0030–0032 S1:30, S4:134; Rosetta Stone 0033 S1:31; Kraken 0036 S1:34 |
| Gaia, Lufenia, Flying Fortress, Wind | 0028 S1:28; Oxyale 0029 S1:29; Unne 0034 S1:32; Chime 0035 S1:33; Warp Cube 0026 S1:26; Adamantite 0051 S1:47; observatory 0050 (FfiObservatory); Tiamat 0037 S1:35 |
| Chaos | the past 0038 S1:36; tablet 0039 S1:37; the four again 0040–0043 S1:38–41; Chaos 0044 → the ending S1:42, 43 |

- Astos gives gil 1 and exp 1, like 10 of FFI's 12 bosses: the ranks follow FFV, whose bosses give next to none.
- FFV's shop keeps purchase limits for normal items only, and `HasItem` / `HasImportantItem` miss our key items: the
  Bottled Faerie's limit counts the bag directly.

## 6. Ending (FfiEnding)

Chaos' map → sc_e_0044_1 → Map_40003, the epilogue (MSG_EPL_01..19) → Map_40004, FFI's staff roll (13 parts, through
EndRollManager.GetAsset, from the extractor's `endroll` cache, at FFV's 480 s pace). What follows the roll (the key wait, the
save window, back to the title) is FFV's own and has not been seen in a run.
