using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using Last.Data.Master;
using Last.Management;

namespace FFV.FF1Mod;

/// <summary>
/// Test only ([AutoTest] Cast, CAST= in tools/autotest.sh): casts chosen spells in a test battle. The battle
/// watcher presses Confirm, so each party member decides on Fight; when that act is decided
/// (BattleStatusControlInfo.ActDecision), it becomes the next spell of the list instead, aimed by the spell's
/// side and range, with its MP paid by FFV as usual. Before every act, each unit's HP, attack, evasion and
/// conditions are logged, so a test reads each spell's effect from the line after it. Never active outside
/// AutoTest.
/// </summary>
internal static class SpellTest
{
    private static readonly List<int> _queue = new();
    private static int _level;
    private static bool _hurt;
    private static int _next;
    private static bool _strong, _active;
    private static readonly List<(int id, int count)> _status = new();   // (condition, first n allies; 0 = all)
    private static readonly List<int> _enemyStatus = new();
    private static IntPtr _boosted;
    private static bool _weak;

    internal static void Patch(string list)
    {
        foreach (var s in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(s, out int id)) _queue.Add(id);
            else if (s.StartsWith("L") && int.TryParse(s.Substring(1), out int lv)) _level = lv;   // L<n>: casters' level
            else if (s.StartsWith("I") && int.TryParse(s.Substring(1), out int item)) _queue.Add(-item);   // I<content>: use that item from the bag
            else if (s == "HURT") _hurt = true;   // ally targets go to 1 HP before an ally-targeted cast (heal tests)
            else if (s == "STRONG") _strong = true;
            else if (s == "WEAK") _weak = true;   // every enemy starts at 1 HP (a scripted battle a test only needs won)   // every ally level 50, 9999 HP, high defense, this battle
            else if (s.StartsWith("EST") && int.TryParse(s.Substring(3), out int est)) _enemyStatus.Add(est);   // EST<n>: enemies start with condition n
            else if (s.StartsWith("ST"))   // ST<n>: allies start with condition n; ST<n>/<k>: only the first k allies
            {
                var parts = s.Substring(2).Split('/');
                if (int.TryParse(parts[0], out int st)) _status.Add((st, parts.Length > 1 && int.TryParse(parts[1], out int k) ? k : 0));
            }
        _active = _queue.Count > 0 || _strong || _weak || _status.Count > 0 || _enemyStatus.Count > 0;
        if (!_active) return;
        L($"on: strong {_strong}, ally conditions [{string.Join(",", _status)}], enemy conditions [{string.Join(",", _enemyStatus)}]");
        if (_queue.Count == 0) return;
        try
        {
            var h = new Harmony(Plugin.Guid + ".spelltest");
            h.Patch(AccessTools.Method(typeof(BattleStatusControlInfo), nameof(BattleStatusControlInfo.ActDecision)),
                prefix: new HarmonyMethod(typeof(SpellTest), nameof(DecisionPre)));
            L($"on: {_queue.Count} spells ({list})");
        }
        catch (Exception e) { Plugin.L.LogError("[CAST] could not patch: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[CAST] " + s);

    private static void DecisionPre(BattleStatusControlInfo __instance, ref BattleActData battleActData)
    {
        try
        {
            if (_next >= _queue.Count || battleActData?.AttackUnitData == null) return;
            if (battleActData.AttackUnitData.TryCast<BattlePlayerData>() == null) return;
            var mm = MasterManager.Instance;
            int id = _queue[_next++];
            if (id < 0) { UseItem(__instance, ref battleActData, -id); return; }
            var ab = mm.GetData<Ability>(id);
            if (ab == null) { L($"ability {id} missing"); return; }
            // side: heals and support (system 1 / 2) on the party, the rest on the enemies; ranges 2 / 4 = everyone
            bool ally = ab.SystemId == 1 || ab.SystemId == 2;
            bool all = ab.RengeId == 2 || ab.RengeId == 4;
            var targets = new List<BattleUnitData>();
            if (ab.RengeId == 5) targets.Add(battleActData.AttackUnitData);
            else if (ally)
            {
                foreach (var p in __instance.BattlePlayerDatasList)
                    if (p != null && p.BattleUnitDataInfo.Parameter.CurrentHP > 0) { targets.Add(p); if (!all) break; }
                // one ally: the first with an ailment, if any (cure tests)
                if (!all)
                    foreach (var p in __instance.BattlePlayerDatasList)
                        if (p != null && p.BattleUnitDataInfo.Parameter.CurrentHP > 0 && Ailing(p)) { targets.Clear(); targets.Add(p); break; }
            }
            else
                foreach (var e in __instance.BattleEnemyDatasList)
                    if (e != null && e.BattleUnitDataInfo.Parameter.CurrentHP > 0) { targets.Add(e); if (!all) break; }
            var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<BattleUnitData>(targets.Count);
            for (int i = 0; i < targets.Count; i++) arr[i] = targets[i];
            // test only, in memory: the spell costs no MP (test casters' MP pools are tiny, and FFV caps a raised MP
            // at the maximum); master data is never saved, and tests never save
            ab.UseValue = 0;
            if (_hurt && ally) foreach (var t in targets) t.BattleUnitDataInfo.Parameter.CurrentHP = 1;   // test only
            if (_level > 0) battleActData.AttackUnitData.BattleUnitDataInfo.Parameter.BaseLevel = _level;   // test only, this battle
            int content = 0;
            foreach (var kv in mm.GetList<Content>()) if (kv.Value.TypeId == 4 && kv.Value.TypeValue == id) { content = kv.Key; break; }
            // the school's command (White / Black / Time Magic Lv. 6), so FFV runs it as a spell
            Command? cmd = null;
            foreach (var kv in mm.GetList<Command>())
                if (kv.Value.AbilityGroupId == ab.AbilityGroupId && kv.Value.CommandLv == 6) { cmd = kv.Value; break; }
            var abl = new Il2CppSystem.Collections.Generic.List<Ability>();
            abl.Add(ab);
            var tt = ab.RengeId == 5 ? BattleActData.TargetType.Self
                : ally ? (all ? BattleActData.TargetType.AllMember : BattleActData.TargetType.SingleMember)
                : (all ? BattleActData.TargetType.AllEnemy : BattleActData.TargetType.SingleEnemy);
            // a new act, built as FFV builds a decided spell (the Fight act keeps state a spell does not want)
            var act = ActUtility.CreateEnemyAiBattleActData(id, battleActData.AttackUnitData, arr, BattleActData.ActType.Normal);
            if (act == null) { L($"no act for {id}"); return; }
            if (cmd != null) act.Command = cmd;
            act.usedContentId = content;
            battleActData = act;
            L($"cast {Name(content)} ({id}) on {targets.Count} {(ally ? "ally" : "enemy")} target(s)");
        }
        catch (Exception e) { Plugin.L.LogWarning("[CAST] " + e); }
    }

    // I<content>: the party member uses that item from the bag (heals and cures on an ally, the rest on an enemy),
    // built as an item act: Item command, use type Item, the item in itemList
    private static void UseItem(BattleStatusControlInfo info, ref BattleActData battleActData, int content)
    {
        Last.Data.User.OwnedItemData? item = null;
        var bag = UserDataManager.Instance()?.normalOwnedItems;
        if (bag != null) foreach (var b in bag) if (b.Value != null && b.Value.ContentId == content) { item = b.Value; break; }
        if (item == null) { L($"item {content} not in the bag"); return; }
        var c = MasterManager.Instance.GetData<Content>(content);
        bool ally = true;
        if (c != null && c.TypeId == 1) { var it = MasterManager.Instance.GetData<Item>(c.TypeValue); ally = it == null || it.SystemId == 1 || it.SystemId == 2; }
        var targets = new List<BattleUnitData>();
        if (ally) foreach (var p in info.BattlePlayerDatasList) { if (p != null && p.BattleUnitDataInfo.Parameter.CurrentHP > 0) { targets.Add(p); break; } }
        else foreach (var e in info.BattleEnemyDatasList) { if (e != null && e.BattleUnitDataInfo.Parameter.CurrentHP > 0) { targets.Add(e); break; } }
        if (_hurt && ally) foreach (var t in targets) { t.BattleUnitDataInfo.Parameter.CurrentHP = 1; t.BattleUnitDataInfo.Parameter.CurrentMP = 1; }   // test only
        var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<BattleUnitData>(targets.Count);
        for (int i = 0; i < targets.Count; i++) arr[i] = targets[i];
        // an item act, as the battle menu makes one: FFV's item constructor with the Item command (3)
        var il = new Il2CppSystem.Collections.Generic.List<Last.Data.User.OwnedItemData>();
        il.Add(item);
        var act = new BattleActData(battleActData.AttackUnitData, arr, MasterManager.Instance.GetData<Command>(3), il,
            BattleActData.ActType.Normal, ally ? BattleActData.TargetType.SingleMember : BattleActData.TargetType.SingleEnemy);
        act.usedContentId = content;
        battleActData = act;
        L($"use {Name(content)} (content {content}, abilities {act.abilityList?.Count ?? 0}, items {act.itemList?.Count ?? 0}) on {targets.Count} {(ally ? "ally" : "enemy")} target(s)");
    }

    private static string _lastState = "";
    // polled (FfiMagic.Update, 4 Hz): the battle's state whenever it changes
    internal static void Tick()
    {
        if (!_active) return;
        try
        {
            var info = BattlePlugManager.instance?.BattleStatusControl?.BattleStatusControlInfo;
            if (info == null) return;
            if (info.Pointer != _boosted && info.BattlePlayerDatasList != null && info.BattlePlayerDatasList.Count > 0)
            {
                _boosted = info.Pointer;
                Boost(info);
                L("battle start, " + StartItems.Summary());
            }
            var parts = new List<string>();
            foreach (var p in info.BattlePlayerDatasList) if (p != null) parts.Add(Unit("P", p));
            foreach (var e in info.BattleEnemyDatasList) if (e != null) parts.Add(Unit("E", e));
            string st = string.Join(" | ", parts);
            if (st != _lastState) { _lastState = st; L("state " + st); }
        }
        catch (Exception e) { Plugin.L.LogWarning("[CAST] state: " + e.Message); }
    }

    // test only, this battle's parameters (never saved; tests never save)
    private static void Boost(BattleStatusControlInfo info)
    {
        if (!_strong && !_weak && _status.Count == 0 && _enemyStatus.Count == 0) return;
        int n = 0;
        foreach (var p in info.BattlePlayerDatasList)
        {
            var q = p?.BattleUnitDataInfo?.Parameter;
            if (q == null) continue;
            n++;
            if (_strong)
            {
                q.BaseLevel = 50; q.BaseMaxHp = 9999; q.CurrentHP = 9999;
                q.BaseMaxMp = 999; q.CurrentMP = 999;
                q.BaseDefense = 200; q.BaseAbilityDefense = 200; q.BaseVitality = 99;
            }
            foreach (var (id, count) in _status) if (count == 0 || n <= count) AddCondition(q, id);
        }
        foreach (var e in info.BattleEnemyDatasList)
        {
            var q = e?.BattleUnitDataInfo?.Parameter;
            if (q == null) continue;
            foreach (int id in _enemyStatus) AddCondition(q, id);
            if (_weak) { q.CurrentHP = 1; q.BaseDefense = 0; q.BaseEvasionRate = 0; q.BaseEvasionCount = 0; }
        }
        L($"boost: strong {_strong}, weak {_weak}, ally conditions [{string.Join(",", _status)}], enemy conditions [{string.Join(",", _enemyStatus)}]");
    }

    // silence, sleep, paralysis, blind, poison, petrify, confusion, toad (402), mini (401), old (37)
    private static readonly HashSet<int> Ailments = new() { 6, 7, 8, 9, 10, 11, 12, 13, 14, 37 };
    private static bool Ailing(BattleUnitData u)
    {
        var l = u.BattleUnitDataInfo.Parameter.CurrentConditionList;
        if (l != null) foreach (var c in l) if (c != null && Ailments.Contains(c.Id)) return true;
        return false;
    }

    private static void AddCondition(Last.Data.CharacterParameterBase q, int id)
    {
        var c = MasterManager.Instance.GetData<Condition>(id);
        if (c == null) { L($"condition {id} missing"); return; }
        foreach (var x in q.CurrentConditionList) if (x != null && x.Id == id) return;
        q.CurrentConditionList.Add(c);
    }

    private static string Unit(string side, BattleUnitData u)
    {
        var q = u.BattleUnitDataInfo.Parameter;
        var conds = new List<string>();
        if (q.CurrentConditionList != null) foreach (var c in q.CurrentConditionList) if (c != null) conds.Add(c.Id.ToString());
        return $"{side} hp {q.CurrentHP} mp {q.CurrentMP} atk {q.ConfirmedAttack()} eva {q.ConfirmedEvasionRate()} acc {q.ConfirmedAccuracyRate()}{(side == "E" ? $" fear {q.BaseFear}/{q.TemporaryFear}/{q.ConfirmedFear()}" : "")} [{string.Join(",", conds)}]";
    }

    private static string Name(int content)
    {
        var c = MasterManager.Instance.GetData<Content>(content);
        if (c == null) return "?";
        var n = MessageManager.Instance.GetMessage(c.MesIdName) ?? "?";
        return System.Text.RegularExpressions.Regex.Replace(n, "<[^>]+>", "");
    }
}
