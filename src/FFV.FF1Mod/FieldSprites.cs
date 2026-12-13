using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Unity.IL2CPP;
using Last.Entity.Field;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Field (walking) sprite of the party member FFV shows (the leader; L1/R1 cycles it) when that member is a
// new character (status 7..11): its job's FFI / FFIII field sprite from ff1-cache (NewCharacters.FieldGroup). Route (recon,
// docs/ENGINE-NOTES.md section 7): FieldPlayer.SpriteAnimLastField.SetupSpritesAnim(Dictionary<string, Sprite>,
// its AnimAssetDatas, no custom anims) with every pose name of FFV's atlas mapped to a cache sprite; FFV's
// atlas and files are untouched. FFV rebuilds the player on map loads, so a watcher re-applies whenever the
// renderer shows a sprite that is not ours, or the shown member / its job changed. Active with Roster = New.
internal sealed class FieldSprites : MonoBehaviour
{
    private const string Tag = "FFC_";   // name prefix of our field sprites
    private FieldPlayer _player;
    private SpriteRenderer _renderer;
    private string _applied;             // "status:job" handled for _player
    private bool _keepFfv;               // that member keeps FFV's sprite
    private Last.Map.FieldController _fc;
    private string _group;               // the FFI sprite set the player got (null: FFV's own)

    internal static void Start()
    {
        if (!NewCharacters.On) return;
        try { IL2CPPChainloader.AddUnityComponent<FieldSprites>(); }
        catch (Exception e) { Plugin.L.LogError("[FIELDSPR] could not start: " + e); }
    }

    // LateUpdate: after FFV's own Update in the same frame, so FFV's sprite is replaced before rendering.
    public void LateUpdate()
    {
        try
        {
            if (_player == null)
            {
                if (Time.frameCount % 15 != 0) return;
                _player = UnityEngine.Object.FindObjectOfType<FieldPlayer>();
                _renderer = null;
                _applied = null;
                _keepFfv = false;
                _fc = null;
                _group = null;
                if (_player == null) return;
            }
            if (_renderer == null) _renderer = _player.GetComponentInChildren<SpriteRenderer>();
            if (_fc == null) _fc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
            var cur = _renderer != null ? _renderer.sprite : null;
            if (cur == null) return;

            bool ours = cur.name.StartsWith(Tag);
            StandIn();
            if (Riding(_fc)) return;                                 // a vehicle's sprite: FFV's own (ship, airship)

            var (status, job) = Shown(_fc);
            string key = $"{status}:{job}:{NewCharacters.Promoted}";
            if (key == _applied && (ours || _keepFfv)) return;
            _applied = key;
            _keepFfv = true;                                         // FFV's own sprite for this member / job
            if (status < NewCharacters.FirstStatus) return;
            var group = NewCharacters.FieldGroup(job);
            if (group == null) return;
            if (!Apply(_player, group)) { _applied = null; return; }  // not ready yet: retry
            _keepFfv = false;
            _group = group;
            Plugin.L.LogInfo($"[FIELDSPR] f{Time.frameCount} shown s{status} j{job} -> {group} (was showing '{cur.name}')");
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[FIELDSPR] " + e);
            _player = null;
        }
    }

    // While an event script runs (FFI's opening ends with one), FFV hides the player and shows a stand-in,
    // a ResidentPartyEntity at the player's position (the script's entity -1001), with FFV's default sprite:
    // it gets the player's FFI sprite too (checked every frame around the opening's end, else every 15).
    private void StandIn()
    {
        int every = Opening.Playing || Opening.EndedAgo() < 5f ? 1 : 15;   // every frame around the opening's end
        if (_group == null || _keepFfv || Time.frameCount % every != 0) return;
        foreach (var e in UnityEngine.Object.FindObjectsOfType<FieldNonPlayer>())
        {
            if (e == null || !e.gameObject.activeInHierarchy || !e.gameObject.name.StartsWith("ResidentPartyEntity")) continue;
            var r = e.GetComponentInChildren<SpriteRenderer>();
            if (r == null || r.sprite == null || r.sprite.name.StartsWith(Tag)) continue;
            if (Apply(e, _group)) Plugin.L.LogInfo($"[FIELDSPR] f{Time.frameCount} stand-in {e.gameObject.name} -> {_group} (was showing '{r.sprite.name}')");
        }
    }

    // In a vehicle (or boarding: -1) the player shows the vehicle's sprite; walking is transportation 1. Back on foot
    // the renderer shows FFV's walking sprite again, not ours, and the watcher re-applies.
    private static bool Riding(Last.Map.FieldController fc)
    {
        try { var t = fc?.Last_Map_IEntityAccessor_GetCurrentTransportation(); return t != null && t.id != 1; }
        catch { return false; }
    }

    // The party member FFV shows (L1/R1 cycles it): FieldController.GetPickupCharacterCorpsId() = party slot
    // index -> that owned character's status and job. FFV's cast -> status < 7 (keep FFV's sprite).
    // (The player's AssetStructure.AssetId stays at the first member's id and does not follow L1/R1.)
    private static (int status, int job) Shown(Last.Map.FieldController fc)
    {
        var u = UserDataManager.Instance();
        var corps = u?.corpsList;
        var list = u?.OwnedCharacterList;
        if (fc == null || corps == null || list == null || corps.Count == 0) return (0, 0);
        int slot = fc.GetPickupCharacterCorpsId();
        if (slot < 0 || slot >= corps.Count) slot = 0;
        int id = corps[slot].CharacterId;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].Id == id) return (list[i].characterStatusId, list[i].JobId);
        return (0, 0);
    }

    private static bool Apply(FieldCharaEntity p, string group)
    {
        var an = p.SpriteAnimLastField;
        var names = an?.spriteModel?.cashSpriteList;
        if (an == null || names == null || names.Count == 0) return false;
        var game = group.Substring(3, 3);
        var dir = Path.Combine(CacheSprites.CacheRoot, "chara", game, group);
        if (!Directory.Exists(dir)) { Plugin.L.LogWarning($"[FIELDSPR] missing {dir} (run the extractor)"); return false; }

        var keys = new List<string>();
        foreach (var kv in names) keys.Add(kv.Key);
        var dic = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
        foreach (var k in keys)
        {
            var s = Pose(dir, k);
            if (s != null) dic.Add(k, s);
        }
        if (dic.Count == 0) return false;
        an.SetupSpritesAnim(dic, an.animAsset, new Il2CppSystem.Collections.Generic.List<AnimAssetData>());
        p.UpdateSprite(true);
        return true;
    }

    // FFV pose name -> the cache sprite: same name, else an alias, else a walk / standing pose that faces
    // the same way (…L_ = side, …B_ = back).
    private static Sprite Pose(string dir, string pose)
    {
        foreach (var name in Candidates(pose))
        {
            var s = CacheSprites.LoadPng(Path.Combine(dir, name + ".png"), Tag + name);
            if (s != null) return s;
        }
        return null;
    }

    private static IEnumerable<string> Candidates(string pose)
    {
        yield return pose;
        if (pose.StartsWith("RightHandUp")) yield return pose.Replace("RightHandUpB", "HandUp").Replace("RightHandUp", "HandUp");
        if (pose.StartsWith("HandUp")) yield return pose.Replace("HandUpB", "RightHandUp").Replace("HandUp", "RightHandUp");
        var core = pose.Length > 3 ? pose.Substring(0, pose.Length - 3) : pose;   // drop "_00"
        if (core.EndsWith("L") || pose.StartsWith("Look") && core.EndsWith("Left")) yield return "WalkL_00";
        if (core.EndsWith("B")) yield return "WalkB_00";
        if (pose.StartsWith("Down")) yield return "Down_00";
        yield return "Default_00";
    }
}
