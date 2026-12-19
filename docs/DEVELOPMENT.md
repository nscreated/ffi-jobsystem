# Development: setup, build, test

How to work on the mod. The engine itself: docs/ENGINE-NOTES.md. The plan: docs/MASTER-PLAN.md.

## Environment

| Item | Value |
|---|---|
| OS | CachyOS (Arch). Login shell fish; scripts use bash |
| Game | FFV PR on Steam, Windows build under Proton Experimental |
| Steam launch option | `WINEDLLOVERRIDES="winhttp=n,b" %command%` |
| Game folder | `~/.steam/root/steamapps/common/FINAL FANTASY V PR` (FFI: `FINAL FANTASY PR`, FFIII: `FINAL FANTASY III PR`) |
| .NET SDK | 10.x, building `net6.0` (BepInEx's bundled runtime) |
| Repo | `typing-cat/Final-Fantasy-VxI` (was `Final-Fantasy-V.I`, `nscreated/ffi-jobsystem`). Plugin id `com.typingcat.ffv.ff1mod` (was `com.nscreated.ffv.ff1mod`): BepInEx names the config file after it; the plugin copies the old file's settings over once (Plugin.MigrateConfig). |

## BepInEx

- The IL2CPP Windows build: `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.*`. The Mono build installs silently and does
  nothing (check `target_assembly` in `doorstop_config.ini`).
- First launch generates `BepInEx/interop/`. `BepInEx/LogOutput.log` is overwritten every launch.
- Config: `BepInEx/config/com.typingcat.ffv.ff1mod.cfg`. New keys appear only after a launch with the new build;
  edit with `tools/setcfg.py SECTION KEY VALUE [KEY VALUE ...]`.

## Layout and build

- `src/FFV.FF1Mod/` the plugin (one module per feature, each behind a config switch).
  `dotnet build src/FFV.FF1Mod` builds and copies the DLL into the game's `BepInEx/plugins` (close the game first).
- `libs/interop`, `libs/game`: symlinks into the game folder (references, `Private=false`).
- `extracted/` (gitignored): decompiled interop of FFV and FFI (`ilspycmd -p -o extracted/ffv-interop
  libs/interop/Assembly-CSharp.dll`), master tables, text, AI and map dumps used by the generators and recon.
- `tools/extractor/` builds `BepInEx/ff1-cache/` from the player's own FFI / FFIII installs (docs/FFI-ASSETS.md).
  `build.sh` makes the single-file executable `dist/ff1-extract`. CI (`.github/workflows/extractor.yml`, run by
  hand: `gh workflow run extractor.yml`, then `gh run download <id>`) builds the Linux and Windows executables;
  ship the CI's Linux build (Ubuntu's older glibc). Test the Windows .exe under Proton's own Wine with a throwaway
  prefix: `WINEPREFIX=<tmp>/wp "<Proton 10.0>/files/bin/wine64" ff1-extract.exe --ffi "Z:<path>" ... --out
  "Z:<tmp>/out"`, then `wineserver -k` with the same prefix. Checked 2026-12-13: same 4800 files as Linux.
- `tools/monsters/gen.py`, `tools/magic/gen.py`: generate the monster rows (run by the extractor) and
  `FfiMagicRows.cs`.
- `tools/recon/`: bundle and interop helpers (list_container, dump_text, members, has_setter, ...).
- `research/` (gitignored): third-party mods and recon logs, never redistributed.
- Nothing from the games is committed: assets are read from the player's installs at run time.

## Self-test (`tools/autotest.sh`)

`tools/autotest.sh [limit] [log tags]` starts FFV with `[AutoTest] Run = NewGame`, drives the title, party screen
and map load, waits for `[AUTOTEST] RESULT`, prints the result and tagged log lines, closes the game and resets
the switches. Environment variables pick a scenario: `BATTLE=<party>` with `CAST=` (spell harness: `STRONG`,
`WEAK`, `ST<n>`, `EST<n>`, `L<n>`, `HURT`), `WATCH`, `BATTLEKEYS`, `MAINMENU` + `MMKEYS`, `MENU` / `MENUKEYS`,
`STARTMAP`, `SKIPAT` / `OPFROM` (opening), `MILESTONES`, `JOBLV`, `FIRSTJOB`, `SHOT=1` (screenshot; `SHOTDELAY`).
FFI's event scripts: `STARTMAP=<map> RUNSCRIPT=<FFI script name> RUNPRESS=<s>` runs the script of the entity that
carries it through FFV's event path, presses Action for `RUNPRESS` seconds (messages, its battle; `CAST=STRONG,WEAK`
wins it), logs every instruction (`[SCRIPTS] trace`) and the bag at the end; `FLAGS=S1:7,S4:143` sets FFI flags
first. The header of the script lists them all.
A scene that walks the party (`Route`) needs the party where the player would be: `RUNAT=25:23` puts it on that
cell (Tiled's tile x:y) 2 s after the map loads, and the scene's Route walks it in from there (a cell inside a room
moves only the transform: the entity's level and cell stay behind and Route never finishes, which leaves its
puppet track busy). `RUNDELAY=12` starts the script later (after a PATH_KEYS walk). The trace's Harmony
trampolines catch an exception the game would throw and that ends the script (Il2CppInterop logs "During invoking
native->managed trampoline" instead), so a traced scene can go on where the game stops: run a finished scene once
with `TRACE=false` too.
A script test ends early: once the game has been in its Player state (SubSceneManagerMainGame: no event,
message, battle or map change) for 4 s on end, at least 6 s after the script started, with no reserved
follow-up script waiting, FfiMaps stops pressing and AutoTest logs the bag and quits ("[MAPS] test: the script
is over"; the state changes are logged as "game state ..."). RUNPRESS is now only the upper bound.
Vehicles: `VEHICLE=1004:203:146` puts FFI's ship (1004; airship 1003) on the world map at that tile; with
`STARTMAP=1001 STARTPOINT=5` the party starts outside Pravoka (a world-map point skips the opening). Started on
the world map, the vehicle is put 3 s after arrival (after the world's entry script sets its entities), so begin
PATH_KEYS with a wait such as `Action:4`; `VEHICLE=1003:203:143` puts the airship on the party's own tile there,
and Action boards it. The log lists the vehicle entities on each world-map arrival, and the trace logs the field's
vehicle calls.

- Tests never save: `SaveSlotManager.Save` / `SaveSlot` are refused under AutoTest.
- Stuck processes after a crash: `pgrep -af "FINAL FANTASY V"`, `pkill -f "FINAL FANTASY V"`.

## Performance

The mod shares the frame with the game: 16.7 ms at 60 fps. Measured 2026-12-17 on a Ryzen 6800U at 2560x1600, the
world map ran at 17 fps with 53 of 60 ms in the mod; now 59-60 fps with about 2 ms.
- No `FindObjectOfType` / `FindObjectsOfType` / `GameObject.Find` in code that repeats during play, even twice a
  second: one call takes about 15 ms on the world map. Use `Field` (Field.cs): `Map`, `Controller`, `Player`,
  `Effects`. The controller has the map's entities (`entityList`) and the parked vehicles (`residentCharaEntityList`).
- Keeping our addresses in `completeAssetDic`: compare them only when the table changed (`AssetWatch`).
- Title-only watchers check that the title scene is loaded before they search.

## Rules

- One change per run; recon (log-only) before building; every new feature behind a switch (FFV's behaviour by
  default, except features the user asked for, which default to FFI).
- Say what is confirmed and what is inferred.
- Never save during tests.
- Add, never overwrite FFV rows or assets (MASTER-PLAN section 2).
- Commit verified work and push.

## Harmony and BepInEx IL2CPP quick reference

- Plugin base `BasePlugin`, entry `Load()`. MonoBehaviours: `IL2CPPChainloader.AddUnityComponent<T>()`, with a
  `T(IntPtr ptr) : base(ptr)` constructor.
- Scene events need IL2CPP delegates: `SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)Handler`.
- Look methods up with `AccessTools.Method` and log when null; wrap patch bodies in try/catch. What breaks:
  docs/ENGINE-NOTES.md section 1.
