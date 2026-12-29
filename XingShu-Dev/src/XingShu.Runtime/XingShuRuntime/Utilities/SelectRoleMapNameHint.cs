using System;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Configurable floating display of the active map name (and mode/difficulty) on the
/// native character-selection screen (<see cref="RoomHeroPanel"/>). At the edge of the screen
/// it stands there like a tab, everywhere else it lies. Supports dragging when unlocked as
/// well as size and normalized position sliders.
/// </summary>
internal sealed class SelectRoleMapNameHint : MonoBehaviour
{
    private static SelectRoleMapNameHint _instance;
    private const float RefreshIntervalSeconds = 0.15f;

    private bool _enabled;
    private float _posX = XingShuConfigKeys.SelectRoleMapNamePosXDefault;
    private float _posY = XingShuConfigKeys.SelectRoleMapNamePosYDefault;
    private float _scale = XingShuConfigKeys.SelectRoleMapNameScaleDefault;
    private bool _locked = XingShuConfigKeys.SelectRoleMapNameLockedDefault;
    private bool _dragging;

    // Beside the first column begins what HeroPickView shows about its player.
    private const float TabsReach = 58f, DockZone = 110f, Enter = .4f, EnterAfter = .35f, EnterFrom = 110f;
    private const int NoFinger = int.MinValue;

    private readonly PickPiece _piece = new PickPiece();
    private readonly PickBudget _budget = new PickBudget();
    private readonly PanelGuard _guard = new PanelGuard("map plate");
    private Func<PickSay> _says;
    private float _nextTick;
    // The panel may turn what lies directly in it off and on again, so the plate lies in this one.
    private GComponent _home;
    private PickSprite _plate;
    private UIRoomHeroPanel _attachedUi;
    private string _name = "", _mode = "", _level = "", _lastKey = "";
    private int _side, _finger = NoFinger;
    // Where on the plate it is held, as a share of its size, and where that is now.
    private Vector2 _grip, _held;
    private float _left, _top;
    private bool _placed, _due, _resting;

    // All of it, in units of the panel. Empty if it is not there, or on its way in a hand.
    internal static PanelBox Rests => !IsPanelInSight || _instance._dragging && _instance._side == 0 ? default
        : _instance._side == 0 ? _instance.Reached(_instance.Where) : _instance.Where;

    internal static bool IsEnabled => _instance != null && _instance._enabled;
    internal static bool IsPanelInSight => _instance != null && _instance._plate != null && !_instance._plate.Area.isDisposed && _instance._plate.Area.visible && _instance._plate.Area.onStage;
    internal static float PosX => _instance != null ? _instance._posX
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.SelectRoleMapNamePosX, XingShuConfigKeys.SelectRoleMapNamePosXDefault), 0f, 1f, XingShuConfigKeys.SelectRoleMapNamePosXDefault);
    internal static float PosY => _instance != null ? _instance._posY
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.SelectRoleMapNamePosY, XingShuConfigKeys.SelectRoleMapNamePosYDefault), 0f, 1f, XingShuConfigKeys.SelectRoleMapNamePosYDefault);
    internal static float Scale => _instance != null ? _instance._scale
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.SelectRoleMapNameScale, XingShuConfigKeys.SelectRoleMapNameScaleDefault), XingShuConfigKeys.SelectRoleMapNameScaleMin, XingShuConfigKeys.SelectRoleMapNameScaleMax, XingShuConfigKeys.SelectRoleMapNameScaleDefault);
    internal static bool Locked => _instance != null ? _instance._locked
        : XingShuConfigService.GetBool(XingShuConfigKeys.SelectRoleMapNameLocked, XingShuConfigKeys.SelectRoleMapNameLockedDefault);

    internal static void SetEnabled(bool value)
    {
        if (_instance == null)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.SelectRoleMapNameEnabled, value);
            XingShuConfigService.Save();
            return;
        }
        _instance._enabled = value;
        XingShuConfigService.SetBool(XingShuConfigKeys.SelectRoleMapNameEnabled, value);
        XingShuConfigService.Save();
        if (!value)
        {
            _instance.RemoveBadge();
        }
        else
        {
            _instance._nextTick = 0f;
        }
    }

    internal static void SetPosition(float x, float y)
    {
        float nx = FloatingHintLayoutMath.FiniteClamp(x, 0f, 1f, XingShuConfigKeys.SelectRoleMapNamePosXDefault);
        float ny = FloatingHintLayoutMath.FiniteClamp(y, 0f, 1f, XingShuConfigKeys.SelectRoleMapNamePosYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNamePosX, nx);
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNamePosY, ny);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._posX = nx;
            _instance._posY = ny;
            _instance._nextTick = 0f;
        }
    }

    // One press of an arrow in the settings.
    internal static void Step(float x, float y)
    {
        const float step = .005f;
        float atX = PosX, atY = PosY;
        if (!IsPanelInSight || _instance._dragging) SetPosition(atX + x * step, atY + y * step);
        else if (_instance.Further(x, y, step, ref atX, ref atY)) SetPosition(atX, atY);
    }

    // It keeps clear of the tabs and holds on to an edge, so it is not always where the numbers
    // say. They go on until something can be seen of it. False if there is no way.
    private bool Further(float x, float y, float step, ref float atX, ref float atY)
    {
        if (_side != 0 && x != 0f)
        {
            atX = PickMap.Inside(atX);
            return x * _side < 0f;
        }
        PanelBox now = Goal(atX, atY);
        for (int i = 0; i < 200; i++)
        {
            atX = Mathf.Clamp01(atX + x * step);
            atY = Mathf.Clamp01(atY + y * step);
            int side = _side == 0 && x != 0f ? PickMap.Side(_name, atX, Beside) : 0;
            if (side != 0)
            {
                atX = side > 0 ? XingShuConfigKeys.SelectRoleMapNamePosXDefault : 1f - XingShuConfigKeys.SelectRoleMapNamePosXDefault;
                return true;
            }
            PanelBox there = Goal(atX, atY);
            if ((there.X - now.X) * x + (there.Y - now.Y) * y >= 1f) return true;
        }
        return false;
    }

    internal static void SetScale(float scale)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            scale,
            XingShuConfigKeys.SelectRoleMapNameScaleMin,
            XingShuConfigKeys.SelectRoleMapNameScaleMax,
            XingShuConfigKeys.SelectRoleMapNameScaleDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNameScale, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._scale = clamped;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetLocked(bool locked)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.SelectRoleMapNameLocked, locked);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._locked = locked;
            _instance.StopDrag();
            _instance._nextTick = 0f;
        }
    }

    internal static void ResetLayout()
    {
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNamePosX, XingShuConfigKeys.SelectRoleMapNamePosXDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNamePosY, XingShuConfigKeys.SelectRoleMapNamePosYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNameScale, XingShuConfigKeys.SelectRoleMapNameScaleDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.SelectRoleMapNameLocked, XingShuConfigKeys.SelectRoleMapNameLockedDefault);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._posX = XingShuConfigKeys.SelectRoleMapNamePosXDefault;
            _instance._posY = XingShuConfigKeys.SelectRoleMapNamePosYDefault;
            _instance._scale = XingShuConfigKeys.SelectRoleMapNameScaleDefault;
            _instance._locked = XingShuConfigKeys.SelectRoleMapNameLockedDefault;
            _instance.StopDrag();
            _instance._nextTick = 0f;
        }
    }

    public static void Install(GameObject host)
    {
        if (_instance != null || host == null) return;
        _instance = host.AddComponent<SelectRoleMapNameHint>();
        _instance.LoadConfig();
    }

    private void LoadConfig()
    {
        _enabled = XingShuConfigService.GetBool(
            XingShuConfigKeys.SelectRoleMapNameEnabled,
            XingShuConfigKeys.SelectRoleMapNameEnabledDefault);
        _posX = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.SelectRoleMapNamePosX, XingShuConfigKeys.SelectRoleMapNamePosXDefault),
            0f, 1f, XingShuConfigKeys.SelectRoleMapNamePosXDefault);
        _posY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.SelectRoleMapNamePosY, XingShuConfigKeys.SelectRoleMapNamePosYDefault),
            0f, 1f, XingShuConfigKeys.SelectRoleMapNamePosYDefault);
        _scale = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.SelectRoleMapNameScale, XingShuConfigKeys.SelectRoleMapNameScaleDefault),
            XingShuConfigKeys.SelectRoleMapNameScaleMin, XingShuConfigKeys.SelectRoleMapNameScaleMax, XingShuConfigKeys.SelectRoleMapNameScaleDefault);
        _locked = XingShuConfigService.GetBool(
            XingShuConfigKeys.SelectRoleMapNameLocked,
            XingShuConfigKeys.SelectRoleMapNameLockedDefault);
    }

    // After the game has moved everything, and in every frame: it may be on its way.
    private void LateUpdate()
    {
        if (_plate == null && (Time.unscaledTime < _nextTick || !_guard.Ready)) return;
        try
        {
            if (Time.unscaledTime >= _nextTick)
            {
                _nextTick = Time.unscaledTime + RefreshIntervalSeconds;
                Tick();
            }
            if (_plate != null) Follow();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            RemoveBadge();
        }
    }

    private void Tick()
    {
        if (!_enabled
            || !SimpleSingletonProvider<UIManager>.hasInstance
            || !SimpleSingletonProvider<GameLogicManager>.hasInstance)
        {
            RemoveBadge();
            return;
        }

        var uiMgr = SimpleSingletonProvider<UIManager>.inst;
        var panel = uiMgr.currentPanel as RoomHeroPanel;
        if (panel == null || !panel.IsOpen())
        {
            RemoveBadge();
            return;
        }

        UIRoomHeroPanel ui = panel.UIObject;
        if (ui == null || ui.isDisposed || !ui.visible || !ui.onStage || ui.width < 480f || ui.height < 360f)
        {
            RemoveBadge();
            return;
        }

        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        var roomInfo = logic.room?.curRoomInfo;
        if (roomInfo == null || roomInfo.MapId <= 0)
        {
            RemoveBadge();
            return;
        }

        string mapName = ResolveMapName(roomInfo.MapId);
        if (string.IsNullOrEmpty(mapName))
        {
            RemoveBadge();
            return;
        }

        int mapType = 0;
        bool isPve = false;
        int diff = -1;
        try { mapType = (int)roomInfo.MapType; } catch { }
        try { isPve = roomInfo.IsPVE(); } catch { }
        try { diff = (int)roomInfo.Difficulty; } catch { }

        ResolveModeAndDifficulty(mapType, isPve, diff, out _mode, out _level);
        _name = mapName;
        EnsureBadge(ui);
        if (!_home.touchable) _home.touchable = true;
        _plate.Area.touchable = !_locked;
        Draw();
    }

    internal static string ResolveMapName(int mapId)
    {
        MapInfoConfigure mapCfg = null;
        if (StaticConfigure.Map?.InfoDict != null)
        {
            StaticConfigure.Map.InfoDict.TryGetValue(mapId, out mapCfg);
        }
        if (mapCfg == null)
        {
            mapCfg = mapId.GetMapDataConfigure();
        }
        if (mapCfg != null && mapCfg.MapName > 0)
        {
            string localized = mapCfg.MapName.GetLocal(UIStringType.Map);
            if (!string.IsNullOrEmpty(localized)) return localized;
        }
        return "地图 #" + mapId;
    }

    private static void ResolveModeAndDifficulty(int mapType, bool isPve, int diff, out string modeName, out string diffText)
    {
        modeName = "";
        diffText = "";
        try
        {
            GameModeInfoConfigure modeCfg = mapType.GetGameModeInfoConfigure();
            if (modeCfg != null && modeCfg.NameID > 0)
            {
                modeName = modeCfg.NameID.GetLocal(UIStringType.GameMode) ?? "";
            }
        }
        catch { }

        try
        {
            if (isPve)
            {
                var diffCfg = diff.GetChoosingTimeLimitDifficultyConfigure();
                if (diffCfg != null && diffCfg.DescriptionID > 0)
                {
                    diffText = diffCfg.DescriptionID.GetLocal(UIStringType.ChoosingTimeLimit) ?? "";
                }
                if (string.IsNullOrEmpty(diffText) && diff >= 0)
                {
                    diffText = "难度 " + (diff + 1);
                }
            }
        }
        catch { }
    }

    private void EnsureBadge(UIRoomHeroPanel ui)
    {
        if (_plate != null && _attachedUi == ui && !PanelParts.Lost(_home, ui) && !_plate.Area.isDisposed) return;
        RemoveBadge();
        _attachedUi = ui;
        _home = new GComponent { name = "XINGSHU_SelectRoleMapNamePanel", opaque = false };
        ui.AddChild(_home);
        _plate = new PickSprite(_home, "Map");
        GComponent area = _plate.Area;
        area.onTouchBegin.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (_locked || input == null || input.button != 0 || _finger != NoFinger) return;
            _finger = input.touchId;
            _held = At(input);
            PanelBox where = Where;
            _grip = new Vector2(Mathf.Clamp01((_held.x - where.X) / Mathf.Max(1f, where.W)), Mathf.Clamp01((_held.y - where.Y) / Mathf.Max(1f, where.H)));
            context.CaptureTouch();
        }));
        area.onTouchMove.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input == null || input.touchId != _finger) return;
            Vector2 at = At(input);
            // A click is no reason to move it.
            if (!_dragging && (at - _held).magnitude < 8f) return;
            _dragging = true;
            _held = at;
        }));
        area.onTouchEnd.Add((EventCallback1)(context =>
        {
            if (context.inputEvent != null && context.inputEvent.touchId == _finger) CommitDraggedPosition();
        }));
        area.onRemovedFromStage.Add((EventCallback0)StopDrag);
    }

    // The pointer, in units of the panel.
    private Vector2 At(InputEvent input) => _attachedUi.GlobalToLocal(input.position);

    // The plate, in units of the panel.
    private PanelBox Where => _plate.Where;

    // How much space there is beside the first column, in units of the plate.
    private float Beside => _attachedUi.com_player_1 != null ? (_attachedUi.com_player_1.x + _attachedUi.x - TabsReach) / _scale : 0f;

    // Which edge it stands at, 0 for none. In a hand it is the one that is near.
    private int SideNow()
    {
        if (!_dragging) return PickMap.Side(_name, _posX, Beside);
        float width = _attachedUi.width;
        return PickMap.Side(_name, _held.x > width - DockZone ? 1f : _held.x < DockZone ? 0f : .5f, Beside);
    }

    private void Draw()
    {
        int side = SideNow();
        float pixel = PlayerPanelRows.Pixel / _scale;
        // Behind a notch there is still something to be seen of it, but nothing to read.
        float beyond = side > 0 ? Mathf.Max(0f, GRoot.inst.width - _attachedUi.x - _attachedUi.width) / _scale : Mathf.Max(0f, _attachedUi.x) / _scale;
        string key = _name + "|" + _mode + "|" + _level + "|" + side + "|" + pixel + "|" + (side == 0 ? 0f : beyond);
        if (_lastKey == key) return;
        _lastKey = key;
        if (_side != side) _placed = false;
        _side = side;
        HeroPickDraw.Measure = StatsRuler.Measure;
        if (side == 0) HeroPickDraw.MapLies(_piece, _name, _mode, _level);
        else HeroPickDraw.MapStands(_piece, _name, _mode, _level, side < 0, beyond);
        _due |= _plate.Take(_piece, pixel, Time.unscaledTime + EnterAfter);
        _plate.Area.SetScale(_scale, _scale);
    }

    // Puts it where it belongs. In every frame.
    private void Follow()
    {
        if (PanelParts.Lost(_home, _attachedUi))
        {
            RemoveBadge();
            return;
        }
        // Over the floating ball the game does not hear that it has been let go of.
        if (_finger != NoFinger && !Input.GetMouseButton(0) && Input.touchCount == 0) CommitDraggedPosition();
        if (_dragging && SideNow() != _side) Draw();
        if (_due)
        {
            _budget.Start();
            _due = !_plate.Work(_budget);
        }
        float step = Mathf.Min(Time.unscaledDeltaTime, .1f), pixel = PlayerPanelRows.Pixel, now = Time.unscaledTime;
        PanelBox goal = _dragging ? Carried() : Goal(_posX, _posY);
        // Once it can be seen it goes there step by step: the tabs move, and so does the ball.
        bool glides = _placed && !_dragging && (_side != 0 || now > _plate.From);
        _left = glides && _side == 0 ? PickMove.Near(_left, goal.X, step) : goal.X;
        _top = glides ? PickMove.Near(_top, goal.Y, step) : goal.Y;
        _placed = true;
        Vector2 origin = PanelParts.Origin(_home);
        _plate.Place(PanelGrid.Snap(origin.x + _left, pixel) - origin.x, PanelGrid.Snap(origin.y + _top, pixel) - origin.y);
        float since = now - _plate.From;
        _plate.Pose(_side * EnterFrom * PickMove.Left(since, Enter), 0f, 1f, _side == 0 ? Mathf.Clamp01(since / .2f) : 1f);
        Say();
    }

    // Where it belongs with these numbers.
    private PanelBox Goal(float posX, float posY)
    {
        float w = _plate.Box.W * _scale, h = _plate.Box.H * _scale, x, y;
        if (_side == 0)
        {
            FloatingHintLayoutMath.ComputeClampedXY(_attachedUi.width, _attachedUi.height, _plate.Box.W, _plate.Box.H, _scale, posX, posY,
                FloatingHintLayoutMath.DefaultScreenMargin, out x, out y);
            PanelBox all = Reached(new PanelBox(x, y, w, h)), free = PickMap.Clear(all, HeroPickView.Tabs, _attachedUi.width);
            return new PanelBox(x + free.X - all.X, y + free.Y - all.Y, w, h);
        }
        float lower = PickMap.Lower(_attachedUi.height);
        x = _side > 0 ? _attachedUi.width - w : 0f;
        y = PickMap.Top(posY, h, lower);
        PanelBox ball = HeroPickView.Ball(_attachedUi);
        if (ball.Right > x - PickMap.Margin && ball.X < x + w + PickMap.Margin) y = PickMap.Past(y, h, ball, lower);
        return new PanelBox(x, y, w, h);
    }

    // Where the hand has it.
    private PanelBox Carried()
    {
        float w = _plate.Box.W * _scale, h = _plate.Box.H * _scale, x = _held.x - _grip.x * w, y = _held.y - _grip.y * h;
        if (_side == 0)
            FloatingHintLayoutMath.ClampXYToBounds(_attachedUi.width, _attachedUi.height, _plate.Box.W, _plate.Box.H, _scale, x, y,
                FloatingHintLayoutMath.DefaultScreenMargin, out x, out y);
        else
        {
            float lower = PickMap.Lower(_attachedUi.height);
            x = _side > 0 ? _attachedUi.width - w : 0f;
            y = PickMap.Top(PickMap.FromTop(y, lower), h, lower);
        }
        return new PanelBox(x, y, w, h);
    }

    // With the label that sticks out of it.
    private PanelBox Reached(PanelBox at)
    {
        PanelBox reach = _piece.Reach;
        return new PanelBox(at.X + reach.X * _scale, at.Y + reach.Y * _scale, reach.W * _scale, reach.H * _scale);
    }

    private void Say()
    {
        bool rests = _plate.Pointed && !_dragging && !_locked && !XingShuUICenter.Covers;
        if (rests)
        {
            PanelBox box = _plate.OnScreen;
            PickTip.Rest(_plate, _side > 0 ? PickTip.Before(box) : _side < 0 ? PickTip.Beside(box) : box, _says ??= () => PickWords.Map(_name, _mode, _level));
        }
        else if (_resting) PanelTip.Leave(_plate);
        _resting = rests;
        PanelTip.Tick();
    }

    private void CommitDraggedPosition()
    {
        bool moved = _dragging;
        StopDrag();
        if (!moved || _plate == null || _attachedUi == null || _attachedUi.isDisposed) return;
        if (_side != 0)
        {
            _posX = _side > 0 ? XingShuConfigKeys.SelectRoleMapNamePosXDefault : 1f - XingShuConfigKeys.SelectRoleMapNamePosXDefault;
            _posY = PickMap.FromTop(_top, PickMap.Lower(_attachedUi.height));
        }
        else
        {
            FloatingHintLayoutMath.ComputeNormalizedFromXY(_attachedUi.width, _attachedUi.height, _plate.Box.W, _plate.Box.H, _scale,
                Where.X, Where.Y, FloatingHintLayoutMath.DefaultScreenMargin, out _posX, out _posY);
            // It has been let go of before the edge.
            if (PickMap.Side(_name, _posX, Beside) != 0) _posX = PickMap.Inside(_posX);
        }
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNamePosX, _posX);
        XingShuConfigService.SetFloat(XingShuConfigKeys.SelectRoleMapNamePosY, _posY);
        XingShuConfigService.Save();
    }

    private void StopDrag()
    {
        _dragging = false;
        _finger = NoFinger;
    }

    private void RemoveBadge()
    {
        StopDrag();
        if (_plate != null)
        {
            _plate.Dispose();
            PickTip.Drop();
        }
        _plate = null;
        PanelParts.Drop(ref _home);
        _attachedUi = null;
        _lastKey = "";
        _side = 0;
        _placed = _due = _resting = false;
    }

    private void OnDestroy()
    {
        RemoveBadge();
        if (_instance == this) _instance = null;
    }
}
