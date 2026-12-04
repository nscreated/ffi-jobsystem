using System;
using System.Text;
using UnityEngine;
using Last.Management;

namespace FFV.FF1Mod;

// Read-only. Polls UserDataManager and logs the owned characters, party and corps
// whenever they change. Mode: Off | Log.
public class PartyDump : MonoBehaviour
{
    public PartyDump(IntPtr ptr) : base(ptr) { }

    internal static string Mode = "Log";
    private static string _last = "";
    private float _next;

    private void Update()
    {
        if (Mode != "Log") return;
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        try { Scan(); }
        catch (Exception e)
        {
            Plugin.L.LogError($"[PARTY] scan error: {e.Message}");
            _next = Time.unscaledTime + 30f;
        }
    }

    private static void Scan()
    {
        var udm = UserDataManager.Instance();
        if (udm == null) return;
        var list = udm.OwnedCharacterList;
        if (list == null || list.Count == 0) return;

        var sb = new StringBuilder();
        sb.AppendLine($"owned={list.Count} map={udm.CurrentMapId} gil={udm.OwendGil}");
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c == null) continue;
            sb.Append($"  [{i}] id={c.Id} status={c.characterStatusId} job={c.JobId} name='{c.Name}' exp={c.CurrentExp}");
            var p = c.Parameter;
            if (p != null)
            {
                sb.Append($" | lv={p.ConfirmedLevel()} hp={p.ConfirmedMaxHp()} mp={p.ConfirmedMaxMp()}");
                sb.Append($" | NATURAL hp={p.NaturalMaxHp()} mp={p.NaturalMaxMp()} equipHp={p.EquipMaxHp} equipMp={p.EquipMaxMp} addHp={p.AddtionalMaxHp} addMp={p.AddtionalMaxMp}");
                sb.Append($" | natural str={p.NaturalPower()} vit={p.NaturalVitality()} agi={p.NaturalAgility()}");
                sb.Append($" int={p.NaturalIntelligence()} spi={p.NaturalSpirit()} mag={p.NaturalMagic()} luck={p.NaturalLuck()}");
                sb.Append($" | atk={p.ConfirmedAttack()} def={p.ConfirmedDefense()} acc={p.ConfirmedAccuracyRate()} eva={p.ConfirmedEvasionRate()}");
            }
            sb.AppendLine();
            try
            {
                var cmds = c.CommandList;
                var ids = new StringBuilder();
                if (cmds != null)
                    for (int k = 0; k < cmds.Count; k++) ids.Append(cmds[k].PrimaryKey()).Append(' ');
                sb.AppendLine($"      commands: {ids}| equipSlots={(c.EquipmentData != null ? c.EquipmentData.Count : -1)} jobs={(c.OwnedJobDataList != null ? c.OwnedJobDataList.Count : -1)}");
            }
            catch (Exception e) { sb.AppendLine($"      (detail error: {e.Message})"); }
        }

        try
        {
            var party = udm.GetPartyMemberData();
            sb.Append("  party: ");
            if (party != null) for (int i = 0; i < party.Count; i++) sb.Append($"{party[i].Id} ");
            sb.AppendLine();
            var corps = udm.corpsList;
            sb.Append("  corps: ");
            if (corps != null) for (int i = 0; i < corps.Count; i++) sb.Append($"{corps[i].Id}->{corps[i].CharacterId} ");
            sb.AppendLine();
        }
        catch (Exception e) { sb.AppendLine($"  (party/corps error: {e.Message})"); }

        var text = sb.ToString();
        if (text == _last) return;
        _last = text;
        Plugin.L.LogInfo("[PARTY] change detected:\n" + text.TrimEnd());
    }
}
