using BepInEx.Configuration;

namespace FFV.FF1Mod;

// Which game the mod is playing: [Game] Current = FFI | FFV (FFV = the stock game: its opening, cast, look and sound).
// Set in the title's Options too (GameSwitchMenu); read once at launch.
// Game-specific presentation asks this instead of its own switch alone: world/menu/battle/victory music (FfiMusic),
// battle backgrounds, spell effects, job progression (JobSystem). Content that exists only for FFI (its map,
// monsters, characters) keeps its own switches.
internal enum GameId { FFV, FFI }

internal static class GameContext
{
    internal static ConfigEntry<string> Setting;
    // the game of this session: read once at launch (the title's Options can change the setting; it takes effect
    // the next time the game starts, so a session never mixes the two)
    private static GameId _session = GameId.FFI;
    internal static GameId Current => _session;
    internal static GameId Saved => Setting == null || Setting.Value == "FFI" ? GameId.FFI : GameId.FFV;
    internal static bool Ffi => Current == GameId.FFI;

    internal static void Bind(ConfigFile cfg)
    {
        Setting = cfg.Bind("Game", "Current", "FFI",
            new ConfigDescription("The game the mod is playing. FFI = FFI's presentation (music, battle backgrounds, spell effects, job progression). " +
                                  "FFV = FFV's own presentation everywhere.",
                new AcceptableValueList<string>("FFI", "FFV")));
        _session = Saved;
        Plugin.L.LogInfo($"[GAME] current game: {Current}");
    }
}
