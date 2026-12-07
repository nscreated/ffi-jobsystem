using System;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using KI = Serial.FF1.UI.KeyInput;
using TC = Serial.FF1.UI.Touch;

namespace FFV.FF1Mod;

// Recon for the real FINAL FANTASY PR new-game flow. Log-only, poll-only, no hooks.
// [NG]    : the party-creation window controller (state, index, party list, sub-windows, timeScale),
//           logged whenever any of it changes.
// [TITLE] : the title UI behind it (logo, background, menu), logged whenever it changes.
public class NewGameRecon : MonoBehaviour
{
    public NewGameRecon(IntPtr ptr) : base(ptr) { }

    private KI.NewGameWindowController _ctl;
    private bool _hadCtl;
    private string _key = "";
    private float _nextScan, _nextTitle;
    private int _scans, _touchLogs;
    private GameObject _titleImage;
    private string _titleKey = "";
    private bool _errLogged;

    public void Update()
    {
        try
        {
            if (_ctl == null)
            {
                if (_hadCtl)
                {
                    _hadCtl = false;
                    Plugin.L.LogInfo($"[NG {Time.realtimeSinceStartup:F2}] f{Time.frameCount} controller gone (destroyed or scene unloaded)");
                }
                Find();
            }
            else Poll();
            PollTitle();
        }
        catch (Exception e)
        {
            if (!_errLogged) { _errLogged = true; Plugin.L.LogError("[NG] update failed: " + e); }
        }
    }

    private void Find()
    {
        if (Time.unscaledTime < _nextScan) return;
        _nextScan = Time.unscaledTime + 1f;
        var sc = SceneManager.GetSceneByName("TitleScreen");
        if (!sc.IsValid() || !sc.isLoaded) return;
        _scans++;

        var all = Resources.FindObjectsOfTypeAll<KI.NewGameWindowController>();
        for (int i = 0; i < all.Length; i++)
        {
            var c = all[i];
            if (c == null || !c.gameObject.scene.IsValid()) continue;
            _ctl = c;
            _hadCtl = true;
            _key = "";
            Plugin.L.LogInfo($"[NG {Time.realtimeSinceStartup:F2}] f{Time.frameCount} controller cached: KeyInput {c.gameObject.name} id={c.GetInstanceID()} activeInHierarchy={c.gameObject.activeInHierarchy} scene={c.gameObject.scene.name}");
            return;
        }

        if (_scans % 5 == 0 && _touchLogs < 6)
        {
            _touchLogs++;
            int touch = Resources.FindObjectsOfTypeAll<TC.NewGameWindowController>().Length;
            Plugin.L.LogInfo($"[NG {Time.realtimeSinceStartup:F2}] no KeyInput controller yet (Touch variants found: {touch})");
        }
    }

    private void Poll()
    {
        string st = "?";
        try { if (_ctl.stateMachine != null) st = _ctl.stateMachine.Current.ToString(); }
        catch (Exception e) { st = "err:" + e.Message; }

        string key = $"state={st} idx={_ctl.selectedIndex} popup={_ctl.isCommonPopup}"
            + $" sel={Act(_ctl.selectWindow)} name={Act(_ctl.nameContentWindowParent)} kb={Act(_ctl.keyBoard)} help={Act(_ctl.keyHelpParent)}"
            + $" party={ListStr()} ts={Time.timeScale}";
        if (key == _key) return;
        _key = key;
        Plugin.L.LogInfo($"[NG {Time.realtimeSinceStartup:F2}] f{Time.frameCount} {key}");
    }

    private string ListStr()
    {
        try
        {
            var l = _ctl._SelectedDataList_k__BackingField;
            if (l == null) return "null";
            var sb = new StringBuilder("[");
            for (int i = 0; i < l.Count; i++)
            {
                var d = l[i];
                sb.Append(d == null ? "null" : $"{d.CharacterStatusId}:{d.CharacterName}");
                if (i < l.Count - 1) sb.Append(',');
            }
            return sb.Append(']').ToString();
        }
        catch (Exception e) { return "err:" + e.Message; }
    }

    private void PollTitle()
    {
        if (Time.unscaledTime < _nextTitle) return;
        _nextTitle = Time.unscaledTime + 0.5f;

        if (_titleImage == null)
        {
            var sc = SceneManager.GetSceneByName("TitleScreen");
            if (!sc.IsValid() || !sc.isLoaded) return;
            _titleImage = GameObject.Find("title_image");
            if (_titleImage == null) return;
        }

        Transform root = _titleImage.transform;
        for (var x = _titleImage.transform.parent; x != null; x = x.parent)
            if (x.name == "title(Clone)") { root = x; break; }

        var bg = root.Find("backrgound_image");
        var content = root.Find("content_root");
        var menu = root.Find("content_root/menu");
        string key = $"root={(root.gameObject.activeInHierarchy ? 1 : 0)} logo={(_titleImage.activeInHierarchy ? 1 : 0)}"
            + $" bg={(bg != null && bg.gameObject.activeInHierarchy ? 1 : 0)}"
            + $" content={(content != null && content.gameObject.activeInHierarchy ? 1 : 0)}"
            + $" menu={(menu != null && menu.gameObject.activeInHierarchy ? 1 : 0)}";
        if (key == _titleKey) return;
        _titleKey = key;
        Plugin.L.LogInfo($"[TITLE {Time.realtimeSinceStartup:F2}] f{Time.frameCount} {key}");
    }

    private static string Act(GameObject g) => g == null ? "-" : (g.activeSelf ? "1" : "0");
}
