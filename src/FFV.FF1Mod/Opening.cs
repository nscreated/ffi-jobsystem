using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using BepInEx.Configuration;
using Last.Interpreter;
using Last.Interpreter.Instructions;
using Last.Management;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// FFI's opening (switch [NewGame] Opening = FFI | Skip, default FFI: user request 2026-12-10, "bring it over in
// full, but also add a skip button"). Needs [Map] World = FFI (it plays on FFI's world map, map 1001).
//
// How it runs: FFI's opening is the event script sc_e_0001 on the world map ("オープニング"): a camera tour
// over the world with text, a sandstorm, a stormy sea, rotting earth, a dark sky, the crystals and the party
// appearing outside Corneria. FFV starts its own opening the same way: on a new game it runs the start map's
// sc_e_0001 (EventActionScript.RunScript("") -> GetScript("sc_e_0001"), seen with [Recon] Scripts = Log). So
// the script is put into map 1001's package (WorldMap asks Script() / Entities()) and FFV's own interpreter
// plays it. Everything the script uses that FFV lacks is added next to FFV's:
//   - FFI's own system calls (FFI code, not in FFV): added to FFV's SystemCallTable under FFI's names:
//       オープニングメッセージ - N  the 8 opening lines (MSG_OP_*, as MSG_FF1_OP_*), drawn by us
//       砂嵐表示 / 砂嵐非表示        sandstorm overlay (FFI's bg_near_sandstorm)
//       荒れた海 / 通常の海          stormy / normal sea
//       暗雲スカイボックス / 通常スカイボックス  dark / normal sky (bird view)
//   - music: PlayBGM 18 -> 1018 (FFI's opening theme), 70 -> 1070 (world); FfiMusic
//   - sound: PlaySE n -> 1000 + n, se_asset rows naming FFI's sounds in FFV's own ff1_se bundle
//   - the crystal effect: entity 144 (screen effect, FFI mapobject 184 = ef_ff1_e_015) -> mapobject 1184, FFI's
//     effect bundle from ff1-cache/opening (FfiEffect)
//   - entity set ev_e_0005 (set at the end); without FFI's towns its "bridge not built" block goes (bridge shown built)
// Skip: a key bar entry "Skip" while the opening plays; the skip key (Done: Tab / Triangle / Y, as on FFI's
// new-game screen)
// jumps the script to its own ending (the part that places the party, plays the world theme and fades in).
// AutoSave in the script is left out while the self-test runs (tests never save).
internal static class Opening
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => GameContext.Ffi && WorldMap.On && (Mode == null || Mode.Value == "FFI");
    private const string ScriptName = "sc_e_0001", EntitySet = "ev_e_0005";
    internal const int CrystalEntity = 144;

    internal static void Bind(ConfigFile cfg)
    {
        Mode = cfg.Bind("NewGame", "Opening", "FFI",
            new ConfigDescription("FFI = play FFI's opening on a new game (skippable). Skip = start on the world map right away.",
                new AcceptableValueList<string>("FFI", "Skip")));
    }

    // ---- script / entities for WorldMap's package ----
    private static readonly Dictionary<int, int> Bgm = new() { [18] = FfiMusic.OpeningBgm, [70] = FfiMusic.WorldBgm };
    // the game is not FFI (GameContext): FFV's own tracks (56 = FFV's prelude, SWAV_BGM_FF5_01; 2 = its world theme)
    private static readonly Dictionary<int, int> FfvBgm = new() { [18] = 56, [70] = 2 };
    internal const int SeBase = 1000;
    // FFI's opening sounds (FFI se_asset rows; the sounds are in FFV's own ff1_se bundle)
    private static readonly (int id, string asset)[] Sounds =
    {
        (120, "SWAV_ff1_se020_opening_crystal_coalescence.sab"), (121, "SWAV_ff1_se021_opening_crystal_rotation.sab"),
        (122, "SWAV_ff1_se022_opening_heavy_wave_of.sab"), (123, "SWAV_ff1_se023_opening_wind.sab"),
        (145, "SWAV_ff1_se045_shine_opening_crystal.sab"), (156, "SWAV_ff1_se056_opening_thunder.sab"),
    };
    internal static int EndAddress = -1;          // where the skip jumps to (the script's "normal sea" call)
    internal static readonly List<string> SysCalls = new();

    // FFI's sc_e_0001 with FFV ids; null if missing.
    internal static string Script(string dir)
    {
        string file = Path.Combine(dir, "Map_10010", ScriptName + ".json");
        if (!File.Exists(file)) { Plugin.L.LogWarning($"[OPENING] missing {file}"); return null; }
        var js = JsonNode.Parse(File.ReadAllText(file))!;
        var mn = js["Mnemonics"]!.AsArray();
        int bgm = 0, se = 0, nop = 0;
        for (int i = 0; i < mn.Count; i++)
        {
            var m = mn[i]!;
            string op = (string)m["mnemonic"]!;
            var iv = m["operands"]!["iValues"]!.AsArray();
            if (op == "PlayBGM" && (GameContext.Ffi ? Bgm : FfvBgm).TryGetValue((int)iv[0]!, out int b)) { iv[0] = b; bgm++; }
            else if (op == "PlaySE" && (int)iv[0]! > 0 && (int)iv[0]! < SeBase) { iv[0] = SeBase + (int)iv[0]!; se++; }
            // self-tests never save, and skip the closing help window (a test cannot press its keys)
            else if ((op == "AutoSave" || op == "ShowHelpAndExit") && AutoTest.On) { m["mnemonic"] = "Nop"; nop++; }
            else if (op == "SysCall")
            {
                string name = (string)m["operands"]!["sValues"]![0]!;
                if (!SysCalls.Contains(name)) SysCalls.Add(name);
                if (name == "通常の海" && EndAddress < 0) EndAddress = i;
            }
            else if (op == "Call" && _effectCall < 0 && (int)iv[0]! < mn.Count && ((string)mn[(int)iv[0]!]!["label"] ?? "").StartsWith("エフェクト再生"))
            {
                _effectCall = i;
                _effectFrom = (int)iv[0]!;
                for (_effectTo = _effectFrom; _effectTo < mn.Count && (string)mn[_effectTo]!["mnemonic"]! != "Return"; _effectTo++) { }
            }
            else if (op == "FadeOut" && _effectCall >= 0 && _whiteFade < 0) _whiteFade = i;
        }
        if (EndAddress >= 0) AppendSkip(mn);
        Plugin.L.LogInfo($"[OPENING] script {ScriptName}: {mn.Count} instructions; bgm {bgm}, se {se} remapped, autosave/help dropped {nop}; " +
                         $"system calls: {string.Join(", ", SysCalls)}; skip -> {EndAddress}; crystals {_effectCall}..{_whiteFade}");
        return js.ToJsonString();
    }

    // The skip block, appended after FFI's own code: a quick white fade-out (the opening ends on white), end the
    // puppets (camera moves, effects), stop the looping wind / wave sounds, back to the normal view, sky and
    // no sandstorm, then on to the script's own ending at EndAddress (normal sea, party placed, white fade-in).
    internal static int SkipAddress = -1;
    private static void AppendSkip(JsonArray mn)
    {
        SkipAddress = mn.Count;
        JsonObject Ins(string op, int[] iv = null, double[] rv = null, string sv = null)
        {
            var i = new JsonArray(); var r = new JsonArray(); var str = new JsonArray();
            for (int k = 0; k < 8; k++)
            {
                i.Add(iv != null && k < iv.Length ? iv[k] : 0);
                r.Add(rv != null && k < rv.Length ? rv[k] : 0.0);
                str.Add(k == 0 && sv != null ? sv : "");
            }
            return new JsonObject
            {
                ["label"] = mn.Count == SkipAddress ? "スキップ" : "", ["mnemonic"] = op, ["type"] = 1, ["comment"] = "ffv.ff1mod skip",
                ["operands"] = new JsonObject { ["iValues"] = i, ["rValues"] = r, ["sValues"] = str },
            };
        }
        void Add(JsonObject o) => mn.Add(o);
        Add(Ins("FadeOut", new[] { 255, 255, 255, 255 }, new[] { 0.6 }));
        Add(Ins("FinishPuppet"));
        Add(Ins("StopSE", new[] { 22 }));
        Add(Ins("StopSE", new[] { 23 }));
        Add(Ins("ChangeView", new[] { 0 }));
        Add(Ins("SysCall", sv: "通常スカイボックス"));
        Add(Ins("SysCall", sv: "砂嵐非表示"));
        // the jump lands after its target (seen: Jump 63 went on with 64), so the normal-sea call is made here
        Add(Ins("SysCall", sv: "通常の海"));
        Add(Ins("Jump", new[] { EndAddress }));
    }

    // FFI's ev_e_0005. Without FFI's story (FfiMaps off) the bridge is shown built (WorldMap), so its "bridge not
    // passable" collision (object type 19) goes; with the story the bridge is FFI's: unbuilt until ScenarioFlag1 6
    // (issue #7), so the collision stays.
    internal static string Entities(string dir)
    {
        string file = Path.Combine(dir, "Map_10010", EntitySet + ".json");
        if (!File.Exists(file)) return null;
        var js = JsonNode.Parse(File.ReadAllText(file))!;
        if (FfiMaps.On) return js.ToJsonString();
        foreach (var layer in js["layers"]!.AsArray())
        {
            var objs = layer!["objects"]?.AsArray();
            if (objs == null) continue;
            for (int i = objs.Count - 1; i >= 0; i--)
                foreach (var p in objs[i]!["properties"]!.AsArray())
                    if ((string)p!["name"]! == "object_type" && (int)p["value"]! == 19) { objs.RemoveAt(i); break; }
        }
        return js.ToJsonString();
    }

    // ---- rows, text, system calls (call until true) ----
    private static bool _rows, _calls;
    private static readonly string[] Lines = new string[9];   // MSG_OP_01..08
    // the script calls "オープニングメッセージ" 8 times; FFI shows the lines in this order
    private static readonly int[] Order = { 1, 2, 7, 8, 3, 4, 5, 6 };
    private static readonly List<External.Instruction> Keep = new();

    internal static bool Ensure()
    {
        if (!On) return true;
        try
        {
            if (!_rows)
            {
                var mm = Last.Data.Master.MasterManager.Instance;
                var se = mm?.GetList<Last.Data.Master.SeAsset>();
                var dict = MessageManager.Instance?.GetMessageDictionary();
                if (se == null || se.Count == 0 || dict == null || dict.Count == 0) return false;
                foreach (var (id, asset) in Sounds)
                    if (!se.ContainsKey(SeBase + id)) se.Add(SeBase + id, new Last.Data.Master.SeAsset($"{SeBase + id},ff1_se,{asset},0"));
                string tsv = Path.Combine(CacheSprites.CacheRoot, "opening", "messages.tsv");
                if (File.Exists(tsv))
                    foreach (var line in File.ReadAllLines(tsv))
                    {
                        var p = line.Split('\t');
                        if (p.Length == 2 && p[0].StartsWith("MSG_OP_") && int.TryParse(p[0].Substring(7), out int n) && n >= 1 && n <= 8)
                        {
                            Lines[n] = p[1];
                            string key = "MSG_FF1_OP_" + p[0].Substring(7);
                            if (!dict.ContainsKey(key)) dict.Add(key, p[1]);
                        }
                    }
                else Plugin.L.LogWarning($"[OPENING] missing {tsv} (run the extractor): no opening text");
                _rows = true;
                Plugin.L.LogInfo($"[OPENING] se rows {SeBase}+ ({Sounds.Length}), text {(Lines[1] != null ? "ok" : "missing")}");
            }
            if (!FfiEffect.Ensure()) return false;
            if (!_calls)
            {
                var table = Last.Interpreter.Instructions.SystemCall.Current.SystemCallTable;
                if (table == null || table.Count == 0) return false;
                foreach (var name in SysCalls)
                {
                    if (table.ContainsKey(name) && !FfiSysCalls.StandIn(name)) continue;
                    table.Remove(name);                            // FfiSysCalls' stand-in, if it came first
                    string n = name;
                    External.Instruction ins = (Func<MainCore, int>)(mc => Call(n, mc));
                    Keep.Add(ins);
                    table.Add(name, ins);
                }
                _calls = true;
                Plugin.L.LogInfo($"[OPENING] system calls added: {SysCalls.Count} (table {table.Count})");
            }
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[OPENING] setup failed: " + e);
            _rows = _calls = true;
            return true;
        }
    }

    // ---- the system calls ----
    internal static MainCore Core;   // the opening's interpreter (for the skip)
    private static float _began;
    internal static float Since() => Time.unscaledTime - _began;
    // the script's tail after the ending call (party placed, fade in, help) still runs: about 4 s
    private static float _endedAt = -100f;
    internal static bool Busy() => Time.unscaledTime - _endedAt < 6f;
    internal static float EndedAgo() => Time.unscaledTime - _endedAt;
    internal static bool Playing;
    private static int _message;
    private static bool _jumped;     // how many opening lines were shown
    private static float _callStart = -1f;

    private static int Call(string name, MainCore mc)
    {
        try
        {
            if (name == "荒れた海") { Begin(mc); Effects.StormySea(true); return Last.Interpreter.Core.Next; }
            if (name == "通常の海") { Effects.StormySea(false); Ending(); return Last.Interpreter.Core.Next; }
            if (name == "砂嵐表示") { Effects.Sandstorm(true); return Last.Interpreter.Core.Next; }
            if (name == "砂嵐非表示") { Effects.Sandstorm(false); return Last.Interpreter.Core.Next; }
            if (name == "暗雲スカイボックス") { Effects.DarkSky(true); return Last.Interpreter.Core.Next; }
            if (name == "通常スカイボックス") { Effects.DarkSky(false); return Last.Interpreter.Core.Next; }
            if (name.StartsWith("オープニングメッセージ")) return Message(mc);
            Plugin.L.LogWarning($"[OPENING] system call {name}: not handled");
        }
        catch (Exception e) { Plugin.L.LogError($"[OPENING] {name}: {e}"); _callStart = -1f; }
        return Last.Interpreter.Core.Next;
    }

    private static void Begin(MainCore mc)
    {
        Core = mc;
        Playing = true;
        _began = Time.unscaledTime;
        _skip = false;
        _skipped = false;
        _sandOn = false;
        _sandAlpha = 0f;
        _message = 0;
        Overlay.Show();
        Plugin.L.LogInfo("[OPENING] started");
    }

    // One opening line: fade in, hold, fade out; the script waits (Blank = run this instruction again).
    internal const float FadeIn = 1f, Hold = 4f, FadeOut = 1f;
    private static int Message(MainCore mc)
    {
        if (_skip || _skipped) { _callStart = -1f; Overlay.LineAlpha(0f); return Last.Interpreter.Core.Next; }
        if (_callStart < 0f)
        {
            int n = _message < Order.Length ? Order[_message] : 0;
            _message++;
            _callStart = Time.unscaledTime;
            Overlay.Line(n > 0 ? Lines[n] : null, dark: n == 4);
            Plugin.L.LogInfo($"[OPENING] line {_message}: MSG_OP_0{n}");
        }
        float t = Time.unscaledTime - _callStart;
        float a = t < FadeIn ? t / FadeIn : t < FadeIn + Hold ? 1f : Mathf.Clamp01(1f - (t - FadeIn - Hold) / FadeOut);
        Overlay.LineAlpha(a);
        if (t < FadeIn + Hold + FadeOut) return Last.Interpreter.Core.Blank;
        _callStart = -1f;
        Overlay.LineAlpha(0f);
        return Last.Interpreter.Core.Next;
    }

    // per frame (WorldMap's tick): skip key, key bar
    internal static void Tick()
    {
        try { TickInner(); }
        catch (Exception e)
        {
            if (_tickErrors++ < 3) Plugin.L.LogError("[OPENING] tick: " + e);
        }
    }

    private static int _tickErrors;
    private static void TickInner()
    {
        if (!Playing) return;
        SkipNow();
        // guard: the main script is in its ending block (after the normal-sea call)
        int at = Core != null ? Core.programCounter.currentAddress : -1;
        if (EndAddress >= 0 && at > EndAddress && at < EndAddress + 12 && !_skip) { Ending(); return; }
        if (!_jumped && AutoTest.On && AutoTest.OpeningFrom != null && AutoTest.OpeningFrom.Value > 0 && Core != null && Since() > 0.5f)
        {
            _jumped = true;
            Plugin.L.LogInfo($"[OPENING] test: jump to {AutoTest.OpeningFrom.Value}");
            _callStart = -1f;
            Core.programCounter.JumpTo(AutoTest.OpeningFrom.Value);
        }
        Overlay.Tick();
        Crystals();
        SandTick();
        Effects.SkyTick();
        foreach (var ev in MenuInput.Poll())
            if (ev.Key == MenuKey.Done) { Skip(); break; }
    }

    // the crystal effect on the overlay: from the effect call (Call エフェクト再生, which starts the effect's
    // puppets) to the end of the opening (the screen is white by then, like the effect's last frame)
    // _effectFrom.._effectTo: the called block (it waits for the effect's puppets)
    private static int _effectCall = -1, _whiteFade = -1, _effectFrom = -1, _effectTo = -1;
    private static void Crystals()
    {
        if (Core == null || _effectCall < 0) return;
        int pc = Core.programCounter.currentAddress;
        bool on = (pc >= _effectFrom && pc <= _effectTo) || (pc > _effectCall && pc <= _whiteFade);
        Overlay.Crystal(on ? Effects.CrystalTexture() : null, 1f);
    }

    // sandstorm overlay (Effects.Sandstorm): fades in / out, scrolls with the wind
    internal const float SandFade = 0.5f, SandScale = 3f;
    private static readonly Vector2 SandWind = new(-0.9f, 0.25f);   // texture repeats per second
    private static bool _sandOn;
    private static float _sandAlpha;
    internal static void Sand(bool on) => _sandOn = on;
    private static void SandTick()
    {
        float target = _sandOn ? 1f : 0f;
        _sandAlpha = Mathf.MoveTowards(_sandAlpha, target, Time.unscaledDeltaTime / SandFade);
        Overlay.Sand(_sandAlpha);
    }

    // ---- skip ----
    // Skip: between two interpreter steps (our per-frame tick) the main core jumps to the skip block and
    // fetches it as its current instruction. The jump alone is not enough: the core keeps running its current
    // instruction (a Wait, a Call waiting on puppets, a message) and only then moves on from the new address.
    private static bool _skip, _skipped;
    internal static void Skip()
    {
        if (!Playing || _skip || _skipped || Core == null || SkipAddress < 0) return;
        _skip = true;
        _skipped = true;
        Plugin.L.LogInfo($"[OPENING] skip at {Core.programCounter.currentAddress}");
        _callStart = -1f;
        Overlay.LineAlpha(0f);
        Overlay.HideKeys();
    }

    private static void SkipNow()
    {
        var __instance = Core;
        if (!_skip || __instance == null) return;
        _skip = false;
        try
        {
            __instance.callStack?.Clear();
            __instance.programCounter.JumpTo(SkipAddress);
            __instance.Fetch();
            Plugin.L.LogInfo($"[OPENING] skip: now at {__instance.programCounter.currentAddress} ({__instance.currentInstruction?.mnemonic})");
        }
        catch (Exception e) { Plugin.L.LogError("[OPENING] skip: " + e); }
    }

    // the script reached its ending (normal sea) or was skipped there
    internal static void Ending()
    {
        if (!Playing) return;
        Playing = false;
        _endedAt = Time.unscaledTime;
        Overlay.Hide();
        Plugin.L.LogInfo("[OPENING] ending");
    }

    // ---- the text and the skip key bar ----
    private static class Overlay
    {
        private static GameObject _go;
        private static Text _line;
        private static KeyBar _keys;
        private static RawImage _crystal;
        // sandstorm (matched by eye to FFI's recording: washed-out ripples, soft drifting patches): a flat sand
        // haze plus FFI's grain texture magnified and smoothed, drifting with the wind.
        private static RawImage _sand, _dust;
        private static Vector2 _sandOffset, _dustOffset;
        private static readonly Color Grain = new(0.86f, 0.76f, 0.50f, 1f), Dust = new(1f, 1f, 1f, 1f);
        private const float GrainAlpha = 0.3f, DustAlpha = 0.3f, DustScale = 8f;

        private static RawImage SandLayer(string name, Texture2D tex)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_go.transform, false);
            go.transform.SetSiblingIndex(0);
            var ri = go.AddComponent<RawImage>();
            ri.raycastTarget = false;
            ri.texture = tex;
            ri.rectTransform.anchorMin = Vector2.zero;
            ri.rectTransform.anchorMax = Vector2.one;
            ri.rectTransform.offsetMin = ri.rectTransform.offsetMax = Vector2.zero;
            return ri;
        }

        internal static void Sand(float a)
        {
            if (_go == null) return;
            if (_sand == null)
            {
                var tex = Effects.SandTexture();
                if (tex == null) return;
                var soft = UnityEngine.Object.Instantiate(tex);
                soft.filterMode = FilterMode.Bilinear;
                soft.wrapMode = TextureWrapMode.Repeat;
                _sand = SandLayer("sandstorm", null);
                _dust = SandLayer("sandstorm_dust", soft);
            }
            _sand.gameObject.SetActive(a > 0f);
            _dust.gameObject.SetActive(a > 0f);
            if (a <= 0f) return;
            var size = _go.GetComponent<RectTransform>().rect.size;
            float dt = Time.unscaledDeltaTime;
            _sandOffset = Wrap(_sandOffset + SandWind * dt);
            _dustOffset = Wrap(_dustOffset + SandWind * (dt * 0.25f));
            float px = 128f * SandScale, dpx = 128f * DustScale;
            _sand.uvRect = new Rect(_sandOffset.x, _sandOffset.y, size.x / px, size.y / px);
            _dust.uvRect = new Rect(_dustOffset.x, _dustOffset.y, size.x / dpx, size.y / dpx);
            _sand.color = new Color(Grain.r, Grain.g, Grain.b, a * GrainAlpha);
            _dust.color = new Color(Dust.r, Dust.g, Dust.b, a * DustAlpha);
        }

        private static Vector2 Wrap(Vector2 v) => new(Mathf.Repeat(v.x, 1f), Mathf.Repeat(v.y, 1f));

        private static Image _crystalBack;
        internal static void Crystal(Texture tex, float a)
        {
            if (_crystal == null) return;
            bool on = tex != null && a > 0f;
            _crystal.gameObject.SetActive(on);
            _crystalBack.gameObject.SetActive(on);
            if (!on) return;
            _crystal.texture = tex;
            // the square texture across the whole screen width, top and bottom cropped (crystal size then
            // matches FFI's)
            float v = Mathf.Clamp01((float)Screen.height / Mathf.Max(1, Screen.width));
            _crystal.uvRect = new Rect(0f, (1f - v) / 2f, 1f, v);
            _crystal.color = new Color(1, 1, 1, a);
            _crystalBack.color = new Color(0, 0, 0, a);
        }
        internal static void Tick() => _keys?.Set((MenuKey.Done, "Skip"));

        internal static void Show()
        {
            if (_go != null) return;
            var root = MenuUi.Canvas("ffi_opening", out _go);
            UnityEngine.Object.DontDestroyOnLoad(_go);
            _go.GetComponent<Canvas>().sortingOrder = 29000;
            var bg = _go.transform.Find("black");
            if (bg != null) UnityEngine.Object.Destroy(bg.gameObject);
            // the crystal effect, under the text
            _crystalBack = MenuUi.Img(_go.transform, "crystal_back", null, Color.black);
            _crystalBack.rectTransform.anchorMin = Vector2.zero;
            _crystalBack.rectTransform.anchorMax = Vector2.one;
            _crystalBack.rectTransform.offsetMin = _crystalBack.rectTransform.offsetMax = Vector2.zero;
            _crystalBack.transform.SetSiblingIndex(0);
            var cgo = new GameObject("crystal");
            cgo.transform.SetParent(_go.transform, false);
            cgo.transform.SetSiblingIndex(1);
            _crystal = cgo.AddComponent<RawImage>();
            _crystal.raycastTarget = false;
            _crystal.rectTransform.anchorMin = Vector2.zero;
            _crystal.rectTransform.anchorMax = Vector2.one;
            _crystal.rectTransform.offsetMin = _crystal.rectTransform.offsetMax = Vector2.zero;
            Crystal(null, 0f);
            // FFI's opening text: centred, about a third of the screen wide for the first line
            _line = MenuUi.Label(root, "", 0, 510, 1920, 80, 51, MenuUi.White, TextAnchor.MiddleCenter);
            _line.color = new Color(1, 1, 1, 0);
            _keys = new KeyBar(root, 30, 980, 1860, 88);
            Tick();
        }

        internal static void Line(string text, bool dark)
        {
            if (_line == null) return;
            _line.text = text ?? "";
            var sh = _line.GetComponent<Shadow>();
            if (sh != null) sh.effectColor = dark ? new Color(1, 1, 1, 0) : new Color(0, 0, 0, 0.8f);
            _dark = dark;
        }

        private static bool _dark;
        internal static void LineAlpha(float a)
        {
            if (_line == null) return;
            var c = _dark ? new Color(0.1f, 0.1f, 0.1f) : new Color(1f, 1f, 1f);
            c.a = a;
            _line.color = c;
            var sh = _line.GetComponent<Shadow>();
            if (sh != null && !_dark) sh.effectColor = new Color(0, 0, 0, 0.8f * a);
        }

        internal static void HideKeys()
        {
            if (_keys != null) _keys = null;
            var k = _go != null ? _go.transform.Find("root/keybar") : null;
            if (k != null) k.gameObject.SetActive(false);
        }

        internal static void Hide()
        {
            if (_go != null) UnityEngine.Object.Destroy(_go);
            _go = null;
            _line = null;
            _keys = null;
            _crystal = null;
            _crystalBack = null;
            _sand = null;
            _dust = null;
        }
    }
}
