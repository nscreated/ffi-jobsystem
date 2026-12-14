using System.Linq;

namespace FFV.FF1Mod;

// Spellblade as FFV does it (user decision 2026-12-13; source: the fandom page "Spellblade (Final Fantasy V)"):
// a blade is never bought. It joins the !Spellblade list when the party gets its white or black spell. FFV links
// the two in MagicSwordData.magicSwordIdList (spell content -> blade content, 18 pairs, Fire 392 -> 356); the
// engine's UpdateOwnedData runs on every content gained. Our blades (Dark, Hold, Quake: FfiMagicRows.Blades) are
// linked to the FFI spells of the same name while the game is FFI, and taken out again otherwise.
internal static class FfiSpellblade
{
    private static bool _added, _tested;
    private static void L(string s) => Plugin.L.LogInfo("[BLADE] " + s);

    private static (int Spell, int Blade)[] Links() =>
        FfiMagicRows.Blades.Select(b => (FfiMagicRows.Spells.FirstOrDefault(s => s.Name == b.Name).Content, b.Content))
            .Where(x => x.Item1 > 0).ToArray();

    internal static void Sync()
    {
        if (AutoTest.On) TestOwned();
        bool ffi = GameContext.Ffi && FfiMagic.On;
        if (ffi == _added) return;
        var data = Serial.ProviderManager.instance?.MagicSwordProvider?.serialData?.TryCast<Serial.FF5.Management.MagicSwordData>();
        var dict = data?.magicSwordIdList;
        if (dict == null || dict.Count == 0) return;
        int n = 0;
        foreach (var (spell, blade) in Links())
        {
            if (ffi && !dict.ContainsKey(spell)) { dict[spell] = blade; n++; }
            if (!ffi && dict.ContainsKey(spell) && dict[spell] == blade) { dict.Remove(spell); n++; }
        }
        _added = ffi;
        L($"{(ffi ? "linked" : "unlinked")} {n} blades to their spells (FFV's table: {dict.Count})");
        // saves from before: a party that owns the spell gets the blade now
        if (ffi) Grant();
    }

    // the party owns a linked spell but not its blade (a save from before the link, or spells given in a test)
    private static void Grant()
    {
        var owned = Last.Management.UserDataManager.Instance()?.OwnedMagicList;
        if (owned == null) return;
        var udc = new Last.Management.UserDataClient();
        int n = 0;
        foreach (var (spell, blade) in Links())
            if (owned.Contains(spell) && !owned.Contains(blade)) { udc.AddOwnedMagic(blade); n++; }
        if (n > 0) { new Last.Management.OwnedCharacterClient().UpdateOwnedMagicFromHisotry(); L($"granted {n} blades for spells already owned"); }
    }

    // test log: which blades the party owns, a few seconds into the map
    private static float _at = -1;
    private static void TestOwned()
    {
        if (_tested) return;
        var owned = Last.Management.UserDataManager.Instance()?.OwnedMagicList;
        if (owned == null || owned.Count == 0) return;
        if (_at < 0) { _at = UnityEngine.Time.time + 8; return; }
        if (UnityEngine.Time.time < _at) return;
        _tested = true;
        Log(owned, "before grant");
        Grant();
        Log(owned, "after");
    }

    private static void Log(Il2CppSystem.Collections.Generic.HashSet<int> owned, string when)
    {
        var list = new System.Collections.Generic.List<string>();
        foreach (var (spell, blade) in Links().Concat(new[] { (392, 356), (377, 360) }))
            list.Add($"{spell}:{(owned.Contains(spell) ? "own" : "-")}>{blade}:{(owned.Contains(blade) ? "own" : "-")}");
        L($"test ({when}): spell>blade {string.Join(" ", list)}");
    }
}
