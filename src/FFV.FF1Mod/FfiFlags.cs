namespace FFV.FF1Mod;

/// <summary>
/// FFI's flag block (MASTER-PLAN section 5, docs/PLAN-PHASE6.md stage 1). FFV's DataStorage keeps one 1024-bit
/// space per family, viewed through four categories: ScenarioFlag1 n is bit n, ScenarioFlag2 n is bit 256 + n,
/// and so on (probe 2026-12-12: indices up to 1024 / 768 / 512 / 256 are valid). FFV's own scripts use scenario
/// bits 0-448 (ScenarioFlag1 0-419, ScenarioFlag2 0-192), ScenarioFlag3 0-15 and ScenarioFlag4 126-233, so FFI's
/// flags live in ScenarioFlag3 64-255, which FFV never touches:
///   FFI ScenarioFlag1 n (0-49)     -> ScenarioFlag3 64 + n
///   FFI ScenarioFlag4 n (133-159)  -> ScenarioFlag3 n
///   our milestones (JobSystem)     -> ScenarioFlag3 224-228
/// FFI's scripts also set treasure flags. Most are chest flags, matching the flag of a scripted chest (FfiMaps
/// moves FFI's chest flag n to kTreasureFlag1 300 + n); the rest mark key items received:
///   TreasureFlag1 n >= 1, TreasureFlag2 n >= 500  -> TreasureFlag1 300 + n (the chest's own flag)
///   TreasureFlag2 244-255                          -> TreasureFlag1 900 + (n - 244)
///   TreasureFlag3 n                                -> TreasureFlag1 920 + n
///   TreasureFlag1 0                                -> TreasureFlag1 950
/// </summary>
internal static class FfiFlags
{
    internal const int ScenarioBase = 64;      // FFI ScenarioFlag1 n -> ScenarioFlag3 64 + n
    internal const int Milestones = 224;       // ScenarioFlag3 224..228
    internal const int TreasureBase = 300;     // chest flags (FfiMaps.TreasureFlagBase)

    // FFI's (category, index) in a script -> ours; null = not FFI's (left alone, logged by the caller)
    internal static (string Category, int Index)? Map(string category, int n) => category switch
    {
        "ScenarioFlag1" when n >= 0 && n < 64 => ("ScenarioFlag3", ScenarioBase + n),
        "ScenarioFlag4" when n >= 128 && n < 192 => ("ScenarioFlag3", n),
        "TreasureFlag1" when n == 0 => ("TreasureFlag1", 950),
        "TreasureFlag1" when n > 0 && n < 513 => ("TreasureFlag1", TreasureBase + n),
        "TreasureFlag2" when n >= 244 && n < 256 => ("TreasureFlag1", 900 + n - 244),
        "TreasureFlag2" when n >= 500 && n < 513 => ("TreasureFlag1", TreasureBase + n),
        "TreasureFlag3" when n >= 0 && n < 30 => ("TreasureFlag1", 920 + n),
        _ => null,
    };
}
