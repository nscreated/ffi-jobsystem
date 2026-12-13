using System.Linq;
using System.Reflection;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;

namespace FFV.FF1Mod;

// Test only: logs what an engine method calls (XrefScan) and who calls it (UsedBy), from Il2CppInterop's
// cross-reference scan of GameAssembly. Used to follow FFV's vehicle boarding path.
internal static class XrefRecon
{
    private static readonly (System.Type t, string m)[] Targets =
    {
        (typeof(Last.Map.FieldController), "CanLand"),
        (typeof(Last.Map.FieldController), "UpdateStateSwitchLandable"),
        (typeof(Last.Map.FieldController), "TransportationLanding"),
        (typeof(Last.Map.FieldController), "BoardingTransportationAction"),
        (typeof(Last.Map.FieldController), "SetupTransportationMapObject"),
        (typeof(Last.Map.FieldController), "TransportationDownloadData"),
        (typeof(Last.Map.InteractiveTargetObserver), "TrasnsportationEntityInsert"),
        (typeof(Last.Map.InteractiveTargetObserver), "SwitchTransportationTargetList"),
        (typeof(Last.Map.InteractiveTargetObserver), "AddEventGroup"),
        (typeof(Last.Map.InteractiveTargetObserver), "Setup"),
        (typeof(Last.Map.InteractiveTargetObserver), "SearchInteractiveArea"),
        (typeof(Last.Map.InteractiveTargetObserver), "IsExistLockInteractiveTarget"),
        (typeof(Last.Map.InteractiveTargetObserver), "CanPlayerInteractToEntityPosition"),
    };

    private static string Name(MethodBase? m) => m == null ? "?" : $"{m.DeclaringType?.Name}.{m.Name}";

    internal static void Run()
    {
        foreach (var (t, name) in Targets)
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(x => x.Name == name))
            {
                try
                {
                    var calls = XrefScanner.XrefScan(m).Where(x => x.Type == XrefType.Method).Select(x => Name(x.TryResolve())).Distinct();
                    var users = XrefScanner.UsedBy(m).Where(x => x.Type == XrefType.Method).Select(x => Name(x.TryResolve())).Distinct();
                    Plugin.L.LogInfo($"[XREF] {t.Name}.{name}: calls {string.Join(", ", calls)}");
                    Plugin.L.LogInfo($"[XREF] {t.Name}.{name}: used by {string.Join(", ", users)}");
                }
                catch (System.Exception e) { Plugin.L.LogInfo($"[XREF] {t.Name}.{name}: {e.GetType().Name} {e.Message}"); }
            }
    }
}
