using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Last.Data.Master;
using Last.Management;

namespace FFV.FF1Mod;

// Sub-milestone 2: six new characters (character_status 7..12), no canon names, one per starting job
// (docs/JOB-PROGRESSION-SPEC.md). All share Bartz's level-1 base row (user decision: identical base; jobs
// differentiate them). The battle sprite follows the job: FFI / FFIII groups from ff1-cache (CacheSprites),
// FFV's own sprite for Samurai, Dancer and Mime. Field sprite: Bartz's for now (not yet replaced).
// Switch [NewGame] Roster = New | FFV (default New since sub-milestone 3; FFV = the old Bartz..Krile roster). Rows are added once, before the party menu opens.
internal static class NewCharacters
{
    internal static ConfigEntry<string> Roster;
    internal static bool On => Roster != null && Roster.Value == "New";

    internal const int FirstStatus = 7, Count = 6;
    private const int RowBase = 133;
    // Own field_character_asset row per new character (FFV uses ids 1..39; its status 6 does the same: own
    // row, Bartz's atlas), so the field player's AssetId tells which character FFV is showing (L1/R1 cycles it).
    internal const int FieldAssetBase = 1000;   // id = 1000 + status   // FFV uses intermediate_growth_curve / character_asset ids 1..132

    // Bartz's character_status row (FFV master data), cloned per new character.
    private const int CommandId1 = 34;   // column index of command_id1 (command_id1..6 = 34..39)
    private const string BartzRow =
        "1,1,1,1,0,1,1,MSG_CHAR_NAME_06,2,0,0,0,0,0,0,0,0,0,0,4,3,1,0,0,1,0,0,0,0,0,0,0,0,1,1,39,31,3,0,0,77,59,213,176,177,0,0,0,1";

    // Starting jobs in FFI's class-grid order: Knight, Thief, Monk / Red Mage, White Mage, Black Mage.
    internal static readonly (int Job, string JobName, string Desc)[] Starting =
    {
        // Descriptions: FFI's class texts (MSG_JOB_INF_01..06) for the matching FFI classes.
        (7, "Knight",     "Can use a wide array of weapons and armor."),
        (2, "Thief",      "Nimbly runs circles around opponents."),
        (3, "Monk",       "Specializes in bare-knuckled attacks."),
        (4, "Red Mage",   "Proficient in both black and white magic."),
        (5, "White Mage", "Supports the party with white magic."),
        (6, "Black Mage", "Damages opponents with black magic."),
    };

    // FFV job id -> battle sprite group (spec section 4; null = keep FFV's sprite).
    private static readonly Dictionary<int, string> JobSprite = new()
    {
        [1] = "bc_ff3_p022_c00",   // Freelancer  <- FFIII Onion Knight
        [2] = "bc_ff1_p002",       // Thief
        [3] = "bc_ff1_p003",       // Monk
        [4] = "bc_ff1_p004",       // Red Mage
        [5] = "bc_ff1_p005",       // White Mage
        [6] = "bc_ff1_p006",       // Black Mage
        [7] = "bc_ff1_p001",       // Knight      <- FFI Warrior (Knight after promotion: later)
        [8] = "bc_ff1_p008",       // Ninja
        [9] = "bc_ff3_p013",       // Ranger
        [10] = "bc_ff3_p015",      // Geomancer
        [11] = "bc_ff3_p016",      // Dragoon
        [12] = "bc_ff3_p018",      // Bard
        [13] = "bc_ff3_p020",      // Summoner    <- FFIII Evoker
        [14] = "bc_ff3_p017",      // Berserker   <- FFIII Viking
        [16] = "bc_ff3_p012",      // Time Mage   <- FFIII Magus
        [17] = "bc_ff3_p014",      // Chemist     <- FFIII Scholar
        [19] = "bc_ff3_p011",      // Blue Mage   <- FFIII Devout
        [20] = "bc_ff3_p019",      // Mystic Knight <- FFIII Dark Knight
        [21] = "bc_ff3_p017",      // Beastmaster <- FFIII Viking
    };

    // Field (walking) sprite group for a job: the battle group's mo_ twin (FFIII swaps Ranger/Scholar
    // field bundles); null = keep FFV's (Samurai, Dancer, Mime).
    internal static string FieldGroup(int job)
    {
        if (job == 9) return "mo_ff3_p014_c00";    // Ranger
        if (job == 17) return "mo_ff3_p013_c00";   // Chemist <- Scholar
        if (!JobSprite.TryGetValue(job, out var g)) return null;
        g = "mo_" + g.Substring(3);
        return g.EndsWith("_c00") ? g : g + "_c00";
    }

    private static bool _done;

    internal static void Bind(ConfigFile cfg)
    {
        Roster = cfg.Bind("NewGame", "Roster", "New",
            new ConfigDescription(
                "New = the party menu offers six new characters (one per starting job, FFI/FFIII sprites per job) " +
                "instead of FFV's cast. FFV = Bartz, Lenna, Galuf, Faris, Krile.",
                new AcceptableValueList<string>("FFV", "New")));
    }

    internal static int StatusFor(int slot) => FirstStatus + slot;

    // Adds the rows and registers the sprites; safe to call more than once.
    internal static bool Ensure()
    {
        if (_done) return true;
        try
        {
            var mm = MasterManager.Instance;
            var cs = mm.GetList<CharacterStatus>();
            var ig = mm.GetList<IntermediateGrowthCurve>();
            var ca = mm.GetList<CharacterAsset>();
            var fa = mm.GetList<FieldCharacterAsset>();
            int sprites = 0;
            var groups = new HashSet<string>(JobSprite.Values);
            foreach (var g in groups) if (CacheSprites.RegisterBattleGroup(g)) sprites++;

            for (int i = 0; i < Count; i++)
            {
                int status = FirstStatus + i, rowBase = RowBase + i * 22, fieldId = FieldAssetBase + status;
                if (!fa.ContainsKey(fieldId))
                {
                    var b = fa[1];   // Bartz
                    fa.Add(fieldId, new FieldCharacterAsset($"{fieldId},{status},{b.AssetName},{b.ShadowType},{b.ShadowName}"));
                }
                if (!cs.ContainsKey(status))
                {
                    var p = BartzRow.Split(',');
                    p[0] = status.ToString();                     // id
                    p[5] = rowBase.ToString();                    // growth_curve_group_id -> own job-1 row
                    p[6] = Starting[i].Job.ToString();            // job_id
                    p[p.Length - 1] = status.ToString();          // character_asset_id
                    // command_id1..4 = Attack, 39 Reveal, 31 Release, Items in Bartz's row: our characters get
                    // Attack and Items only (the stray 39 / 31 were hidden by FFV's release conditions; MASTER-PLAN 2.5)
                    p[CommandId1 + 1] = "0";
                    p[CommandId1 + 2] = "0";
                    cs.Add(status, new CharacterStatus(string.Join(",", p)));
                }
                for (int job = 1; job <= 22; job++)
                {
                    int id = rowBase + job - 1;
                    if (!ig.ContainsKey(id))
                    {
                        var src = ig[job];   // Bartz rows 1..22 = (1, job)
                        ig.Add(id, new IntermediateGrowthCurve($"{id},{status},{job},{src.GrowthCurveGroupId},{src.ExpTableGroupId}"));
                    }
                    if (!ca.ContainsKey(id))
                    {
                        var src = ca[job];   // Bartz rows 1..22 = (1, job)
                        string name = JobSprite.TryGetValue(job, out var g) && groups.Contains(g) ? g : src.AssetName;
                        ca.Add(id, new CharacterAsset($"{id},{status},{job},{src.AssetType},{name},{src.SizeType},{fieldId}"));
                    }
                }
            }
            // FFV builds its (status, job) -> sprite-group table once; rebuild it so the new rows are seen.
            Last.Data.CharacterAssetNameProvider.Reset();
            Last.Data.CharacterAssetNameProvider.SetupAssetNames();
            string chk = Last.Data.CharacterAssetNameProvider.GetAssetName(mm, FirstStatus, Starting[0].Job);
            Plugin.L.LogInfo($"[NEWCHAR] status {FirstStatus}..{FirstStatus + Count - 1} added; {sprites}/{groups.Count} sprite groups; " +
                             $"asset({FirstStatus}, {Starting[0].Job}) = '{chk}'");
            _done = true;
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[NEWCHAR] failed: " + e);
            return false;
        }
    }
}
