# Final Fantasy VxI

Until noted otherwise, all of the following was written by the author.

**"What if Final Fantasy I, but Final Fantasy V?"** After seeing a lot of mashups people are creating using modern recomp and reimplementation methods, I wanted to get in on that action. The Final Fantasy Pixel Remaster games are great candidates for this since they are all Unity IL2CPP games sharing a lot of the same DNA. This is the first milestone of a larger project, which is to unite all of the Pixel Remaster games into a multiverse all sharing the Final Fantasy V Job System. 

## My stance on AI

For better or for worse, AI is a part of the landscape and it is not going away. That does not mean I am neutral about how it is used. AI shouldn't be used for expression, full stop. I don't let AI write my emails, I don't like or post AI images, I won't (knowingly) listen to AI generated music for my personal enjoyment.

What is AI useful for? Functional things. Need forms for the HR office? Generate them! Need a script to hunt down a malicious email in Exchange Online? Generate it! Need technical documentation of a system? You get the idea. We will always need people who know how to code. But coding is engineering, not art, not expression. Have you tried the ArtCraft apps? They're amazing. Do 3D-printing enthusiasts get cussed out in subreddits because they didn't loving hand-craft their models?

Sure there are gray areas in this distinction between expression and function. Ads are a big one. Is this project a gray area? Not really. I had an idea, and I had a path to make my idea a reality that didn't require me to learn C# or Python. I'm not creating a game, I'm modding existing commercial games, and if people like this project, it could result in more sales for Square Enix (because you need to buy the games). 

You don't have to agree with me or like me or like this project. I made it for my own personal enjoyment.

## What is this?

This project comes in two parts: (1) A BepInEx plugin for Final Fantasy V Pixel Remaster that completely implements Final Fantasy I on its engine, and (2) an executable that pulls required assets from Final Fantasy (I) Pixel Remaster and Final Fantasy III Pixel Remaster.

How do I smush the two games together? The goal is to change Final Fantasy I **as little as possible** to make this work.

|Final Fantasy I|Final Fantasy V  |Final Fantasy III|Other Additions
|--|--|--|--|
| Characters | Game engine | Some sprites for jobs |Skip button for cutscenes|
|Map and vehicles|ATB||Jobs are locked behind<br>prerequisites (ala FFT)|
|Economy|Job system|
|Monsters|Menus|
|Art, music, sound|Difficulty curve*|
|Scripts and events|ONLY necessary magic and<br>equipment for job system to work|
 

### *Regarding the difficulty curve
Final Fantasy I's monsters have been scaled upward to compare in difficulty to Final Fantasy V. However, Final Fantasy V was a much longer game than Final Fantasy I, which means that the difficulty ramps up quite a bit faster than normal.

## Requirements (AI generated text here on out, because it's just instructions!)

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
2. From the [latest release](../../releases/latest), put `FFV.FF1Mod.dll` in `BepInEx/plugins/`.
3. From the same release, run the extractor: `ff1-extract` (Linux) or `ff1-extract.exe` (Windows). It finds the
   three games in your Steam libraries, or asks for their folders, and writes `BepInEx/ff1-cache/` in the FFV
   folder. Run it again after a game update.
4. Start FFV. The title shows FFI's logo, and New Game starts FFI: you pick your party, then FFI's opening plays.

**Back up your saves first.** The mod saves into FFV's own slots, and Steam Cloud syncs that folder.

## Settings

`BepInEx/config/com.typingcat.ffv.ff1mod.cfg` (created on first launch) has a switch for every feature. The
defaults give you the FFI game. `[Game] Current = FFV` turns the mod off and gives you plain FFV; the title screen's Options
menu sets the same switch.

"Walking Speed", in the title screen's Options and the main menu's Configuration, sets the walking speed at once: Original
(the default), Classic (the SNES's, slower) or Fast (about 1.5 times the original). `[Field] WalkSpeed` is the same setting. Classic and Fast match a 60 Hz screen, so walking stutters less. The presets come from
[ffpr-tool](https://github.com/noskill-io/ffpr-tool) by noskill-io. You don't need that tool, and `GameAssembly.dll`
isn't modified; if you already patched it with the tool, restore the original file first.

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
