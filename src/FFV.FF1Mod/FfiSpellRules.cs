using System;
using System.Linq;
using Last.Battle;
using Last.Battle.Calc;
using Last.Data;
using Last.Data.Master;
using Last.Management;
using Last.Systems;

namespace FFV.FF1Mod;

/// <summary>
/// The magic plan's special rules for the new spells, applied to FFV's own result for one caster, target and
/// spell (SerialBattleUtility.GetSerialCalcResultDic, before FFV applies them): FFV's formulas run unchanged, and only these
/// spells' results are changed.
///   Dia family: undead only (other targets: miss).
///   Kill: always kills a target below 25% HP (Death immunity and the hit roll set aside).
///   Stun: misses a target whose level is not below the caster's.
///   Temper: stacks to +60% (FFV stacks its condition, overlapped_type 1, without a limit): a 5th cast misses.
///   Diaja: pierces Shell (the target's Shell is set aside while FFV computes the damage).
/// Needs FfiMagic (the rows); runs whenever the game is FFI (GameContext).
/// </summary>
internal static class FfiSpellRules
{
    // ability ids (FfiMagicRows.Spells): tools/magic/gen.py order
    private static readonly int[] Dia = { 7101, 7106, 7112, 7118 };
    private const int Diaja = 7118, Kill = 7125, Stun = 7129, Temper = 7126;
    private const int UndeadRace = 6;     // FFV species 6 = undead (tools/monsters/gen.py SPECIES)
    private const int ShellCondition = 24, KoCondition = 5;

    internal static void Patch(HarmonyLib.Harmony h)
    {
        h.Patch(HarmonyLib.AccessTools.Method(typeof(ClacExecuteFF5), nameof(ClacExecuteFF5.MainExecution)),
            prefix: new HarmonyLib.HarmonyMethod(typeof(FfiSpellRules), nameof(Pre)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(FfiSpellRules), nameof(Post)));
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.Management.SerialBattleUtility),
                nameof(Serial.FF5.Management.SerialBattleUtility.GetSerialCalcResultDic)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(FfiSpellRules), nameof(ResultsPost)));
    }

    private static void L(string s) => Plugin.L.LogInfo("[SPELLRULE] " + s);

    private static bool Ours(Ability a) => a != null && a.Id >= 7101 && a.Id <= 7131 && GameContext.Ffi;

    // Diaja: Shell set aside for the calculation, restored in Post
    private static void Pre(CharacterParameterBase target, Ability ability, out Condition __state)
    {
        __state = null;
        try
        {
            if (!Ours(ability) || ability.Id != Diaja || target == null) return;
            var list = target.CurrentConditionList;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id == ShellCondition) { __state = list[i]; list.RemoveAt(i); return; }
        }
        catch (Exception e) { L("pre: " + e.Message); }
    }

    // (MainExecution's result tuple is not read: Harmony sees its eight-field Il2Cpp value tuple misaligned)
    private static void Post(CharacterParameterBase target, Condition __state)
    {
        try { if (__state != null) target.CurrentConditionList.Add(__state); }
        catch (Exception e) { L("post: " + e.Message); }
    }

    // the act's results, one per target, before FFV applies them
    private static void ResultsPost(BattleActData actData,
        Il2CppSystem.Collections.Generic.Dictionary<BattleUnitData, ICalcResult> __result)
    {
        var battleActData = actData; var ICalcResultDic = __result;
        try
        {
            if (battleActData?.abilityList == null || battleActData.abilityList.Count == 0 || ICalcResultDic == null) return;
            var ability = battleActData.abilityList[0];
            Touch(battleActData, ability, ICalcResultDic);
            Blade(battleActData, ability, ICalcResultDic);
            if (!Ours(ability)) return;
            L($"results for {ability.Id}: {ICalcResultDic.Count} target(s)");
            var user = battleActData.AttackUnitData?.BattleUnitDataInfo?.Parameter;
            if (user == null) return;
            int id = ability.Id;
            foreach (var kv in ICalcResultDic)
            {
                var target = kv.Key?.BattleUnitDataInfo?.Parameter;
                var r = kv.Value?.TryCast<CalcResult>();
                if (target == null || r == null) continue;
                if (Dia.Contains(id) && !IsUndead(target))
                {
                    r.value = 0; r.hitType = HitType.Miss; r.resultConditions?.Clear();
                    L($"{id}: target not undead, miss");
                }
                else if (id == Stun && target.ConfirmedLevel() >= user.ConfirmedLevel())
                {
                    r.value = 0; r.hitType = HitType.Miss; r.resultConditions?.Clear();
                    L($"{id}: target lv {target.ConfirmedLevel()} >= caster lv {user.ConfirmedLevel()}, miss");
                }
                else if (id == Kill && target.CurrentHP > 0 && target.CurrentHP * 4 < target.ConfirmedMaxHp()
                         && (r.hitType == HitType.Miss || !Has(r.resultConditions, KoCondition)))
                {
                    // Death immunity and the hit roll set aside: the result becomes a hit, and the target is brought to
                    // 0 HP, which FFV's own end-of-act check turns into KO (FFV re-checks immunity for an added KO)
                    r.hitType = HitType.Hit; r.missType = Last.Systems.CalcResult.MissType.Normal;
                    target.CurrentHP = 0;
                    L($"{id}: target below 25% hp, killed");
                }
                else if (id == Temper && Count(target.CurrentConditionList, FfiMagicRows.TemperCondition) >= 4)
                {
                    r.hitType = HitType.Miss; r.resultConditions?.Clear();
                    L($"{id}: temper already +60%, miss");
                }
            }
        }
        catch (Exception e) { L("results: " + e.Message); }
    }

    // FFI's touch status: an FFI monster (1000+) whose attack hits adds its status (monster attack_plus, FFV's condition
    // id from tools/monsters/gen.py) to the result, at TouchChance percent; FFV's engine does not read attack_plus
    private const int MonsterAttack = 381, TouchChance = 50;
    private static readonly System.Random _rng = new();
    private static void Touch(BattleActData act, Ability ability,
        Il2CppSystem.Collections.Generic.Dictionary<BattleUnitData, ICalcResult> results)
    {
        if (ability.Id != MonsterAttack || !GameContext.Ffi) return;
        var m = act.AttackUnitData?.TryCast<BattleEnemyData>()?.MonsterMaster;
        if (m == null || m.Id <= 1000 || m.AttackPlus <= 0) return;
        var c = Cond(m.AttackPlus);
        if (c == null) return;
        foreach (var kv in results)
        {
            var r = kv.Value?.TryCast<CalcResult>();
            var target = kv.Key?.BattleUnitDataInfo?.Parameter;
            if (r == null || target == null || r.value <= 0 || (r.hitType != HitType.Hit && r.hitType != HitType.Critical)) continue;
            if (Has(target.CurrentConditionList, c.Id) || _rng.Next(100) >= TouchChance) continue;
            if (r.resultConditions == null) r.resultConditions = new Il2CppSystem.Collections.Generic.List<Condition>();
            if (!Has(r.resultConditions, c.Id)) r.resultConditions.Add(c);
            L($"touch: monster {m.Id} adds condition {c.Id}");
        }
    }

    // Spellblade Dark / Hold (FfiMagicRows.Blades): a physical hit (type 4, system 3: Fight and the like) by a unit
    // whose active blade (MagicSwordConditionFunction.MsAbility) is one of ours adds blind (always) / paralysis
    // (HoldChance percent); FFV adds a blade's status in its own code by FFV ability id, so ours get nothing there
    private const int BlindCondition = 9, ParalyzeCondition = 8, HoldChance = 35;
    internal static int ActiveBlade(BattleUnitData unit)
    {
        var list = unit?.BattleUnitDataInfo?.BattleConditionFunction;
        if (list == null) return 0;
        for (int i = 0; i < list.Count; i++)
        {
            var ms = list[i]?.TryCast<MagicSwordConditionFunction>();
            if (ms?.MsAbility != null) return ms.MsAbility.Id;
        }
        return 0;
    }

    private static void Blade(BattleActData act, Ability ability,
        Il2CppSystem.Collections.Generic.Dictionary<BattleUnitData, ICalcResult> results)
    {
        if (ability.TypeId != 4 || ability.SystemId != 3 || act.AttackUnitData?.TryCast<BattlePlayerData>() == null) return;
        int blade = ActiveBlade(act.AttackUnitData);
        if (blade == 0 || blade < FfiMagicRows.Blades[0].Ability || blade > FfiMagicRows.Blades[^1].Ability) return;
        string name = "";
        foreach (var b in FfiMagicRows.Blades) if (b.Ability == blade) name = b.Name;
        int cond = name == "Dark" ? BlindCondition : name == "Hold" ? ParalyzeCondition : 0;
        if (cond == 0) return;
        var c = Cond(cond);
        if (c == null) return;
        foreach (var kv in results)
        {
            var r = kv.Value?.TryCast<CalcResult>();
            var target = kv.Key?.BattleUnitDataInfo?.Parameter;
            if (r == null || target == null || r.value <= 0 || (r.hitType != HitType.Hit && r.hitType != HitType.Critical)) continue;
            if (Has(target.CurrentConditionList, cond) || (cond == ParalyzeCondition && _rng.Next(100) >= HoldChance)) continue;
            if (r.resultConditions == null) r.resultConditions = new Il2CppSystem.Collections.Generic.List<Condition>();
            if (!Has(r.resultConditions, cond)) r.resultConditions.Add(c);
            L($"blade {name}: adds condition {cond}");
        }
    }

    private static bool IsUndead(CharacterParameterBase p)
    {
        var races = p.ConfirmedRaceList();
        if (races == null) return false;
        for (int i = 0; i < races.Count; i++) if (races[i] == UndeadRace) return true;
        return false;
    }

    private static int Count(Il2CppSystem.Collections.Generic.List<Condition> list, int id)
    {
        int n = 0;
        if (list != null) for (int i = 0; i < list.Count; i++) if (list[i].Id == id) n++;
        return n;
    }

    private static bool Has(Il2CppSystem.Collections.Generic.List<Condition> list, int id)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return true;
        return false;
    }

    private static Condition Cond(int id)
    {
        var d = MasterManager.Instance?.GetList<Condition>();
        return d != null && d.ContainsKey(id) ? d[id] : null;
    }
}
