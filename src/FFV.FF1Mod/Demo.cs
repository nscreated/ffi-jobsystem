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
    internal static ConfigEntry<bool> Hide;
    internal static ConfigEntry<string> IdleFix;

    private Advertisement _ad;
    private float _nextFind;
    private string _last = "";
    private bool _jumped;
    private bool _errLogged;

    internal static void Start(ConfigFile cfg)
    {
        Watch = cfg.Bind("Debug", "WatchDemo", true,
            "Log every state change of the Advertisement demo.");
        JumpTo = cfg.Bind("Opening", "DemoJumpTo", "kEndFade",
            "None, or an Advertisement state to jump to: kSoaring, kEndFade, kTitleFadeIn, kExit.");
        JumpWhen = cfg.Bind("Opening", "DemoJumpWhen", "kStartFade",
            "Jump as soon as the demo first enters this state.");
        Hide = cfg.Bind("Opening", "DemoHide", true,
            "While skipping the demo, keep its camera off so none of its frames show.");
        IdleFix = cfg.Bind("Opening", "DemoIdleFix", "StopTimer",
            new ConfigDescription(
                "How to stop the demo replaying when the title sits idle. None, StopTimer (call StopIdleTimer on entering kIdle), or Duration (set kIdleDuration huge).",
                new AcceptableValueList<string>("None", "StopTimer", "Duration")));
        try { IL2CPPChainloader.AddUnityComponent<DemoWatch>(); }
        catch (Exception e) { Plugin.L.LogError("[DEMO] could not start watcher: " + e); }
    }

    public void Update()
    {
        try
        {
            bool skipping = GameContext.Ffi && JumpTo.Value != "None";   // FFV: its own title demo

            if (_ad == null)
            {
                if (Time.realtimeSinceStartup < _nextFind) return;
                _nextFind = Time.realtimeSinceStartup + 0.25f;
                if (!UnityEngine.SceneManagement.SceneManager.GetSceneByName("Title").isLoaded) return;   // only there: the scan is slow on the field
                _ad = UnityEngine.Object.FindObjectOfType<Advertisement>();
                if (_ad == null) return;
                _last = "";
                _jumped = false;
                Plugin.L.LogInfo($"[DEMO {Time.realtimeSinceStartup:F2}] Advertisement instance found");

                if (skipping && IdleFix.Value == "Duration")
                {
                    try
                    {
                        Advertisement.kIdleDuration = 1000000.0;
                        Plugin.L.LogInfo($"[DEMO] kIdleDuration now {Advertisement.kIdleDuration}");
                    }
                    catch (Exception e) { Plugin.L.LogWarning("[DEMO] could not set kIdleDuration: " + e.Message); }
                }
            }

            if (skipping && Hide.Value) _ad.EnableCamera(false);

            string cur = _ad.current.ToString();
            if (cur != _last)
            {
                if (Watch.Value)
                    Plugin.L.LogInfo($"[DEMO {Time.realtimeSinceStartup:F2}] state -> {cur}");
                _last = cur;

                if (skipping && cur == "kIdle" && IdleFix.Value == "StopTimer")
                {
                    try
                    {
                        _ad.StopIdleTimer();
                        Plugin.L.LogInfo($"[DEMO {Time.realtimeSinceStartup:F2}] StopIdleTimer called");
                    }
                    catch (Exception e) { Plugin.L.LogWarning("[DEMO] StopIdleTimer failed: " + e.Message); }
                }
            }

            string target = JumpTo.Value;
            if (!_jumped && skipping && cur == JumpWhen.Value &&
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
