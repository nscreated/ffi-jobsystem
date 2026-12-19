using System;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using HarmonyLib;
using Last.Entity.Field;

namespace FFV.FF1Mod;

// The field walking speed, with the presets of ffpr-tool (github.com/noskill-io/ffpr-tool, its ff5pr branch). That
// tool rewrites GameAssembly.dll on disk; this changes the running game only, so there is nothing to restore.
//
// One step of a cell (16 px) takes base / magnification seconds. The base, 0.24, is one float constant in
// GameAssembly's .rdata, read by FieldPlayer.GetMoveSpeed and the field's common move-time function and nothing else:
// changing it moves the party, followers and NPCs together. Scripted moves with a speed id have constants of their
// own and stay stock. The magnifications (walk 1.2, dash 2.4, ship 2.4, airship 4, chocobo and low flight 1.8) are
// immediates in ChangeEntityMoveMagnificationByCurrentMoveState, so the ones the presets change are set after it.
internal static class WalkSpeed
{
    private const float StockBase = 0.24f;      // 80 px/s walking
    private const float ClassicBase = 0.3148f;  // 61 px/s: the SNES's pace, a pixel a frame at 60 Hz
    private const float FastBase = 0.1574f;     // 122 px/s: two pixels a frame
    private const float Airship = 4.8f, Riding = 1.2f;

    internal static readonly string[] Modes = { "Original", "Classic", "Fast" };
    private static ConfigEntry<string> _mode;
    internal static string Mode => _mode.Value;
    private static int _logged;                 // move states already logged (bits)

    internal static void Start(ConfigFile cfg)
    {
        _mode = cfg.Bind("Field", "WalkSpeed", "Original",
            new ConfigDescription(
                "Also in the game's Config menu (Walking Speed). Walking speed on maps; it applies to dashing and vehicles too, and to both games. Original = stock (80 pixels a second). " +
                "Classic = the SNES's speed (about 60). Fast = about 120. Classic and Fast match a 60 Hz screen, so walking stutters less.",
                new AcceptableValueList<string>(Modes)));
        try
        {
            // the hook first: if it fails, the base stays stock too (and there is no row to choose it)
            new Harmony(Plugin.Guid + ".walkspeed").Patch(
                AccessTools.Method(typeof(FieldPlayer), nameof(FieldPlayer.ChangeEntityMoveMagnificationByCurrentMoveState)),
                postfix: new HarmonyMethod(typeof(WalkSpeed), nameof(MagnificationPost)));
            if (Mode != "Original") SetBase();
            WalkSpeedMenu.Patch(new Harmony(Plugin.Guid + ".walkmenu"));
        }
        catch (Exception e) { Plugin.L.LogError("[WALK] setup failed: " + e); }
    }

    // the Config menu's choice (WalkSpeedMenu): saved, and applied at once, to a ride under way too
    internal static void Set(string mode)
    {
        _mode.Value = mode;   // BepInEx writes the cfg file
        _logged = 0;
        SetBase();
        var player = Field.Player;
        if (player != null) player.ChangeEntityMoveMagnificationByCurrentMoveState();
    }

    private static void MagnificationPost(FieldPlayer __instance)
    {
        try
        {
            if (!_changed) return;
            var state = __instance.moveState;
            if (state == FieldPlayerConstants.MoveState.AirShip) __instance.entityMoveMagnification = Airship;
            else if (state is FieldPlayerConstants.MoveState.Chocobo or FieldPlayerConstants.MoveState.LowFlying)
                __instance.entityMoveMagnification = Riding;
            int bit = 1 << (int)state;
            if ((_logged & bit) != 0) return;
            _logged |= bit;
            Plugin.L.LogInfo($"[WALK] {state}: {__instance.GetMoveSpeed():F4} s a cell");
        }
        catch (Exception e) { Plugin.L.LogWarning("[WALK] " + e.Message); }
    }

    // ---- the base constant ----
    private static IntPtr _at;                  // the constant, once found and checked
    private static bool _changed;               // it holds a preset's value, not stock

    // GetMoveSpeed is: movss xmm0,[rip+disp] / divss xmm0,[rcx+magnification]. The constant's address is read from it, and
    // nothing is written unless the code and the value are the expected ones (a game update may change either).
    private static void SetBase()
    {
        if (_at == IntPtr.Zero) _at = FindBase();
        if (_at == IntPtr.Zero) return;
        float value = Mode == "Classic" ? ClassicBase : Mode == "Fast" ? FastBase : StockBase;
        const uint readWrite = 0x04;
        if (!VirtualProtect(_at, (UIntPtr)4, readWrite, out uint old)) { Plugin.L.LogWarning("[WALK] the constant's page can't be written: speed unchanged"); return; }
        Marshal.WriteInt32(_at, BitConverter.SingleToInt32Bits(value));
        VirtualProtect(_at, (UIntPtr)4, old, out _);
        _changed = value != StockBase;
        Plugin.L.LogInfo($"[WALK] {Mode}: base {value} s");
    }

    private static IntPtr FindBase()
    {
        var field = typeof(FieldPlayer).GetField("NativeMethodInfoPtr_GetMoveSpeed_Public_Virtual_Final_New_Single_0",
            BindingFlags.NonPublic | BindingFlags.Static) ?? throw new MissingFieldException("GetMoveSpeed's method pointer");
        IntPtr code = Marshal.ReadIntPtr((IntPtr)field.GetValue(null)!);   // MethodInfo.methodPointer
        byte[] head = new byte[12];
        Marshal.Copy(code, head, 0, head.Length);
        bool known = head[0] == 0xF3 && head[1] == 0x0F && head[2] == 0x10 && head[3] == 0x05      // movss xmm0,[rip+disp32]
                  && head[8] == 0xF3 && head[9] == 0x0F && head[10] == 0x5E && head[11] == 0x81;   // divss xmm0,[rcx+disp32]
        if (!known) { Plugin.L.LogWarning("[WALK] GetMoveSpeed is not the code expected (game update?): stock speed kept"); return IntPtr.Zero; }
        IntPtr at = code + 8 + BitConverter.ToInt32(head, 4);
        float was = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(at));
        if (Math.Abs(was - StockBase) > 0.0001f) { Plugin.L.LogWarning($"[WALK] base is {was}, not {StockBase} (GameAssembly.dll already patched?): left as it is"); return IntPtr.Zero; }
        return at;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect, out uint old);
}
