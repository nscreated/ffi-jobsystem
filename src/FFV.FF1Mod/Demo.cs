using System;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.FF5.Demo;
using UnityEngine;

namespace FFV.FF1Mod;

public class DemoWatch : MonoBehaviour
{
    public DemoWatch(IntPtr ptr) : base(ptr) { }

    internal static ConfigEntry<bool> Watch;
    internal static ConfigEntry<string> JumpTo;
    internal static ConfigEntry<string> JumpWhen;

    private Advertisement _ad;
    private float _nextFind;
    private string _last = "";
    private bool _jumped;
    private bool _errLogged;

    internal static void Start(ConfigFile cfg)
    {
        Watch = cfg.Bind("Debug", "WatchDemo", true,
            "Log every state change of the Advertisement demo.");
        JumpTo = cfg.Bind("Opening", "DemoJumpTo", "None",
            "None, or an Advertisement state to jump to: kSoaring, kEndFade, kTitleFadeIn, kExit.");
        JumpWhen = cfg.Bind("Opening", "DemoJumpWhen", "kLogoAppear",
            "Jump as soon as the demo first enters this state.");
        try { IL2CPPChainloader.AddUnityComponent<DemoWatch>(); }
        catch (Exception e) { Plugin.L.LogError("[DEMO] could not start watcher: " + e); }
    }

    public void Update()
    {
        try
        {
            if (_ad == null)
            {
                if (Time.realtimeSinceStartup < _nextFind) return;
                _nextFind = Time.realtimeSinceStartup + 0.25f;
                _ad = UnityEngine.Object.FindObjectOfType<Advertisement>();
                if (_ad == null) return;
                _last = "";
                _jumped = false;
                Plugin.L.LogInfo($"[DEMO {Time.realtimeSinceStartup:F2}] Advertisement instance found");
            }

            string cur = _ad.current.ToString();
            if (cur != _last)
            {
                if (Watch.Value)
                    Plugin.L.LogInfo($"[DEMO {Time.realtimeSinceStartup:F2}] state -> {cur}");
                _last = cur;
            }

            string target = JumpTo.Value;
            if (!_jumped && target != "None" && cur == JumpWhen.Value &&
                Enum.TryParse<Advertisement.State>(target, out var st))
            {
                _jumped = true;
                _ad.current = st;
                Plugin.L.LogInfo($"[DEMO {Time.realtimeSinceStartup:F2}] JUMP {cur} -> {st}");
            }
        }
        catch (Exception e)
        {
            if (!_errLogged) { _errLogged = true; Plugin.L.LogError("[DEMO] update failed: " + e); }
        }
    }
}
