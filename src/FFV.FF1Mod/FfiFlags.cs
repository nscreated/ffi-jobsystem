namespace FFV.FF1Mod;

/// <summary>
/// FFI's flag block (MASTER-PLAN section 5, docs/STORY-EVENTS.md section 2). FFV's DataStorage keeps one 1024-bit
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
///   TreasureFlag2 244-255                          -> TreasureFlag1 960 + (n - 244)
///   TreasureFlag3 n (0-19)                         -> TreasureFlag1 980 + n
///   TreasureFlag1 0                                -> TreasureFlag1 1000
/// (FFV's engine sets treasure bit 900 itself after a map loads, so the marks stay above it.)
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
        "TreasureFlag1" when n == 0 => ("TreasureFlag1", 1000),
        "TreasureFlag1" when n > 0 && n < 513 => ("TreasureFlag1", TreasureBase + n),
        "TreasureFlag2" when n >= 244 && n < 256 => ("TreasureFlag1", 960 + n - 244),
        "TreasureFlag2" when n >= 500 && n < 513 => ("TreasureFlag1", TreasureBase + n),
        "TreasureFlag3" when n >= 0 && n < 20 => ("TreasureFlag1", 980 + n),
        _ => null,
    };

    // test log (AutoTest): FFI's flags that are on, in FFI's terms, when they change (once a second)
    private static string _last = "";
    private static float _next;
    // the FFI flags that are on, as tests write them (S1:n, S4:n, Mn, T:n); null while the storage is not there
    internal static string? OnList()
    {
        var ds = Last.Interpreter.DataStorage.instance;
        if (ds == null) return null;
        var sb = new System.Text.StringBuilder();
        try
        {
            for (int i = 64; i < 256; i++)
                if (ds.Get(Last.Interpreter.DataStorage.Category.kScenarioFlag3, i) != 0)
                    sb.Append(i < 128 ? $" S1:{i - ScenarioBase}" : i >= Milestones && i < Milestones + 5 ? $" M{i - Milestones}" : $" S4:{i}");
            for (int i = 960; i < 1001; i++)
                if (ds.Get(Last.Interpreter.DataStorage.Category.kTreasureFlag1, i) != 0) sb.Append($" T:{i}");
        }
        catch { return null; }
        return sb.ToString();
    }

    internal static void TestLog()
    {
        if (UnityEngine.Time.unscaledTime < _next) return;
        _next = UnityEngine.Time.unscaledTime + 1f;
        string? s = OnList();
        if (s == null) return;
        if (s == _last) return;
        _last = s;
        Plugin.L.LogInfo($"[FLAGS] test: FFI flags on:{(s.Length > 0 ? s : " none")}");
    }

    // test (AutoTest Flags): "S1:7,S4:143,T2:244" = FFI's ScenarioFlag1 7, ScenarioFlag4 143, TreasureFlag2 244 on
    internal static void TestSet(string list)
    {
        var ds = Last.Interpreter.DataStorage.instance;
        if (ds == null || list.Length == 0) return;
        foreach (var item in list.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
        {
            var p = item.Split(':');
            if (p.Length != 2 || !int.TryParse(p[1], out int n)) continue;
            string cat = p[0] switch { "S1" => "ScenarioFlag1", "S4" => "ScenarioFlag4", "T1" => "TreasureFlag1", "T2" => "TreasureFlag2", "T3" => "TreasureFlag3", _ => "" };
            var to = Map(cat, n);
            if (to == null) { Plugin.L.LogWarning($"[FLAGS] test: {item} is not an FFI flag"); continue; }
            var c = System.Enum.Parse<Last.Interpreter.DataStorage.Category>("k" + to.Value.Category);
            ds.Set(c, to.Value.Index, 1);
            Plugin.L.LogInfo($"[FLAGS] test: set {item} ({to.Value.Category} {to.Value.Index})");
        }
    }
}
