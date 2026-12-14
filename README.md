# Final Fantasy V.I

Play **Final Fantasy I** inside **Final Fantasy V Pixel Remaster**'s engine: FFI's world, towns, dungeons, story,
monsters and music, with FFV's Active Time Battle, job system and abilities.

It's a [BepInEx](https://github.com/BepInEx/BepInEx) (IL2CPP) plugin for the Steam version of FFV Pixel Remaster.
FFV's own game stays intact. The Options menu on the title screen switches between FFI and plain FFV, and the switch
applies after a restart.

> Fan project, not affiliated with Square Enix. **No game files are included.** The FFI and FFIII content is read
> from your own installs by the extractor, on your machine.

## What you get

- **FFI from start to finish** on FFV's engine: Corneria to the Temple of Chaos, the ship, canoe and airship,
  FFI's maps, chests, people and scripted scenes, and FFI's monsters and bosses rebalanced for FFV's formulas.
- **FFV's jobs, unlocked FFI's way.** You start with FFI's six classes (Knight, Monk, Thief, White Mage,
  Black Mage, Red Mage). Each crystal you relight opens new jobs, two per base class at the Earth Crystal (Dragoon,
  Samurai, Ninja, Ranger, Bard, Summoner, Blue Mage, Mystic Knight...). The full design is in
  [docs/JOB-PROGRESSION-SPEC.md](docs/JOB-PROGRESSION-SPEC.md).
- **FFI's magic on FFV's scale**: FFI's spells join FFV's White, Black and Time Magic. Time Magic, songs and
  summons are sold by their own sellers in FFI's towns. Spellblades come with their spells, as in FFV.
- **FFI's equipment and items**, with FFI's names and prices in proportion to FFI's shops, plus FFV pieces where FFI
  has none.
- **FFI's look**: FFI's title logo, sprites, map effects, battle backgrounds and soundtrack.

## Requirements

All three games on Steam (Pixel Remaster versions):
- FINAL FANTASY V: the game you run.
- FINAL FANTASY (FFI): maps, sprites, monsters, text, music.
- FINAL FANTASY III: job sprites for the jobs FFI lacks.

Also needed:
- [BepInEx 6 (bleeding edge), Unity IL2CPP, Windows x64](https://builds.bepinex.dev/projects/bepinex_be), even on
  Linux. The Mono build installs without errors and does nothing.
- Linux / Steam Deck: run FFV with Proton and set the launch option `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

## Install

1. Unzip BepInEx into the FFV folder (the one with `FINAL FANTASY V.exe`). Start the game once and quit; BepInEx
   then builds its `interop` folder.
2. Put `FFV.FF1Mod.dll` in `BepInEx/plugins/`. There's no published build yet: build it from source (below).
3. Run the extractor, `ff1-extract` (Linux) or `ff1-extract.exe` (Windows), from this repo's
   [Actions](../../actions/workflows/extractor.yml) builds. It finds the three games in your Steam libraries, or
   asks for their folders, and writes `BepInEx/ff1-cache/` in the FFV folder. Run it again after a game update.
4. Start FFV. The title shows FFI's logo, and New Game starts FFI: you pick your party, then FFI's opening plays.

**Back up your saves first.** The mod saves into FFV's own slots, and Steam Cloud syncs that folder.

## Settings

`BepInEx/config/com.typingcat.ffv.ff1mod.cfg` (created on first launch) has a switch for every feature. The
defaults give you the FFI game. `[Game] Current = FFV` turns the mod off and gives you plain FFV; the title screen's Options
menu sets the same switch.

## Building from source

- .NET SDK 6 or later. The project targets `net6.0`, the runtime bundled with BepInEx.
- The project references the game's interop assemblies through `libs/` symlinks into your FFV install.
- `dotnet build src/FFV.FF1Mod` builds the plugin and copies it into the game's `BepInEx/plugins` (close the game
  first).
- `tools/extractor/build.sh` builds the extractor locally. CI builds the Linux and Windows versions
  (`.github/workflows/extractor.yml`).

Developer notes, the self-test harness and the engine findings are in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md),
[docs/ENGINE-NOTES.md](docs/ENGINE-NOTES.md) and [docs/MASTER-PLAN.md](docs/MASTER-PLAN.md). The walkthrough is
[docs/WALKTHROUGH.txt](docs/WALKTHROUGH.txt).

## Status

The game is playable from New Game to the ending; the first full playthrough is under way. Please report bugs
in the issues and attach `BepInEx/LogOutput.log`. The game overwrites that log on every launch, so copy it
before you start the game again.
