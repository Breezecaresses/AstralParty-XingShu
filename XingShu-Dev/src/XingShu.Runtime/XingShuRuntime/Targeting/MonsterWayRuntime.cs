using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using party.model;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting;

/// <summary>
/// Shows where one monster of several on the same tile can go. Their rings lie on top of each other, so the one that is
/// pointed at gets arrows along its ways instead, while the rings of the tile are out of sight and everybody else on it
/// can be seen through. With a finger, a tap on the tile goes through the different ways.
/// </summary>
[DefaultExecutionOrder(106)] // After the camera (100) and the plates of the monsters (105).
internal sealed class MonsterWayRuntime : MonoBehaviour
{
    private const float ThroughAlpha = .3f, FadeIn = .12f, FlowSeconds = .6f;

    private sealed class Standing
    {
        internal long Id;
        internal BattlePlayerData Data;
        internal List<int> Ways;
    }

    private sealed class SeenThrough
    {
        internal float Own, Ours;
    }

    private static readonly FieldInfo Movement = typeof(global::Core.Unit.Character).GetField("move", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo WalkDirections = typeof(CharacterMove).GetField("_walkDirections", BindingFlags.Instance | BindingFlags.NonPublic);

    private static MonsterWayRuntime _instance;

    private readonly PanelGuard _guard = new PanelGuard("monster ways");
    private readonly WayFocus _focus = new WayFocus();
    private readonly WayTaps _taps = new WayTaps();
    private readonly List<Standing> _stack = new List<Standing>();
    private readonly List<Standing> _stackPool = new List<Standing>();
    private readonly List<List<int>> _ways = new List<List<int>>();
    private readonly List<int> _groups = new List<int>();
    private readonly List<int> _neighbors = new List<int>(8);
    private readonly Dictionary<int, int> _crowd = new Dictionary<int, int>();
    private readonly Dictionary<SpriteRenderer, SeenThrough> _through = new Dictionary<SpriteRenderer, SeenThrough>();
    private readonly Dictionary<CharacterAnimator, SpriteRenderer> _sprites = new Dictionary<CharacterAnimator, SpriteRenderer>();
    private readonly Dictionary<Component, Renderer[]> _rings = new Dictionary<Component, Renderer[]>();
    private readonly HashSet<SpriteRenderer> _pale = new HashSet<SpriteRenderer>();
    private readonly HashSet<Component> _away = new HashSet<Component>();
    private readonly List<SpriteRenderer> _done = new List<SpriteRenderer>();
    private readonly List<Component> _back = new List<Component>();
    private readonly List<CharacterAnimator> _deadSprites = new List<CharacterAnimator>();
    private readonly WayMarks _marks = new WayMarks();
    private int _tile = -1;
    private float _shown;
    private bool _pressed, _tappable;
    private Vector2 _pressedAt;

    // The tile whose ways are shown, or -1. Nothing else should point along them meanwhile.
    internal static int Tile => _instance != null ? _instance._tile : -1;

    internal static void Install(GameObject host)
    {
        if (host != null && host.GetComponent<MonsterWayRuntime>() == null) host.AddComponent<MonsterWayRuntime>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
    }

    private void OnDisable() => Leave();

    private void OnDestroy()
    {
        Leave();
        _marks.Dispose();
        if (_instance == this) _instance = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            BattleLogic battle = Board();
            Camera camera = battle == null ? null
                : BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null ? BattleSceneController.inst.mainCamera : Camera.main;
            if (camera == null)
            {
                Leave();
                return;
            }
            if (Stage.touchScreen) Tapped(battle, camera);
            else _focus.Point(Pointed(battle, camera), ThinkingClock.RealSeconds());
            Show(battle);
        }
        catch (Exception ex)
        {
            Leave();
            _guard.Report(ex);
        }
    }

    // Null while there is nothing to ask about, or something else is going on.
    private static BattleLogic Board()
    {
        if (!MonsterTargetRuntime.WaysEnabled || !LauncherModules.CanLoad(nameof(MonsterTargetRuntime)) ||
            !SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<SceneManager>.hasInstance ||
            !SimpleSingletonProvider<LandManager>.hasInstance || Stage.inst == null || GRoot.inst == null) return null;
        SceneManager scene = SimpleSingletonProvider<SceneManager>.inst;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        if (scene?.currentType == null || scene.currentType.Value != SceneType.Battle || logic?.room?.curRoomInfo == null ||
            logic.battle?.PlayerDatas == null || !HandCardDisplayManager.IsPVEMode() || MonsterHeadBadgeHost.HintsCollapsed ||
            MonsterHeadBadgeHost.BadgesCovered() || ActionAssistRouteBridge.IsForkSelecting()) return null;
        var fight = logic.fight?.battleFightData;
        if (fight != null && !fight.isEnd) return null;
        if (SimpleSingletonProvider<UIManager>.hasInstance)
        {
            FightWindow window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
            if (window != null && (!(window.contentPane is UIFightWindow ui) || ui.step?.selectedIndex != 0) && !NativeHideUiHelper.IsWindowInHideUi(window))
                return null;
        }
        return logic.battle;
    }

    // ---- who stands where

    private static bool OnBoard(BattlePlayerData data)
    {
        global::Core.Unit.Character character = data?.CharacterInst;
        return data?.player != null && character != null && character.standLand != null && character.characterAnimator != null &&
            !character.characterAnimator.IsHide() &&
            (data.characterType != CharacterType.Monster || data.Property?.HP != null && data.Property.HP.Value > 0);
    }

    private static bool Hostile(BattlePlayerData data) => OnBoard(data) && data.characterType == CharacterType.Monster &&
        data.player.Hero != null && data.player.Hero.MonsterType != Hero.Types.MonsterType.PveAllyMonster;

    // How many hostile monsters there are on every tile.
    private void Count(BattleLogic battle)
    {
        _crowd.Clear();
        for (int i = 0; i < battle.PlayerDatas.Count; i++)
        {
            BattlePlayerData data = battle.PlayerDatas[i];
            if (!Hostile(data)) continue;
            int tile = data.CharacterInst.standLand.Id;
            _crowd.TryGetValue(tile, out int count);
            _crowd[tile] = count + 1;
        }
    }

    // The monsters of this tile and their ways. Whoever is walking has none at the moment.
    private int Gather(BattleLogic battle, int tile)
    {
        for (int i = 0; i < _stack.Count; i++)
        {
            Standing reused = _stack[i];
            reused.Data = null;
            reused.Ways.Clear();
            _stackPool.Add(reused);
        }
        _stack.Clear();
        _ways.Clear();
        _groups.Clear();
        if (tile < 0) return 0;
        _neighbors.Clear();
        bool loadedNeighbors = false;
        Dictionary<int, UnitLand> nodes = SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst.NodeDict : null;
        for (int i = 0; i < battle.PlayerDatas.Count; i++)
        {
            BattlePlayerData data = battle.PlayerDatas[i];
            if (!Hostile(data) || data.CharacterInst.standLand.Id != tile) continue;
            if (!loadedNeighbors)
            {
                loadedNeighbors = true;
                var adj = data.CharacterInst.standLand.AdjacencyLandIds;
                for (int k = 0; adj != null && k < adj.Count; k++) _neighbors.Add(adj[k]);
            }
            Standing standing;
            if (_stackPool.Count > 0)
            {
                int last = _stackPool.Count - 1;
                standing = _stackPool[last];
                _stackPool.RemoveAt(last);
            }
            else
            {
                standing = new Standing { Ways = new List<int>(4) };
            }
            standing.Ways.Clear();
            if (!ReadVisibleForwardSteps(data, tile, _neighbors, nodes, standing.Ways))
            {
                _stackPool.Add(standing);
                continue;
            }
            standing.Id = data.player.Id;
            standing.Data = data;
            _stack.Add(standing);
            _ways.Add(standing.Ways);
        }
        if (_stack.Count < 2)
        {
            for (int i = 0; i < _stack.Count; i++)
            {
                Standing reused = _stack[i];
                reused.Data = null;
                reused.Ways.Clear();
                _stackPool.Add(reused);
            }
            _stack.Clear();
            return 0;
        }
        return WayGroups.Sort(_ways, _groups);
    }

    // Allocation-free equivalent of MonsterTargetContext.ExtractForwardSteps for live characters on the board.
    private static bool ReadVisibleForwardSteps(BattlePlayerData monster, int tile, List<int> neighbors, Dictionary<int, UnitLand> nodes, List<int> into)
    {
        global::Core.Unit.Character character = monster?.CharacterInst;
        if (character == null || character.standLand == null || nodes == null || Movement == null || WalkDirections == null) return false;
        object movement = Movement.GetValue(character);
        if (movement == null || !(WalkDirections.GetValue(movement) is IList drawn) || drawn.Count == 0) return false;
        Vector3 standPos = character.standLand.transform.localPosition;
        for (int i = 0; i < drawn.Count; i++)
        {
            var effect = drawn[i] as Component;
            if (effect == null || !effect.gameObject.activeInHierarchy) return false;
            Vector3 facing = effect.transform.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f) return false;
            facing = facing.normalized;
            int matched = -1;
            for (int k = 0; k < neighbors.Count; k++)
            {
                int next = neighbors[k];
                if (next < 0 || next == tile || !nodes.TryGetValue(next, out UnitLand land) || land == null) continue;
                Vector3 direction = land.transform.localPosition - standPos;
                direction.y = 0f;
                if (direction.sqrMagnitude < 0.0001f || Vector3.Dot(facing, direction.normalized) < 0.999f) continue;
                if (matched >= 0) return false;
                matched = next;
            }
            if (matched < 0) return false;
            if (!into.Contains(matched)) into.Add(matched);
        }
        return into.Count > 0;
    }

    // ---- what is pointed at

    private long Pointed(BattleLogic battle, Camera camera)
    {
        // With a button held down the map is being dragged.
        if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2)) return 0L;
        Vector2 at = Stage.inst.touchPosition;
        GObject front = GRoot.inst.touchTarget;
        Count(battle);
        long found = 0L;
        float near = float.MaxValue;
        for (int i = 0; i < battle.PlayerDatas.Count; i++)
        {
            BattlePlayerData data = battle.PlayerDatas[i];
            if (!Hostile(data) || _crowd[data.CharacterInst.standLand.Id] < 2) continue;
            if (MonsterHeadBadgeHost.PlateUnder(data, at, front)) return data.player.Id;
            if (front == null && Over(data.CharacterInst, at, camera, out float depth) && depth < near)
            {
                near = depth;
                found = data.player.Id;
            }
        }
        return found;
    }

    // at: on the screen, from the top. Of two that are one behind the other, the nearer one is meant.
    private static bool Over(global::Core.Unit.Character character, Vector2 at, Camera camera, out float depth)
    {
        depth = 0f;
        Transform sprite = character.characterAnimator.transform;
        float grown = Math.Abs(sprite.localScale.y);
        if (grown < .001f) return false;
        Vector3 feet = camera.WorldToScreenPoint(sprite.position);
        Vector3 head = camera.WorldToScreenPoint(sprite.TransformPoint(0f, PlayerHeadTop.TypicalHeight / grown, 0f));
        if (!(feet.z > .1f) || !(head.z > .1f)) return false;
        float tall = head.y - feet.y, y = Screen.height - at.y;
        depth = feet.z;
        return tall > 1f && y >= feet.y - tall * .08f && y <= head.y && Math.Abs(at.x - (feet.x + head.x) * .5f) <= tall * .28f;
    }

    private void Tapped(BattleLogic battle, Camera camera)
    {
        Stage stage = Stage.inst;
        Vector2 at = stage.touchPosition;
        int fingers = stage.touchCount;
        if (fingers > 1) _tappable = false;
        if (fingers > 0 && !_pressed)
        {
            _pressedAt = at;
            _tappable = fingers == 1 && GRoot.inst.touchTarget == null;
        }
        else if (fingers > 0 && (at - _pressedAt).magnitude > Still()) _tappable = false;
        // The system has taken the finger away, for a gesture of its own.
        for (int i = 0; i < Input.touchCount; i++)
            if (Input.GetTouch(i).phase == TouchPhase.Canceled) _tappable = false;
        // However long it took: while the game is made faster its clock runs away from the finger.
        bool tap = _pressed && fingers == 0 && _tappable;
        _pressed = fingers > 0;
        if (tap)
        {
            int tile = TileUnder(battle, camera);
            _taps.Tap(tile, Gather(battle, tile), ThinkingClock.RealSeconds());
        }
    }

    // How far a finger may slip during a tap, in pixels: as far as for the camera of the map.
    private static float Still()
    {
        float dpi = Screen.dpi;
        return dpi > 0f && !float.IsInfinity(dpi) ? Mathf.Clamp(dpi * .04f, 6f, 32f) : 10f;
    }

    // The tile with several monsters that was tapped, be it on the tile itself or on one of them.
    private int TileUnder(BattleLogic battle, Camera camera)
    {
        Count(battle);
        int found = -1;
        float near = float.MaxValue;
        for (int i = 0; i < battle.PlayerDatas.Count; i++)
        {
            BattlePlayerData data = battle.PlayerDatas[i];
            if (!Hostile(data)) continue;
            UnitLand land = data.CharacterInst.standLand;
            if (_crowd[land.Id] < 2 || !Over(data.CharacterInst, _pressedAt, camera, out float depth) && !OnDisc(land, camera, out depth) || depth >= near) continue;
            near = depth;
            found = land.Id;
        }
        return found;
    }

    private bool OnDisc(UnitLand land, Camera camera, out float depth)
    {
        depth = 0f;
        float radius = WayShape.TileRadius * land.transform.localScale.y * 1.15f;
        Vector3 middle = Top(land);
        Ray ray = camera.ScreenPointToRay(new Vector3(_pressedAt.x, Screen.height - _pressedAt.y, 0f));
        if (Math.Abs(ray.direction.y) < .0001f) return false;
        float along = (middle.y - ray.origin.y) / ray.direction.y;
        if (along <= 0f) return false;
        Vector3 hit = ray.origin + ray.direction * along - middle;
        depth = camera.WorldToScreenPoint(middle).z;
        return hit.x * hit.x + hit.z * hit.z <= radius * radius;
    }

    // A tile is a flat block: its upper side is above its origin.
    private static Vector3 Top(UnitLand land) => land.transform.position + Vector3.up * (WayShape.TileTop * land.transform.localScale.y);

    // ---- what is shown

    private void Show(BattleLogic battle)
    {
        List<int> ways = null;
        long one = 0L;
        int group = -1, tile = -1;
        if (Stage.touchScreen)
        {
            _focus.Clear();
            tile = _taps.Tile;
            _taps.Keep(Gather(battle, tile), ThinkingClock.RealSeconds());
            if (_taps.Tile < 0) tile = -1;
            else ways = _ways[_groups.IndexOf(group = _taps.Group)];
        }
        else if (_focus.Shown != 0L)
        {
            for (int i = 0; i < battle.PlayerDatas.Count; i++)
                if (Hostile(battle.PlayerDatas[i]) && battle.PlayerDatas[i].player.Id == _focus.Shown) tile = battle.PlayerDatas[i].CharacterInst.standLand.Id;
            Gather(battle, tile);
            foreach (Standing standing in _stack)
                if (standing.Id == _focus.Shown) ways = standing.Ways;
            one = _focus.Shown;
        }
        if (ways == null)
        {
            Away();
            return;
        }
        if (tile != _tile) _shown = 0f;
        _tile = tile;
        _shown = Math.Min(1f, _shown + Time.unscaledDeltaTime / FadeIn);

        _pale.Clear();
        _away.Clear();
        int layer = 0;
        UnitLand from = null;
        for (int i = 0; i < battle.PlayerDatas.Count; i++)
        {
            BattlePlayerData data = battle.PlayerDatas[i];
            if (!OnBoard(data) || data.CharacterInst.standLand.Id != tile) continue;
            from = data.CharacterInst.standLand;
            // Whoever walks past or away has no ring, and is not in the way for long.
            if (HideRings(data.CharacterInst, ref layer) && !Meant(data.player.Id, one, group)) Pale(data.CharacterInst);
        }
        Restore();
        if (from == null)
        {
            Away();
            return;
        }
        Dictionary<int, UnitLand> tiles = SimpleSingletonProvider<LandManager>.inst.NodeDict;
        _marks.Begin(layer, _shown);
        float phase = (float)(ThinkingClock.RealSeconds() / FlowSeconds % 1d), size = from.transform.localScale.y;
        foreach (int next in ways)
            if (tiles.TryGetValue(next, out UnitLand to) && to != null) _marks.Way(Top(from), Top(to), size, to.transform.localScale.y, phase);
        _marks.End();
    }

    private bool Meant(long id, long one, int group)
    {
        if (group < 0) return id == one;
        for (int i = 0; i < _stack.Count; i++)
            if (_stack[i].Id == id) return _groups[i] == group;
        return false;
    }

    // The rings are kept by the game for the next one who needs one, and it does not look at this switch of theirs.
    private bool HideRings(global::Core.Unit.Character character, ref int layer)
    {
        object movement = Movement?.GetValue(character);
        if (movement == null || !(WalkDirections?.GetValue(movement) is IList drawn)) return false;
        bool any = false;
        for (int i = 0; i < drawn.Count; i++)
        {
            var ring = drawn[i] as Component;
            if (ring == null) continue;
            any = true;
            layer = ring.gameObject.layer;
            _away.Add(ring);
            if (!_rings.TryGetValue(ring, out Renderer[] parts)) _rings[ring] = parts = ring.GetComponentsInChildren<Renderer>(true);
            for (int k = 0; k < parts.Length; k++)
            {
                Renderer part = parts[k];
                if (part != null && !part.forceRenderingOff) part.forceRenderingOff = true;
            }
        }
        return any;
    }

    private void Pale(global::Core.Unit.Character character)
    {
        CharacterAnimator animator = character.characterAnimator;
        if (animator == null) return;
        if (!_sprites.TryGetValue(animator, out SpriteRenderer sprite) || sprite == null)
        {
            sprite = animator.GetComponent<SpriteRenderer>();
            if (sprite == null) return;
            _sprites[animator] = sprite;
        }
        _pale.Add(sprite);
        Color color = sprite.color;
        if (!_through.TryGetValue(sprite, out SeenThrough own)) _through[sprite] = own = new SeenThrough { Own = color.a, Ours = -1f };
        // Somebody who hides is half transparent anyway, and the game may say so in between.
        else if (color.a != own.Ours) own.Own = color.a;
        color.a = Mathf.Lerp(own.Own, Math.Min(own.Own, ThroughAlpha), _shown);
        sprite.color = color;
        own.Ours = sprite.color.a;
    }

    // Everybody who is not in _pale and every ring that is not in _away looks as before again.
    private void Restore()
    {
        _done.Clear();
        foreach (var entry in _through)
        {
            if (entry.Key != null && _pale.Contains(entry.Key)) continue;
            _done.Add(entry.Key);
            if (entry.Key == null) continue;
            Color color = entry.Key.color;
            if (color.a != entry.Value.Ours) continue;
            color.a = entry.Value.Own;
            entry.Key.color = color;
        }
        foreach (SpriteRenderer sprite in _done) _through.Remove(sprite);
        _back.Clear();
        foreach (var entry in _rings)
        {
            if (_away.Contains(entry.Key)) continue;
            _back.Add(entry.Key);
            foreach (Renderer part in entry.Value)
                if (part != null) part.forceRenderingOff = false;
        }
        foreach (Component ring in _back) _rings.Remove(ring);
        if (_sprites.Count > 0)
        {
            _deadSprites.Clear();
            foreach (var entry in _sprites)
                if (entry.Key == null || entry.Value == null) _deadSprites.Add(entry.Key);
            for (int i = 0; i < _deadSprites.Count; i++) _sprites.Remove(_deadSprites[i]);
        }
    }

    private void Away()
    {
        if (_tile < 0 && _through.Count == 0 && _rings.Count == 0) return;
        _tile = -1;
        _shown = 0f;
        _pale.Clear();
        _away.Clear();
        Restore();
        _marks.Hide();
    }

    private void Leave()
    {
        _focus.Clear();
        _taps.Clear();
        _pressed = _tappable = false;
        _sprites.Clear();
        Away();
    }
}

// The arrows and the rings around the next tiles. They lie on the ground of the board itself, so whoever stands in front of them
// covers them as they would any other thing there.
internal sealed class WayMarks
{
    private const int Order = -1; // As the rings of the game: below everybody.
    // Above the tile, or the two would fight for the same pixels.
    private const float Lift = .4f;

    private sealed class Mark
    {
        internal GameObject Object;
        internal MeshRenderer Renderer;
        internal float Solid = -1f;
    }

    private readonly List<Mark> _heads = new List<Mark>(), _rings = new List<Mark>();
    private readonly float[] _at = new float[WayShape.MostMarks], _solid = new float[WayShape.MostMarks];
    private GameObject _root;
    private Material _material;
    private Mesh _head, _ring;
    private MaterialPropertyBlock _block;
    private int _usedHeads, _usedRings, _layer;
    private float _shown;

    internal void Begin(int layer, float shown)
    {
        if (_root == null) Build();
        if (!_root.activeSelf) _root.SetActive(true);
        _layer = layer;
        _shown = shown;
        _usedHeads = _usedRings = 0;
    }

    internal void Way(Vector3 from, Vector3 to, float size, float toSize, float phase)
    {
        from.y += Lift * size;
        to.y += Lift * toSize;
        Vector3 along = to - from;
        float length = along.magnitude;
        if (length < .01f || size < .001f) return;
        along /= length;
        Vector3 up = Vector3.Cross(Vector3.Cross(along, Vector3.up), along);
        if (up.sqrMagnitude < .0001f) return;
        // The meshes lie in their x and z.
        Quaternion turned = Quaternion.LookRotation(along, up);
        int count = WayShape.Marks(length / size, phase, _at, _solid);
        for (int i = 0; i < count; i++) Put(_heads, ref _usedHeads, _head, from + along * (_at[i] * size), turned, size, _solid[i]);
        Put(_rings, ref _usedRings, _ring, to, Quaternion.identity, toSize, 1f);
    }

    internal void End()
    {
        for (int i = _usedHeads; i < _heads.Count; i++) _heads[i].Renderer.enabled = false;
        for (int i = _usedRings; i < _rings.Count; i++) _rings[i].Renderer.enabled = false;
    }

    internal void Hide()
    {
        if (_root != null && _root.activeSelf) _root.SetActive(false);
    }

    internal void Dispose()
    {
        if (_root != null) UnityEngine.Object.Destroy(_root);
        if (_material != null) UnityEngine.Object.Destroy(_material);
        if (_head != null) UnityEngine.Object.Destroy(_head);
        if (_ring != null) UnityEngine.Object.Destroy(_ring);
        _root = null;
        _material = null;
        _head = _ring = null;
        _heads.Clear();
        _rings.Clear();
    }

    private void Put(List<Mark> marks, ref int used, Mesh mesh, Vector3 at, Quaternion turned, float size, float solid)
    {
        if (used == marks.Count)
        {
            var made = new GameObject("XingShuWay");
            made.transform.SetParent(_root.transform, false);
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = made.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = Order;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            marks.Add(new Mark { Object = made, Renderer = renderer });
        }
        Mark mark = marks[used++];
        if (mark.Object.layer != _layer) mark.Object.layer = _layer;
        mark.Object.transform.SetPositionAndRotation(at, turned);
        mark.Object.transform.localScale = new Vector3(size, size, size);
        if (!mark.Renderer.enabled) mark.Renderer.enabled = true;
        solid *= _shown;
        if (solid == mark.Solid) return;
        mark.Solid = solid;
        _block.SetColor("_Color", new Color(1f, 1f, 1f, solid));
        mark.Renderer.SetPropertyBlock(_block);
    }

    private void Build()
    {
        // With the scene everything in it is gone.
        Dispose();
        _root = new GameObject("XingShuMonsterWays");
        // Every sprite comes with a material that is always part of the game.
        var sprite = new GameObject("material");
        sprite.transform.SetParent(_root.transform, false);
        _material = new Material(sprite.AddComponent<SpriteRenderer>().sharedMaterial) { mainTexture = Texture2D.whiteTexture, hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.Destroy(sprite);
        _block = new MaterialPropertyBlock();
        _head = Flat(WayShape.Chevron());
        _ring = Flat(WayShape.Ring());
    }

    private static Mesh Flat(WayMesh shape)
    {
        // The colours of a mesh reach the screen as they are, other than those of a sprite.
        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        Color dark = new Color(.675f, .275f, .98f), light = Color.white;
        if (linear) dark = dark.linear;
        var places = new Vector3[shape.Count];
        var colors = new Color[shape.Count];
        var onto = new Vector2[shape.Count];
        for (int i = 0; i < shape.Count; i++)
        {
            places[i] = new Vector3(shape.Y[i], 0f, shape.X[i]);
            Color color = shape.Dark[i] ? dark : light;
            color.a = shape.Solid[i];
            colors[i] = color;
            onto[i] = new Vector2(.5f, .5f);
        }
        var mesh = new Mesh { name = "XingShuWay", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = places;
        mesh.colors = colors;
        mesh.uv = onto;
        mesh.triangles = shape.Triangles.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }
}
