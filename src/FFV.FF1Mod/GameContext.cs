using BepInEx.Configuration;

namespace FFV.FF1Mod;

// Which game the mod is playing: [Game] Current = FFI (the only game for now; FFV = the stock game's look and sound).
// Game-specific presentation asks this instead of its own switch alone: world/menu/battle/victory music (FfiMusic),
// battle backgrounds, spell effects, job progression (JobSystem). Content that exists only for FFI (its map,
// monsters, characters) keeps its own switches.
internal enum GameId { FFV, FFI }

internal static class GameContext
{
    internal static ConfigEntry<string> Setting;
    internal static GameId Current => Setting == null || Setting.Value == "FFI" ? GameId.FFI : GameId.FFV;
    internal static bool Ffi => Current == GameId.FFI;

    internal static void Bind(ConfigFile cfg)
    {
        Setting = cfg.Bind("Game", "Current", "FFI",
            new ConfigDescription("The game the mod is playing. FFI = FFI's presentation (music, battle backgrounds, spell effects, job progression). " +
                                  "FFV = FFV's own presentation everywhere.",
                new AcceptableValueList<string>("FFI", "FFV")));
        Plugin.L.LogInfo($"[GAME] current game: {Current}");
    }
}
