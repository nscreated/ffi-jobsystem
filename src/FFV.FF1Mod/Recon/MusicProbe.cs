using HarmonyLib;
using Last.Map;

namespace FFV.FF1Mod.Recon;

/// <summary>Test only (file tmp/music_probe): logs each map's music choice: MapModel.GetBgmId, the row's bgm and the
/// scenario replacement list FFV keeps per map (MiscAssetDesc.MapReplaceBgmId), for issue #8.</summary>
internal static class MusicProbe
{
    internal static void Patch()
    {
        if (!AutoTest.On || !System.IO.File.Exists("/home/jeff/.claude/jobs/92afb078/tmp/music_probe")) return;
        var h = new Harmony(Plugin.Guid + ".musicprobe");
        h.Patch(AccessTools.Method(typeof(MapModel), nameof(MapModel.GetBgmId)),
            postfix: new HarmonyMethod(typeof(MusicProbe), nameof(After)));
        h.Patch(AccessTools.Method(typeof(FieldController), nameof(FieldController.PlayBgm), new[] { typeof(int), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(MusicProbe), nameof(Play)));
        var rm = typeof(Last.Management.ResourceManager);
        foreach (var m in rm.GetMethods())
            if (m.Name.StartsWith("Destroy") && m.DeclaringType == rm)
                h.Patch(m, prefix: new HarmonyMethod(typeof(MusicProbe), nameof(Destroy)));
        Plugin.L.LogInfo("[MUSICPROBE] on");
    }
    private static void After(MapModel __instance, int __result)
    {
        var sb = new System.Text.StringBuilder();
        var l = __instance.replaceMiscBgmIdList;
        if (l != null) foreach (var e in l) sb.Append($" {e.senario_number_or_later}->{e.replace_bgm_id}");
        Plugin.L.LogInfo($"[MUSICPROBE] map {__instance.mapId} GetBgmId {__result}; replace list:{sb}");
    }
    private static void Destroy(System.Reflection.MethodBase __originalMethod, object[] __args)
    {
        string a = string.Join(", ", System.Linq.Enumerable.Select(__args, x => x?.ToString() ?? "null"));
        if (a.Contains("bgm", System.StringComparison.OrdinalIgnoreCase) || a.Contains("BGM"))
            Plugin.L.LogInfo($"[MUSICPROBE] ResourceManager.{__originalMethod.Name}({a})");
    }
    private static void Play(int bgmId, bool isFirst) =>
        Plugin.L.LogInfo($"[MUSICPROBE] FieldController.PlayBgm({bgmId}, first {isFirst}); {FfiMusic.Playing()}");
}
