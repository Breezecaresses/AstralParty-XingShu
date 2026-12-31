using System;
using System.Collections.Generic;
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
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>Says below every chip shop of the board what the next chip costs the player of this computer, and whether they have enough.</summary>
[DefaultExecutionOrder(121)] // After the camera, and after everything it makes room for: the last of those are the coming monsters (120).
internal sealed class ChipPriceRuntime : MonoBehaviour
{
    private const float LookAgain = .25f;
    // How much a tile of the usual size on the screen measures, in units of the interface.
    private const float UsualTile = 76f;

    private static ChipPriceRuntime _instance;

    private readonly PanelGuard _guard = new PanelGuard("chip price");
    private readonly List<Sign> _signs = new List<Sign>();
    private readonly List<PanelBox> _taken = new List<PanelBox>();
    private bool _enabled, _shown, _on;
    private float _scale, _again;
    private int _price, _gold;

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.ChipPriceEnabled, XingShuConfigKeys.ChipPriceEnabledDefault);

    internal static float Scale => _instance != null ? _instance._scale : ReadScale();

    // Whether the button that puts the hints of the board away has something to do here, put away or not.
    internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled && _instance._enabled && _instance._signs.Count > 0;

    public static void Install(GameObject host)
    {
        if (!LauncherModules.CanLoad(nameof(ChipPriceRuntime))) return;
        if (host != null && host.GetComponent<ChipPriceRuntime>() == null) host.AddComponent<ChipPriceRuntime>();
    }

    internal static void SetEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.ChipPriceEnabled, value);
        XingShuConfigService.Save();
        if (_instance == null) return;
        _instance._enabled = value;
        _instance._again = 0f;
    }

    internal static void SetScale(float value)
    {
        value = Mathf.Clamp(value, XingShuConfigKeys.ChipPriceScaleMin, XingShuConfigKeys.ChipPriceScaleMax);
        XingShuConfigService.SetFloat(XingShuConfigKeys.ChipPriceScale, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._scale = value;
    }

    private static float ReadScale() => Mathf.Clamp(
        XingShuConfigService.GetFloat(XingShuConfigKeys.ChipPriceScale, XingShuConfigKeys.ChipPriceScaleDefault),
        XingShuConfigKeys.ChipPriceScaleMin, XingShuConfigKeys.ChipPriceScaleMax);

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        // It knows what else is on the board, and may not be there without a monster module.
        MonsterHeadBadgeHost.Install(gameObject);
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.ChipPriceEnabled, XingShuConfigKeys.ChipPriceEnabledDefault);
        _scale = ReadScale();
    }

    private void OnDisable() => Drop();

    private void OnDestroy()
    {
        Drop();
        if (_instance == this) _instance = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            if (Time.unscaledTime >= _again)
            {
                _again = Time.unscaledTime + LookAgain;
                Look();
            }
            if (!_on) return;
            _shown = !MonsterHeadBadgeHost.HintsCollapsed && !MonsterHeadBadgeHost.BadgesCovered() && !Fighting();
            Present();
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    // What there is to say, a few times in a second.
    private void Look()
    {
        _on = false;
        GameLogicManager logic = _enabled && SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
        SceneManager scene = SimpleSingletonProvider<SceneManager>.hasInstance ? SimpleSingletonProvider<SceneManager>.inst : null;
        Dictionary<int, UnitLand> tiles = SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst.NodeDict : null;
        if (logic?.battle == null || tiles == null || scene?.currentType == null || scene.currentType.Value != SceneType.Battle ||
            logic.room?.roomController?.roomStateType != RoomStateType.RUNNING || logic.replay?.Session?.IsReplay == true ||
            logic.watch?.PlayerIsWatcher() == true || XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession() ||
            !OwnShops.ChipPrice(out _price))
        {
            Drop();
            return;
        }
        BattlePlayerData self = logic.battle.GetSelfPlayerData();
        if (self?.Property?.gold == null)
        {
            Drop();
            return;
        }
        _gold = self.Property.gold.Value;
        int count = 0;
        foreach (KeyValuePair<int, UnitLand> tile in tiles)
        {
            if (tile.Value == null || tile.Value.LandType != LandType.Relic) continue;
            if (count == _signs.Count) _signs.Add(new Sign());
            _signs[count++].Land = tile.Value;
        }
        for (int i = _signs.Count - 1; i >= count; i--)
        {
            _signs[i].Drop();
            _signs.RemoveAt(i);
        }
        _on = count > 0;
    }

    private static bool Fighting()
    {
        var fight = SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData;
        return fight != null && !fight.isEnd || ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst) != null;
    }

    private void Present()
    {
        Camera camera = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null ? BattleSceneController.inst.mainCamera : Camera.main;
        if (!_shown || camera == null || GRoot.inst == null || GRoot.inst.isDisposed)
        {
            foreach (Sign sign in _signs) sign.Hide();
            return;
        }
        _taken.Clear();
        MonsterHeadBadgeHost.Occupied(_taken);
        EventMonsterSpawnRuntime.Occupied(_taken);
        LandingThreatRuntime.Occupied(_taken);
        float scale = _scale * (XingShuMobileUIHelper.IsMobile ? 1.3f : 1f);
        foreach (Sign sign in _signs)
        {
            sign.Show(camera, _price, _gold, scale, _taken);
            if (sign.Seen) _taken.Add(sign.Box);
        }
    }

    private void Drop()
    {
        foreach (Sign sign in _signs) sign.Drop();
        _signs.Clear();
        _on = false;
    }

    // For a window that looks for a place on the board: where the plates are, in units of the interface.
    internal static void Occupied(List<PanelBox> boxes)
    {
        if (_instance == null || !_instance._on || !_instance._shown) return;
        foreach (Sign sign in _instance._signs) if (sign.Seen) boxes.Add(sign.Box);
    }

    // Whether something fits there: on the screen, off the display of the game, and not over anything else.
    internal static bool Free(PanelBox box, List<PanelBox> taken)
    {
        if (box.X < 0f || box.Y < 0f || box.Right > GRoot.inst.width || box.Bottom > GRoot.inst.height ||
            MonsterHeadBadgeHost.IntersectsHud(box.X, box.Y, box.W, box.H)) return false;
        foreach (PanelBox other in taken)
            if (box.Meets(other)) return false;
        return true;
    }

    // Where the upper side of a tile is on the screen, in units of the interface.
    internal static bool TileBox(Camera camera, UnitLand land, out PanelBox box)
    {
        box = default;
        // A tile is a flat block: its upper side is above its origin.
        float size = land.transform.localScale.y, radius = 7.1f * size;
        Vector3 middle = land.transform.position + Vector3.up * (1.85f * size), forward = camera.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > .0001f ? forward.normalized * radius : Vector3.forward * radius;
        Vector3 at = camera.WorldToScreenPoint(middle), side = camera.WorldToScreenPoint(middle + camera.transform.right * radius);
        Vector3 near = camera.WorldToScreenPoint(middle - forward), far = camera.WorldToScreenPoint(middle + forward);
        if (!(at.z > .1f) || !(near.z > .1f) || !(far.z > .1f)) return false;
        float wide = Mathf.Abs(side.x - at.x);
        if (!BadgePlate.Real(at.x + near.y + far.y + wide) || wide < 4f) return false;
        Vector2 a = GRoot.inst.GlobalToLocal(new Vector2(at.x - wide, Screen.height - far.y));
        Vector2 b = GRoot.inst.GlobalToLocal(new Vector2(at.x + wide, Screen.height - near.y));
        box = new PanelBox(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
        return true;
    }

    // The plate at one tile.
    private sealed class Sign
    {
        internal UnitLand Land;
        internal bool Seen { get; private set; }
        internal PanelBox Box { get; private set; }

        private GComponent _group;
        private PanelCanvas _paper;
        private PanelLabel _word, _missing, _number;
        private ChipPriceTag _layout;
        private int _price = -1, _lacks = -1;
        private float _scale, _pixel;
        private bool _behind;

        internal void Show(Camera camera, int price, int gold, float scale, List<PanelBox> taken)
        {
            Seen = false;
            if (Land == null || !TileBox(camera, Land, out PanelBox tile))
            {
                Hide();
                return;
            }
            // Smaller with the board, but never too small to read. In steps, because every other size has to be drawn again.
            scale *= Mathf.Round(PanelGrid.Clamp(tile.W / UsualTile, .84f, 1f) * 12f) / 12f;
            float pixel = PlayerPanelRows.Pixel;
            int lacks = Mathf.Max(0, price - gold);
            bool lost = PanelParts.Lost(_group, GRoot.inst);
            if (lost || price != _price || lacks != _lacks || scale != _scale || pixel != _pixel)
            {
                if (lost) Build();
                _price = price;
                _lacks = lacks;
                _scale = scale;
                _pixel = pixel;
                Draw();
            }
            float x = PanelGrid.Snap(tile.MiddleX, pixel);
            for (int i = 0; i < 2 && !Seen; i++)
            {
                // It stays where it is as long as it can.
                bool behind = i == 0 ? _behind : !_behind;
                // Over somebody who stands there it would be in their face.
                if (behind && EventMonsterSpawnRuntime.IsTaken(Land.transform.position)) continue;
                float y = PanelGrid.Snap(behind ? _layout.Behind(tile) : _layout.Front(tile), pixel);
                PanelBox reach = _layout.Bounds, box = new PanelBox(x + reach.X, y + reach.Y, reach.W, reach.H);
                if (!Free(box, taken)) continue;
                _behind = behind;
                Box = box;
                Seen = true;
                _group.SetXY(x, y);
            }
            if (!Seen) _behind = false;
            PanelParts.Show(_group, Seen);
        }

        private void Build()
        {
            Drop();
            _group = new GComponent { name = "XINGSHU_ChipPrice", touchable = false, opaque = false, visible = false };
            // All panels of the game have an order of their own. Without one it stays below them.
            GRoot.inst.AddChild(_group);
            _paper = new PanelCanvas(_group);
            _word = new PanelLabel(_group, PanelLabel.Words);
            _missing = new PanelLabel(_group, PanelLabel.Digits);
            _number = new PanelLabel(_group, PanelLabel.Digits);
        }

        private void Draw()
        {
            bool enough = _lacks == 0;
            float word = _word.Write(enough ? ChipPriceTag.Enough : ChipPriceTag.Short, PanelGrid.Font(ChipPriceTag.WordSize * _scale), PanelInk.Ink);
            float missing = _missing.Write(enough ? "" : _lacks.ToString(), PanelGrid.Font(ChipPriceTag.MissingSize * _scale), PanelInk.Ink);
            float number = _number.Write(_price.ToString(), PanelGrid.Font(ChipPriceTag.PriceSize * _scale), PanelInk.Text);
            _layout = ChipPriceTag.Place(word, missing, number, _scale);
            _word.Place(_layout.WordX, _layout.WordBaseline);
            _missing.Place(_layout.MissingX, _layout.MissingBaseline);
            _number.Place(_layout.PriceX, _layout.PriceBaseline);
            _paper.Mesh.Clear(_pixel);
            _layout.Draw(_paper.Mesh, enough);
            _paper.Paint(_layout.Bounds);
            PanelParts.Finish(_group);
        }

        internal void Hide()
        {
            Seen = false;
            PanelParts.Show(_group, false);
        }

        internal void Drop()
        {
            Seen = false;
            _price = -1;
            PanelParts.Drop(ref _group);
        }
    }
}
