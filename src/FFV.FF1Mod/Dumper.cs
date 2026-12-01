using System;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

public class Runner : MonoBehaviour
{
    public Runner(IntPtr ptr) : base(ptr) { }

    private static readonly float[] Marks = { 16f, 22f, 30f, 40f, 55f, 75f };
    private int _next;

    public void Update()
    {
        if (_next < Marks.Length && Time.realtimeSinceStartup >= Marks[_next])
        {
            Dumper.DumpAll($"t{(int)Marks[_next]}");
            _next++;
        }
    }
}

internal static class Dumper
{
    private static readonly string Dir = Path.Combine(Paths.BepInExRootPath, "dumps");

    public static void DumpAll(string tag)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            DumpScene(SceneManager.GetSceneAt(i), tag);
    }

    public static void DumpScene(Scene s, string tag)
    {
        try
        {
            if (!s.isLoaded) return;
            Directory.CreateDirectory(Dir);
            var sb = new StringBuilder();
            foreach (var root in s.GetRootGameObjects())
                Walk(root.transform, 0, sb);
            File.WriteAllText(Path.Combine(Dir, $"{tag}_{s.name}.txt"), sb.ToString());
            Plugin.L.LogInfo($"[DUMP] {tag}_{s.name}.txt");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[DUMP] failed for {s.name}: {e.Message}");
        }
    }

    private static void Walk(Transform t, int depth, StringBuilder sb)
    {
        var go = t.gameObject;
        sb.Append(' ', depth * 2).Append(go.name);
        if (!go.activeSelf) sb.Append(" [inactive]");
        foreach (var c in go.GetComponents<Component>())
            sb.Append(" | ").Append(c == null ? "null" : c.ToString());
        sb.AppendLine();
        for (int i = 0; i < t.childCount; i++)
            Walk(t.GetChild(i), depth + 1, sb);
    }
}
