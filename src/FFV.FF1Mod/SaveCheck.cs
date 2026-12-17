using System;
using System.Linq;
using System.Text;
using HarmonyLib;
using Last.Management;
using UnityEngine;
using FileOps = Il2CppSystems.Files.FileOperationUtility;

namespace FFV.FF1Mod;

/// <summary>
/// Test only (AutoTest SaveCheck; tools/autotest.sh SAVECHECK=true): save and load through the game's own code
/// without touching the save folder or Steam Cloud. Every disk write (FileOperationUtility.FileWrite) and cloud
/// write (SteamSDKManager.CloudFileWriteAsync) of the run answers "done" and writes nothing; the save's bytes
/// (plain JSON: FileWrite encrypts) are kept.
///   In game: some seconds after the start map loads, SaveSlotManager.Save runs; the state (map, gil, party,
///   FFI items, key items, vehicles, FFI flags) is logged, changed, the kept save loaded back (GotoLoadSaveData)
///   and the state compared. SAVEKEEP=file also writes the kept save and its state outside the save folder.
///   Fresh boot (SAVELOAD=that file): at the title, Load Game, the Quick Save, Yes, by the menus; when the game
///   reads the Quick Save from disk to load it, the decrypted text becomes the kept save (DecryptPost); the state
///   after loading is compared with the saved one.
/// </summary>
internal static class SaveCheck
{
    internal static bool On => AutoTest.On && (AutoTest.SaveCheckEntry?.Value ?? false);
    private static string? _captured;
    private static int _writes;

    internal static void Patch(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(FileOps), nameof(FileOps.FileWrite)),
            prefix: new HarmonyMethod(typeof(SaveCheck), nameof(FileWritePre)));
        h.Patch(AccessTools.Method(typeof(SteamSDKManager), nameof(SteamSDKManager.CloudFileWriteAsync)),
            prefix: new HarmonyMethod(typeof(SaveCheck), nameof(CloudWritePre)));
        if ((AutoTest.SaveLoad?.Value ?? "").Length > 0)
            h.Patch(AccessTools.Method(typeof(FileOps), nameof(FileOps.FileRead), new[] { typeof(string), typeof(string), typeof(string), typeof(int) }),
                postfix: new HarmonyMethod(typeof(SaveCheck), nameof(DecryptPost)));
        Plugin.L.LogInfo("[SAVECHECK] on: disk and cloud writes are blocked for this run");
    }

    private static bool FileWritePre(string __0, string __1, string __2, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> __3,
                                     ref FileOps.ResultCode __result)
    {
        _writes++;
        byte[] data = __3 != null ? __3.ToArray() : Array.Empty<byte>();
        string text = Encoding.UTF8.GetString(data);
        Plugin.L.LogInfo($"[SAVECHECK] write {_writes} blocked: '{__0}' '{__1}' '{__2}', {data.Length} bytes, starts '{Head(text)}'");
        if (text.Contains("userData") || text.Contains("UserData")) _captured = text;
        __result = FileOps.ResultCode.Success;
        return false;
    }

    private static string? _auto;
    // slot ids: 21 = Autosave, 22 = Quick Save (SuspendedSlot), 1..20 = files

    // the load re-reads the slot from disk by id: once Load Game is chosen, the Quick Save's decrypted text
    // becomes the kept save (the file is only read)
    private static void DecryptPost(ref string __result)
    {
        // SAVELOAD=auto: the player's autosave (slot 21, read at boot) stands in for whichever save the title loads
        if (AutoTest.SaveLoad.Value == "auto" && __result != null)
        {
            if (__result.StartsWith("{\"id\":21,")) { _auto = __result; return; }
            if (_titleKeysAt < 0 || _auto == null || !__result.StartsWith("{\"id\":") || !__result.Contains("userData")) return;
            var a = System.Text.Json.Nodes.JsonNode.Parse(_auto)!;
            a["id"] = System.Text.Json.Nodes.JsonNode.Parse(__result)!["id"]!.GetValue<int>();
            __result = a.ToJsonString();
            Plugin.L.LogInfo($"[SAVECHECK] the autosave stands in for slot {a["id"]} ({__result.Length} chars)");
            if (!_fromFile) { _fromFile = true; _phase = 2; _at = -1f; }   // no save-and-reload round of its own
            return;
        }
        if (_titleKeysAt < 0 || __result == null || !__result.StartsWith("{\"id\":") || !__result.Contains("userData")) return;
        // a file stands in for whichever slot the title loads (it opens on the newest, not always the Quick Save)
        if (AutoTest.SaveLoad.Value == "slot") return;   // SAVELOAD=slot: the player's own save, loaded as it is
        var j = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(AutoTest.SaveLoad.Value))!;
        j["id"] = System.Text.Json.Nodes.JsonNode.Parse(__result)!["id"]!.GetValue<int>();
        __result = j.ToJsonString();
        string state = AutoTest.SaveLoad.Value + ".state";
        _before = System.IO.File.Exists(state) ? System.IO.File.ReadAllText(state) : "";
        if (!_fromFile) { _fromFile = true; _phase = 2; _at = -1f; }
        Plugin.L.LogInfo($"[SAVECHECK] fresh boot: slot {j["id"]} read from disk is now the kept save ({__result.Length} chars)");
    }

    private static string Describe(string what, SaveSlotData? d)
    {
        if (d == null) return $"{what}: none";
        int party = -1; try { party = d.PartyList?.Count ?? -1; } catch { }
        return $"{what}: id {d.Id}, load {d.IsLoad}, success {d.IsSuccess}, userData {d.UserData?.Length ?? 0}, map '{Head(d.MapData ?? "")}', " +
               $"area '{d.CurrentArea}', place '{d.CurrentLocation}', party {party}, time {d.TimeStamp}";
    }

    private static bool CloudWritePre(string __0)
    {
        Plugin.L.LogInfo($"[SAVECHECK] cloud write blocked: '{__0}'");
        return false;
    }

    private static string Head(string s) => new string(s.Take(80).Select(c => char.IsControl(c) ? '.' : c).ToArray());

    // AutoTest's tick: once the start map is in, save after a few seconds, then check what was kept
    private static float _at = -1f;
    private static int _phase;
    internal static void Tick()
    {
        if (!On) return;
        int map;
        try { map = UserDataManager.Instance().CurrentMapId; } catch { return; }
        if (map < 1001) return;
        if (_at < 0) { _at = Time.unscaledTime; return; }
        float t = Time.unscaledTime - _at;
        if (_phase == 0 && t > 8f)
        {
            _phase = 1;
            _beforeState = State();
            Plugin.L.LogInfo($"[SAVECHECK] before: {_beforeState}");
            try
            {
                var r = SaveSlotManager.Instance().Save(Slot, null, false);
                Plugin.L.LogInfo($"[SAVECHECK] Save({Slot}) -> {r}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[SAVECHECK] save: " + e.Message); }
        }
        if (_phase == 1 && t > 12f)
        {
            _phase = 2;
            if (_captured == null) { Plugin.L.LogWarning($"[SAVECHECK] nothing kept ({_writes} writes)"); return; }
            Plugin.L.LogInfo($"[SAVECHECK] kept save: {_captured.Length} chars");
            string keep = AutoTest.SaveKeep?.Value ?? "";
            if (keep.Length > 0)
            {
                System.IO.File.WriteAllText(keep, _captured);
                System.IO.File.WriteAllText(keep + ".state", _beforeState);
                Plugin.L.LogInfo($"[SAVECHECK] kept save written to {keep} (outside the game's save folder)");
            }
            // change the live state, then load the kept save back through the game's own loader
            try
            {
                var u = UserDataManager.Instance();
                u.OwendGil = 7;
                u.importantOwendItems.Clear();
                Plugin.L.LogInfo($"[SAVECHECK] changed: {State()}");
                var slot = SaveSlotManager.Instance().GetTargetSaveSlotData(Slot);
                if (slot == null || string.IsNullOrEmpty(slot.UserData))
                {
                    slot = FromJson(_captured);
                    Plugin.L.LogInfo($"[SAVECHECK] slot {Slot} not in the list: built from the kept save (userData {slot.UserData?.Length ?? 0} chars)");
                }
                _before = _beforeState;
                SaveSlotManager.Instance().GotoLoadSaveData(slot);
                Plugin.L.LogInfo("[SAVECHECK] loading the kept save");
            }
            catch (Exception e) { Plugin.L.LogWarning("[SAVECHECK] load: " + e); }
        }
        if (_phase == 2 && t > (_fromFile ? 15f : 30f))
        {
            _phase = 3;
            string after = State();
            Plugin.L.LogInfo($"[SAVECHECK] after load: {after}");
            Plugin.L.LogInfo(after == _before ? "[SAVECHECK] PASS: the loaded state is the saved one" : $"[SAVECHECK] FAIL: differs from before: {_before}");
        }
    }
    private static string _before = "", _beforeState = "";

    // a SaveSlotData from the save's JSON (its fields are JSON strings themselves; JsonUtility cannot fill an
    // interop object here)
    private static SaveSlotData FromJson(string json)
    {
        var j = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        string S(string k) => (string?)j[k] ?? "";
        return new SaveSlotData
        {
            Id = (int?)j["id"] ?? Slot,
            PictureData = S("pictureData"),
            UserData = S("userData"),
            ConfigData = S("configData"),
            DataStorage = S("dataStorage"),
            MapData = S("mapData"),
            TimeStamp = S("timeStamp"),
            PlayTime = (double?)j["playTime"] ?? 0,
        };
    }

    private const int Slot = 19;

    // a fresh boot (AutoTest SaveLoad = a file SaveKeep wrote in an earlier run, or "slot": the newest save on disk
    // as it is, read only): at the title, instead of New Game,
    // the title's own Load; the slots as the game read them are logged (a slot it cannot list shows "corrupted")
    internal static bool LoadAtTitle => On && (AutoTest.SaveLoad?.Value ?? "").Length > 0;
    private static bool _fromFile;
    internal static void LoadFromFile()
    {
        var sm = SaveSlotManager.Instance();
        Plugin.L.LogInfo($"[SAVECHECK] {Describe("autosave", sm.AutoSlot)}");
        Plugin.L.LogInfo($"[SAVECHECK] {Describe("quick save", sm.SuspendedSlot)}");
        Plugin.L.LogInfo("[SAVECHECK] fresh boot: Load Game, then Action on the Quick Save and the confirmation");
        _titleKeysAt = _titleSince = Time.unscaledTime;
    }

    // after LoadFromFile, every 1.5 s until the title is gone: Load Game, Action on the Quick Save, Left + Action (Yes)
    private static float _titleKeysAt = -1f, _titleSince;
    private static int _titleKeys;
    private static bool _leftDone;
    internal static void TitleKeys(Last.UI.KeyInput.TitleWindowController title)
    {
        if (_titleKeysAt < 0 || _titleKeys >= 10 || Time.unscaledTime < _titleKeysAt) return;
        // the title reads the slots in the background: opened before that, the load window lists only empty files
        if (_titleKeys == 0 && Time.unscaledTime - _titleSince < 30f)
        {
            int auto = 0; try { auto = SaveSlotManager.Instance().AutoSlot?.Id ?? 0; } catch { }
            if (auto == 0) { _titleKeysAt = Time.unscaledTime + 0.5f; return; }
        }
        _titleKeysAt = Time.unscaledTime + 1.5f;
        string st; try { st = title.stateMachine?.Current.ToString() ?? "?"; } catch { st = "?"; }
        string lw; try { lw = title.loadGameController?.stateMachine?.Current.ToString() ?? "-"; } catch { lw = "?"; }
        Plugin.L.LogInfo($"[SAVECHECK] title state {st}, load window {lw}");
        // keys do not reach the title's own command list (AutoTest's New Game invokes it too); inside the load
        // window they do
        if (_titleKeys++ == 0 || st == "Select")
        {
            // OnKeyAction(LoadGame) opened the window in some runs only: switch the title state, as AutoTest's New Game does
            title.stateMachine.Change(Last.UI.KeyInput.TitleWindowController.State.LoadGame);
            Plugin.L.LogInfo("[SAVECHECK] title: Load Game (title state -> LoadGame)");
            return;
        }
        // the window opens on the Quick Save (the newest readable slot); its "Load?" popup opens on No: Left, then Action
        bool popup = lw == "Popup";
        if (popup && !_leftDone)
        {
            _leftDone = true;
            GameInput.Hold(Il2CppSystem.Input.Key.Left, "yes", 0.01f);   // arrows repeat every frame: one frame
            Plugin.L.LogInfo("[SAVECHECK] title: Left (Yes)");
            _titleKeysAt = Time.unscaledTime + 0.6f;
            return;
        }
        GameInput.Hold(Il2CppSystem.Input.Key.Action, "load", 0.12f);   // Action fires once per hold
        Plugin.L.LogInfo($"[SAVECHECK] title: Action");
        if (!popup) _leftDone = false;
    }

    internal static string State()
    {
        var u = UserDataManager.Instance();
        var cl = new System.Collections.Generic.List<string>();
        foreach (var c in u.OwnedCharacterList) cl.Add($"{c.Id}:s{c.characterStatusId}j{c.JobId}'{c.Name}'");
        var il = new System.Collections.Generic.List<string>();
        foreach (var kv in u.normalOwnedItems) if (kv.Value != null && kv.Value.ContentId >= 6000) il.Add($"{kv.Value.ContentId}x{kv.Value.Count}");
        var kl = new System.Collections.Generic.List<string>();
        foreach (var kv in u.importantOwendItems) if (kv.Value != null) kl.Add($"{kv.Value.ContentId}");
        var vl = new System.Collections.Generic.List<string>();
        foreach (var v in u.OwnedTransportationList) if (v != null && v.Enable) vl.Add($"{v.Id}@{v.MapId}({v.Position.x:F0},{v.Position.y:F0})");
        string vehicles = string.Join(" ", vl);
        string chars = string.Join(" ", cl), items = string.Join(" ", il.OrderBy(x => x)), keys = string.Join(" ", kl.OrderBy(x => x));
        return $"map {u.CurrentMapId}, gil {u.OwendGil}, owned {u.OwnedCharacterList.Count} [{chars}], FFI items [{items}], key items [{keys}], vehicles [{vehicles}], flags {FfiFlags.OnList()}";
    }

}
