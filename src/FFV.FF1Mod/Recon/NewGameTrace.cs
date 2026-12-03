using System;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// Log-only Harmony prefixes on the new-game creation path. Mode: Off | Log.
// Hooks are installed late (first scene load after 8s) and chosen by number from
// BepInEx/newgame_hooks.txt (comma separated, e.g. "4" or "1,2").
//   1 DataInitializeManager.Create
//   2 DataInitializeManager.CreateUserData
//   3 DataInitializeManager.CreatePlayerCharacters
//   4 DataInitializeManager.CreateSpecifyPlayerCharacters
//   5 NewGameWindowController.CreateUserData
//   6 NewGameWindowController.CreateCorps
internal static class NewGameTrace
{
    private static Harmony _h;
    private static bool _done;

    private static readonly (Type t, string name)[] Table =
    {
        (typeof(Last.Management.DataInitializeManager), "Create"),
        (typeof(Last.Management.DataInitializeManager), "CreateUserData"),
        (typeof(Last.Management.DataInitializeManager), "CreatePlayerCharacters"),
        (typeof(Last.Management.DataInitializeManager), "CreateSpecifyPlayerCharacters"),
        (typeof(Serial.FF5.UI.KeyInput.NewGameWindowController), "CreateUserData"),
        (typeof(Serial.FF5.UI.KeyInput.NewGameWindowController), "CreateCorps"),
    };

    internal static void Apply(Harmony h, string mode)
    {
        if (mode != "Log") return;
        _h = h;
        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnScene;
        Plugin.L.LogInfo("[NEWGAME] armed; hooks install at first scene load after 8s");
    }

    private static void OnScene(Scene s, LoadSceneMode m)
    {
        if (_done || Time.realtimeSinceStartup < 8f) return;
        _done = true;
        try
        {
            var path = Path.Combine(Paths.BepInExRootPath, "newgame_hooks.txt");
            if (!File.Exists(path)) File.WriteAllText(path, "5");
            var spec = File.ReadAllText(path).Trim();
            Plugin.L.LogInfo($"[NEWGAME] installing hooks '{spec}' (scene {s.name})");
            foreach (var part in spec.Split(','))
            {
                if (!int.TryParse(part.Trim(), out int n) || n < 1 || n > Table.Length) continue;
                Hook(Table[n - 1].t, Table[n - 1].name);
            }
        }
        catch (Exception e) { Plugin.L.LogError($"[NEWGAME] install error: {e}"); }
    }

    private static void Hook(Type t, string name)
    {
        try
        {
            var m = AccessTools.Method(t, name);
            if (m == null) { Plugin.L.LogWarning($"[NEWGAME] not found: {t.Name}.{name}"); return; }
            Plugin.L.LogInfo($"[NEWGAME] patching {t.Name}.{name} ...");
            _h.Patch(m, prefix: new HarmonyMethod(typeof(NewGameTrace), nameof(Pre)));
            Plugin.L.LogInfo($"[NEWGAME] hooked {t.Name}.{name}");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[NEWGAME] hook failed {t.Name}.{name}: {e.Message}");
        }
    }

    private static void Pre(MethodBase __originalMethod)
    {
        Plugin.L.LogInfo($"[NEWGAME {Time.realtimeSinceStartup:F2}] {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}");
    }
}
