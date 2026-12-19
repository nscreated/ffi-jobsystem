using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using BepInEx.Unity.IL2CPP;
using Last.Entity.Field;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Field (walking) sprite of the party member FFV shows (the leader; L1/R1 cycles it) when that member is a
// new character (status 7..11): its job's FFI / FFIII field sprite from ff1-cache (NewCharacters.FieldGroup). Route (recon,
// docs/ENGINE-NOTES.md section 7): FieldPlayer.SpriteAnimLastField.SetupSpritesAnim(Dictionary<string, Sprite>,
// its AnimAssetDatas, FFI's animations it lacks as custom anims) with every pose name of FFV's atlas mapped to a cache sprite; FFV's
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
    private string _shown;               // the set the player shows now (_group, or the canoe's)
    private readonly List<(SpriteRenderer r, string group)> _standIns = new();   // the stand-ins' body / head renderers, each with its member's group
    private readonly List<SpriteRenderer> _parts = new();      // the player's (VisualInstanceBody / Head)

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
                StandIn();                                           // in an event after a map load the player is hidden
                Swap();
                if (Time.frameCount % 15 != 0) return;
                _player = Field.Player;
                _renderer = null;
                _applied = null;
                _keepFfv = false;
                _fc = null;
                _group = null;
                _shown = null;
                if (_player == null) return;
            }
            if (_renderer == null)
            {
                _renderer = _player.GetComponentInChildren<SpriteRenderer>();
                Parts(_player, _parts);
            }
            if (_fc == null) _fc = Field.Controller;
            var cur = _renderer != null ? _renderer.sprite : null;
            if (cur == null) return;

            bool ours = cur.name.StartsWith(Tag);
            StandIn();
            Swap();
            Parked();
            int ride = RidingId(_fc);
            if (ride != 1)                                           // in a vehicle (or boarding: -1)
            {
                var vg = VehicleGroup(ride);
                if (vg != null) foreach (var r in _parts) Swap(r, vg);
                if (ride == FfiVehicles.Airship && vg != null) AirshipShadow(vg);
                return;
            }

            var (status, job) = Shown(_fc);
            bool canoe = InCanoe(_player);
            string key = $"{status}:{job}:{NewCharacters.Promoted}:{canoe}";
            if (key == _applied && (ours || _keepFfv)) return;
            // applied, yet FFV's frame shows: a scene's own animation holds a frame of FFV's sheet (sc_e_0046's
            // "\rbow" ends on Default_01, played once): Apply cannot replace a held frame: when
            // FFV's frame is still there right after an Apply, swap frames by name instead (until the next one is ours)
            if (key == _applied && _shown != null && Time.frameCount - _appliedAt <= 3) { foreach (var r in _parts) Swap(r, _shown); _appliedAt = Time.frameCount; return; }
            _applied = key;
            _keepFfv = true;                                         // FFV's own sprite for this member / job
            _shown = null;
            var group = canoe ? CanoeGroup : status < NewCharacters.FirstStatus ? null : NewCharacters.FieldGroup(job);
            if (group == null) return;
            if (!Apply(_player, group)) { _applied = null; return; }  // not ready yet: retry
            _keepFfv = false;
            _appliedAt = Time.frameCount;
            _shown = group;
            if (!canoe) _group = group;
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
    // After a battle or map load inside an event (FFI's pirates: sc_e_0009_2) the player is hidden, so FindObjectOfType
    // does not find it and _group is unknown: the stand-in then gets the shown member's sprite directly.
    private void StandIn()
    {
        if (_player != null && _keepFfv) return;
        var fc = _fc ?? Field.Controller;
        var resident = fc?.residentPartyEntityList;
        if (resident == null) return;
        if (resident.Pointer != _residentList) { _residentList = resident.Pointer; _standInApplied.Clear(); _standInCount = -1; }
        // every frame, through FieldController's own list (cheap): a member who appears and walks out of the
        // leader (the party forming up) gets its sprite on its first frame, not at the next scan
        bool changed = false;
        int active = 0;
        for (int i = 0; i < resident.Count; i++)
        {
            var e = resident[i];
            if (e == null || !e.gameObject.activeInHierarchy) continue;
            active++;
            var r = e.GetComponentInChildren<SpriteRenderer>();
            // once per stand-in: afterwards FFV's own poses (the fanfare's RightHandUp) are Swap's job, per frame
            if (_standInApplied.Contains(e.Pointer)) continue;
            if (r == null || r.sprite == null || r.sprite.name.StartsWith(Tag)) continue;
            // the stand-in of party member i (the script's entity -1001 - i): residentPartyEntityList is in party order
            var (status, job) = Member(i);
            var group = status < NewCharacters.FirstStatus ? null : NewCharacters.FieldGroup(job);
            if (group == null) continue;
            if (Apply(e, group))
            {
                changed = true;
                _standInApplied.Add(e.Pointer);
                Plugin.L.LogInfo($"[FIELDSPR] f{Time.frameCount} stand-in {e.gameObject.name} (member {i + 1}) -> {group} (was showing '{r.sprite.name}'{(_player == null ? ", player hidden" : "")})");
            }
        }
        if (!changed && active == _standInCount) return;
        _standInCount = active;
        _standIns.Clear();
        for (int i = 0; i < resident.Count; i++)
        {
            var e = resident[i];
            if (e == null || !e.gameObject.activeInHierarchy) continue;
            var (status, job) = Member(i);
            var group = status < NewCharacters.FirstStatus ? null : NewCharacters.FieldGroup(job);
            if (group == null) continue;
            var parts = new List<SpriteRenderer>();
            Parts(e, parts);
            foreach (var p in parts) _standIns.Add((p, group));
        }
    }

    private int _standInCount = -1;
    private int _appliedAt = -100;                                    // the frame of the player's last Apply
    private IntPtr _residentList;                                   // the map's residentPartyEntityList (a new map: a new list)
    private readonly HashSet<IntPtr> _standInApplied = new();

    // party member slot (corpsList order) -> that owned character's status and job
    private static (int status, int job) Member(int slot)
    {
        var u = UserDataManager.Instance();
        var corps = u?.corpsList;
        var list = u?.OwnedCharacterList;
        if (corps == null || list == null || slot < 0 || slot >= corps.Count) return (0, 0);
        int id = corps[slot].CharacterId;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].Id == id) return (list[i].characterStatusId, list[i].JobId);
        return (0, 0);
    }

    // FFV's own event animations (the fanfare's celebration: RightHandUp / LookDown / Default_01 on the stand-in)
    // put FFV's sprites back on the renderer between our re-applies: every frame, after FFV's update, a sprite
    // that is not ours becomes our sprite of the same pose (cached by file, so a lookup)
    private void Swap()
    {
        if (_shown != null && !Riding(_fc)) foreach (var r in _parts) Swap(r, _shown);
        foreach (var (r, g) in _standIns) Swap(r, g);
    }

    // An entity draws with two renderers, VisualInstanceBody and VisualInstanceHead (FFV's fanfare shows Bartz's
    // head on the second when only the first is replaced); the shadow is left alone
    private static void Parts(Component e, List<SpriteRenderer> into)
    {
        into.Clear();
        foreach (var r in e.GetComponentsInChildren<SpriteRenderer>(true))
            if (r != null && r.gameObject.name.StartsWith("VisualInstance")) into.Add(r);
    }

    private static void Swap(SpriteRenderer r, string group)
    {
        if (r == null || r.sprite == null || !r.gameObject.activeInHierarchy) return;
        var name = r.sprite.name;
        if (name.StartsWith(Tag)) return;
        if (name.EndsWith("(Clone)")) name = name.Substring(0, name.Length - 7);
        var s = Pose(Path.Combine(CacheSprites.CacheRoot, "chara", group.Substring(3, 3), group), name);
        if (s != null) r.sprite = s;
    }

    // FFI's canoe (mo_ff1_v102_c00, FFI's transportation 2 asset 14): FFI's rivers are walkable with the canoe
    // (FfiVehicles.Transport), so on a river cell of FFI's world map the party shows the canoe instead
    private const string CanoeGroup = "mo_ff1_v102_c00";
    private static bool InCanoe(FieldPlayer p)
    {
        if (!FfiMaps.On) return false;
        try { return UserDataManager.Instance().CurrentMapId == WorldMap.MapId && FfiVehicles.OnRiver(p.transform.localPosition); }
        catch { return false; }
    }

    // In a vehicle (or boarding: -1) the player shows the vehicle's sprite; walking is transportation 1. Back on foot
    // the renderer shows FFV's walking sprite again, not ours, and the watcher re-applies.
    private static bool Riding(Last.Map.FieldController fc) => RidingId(fc) != 1;
    private static int RidingId(Last.Map.FieldController fc)
    {
        try { var t = fc?.Last_Map_IEntityAccessor_GetCurrentTransportation(); return t == null ? 1 : t.id; }
        catch { return 1; }
    }

    // FFI's ship and airship (FFI's transportation rows 3 / 4: field_character_asset 15 / 13) in place of FFV's
    // pirate ship / airship sprites our rows 1004 / 1003 name: on the player while riding, and on the parked
    // vehicles of FFI's world map (matched to the owned-vehicle list by tile), swapped by pose name every frame
    private const string ShipGroup = "mo_ff1_v008_c00", AirshipGroup = "mo_ff1_v001_c00";
    private static string VehicleGroup(int id) =>
        !FfiMaps.On ? null : id == FfiVehicles.Ship ? ShipGroup : id == FfiVehicles.Airship ? AirshipGroup : null;

    // Flying, FFV draws the airship's shadow on the ground with a separate entity of the bird's-eye camera rig
    // (BirdView/AirShipShadowSprite: its renderer VisualInstance shows Shadow_00..02 of the airship's set): FFI's
    // airship set has the same three frames
    private readonly List<SpriteRenderer> _shadow = new();
    private Transform _shadowRoot;
    private float _shadowFind;
    private void AirshipShadow(string group)
    {
        // found once and kept (a scene search is slow); a new map makes a new one
        if (_shadowRoot == null)
        {
            _shadow.Clear();
            if (Time.unscaledTime < _shadowFind) return;
            _shadowFind = Time.unscaledTime + 0.1f;
            _shadowRoot = GameObject.Find("AirShipShadowSprite")?.transform;
            if (_shadowRoot == null) return;
        }
        if (_shadow.Count == 0 || Time.frameCount % 30 == 0) Parts(_shadowRoot, _shadow);
        foreach (var r in _shadow)
        {
            Swap(r, group);
            if (!_shadowLogged && r != null && r.sprite != null && r.sprite.name.StartsWith(Tag))
            {
                _shadowLogged = true;
                Plugin.L.LogInfo($"[FIELDSPR] airship shadow -> {group} {r.sprite.name}");
            }
        }
    }
    private static bool _shadowLogged;

    private readonly List<(SpriteRenderer r, string group)> _parked = new();
    private readonly HashSet<int> _parkedSeen = new();
    private void Parked()
    {
        if (!FfiMaps.On) return;
        if (Time.frameCount % 15 == 0)
        {
            _parked.Clear();
            int map = -1;
            try { map = UserDataManager.Instance().CurrentMapId; } catch { }
            if (map == WorldMap.MapId)
            {
                // the vehicles are resident characters (not in the map's entityList)
                var all = Field.Controller?.residentCharaEntityList;
                if (all != null) foreach (var kv in all)
                {
                    var e = kv.Value;
                    if (e == null || !e.gameObject.activeInHierarchy || e.transform.localPosition.x > 10000) continue;
                    if (e.Property?.TryCast<Last.Map.PropertyTransportation>() == null) continue;
                    var g = VehicleGroup(FfiVehicles.ParkedAt(e.transform.localPosition));
                    if (_parkedSeen.Add(e.GetInstanceID()))
                        Plugin.L.LogInfo($"[FIELDSPR] vehicle entity {e.gameObject.name} at {e.transform.localPosition} tile {FfiVehicles.Tile(e.transform.localPosition)} -> {g ?? "not ours"}");
                    if (g == null) continue;
                    var parts = new List<SpriteRenderer>();
                    Parts(e, parts);
                    foreach (var r in parts) _parked.Add((r, g));
                }
            }
        }
        foreach (var (r, g) in _parked) Swap(r, g);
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
        an.SetupSpritesAnim(dic, WithFfiAnims(an.animAsset, dir, dic), new Il2CppSystem.Collections.Generic.List<AnimAssetData>());
        p.UpdateSprite(true);
        return true;
    }

    // FFI's own party animations that FFV's asset lacks (front_stop, right_hand_up, banzai, look_down,
    // crystal_revival...: FFI's scenes play them, and a PlayAnim on a name the entity does not have stops the
    // scene: Marilith's ended after the crystal) -> a copy of the entity's AnimAssetDatas with them added, from the
    // group's anim_info.json, their frames' sprites added to the sprite dictionary under FFI's names. Not as
    // custom anims: a scene's script replaces those with its own Animations list when it starts.
    private static AnimAssetDatas WithFfiAnims(AnimAssetDatas asset, string dir,
        Il2CppSystem.Collections.Generic.Dictionary<string, Sprite> dic)
    {
        if (asset?.animation == null) return asset;
        var extra = CustomAnims(asset, dir, dic);
        if (extra.Count == 0) return asset;
        var all = new Il2CppReferenceArray<AnimAssetData>(asset.animation.Length + extra.Count);
        for (int i = 0; i < asset.animation.Length; i++) all[i] = asset.animation[i];
        for (int i = 0; i < extra.Count; i++) all[asset.animation.Length + i] = extra[i];
        return new AnimAssetDatas { animation = all, shader_type = asset.shader_type };
    }

    private static readonly Dictionary<string, JsonArray> _animInfo = new();
    private static Il2CppSystem.Collections.Generic.List<AnimAssetData> CustomAnims(AnimAssetDatas asset, string dir,
        Il2CppSystem.Collections.Generic.Dictionary<string, Sprite> dic)
    {
        var list = new Il2CppSystem.Collections.Generic.List<AnimAssetData>();
        try
        {
            if (!_animInfo.TryGetValue(dir, out var anims))
            {
                var f = Path.Combine(dir, "anim_info.json");
                anims = File.Exists(f) ? JsonNode.Parse(File.ReadAllText(f))?["animation"] as JsonArray ?? new JsonArray() : new JsonArray();
                _animInfo[dir] = anims;
            }
            var have = new HashSet<string>();
            if (asset?.animation != null) foreach (var a in asset.animation) if (a != null) have.Add(a.name);
            foreach (var node in anims)
            {
                var name = (string?)node?["name"];
                if (name == null || have.Contains(name) || node!["frames"] is not JsonArray frames || frames.Count == 0) continue;
                var arr = new Il2CppReferenceArray<AnimAssetFrameData>(frames.Count);
                for (int i = 0; i < frames.Count; i++)
                {
                    var fr = frames[i]!;
                    var sn = (string?)fr["sprite_name"] ?? "Default_00";
                    if (!dic.ContainsKey(sn)) { var sp = Pose(dir, sn); if (sp != null) dic.Add(sn, sp); }
                    arr[i] = new AnimAssetFrameData
                    {
                        sprite_name = sn,
                        offsetx = (float?)fr["offsetx"] ?? 0f,
                        offsety = (float?)fr["offsety"] ?? 0f,
                        alpha = (float?)fr["alpha"] ?? 1f,
                        rgb = Color.white,
                        flip = (bool?)fr["flip"] ?? false,
                    };
                }
                list.Add(new AnimAssetData
                {
                    name = name,
                    frames = arr,
                    play_speed = (float?)node["play_speed"] ?? 0.4f,
                    play_mode = (int?)node["play_mode"] ?? 1,
                    is_reverse = (bool?)node["is_reverse"] ?? false,
                });
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("[FIELDSPR] custom anims: " + e.Message); }
        return list;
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
