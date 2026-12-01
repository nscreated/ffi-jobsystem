using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace FFV.FF1Mod;

[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "com.nscreated.ffv.ff1mod";
    public const string Name = "FFV FF1 Mod";
    public const string Version = "0.1.0";

    public override void Load()
    {
        Log.LogInfo($"{Name} {Version} loaded");
    }
}
