using System;
using System.Collections.Generic;
using Core;
using Core.Net;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.CameraPort;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;
using party.model;
using party.protocol;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone HUD module displaying each hero's active skill CD, HP, and base ATK/DEF:
/// 1) Locked non-draggable plate anchored over each 3D board character. It is the first child of
///    UIBattleInfoPanel.com_PlayerAttrInfos, so what the game's own display shows over a character
///    (changes that fly past, the sign of a hospital, counters, names of monsters) is drawn above it.
///    Effects in the scene are behind it, see PlayerHeadSigns.
/// 2) A strip under each card of the left player panel (PlayerPanelStrips), without HP, which the card shows itself.
/// </summary>
[DefaultExecutionOrder(110)] // After the camera (100), or the plates trail behind somebody who walks. Before spawn warnings.
public sealed class PlayerCombatStatusHud : MonoBehaviour
{
    private const float TextRefreshIntervalSeconds = 0.12f;
    // Somebody who is choosing often thinks again right away. The plate stays up in between.
    private const float ThoughtHoldSeconds = 1.5f;
    // The owner of a plate has to be in sight for this long before it comes back. Somebody who
    // passes from behind one button to behind the next would only have it for a blink.
    private const float ReturnDelaySeconds = 0.2f;
    private const float HeadRestSeconds = 0.25f;

    internal const string HpIconUrl = "ui://xuaw6o8jmmmw3s";
    internal const string AtkIconUrl = "ui://xuaw6o8jmmmw3v";
    internal const string DefIconUrl = "ui://xuaw6o8jmmmw3u";
    internal const string FallbackMoveIconUrl = "ui://xuaw6o8jmmmw3t";

    private sealed class PillSlot
    {
        internal long PlayerId;
        internal PlayerHeadView Head;
        internal PlayerHeadTop Top;
        internal HeadSpot Spot;
        internal double NextText, ThoughtUntil, HiddenUntil;
        // Its full size for PlateCrowd.
        internal Vector2 Full;
        internal GComponent Panel;
        internal bool ActiveInFrame;
    }

    private sealed class HeroCdEntry
    {
        internal int SkillId;
        internal int Cd = -1;
        internal int Round = -1;
        internal int LastUseRound = -1;
        internal double ConfirmedAtReal = double.NegativeInfinity;
        internal bool NeedsPveSync;
    }

    private static PlayerCombatStatusHud _instance;
    private static readonly Dictionary<long, HeroCdEntry> _heroCds = new Dictionary<long, HeroCdEntry>(8);
    private static RoomInfo _cdRoom;
    private static long _cdRoomId;
    private static long _cdRoomStartTime;
    private static int _cdRound = -1, _cdFirstRound = -1;
    private static RPCAsyncResult _cdSyncRpc;
    private static double _cdSyncDeadlineReal;
    private static double _nextCdSyncReal;
    private static int _cdSyncCursor;

    private readonly List<PillSlot> _headsThisFrame = new List<PillSlot>(4);
    private readonly List<HeadSpot> _headSpots = new List<HeadSpot>(4);
    // Parts of the game's own display that are drawn over the plates.
    private readonly List<PlateBox> _headCovers = new List<PlateBox>(16);
    private readonly List<PanelBox> _chatCovers = new List<PanelBox>(2);
    private readonly PlayerHeadPlacement _headPlacement = new PlayerHeadPlacement();
    private readonly Dictionary<long, PillSlot> _headPills = new Dictionary<long, PillSlot>(4);
    private readonly PlayerPanelStrips _strips = new PlayerPanelStrips(PanelPlace.Strip);
    private readonly PlayerPanelNames _names = new PlayerPanelNames();
    private readonly PanelGuard _stripGuard = new PanelGuard("strip"), _nameGuard = new PanelGuard("names");
    private Func<BattlePlayerData, StripReading> _readStrip;
    private readonly PlayerMoveSpeed _moveSpeed = new PlayerMoveSpeed();
    private Tools.Signal _boundBuffSignal;

    private bool _enabled = XingShuConfigKeys.PlayerCombatHudEnabledDefault;
    private bool _showHead = XingShuConfigKeys.PlayerCombatHudShowHeadDefault;
    private bool _showAvatar = XingShuConfigKeys.PlayerCombatHudShowAvatarDefault;
    private bool _restyleNames = XingShuConfigKeys.PlayerPanelNamesDefault;
    private float _headOffsetY = XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault;
    private float _scale = XingShuConfigKeys.PlayerCombatHudScaleDefault;
    private bool _showCd = XingShuConfigKeys.PlayerCombatHudShowCdDefault;
    private bool _showHp = XingShuConfigKeys.PlayerCombatHudShowHpDefault;
    private bool _showAtkDef = XingShuConfigKeys.PlayerCombatHudShowAtkDefDefault;
    private bool _showStripDelta = XingShuConfigKeys.PlayerCombatHudShowStripDeltaDefault;
    private bool _showMove = XingShuConfigKeys.PlayerCombatHudShowMoveDefault;
    private bool _showFigure = XingShuConfigKeys.PlayerCombatHudShowFigureDefault;

    private GComponent _attachedHeadLayer;
    private double _nextTextRefresh, _nextErrorLog;
    // How large the plates over the heads are because of the camera, since when that is so, and
    // the one of these sizes they are drawn for.
    private float _headZoom = 1f, _headDrawnZoom = 1f;
    private double _headZoomFrom;
    // When there have been plates over the heads, and what makes a screen pixel of them full size.
    private int _headFrame;
    private float _headFull = 1f;

    internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled &&
        _instance._enabled && _instance._showHead &&
        (_instance._showCd || _instance._showHp || _instance._showAtkDef || _instance._showMove);

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudEnabled, XingShuConfigKeys.PlayerCombatHudEnabledDefault);

    internal static bool ShowHead => _instance != null
        ? _instance._showHead
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowHead, XingShuConfigKeys.PlayerCombatHudShowHeadDefault);

    internal static bool ShowAvatar => _instance != null
        ? _instance._showAvatar
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowAvatar, XingShuConfigKeys.PlayerCombatHudShowAvatarDefault);

    internal static bool RestyleNames => _instance != null
        ? _instance._restyleNames
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerPanelNames, XingShuConfigKeys.PlayerPanelNamesDefault);

    internal static float HeadOffsetY => _instance != null
        ? _instance._headOffsetY
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.PlayerCombatHudHeadOffsetY, XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault),
            XingShuConfigKeys.PlayerCombatHudHeadOffsetYMin, XingShuConfigKeys.PlayerCombatHudHeadOffsetYMax, XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault);

    internal static float Scale => _instance != null
        ? _instance._scale
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.PlayerCombatHudScale, XingShuConfigKeys.PlayerCombatHudScaleDefault),
            XingShuConfigKeys.PlayerCombatHudScaleMin, XingShuConfigKeys.PlayerCombatHudScaleMax, XingShuConfigKeys.PlayerCombatHudScaleDefault);

    internal static bool ShowCd => _instance != null
        ? _instance._showCd
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowCd, XingShuConfigKeys.PlayerCombatHudShowCdDefault);

    internal static bool ShowHp => _instance != null
        ? _instance._showHp
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowHp, XingShuConfigKeys.PlayerCombatHudShowHpDefault);

    internal static bool ShowAtkDef => _instance != null
        ? _instance._showAtkDef
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowAtkDef, XingShuConfigKeys.PlayerCombatHudShowAtkDefDefault);

    internal static bool ShowStripDelta => _instance != null
        ? _instance._showStripDelta
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowStripDelta, XingShuConfigKeys.PlayerCombatHudShowStripDeltaDefault);

    internal static bool ShowMove => _instance != null
        ? _instance._showMove
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowMove, XingShuConfigKeys.PlayerCombatHudShowMoveDefault);

    // The pixel figure of the character on its plate over the head.
    internal static bool ShowFigure => _instance != null
        ? _instance._showFigure
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowFigure, XingShuConfigKeys.PlayerCombatHudShowFigureDefault);

    internal static void SetEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudEnabled, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._enabled = value;
            _instance._nextTextRefresh = 0f;
            if (!value)
            {
                HidePool(_instance._headPills);
                _instance._strips.Clear();
            }
        }
    }

    internal static void SetShowHead(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowHead, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showHead = value;
            _instance._nextTextRefresh = 0f;
            if (!value) HidePool(_instance._headPills);
        }
    }

    internal static void SetShowAvatar(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowAvatar, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showAvatar = value;
            _instance._nextTextRefresh = 0f;
            if (!value) _instance._strips.Clear();
        }
    }

    internal static void SetRestyleNames(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerPanelNames, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._restyleNames = value;
    }

    internal static void SetHeadOffsetY(float offY)
    {
        float y = FloatingHintLayoutMath.FiniteClamp(
            offY, XingShuConfigKeys.PlayerCombatHudHeadOffsetYMin, XingShuConfigKeys.PlayerCombatHudHeadOffsetYMax, XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.PlayerCombatHudHeadOffsetY, y);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._headOffsetY = y;
        }
    }

    internal static void SetScale(float scale)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            scale, XingShuConfigKeys.PlayerCombatHudScaleMin, XingShuConfigKeys.PlayerCombatHudScaleMax, XingShuConfigKeys.PlayerCombatHudScaleDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.PlayerCombatHudScale, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._scale = clamped;
        }
    }

    internal static void SetShowCd(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowCd, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showCd = value;
            _instance._nextTextRefresh = 0f;
        }
    }

    internal static void SetShowHp(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowHp, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showHp = value;
            _instance._nextTextRefresh = 0f;
        }
    }

    internal static void SetShowAtkDef(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowAtkDef, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showAtkDef = value;
            _instance._nextTextRefresh = 0f;
        }
    }

    internal static void SetShowStripDelta(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowStripDelta, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showStripDelta = value;
            _instance._nextTextRefresh = 0f;
        }
    }

    internal static void SetShowFigure(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowFigure, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showFigure = value;
            _instance._nextTextRefresh = 0f;
        }
    }

    internal static void SetShowMove(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowMove, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showMove = value;
            _instance._nextTextRefresh = 0f;
        }
    }

    internal static void ResetLayout()
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudEnabled, XingShuConfigKeys.PlayerCombatHudEnabledDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowHead, XingShuConfigKeys.PlayerCombatHudShowHeadDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowAvatar, XingShuConfigKeys.PlayerCombatHudShowAvatarDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerPanelNames, XingShuConfigKeys.PlayerPanelNamesDefault);
        PanelPlace.Strip.Reset();
        XingShuConfigService.SetFloat(XingShuConfigKeys.PlayerCombatHudHeadOffsetY, XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.PlayerCombatHudScale, XingShuConfigKeys.PlayerCombatHudScaleDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowCd, XingShuConfigKeys.PlayerCombatHudShowCdDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowHp, XingShuConfigKeys.PlayerCombatHudShowHpDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowAtkDef, XingShuConfigKeys.PlayerCombatHudShowAtkDefDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowStripDelta, XingShuConfigKeys.PlayerCombatHudShowStripDeltaDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowMove, XingShuConfigKeys.PlayerCombatHudShowMoveDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerCombatHudShowFigure, XingShuConfigKeys.PlayerCombatHudShowFigureDefault);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._enabled = XingShuConfigKeys.PlayerCombatHudEnabledDefault;
            _instance._showHead = XingShuConfigKeys.PlayerCombatHudShowHeadDefault;
            _instance._showAvatar = XingShuConfigKeys.PlayerCombatHudShowAvatarDefault;
            _instance._restyleNames = XingShuConfigKeys.PlayerPanelNamesDefault;
            _instance._headOffsetY = XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault;
            _instance._scale = XingShuConfigKeys.PlayerCombatHudScaleDefault;
            _instance._showCd = XingShuConfigKeys.PlayerCombatHudShowCdDefault;
            _instance._showHp = XingShuConfigKeys.PlayerCombatHudShowHpDefault;
            _instance._showAtkDef = XingShuConfigKeys.PlayerCombatHudShowAtkDefDefault;
            _instance._showStripDelta = XingShuConfigKeys.PlayerCombatHudShowStripDeltaDefault;
            _instance._showMove = XingShuConfigKeys.PlayerCombatHudShowMoveDefault;
            _instance._showFigure = XingShuConfigKeys.PlayerCombatHudShowFigureDefault;
            _instance._nextTextRefresh = 0f;
        }
    }

    public static void Install(GameObject host)
    {
        if (_instance != null || host == null) return;
        _instance = host.AddComponent<PlayerCombatStatusHud>();
        _instance.LoadConfig();
        // Keep the shared control available even if monster modules are disabled.
        MonsterHeadBadgeHost.Install(host);
    }

    private void LoadConfig()
    {
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudEnabled, XingShuConfigKeys.PlayerCombatHudEnabledDefault);
        _showHead = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowHead, XingShuConfigKeys.PlayerCombatHudShowHeadDefault);
        _showAvatar = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowAvatar, XingShuConfigKeys.PlayerCombatHudShowAvatarDefault);
        _restyleNames = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerPanelNames, XingShuConfigKeys.PlayerPanelNamesDefault);
        _headOffsetY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.PlayerCombatHudHeadOffsetY, XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault),
            XingShuConfigKeys.PlayerCombatHudHeadOffsetYMin, XingShuConfigKeys.PlayerCombatHudHeadOffsetYMax, XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault);
        _scale = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.PlayerCombatHudScale, XingShuConfigKeys.PlayerCombatHudScaleDefault),
            XingShuConfigKeys.PlayerCombatHudScaleMin, XingShuConfigKeys.PlayerCombatHudScaleMax, XingShuConfigKeys.PlayerCombatHudScaleDefault);
        _showCd = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowCd, XingShuConfigKeys.PlayerCombatHudShowCdDefault);
        _showHp = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowHp, XingShuConfigKeys.PlayerCombatHudShowHpDefault);
        _showAtkDef = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowAtkDef, XingShuConfigKeys.PlayerCombatHudShowAtkDefDefault);
        _showStripDelta = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowStripDelta, XingShuConfigKeys.PlayerCombatHudShowStripDeltaDefault);
        _showMove = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowMove, XingShuConfigKeys.PlayerCombatHudShowMoveDefault);
        _showFigure = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerCombatHudShowFigure, XingShuConfigKeys.PlayerCombatHudShowFigureDefault);
    }

    private void LateUpdate()
    {
        TickNames();
        try
        {
            Tick();
        }
        catch (Exception ex)
        {
            ClearAll();
            LogError(ex);
        }
    }

    // Whether there are values to show makes no difference to the names.
    private void TickNames()
    {
        if (!_enabled || !_restyleNames || !PlayerPanelRows.InMatch)
        {
            _names.Clear();
            return;
        }
        if (!_nameGuard.Ready) return;
        try
        {
            _names.Tick();
        }
        catch (Exception ex)
        {
            _nameGuard.Report(ex);
            _names.Clear();
        }
    }

    // Everything is built again in the next frame. The log is the only place that tells why the
    // plates were gone.
    private void LogError(Exception ex)
    {
        double now = ThinkingClock.RealSeconds();
        if (now < _nextErrorLog) return;
        _nextErrorLog = now + 10d;
        XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[XingShu PlayerHud] " + ex);
    }

    private void Tick()
    {
        if (!_enabled || (!_showHead && !_showAvatar) || (!_showCd && !_showHp && !_showAtkDef && !_showMove)
            || !SimpleSingletonProvider<SceneManager>.hasInstance
            || SimpleSingletonProvider<SceneManager>.inst.currentType == null
            || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle
            || !SimpleSingletonProvider<GameLogicManager>.hasInstance
            || !SimpleSingletonProvider<UIManager>.hasInstance)
        {
            ClearAll();
            return;
        }

        var uiMgr = SimpleSingletonProvider<UIManager>.inst;
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        var fight = logic.fight?.battleFightData;
        var battleInfoUi = logic.battle?.battleInfo?.UIObject;
        if ((fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(uiMgr) != null)
        {
            HidePool(_headPills);
            // The game folds the whole column away. The strips stay as they are, so
            // that everything beside them is in place when it comes back.
            TickAvatarLayer(battleInfoUi, false);
            return;
        }

        var players = logic.battle?.PlayerDatas;
        if (battleInfoUi == null || battleInfoUi.isDisposed || !battleInfoUi.visible || !battleInfoUi.onStage
            || battleInfoUi.width < 320f || battleInfoUi.height < 240f
            || players == null)
        {
            HidePool(_headPills);
            return;
        }

        double now = ThinkingClock.RealSeconds();
        bool refreshText = now >= _nextTextRefresh;
        EnsureBuffSignalBound(logic);
        if (_showCd)
        {
            TickPveTeammateCdSync(logic, players);
        }
        if (refreshText)
        {
            _nextTextRefresh = now + TextRefreshIntervalSeconds;
        }

        try
        {
            TickHeadLayer(battleInfoUi, players, refreshText);
        }
        catch (Exception ex)
        {
            // A recycled board panel must not interrupt the draggable avatar bar.
            DisposePool(_headPills);
            _headsThisFrame.Clear();
            _headSpots.Clear();
            LogError(ex);
        }
        TickAvatarLayer(battleInfoUi, refreshText);
    }

    private void TickHeadLayer(UIBattleInfoPanel battleInfoUi, List<BattlePlayerData> players, bool refreshText)
    {
        _headsThisFrame.Clear();
        _headSpots.Clear();
        // Fold the complete board panel, including its pointer. Keep tracking
        // cooldowns and updating the independent avatar bar in Tick().
        if (!_showHead || MonsterHeadBadgeHost.HintsCollapsed)
        {
            HidePool(_headPills);
            return;
        }

        GComponent headLayer = battleInfoUi.com_PlayerAttrInfos ?? battleInfoUi.com_AttrInfos;
        Camera cam = BattleSceneController.inst != null ? BattleSceneController.inst.mainCamera : null;
        if (cam == null) cam = Camera.main;

        if (!IsVisibleTree(headLayer)
            || cam == null || cam.targetTexture != null)
        {
            HidePool(_headPills);
            return;
        }

        if (_attachedHeadLayer != headLayer)
        {
            DisposePool(_headPills);
            _attachedHeadLayer = headLayer;
        }

        BeginFrame(_headPills);
        float shrink = HeadZoom();
        float usual = _scale * PlayerHeadView.DeviceScale, headScale = usual * shrink;
        var display = headLayer.displayObject;
        var unit = (display.LocalToGlobal(new Vector2(100f, 100f)) - display.LocalToGlobal(Vector2.zero)) / 100f;
        if (!PortMath.Finite(unit.x) || !PortMath.Finite(unit.y) || unit.x <= .01f || unit.y <= .01f)
        {
            HidePool(_headPills);
            return;
        }
        float margin = 5f * Screen.height / 1080f;
        var screen = new PlateBox(margin, margin, Screen.width - margin * 2f, Screen.height - margin * 2f);
        var native = battleInfoUi.com_BattlePlayer?.com_Container?.com_Player_1?.com_player as UICom_PlayerInfo;
        string font = native?.txt_Gold != null && !native.txt_Gold.isDisposed ? native.txt_Gold.textFormat.font : null;
        float pixel = PlayerHeadLayout.Coarser(1f / (usual * unit.x), _headDrawnZoom);
        if (refreshText || _headCovers.Count == 0) CollectHeadCovers(battleInfoUi, margin);
        bool busy = false, drawn = false;
        double now = ThinkingClock.RealSeconds();

        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero
                || p.CharacterInst == null || !p.CharacterInst.gameObject.activeInHierarchy)
            {
                continue;
            }

            PillSlot slot = EnsureHeadPill(headLayer, p.player.Id);
            if (slot.ActiveInFrame) continue;
            // Asked for before the height of the head is known, so that the figure is
            // there as soon as the plate.
            if (_showFigure && !slot.Head.Initialized) PlayerHeadFigure.Get(p.GetCharacterHeadUrl());
            if (!TryGetBoardHeadAnchor(p.CharacterInst, slot.Top, cam, out Vector3 head, out Vector3 feet)) continue;

            float headY = Screen.height - head.y, feetY = Screen.height - feet.y;
            if (head.x < 0f || head.x > Screen.width || headY > Screen.height + 24f * unit.y ||
                HeadOwnerHidden(head.x, headY + .3f * (feetY - headY)))
            {
                slot.HiddenUntil = now + ReturnDelaySeconds;
            }
            if (now < slot.HiddenUntil) continue;

            // Also in turns, except for a plate that is about to be drawn for the first time. Texts
            // do not count here: with few frames per second there is one in each of them.
            if ((!drawn || !slot.Head.Initialized || !slot.Panel.visible) && slot.Head.Fit(pixel, font)) busy = drawn = true;
            // The end of a round changes all plates at once. They take turns, one in every
            // frame, unless somebody has waited for too long.
            double late = now - slot.NextText;
            if (!slot.Head.Initialized || (slot.Head.HasContent && !slot.Panel.visible) ||
                late > TextRefreshIntervalSeconds || (late >= 0d && !busy))
            {
                RefreshHead(p, slot.Head);
                slot.NextText = now + TextRefreshIntervalSeconds;
                busy = true;
            }
            if (!slot.Head.HasContent) continue;
            slot.ActiveInFrame = true;
            var panel = slot.Panel;
            float scale = Mathf.Min(headScale, Mathf.Min(screen.W / (panel.width * unit.x), screen.H / (panel.height * unit.y)));
            panel.SetScale(scale, scale);
            var spot = slot.Spot;
            // A plate that was hidden appears in its place instead of sliding there.
            if (!panel.visible) spot.Settled = false;
            spot.Walking = slot.Top.Walking;
            spot.X = head.x;
            spot.Head = headY;
            spot.Body = feetY - headY;
            spot.Width = panel.width * scale * unit.x;
            spot.Height = panel.height * scale * unit.y;
            spot.Crest = slot.Head.Crest * scale * unit.y;
            spot.Reach = (spot.Width + spot.Height) / shrink;
            spot.Carry(ref spot.Mark, HeadMark(p.CharacterInst, cam, feet.x, margin), 1.5f * margin);
            if (refreshText || !spot.Settled) CarrySigns(slot, p.CharacterInst, cam, margin);
            _headsThisFrame.Add(slot);
            _headSpots.Add(spot);
        }

        HideInactive(_headPills);
        if (_headsThisFrame.Count == 0) return;
        _headFrame = Time.frameCount;
        _headFull = 1f / (shrink * unit.y);
        _headPlacement.Arrange(_headSpots, screen, margin, (PlayerHeadLayout.HeadGap - _headOffsetY) * shrink * unit.y,
            PlayerHeadShape.TipReach * headScale * unit.y, MonsterHeadBadgeHost.BoardPlacement(), _headCovers);
        foreach (var slot in _headsThisFrame)
        {
            var panel = slot.Panel;
            var spot = slot.Spot;
            var box = _headPlacement.Settle(spot, Time.unscaledDeltaTime);
            // SetXY expects coordinates from the parent's top-left, irrespective of its pivot.
            // Whole screen pixels keep the edges and digits of the plate sharp.
            float left = Mathf.Round(box.X), top = Mathf.Round(box.Y);
            var pos = display.GlobalToLocal(new Vector2(left, top));
            slot.Head.PointTo((spot.X - left) / (panel.scaleX * unit.x),
                PlayerHeadPlacement.Pushed(spot) / (panel.scaleY * unit.y));
            PlateBox figure = slot.Head.Figure;
            float zoom = panel.scaleX * unit.x;
            slot.Head.Crop(spot.Crest <= 0f ? 0f : PlayerHeadPlacement.Seen(
                new PlateBox(spot.Box.X + figure.X * zoom, spot.Box.Y, figure.W * zoom, spot.Crest), _headCovers, margin));
            panel.SetXY(pos.x, pos.y);
            panel.visible = true;
        }
    }

    // The player says how small the plates may get while the free camera is far away. Every step
    // of it would draw all of them again: until it rests, they are only stretched.
    private float HeadZoom()
    {
        float zoom = MapCameraProjection.LabelZoom >= 0.999f ? 1f : MapCameraProjection.HeadSize(MapCameraGUI.LeastHead);
        double now = ThinkingClock.RealSeconds();
        if (Mathf.Abs(zoom - _headZoom) > .001f)
        {
            _headZoom = zoom;
            _headZoomFrom = now;
        }
        else if (now - _headZoomFrom >= HeadRestSeconds) _headDrawnZoom = _headZoom;
        return zoom;
    }

    // Where the plates belong and how large they usually are, for whoever decides how small they get.
    // That comes first in a frame, so it is what the last one had. Nobody has to make room for
    // somebody who only walks by.
    internal static void AddTo(PlateCrowd crowd, GComponent layer)
    {
        if (_instance == null || Time.frameCount - _instance._headFrame > 1) return;
        foreach (PillSlot slot in _instance._headsThisFrame)
        {
            HeadSpot spot = slot.Spot;
            if (spot.Walking) continue;
            // Drawn for another size a plate is a pixel larger or smaller, which must not count:
            // it could go on for ever.
            Vector2 full = new Vector2(spot.Width, spot.Height) * _instance._headFull;
            if (Mathf.Abs(full.x - slot.Full.x) > 8f || Mathf.Abs(full.y - slot.Full.y) > 8f) slot.Full = full;
            Vector2 at = layer.displayObject.GlobalToLocal(new Vector2(spot.X, spot.Head));
            crowd.AddHead(at.x, at.y, slot.Full.x, slot.Full.y, PlayerHeadLayout.HeadGap - _instance._headOffsetY);
        }
    }

    // The upper edge of the screen belongs to the game: buttons, the progress of a
    // campaign or the score of two teams, depending on the mode. A bar right below
    // tells whose turn begins and who is choosing something.
    private void CollectHeadCovers(UIBattleInfoPanel ui, float margin)
    {
        _headCovers.Clear();
        AddHeadCover(ui.btn_ESC, margin);
        AddHeadCover(ui.btn_RoundCondition, margin);
        AddHeadCover(ui.btn_VictoryCondition, margin);
        AddHeadCover(ui.com_MapInfo?.com_Minimap, margin);
        // The picture on this button is wider than the button itself.
        AddHeadCovers(ui.com_MapInfo?.btn_ShowMap, margin);
        AddHeadCovers(ui.com_GameModeComponent, margin);
        AddHeadCover(ui.btn_WatchFollowSwitch, margin);
        AddHeadCovers(ui.com_CampaignTask, margin);
        // Older versions of the game do not have these two.
        AddHeadCovers((ui.GetChild("com_btns") as GComponent)?.GetChild("list_btns") as GComponent, margin);
        AddHeadCovers(ui.GetChild("com_HeroTrial") as GComponent, margin);
        // Windows of this mod are drawn over the whole game, and some stay open for a match.
        XingShuOverlayInput.AddOpenWindows(_headCovers, margin);
        // This one is part of the game's display instead of having a canvas of its own.
        AddHeadCover(ui.GetChild("XINGSHU_MegathSkillDamagePanel"), margin);
        if (SimpleSingletonProvider<UIManager>.hasInstance)
        {
            var tips = SimpleSingletonProvider<UIManager>.inst.tips?.contentPane as UITipsWindow;
            AddHeadCover(tips?.com_RoundStart, margin);
            AddHeadCover(tips?.com_Thinking, margin);
        }
        AddHeadCover(GRoot.inst?.GetChild("__xs_action_nav_bar__"), margin);
        AddHeadCover(GRoot.inst?.GetChild(StatsBoardView.CoverName), margin);
        GObject speed = GRoot.inst?.GetChild(SpeedPadView.CoverName);
        if (speed != null && speed.width > 0f) AddHeadCover(speed, margin);
        AddHeadCover(GRoot.inst?.GetChild(OrderButton.Name), margin);
        AddHeadCover(GRoot.inst?.GetChild(OrderQueueView.Name), margin);
        AddHeadCovers(TeamPickView.Cover, margin);
        if (GRoot.inst != null)
        {
            _chatCovers.Clear();
            FriendChatRuntime.Occupied(_chatCovers);
            for (int i = 0; i < _chatCovers.Count; i++)
            {
                PanelBox slip = _chatCovers[i];
                Vector2 a = GRoot.inst.LocalToGlobal(new Vector2(slip.X, slip.Y));
                Vector2 b = GRoot.inst.LocalToGlobal(new Vector2(slip.Right, slip.Bottom));
                if (PortMath.Finite(a.x) && PortMath.Finite(a.y) && PortMath.Finite(b.x) && PortMath.Finite(b.y))
                    _headCovers.Add(new PlateBox(a.x - margin, a.y - margin, b.x - a.x + margin * 2f, b.y - a.y + margin * 2f));
            }
        }
    }

    private void AddHeadCovers(GComponent parts, float margin)
    {
        if (parts == null || parts.isDisposed) return;
        for (int i = 0; i < parts.numChildren; i++) AddHeadCover(parts.GetChildAt(i), margin);
    }

    private void AddHeadCover(GObject part, float margin)
    {
        PlateBox box = ScreenBox(part, margin);
        if (box.W > 0f) _headCovers.Add(box);
    }

    // Where a part of the game's display is, with some space around it. Empty while it is hidden.
    private static PlateBox ScreenBox(GObject part, float margin)
    {
        if (!IsVisibleTree(part)) return default(PlateBox);
        // The local origin is the pivot when that is the anchor.
        float x = part.pivotAsAnchor ? -part.pivotX * part.width : 0f;
        float y = part.pivotAsAnchor ? -part.pivotY * part.height : 0f;
        Vector2 a = part.LocalToGlobal(new Vector2(x, y)), b = part.LocalToGlobal(new Vector2(x + part.width, y + part.height));
        if (!PortMath.Finite(a.x) || !PortMath.Finite(a.y) || !PortMath.Finite(b.x) || !PortMath.Finite(b.y)) return default(PlateBox);
        return new PlateBox(a.x - margin, a.y - margin, b.x - a.x + margin * 2f, b.y - a.y + margin * 2f);
    }

    // What the game's own display keeps over a head for longer than a moment: the sign of a
    // hospital, or a counter of the map. The changes that fly past are no reason to move, they
    // are drawn over the plate. Nor is anything that only stands beside the character.
    private static PlateBox HeadMark(Character owner, Camera camera, float feetX, float margin)
    {
        var mark = default(PlateBox);
        var info = owner.window?.Com_PlayerAttrInfo;
        if (info == null || info.isDisposed || owner.characterObject == null) return mark;
        // The game has put all of it in its place before the camera moved.
        Vector3 at = camera.WorldToScreenPoint(owner.characterObject.position);
        Vector2 before = info.LocalToGlobal(Vector2.zero);
        float dx = at.x - before.x, dy = Screen.height - at.y - before.y;
        for (int i = 0; i < info.numChildren; i++)
        {
            GObject part = info.GetChildAt(i);
            if (part == info.list_AttrChange || !part.visible) continue;
            // A counter at zero stays there without its contents.
            GObject contents = (part as GComponent)?.GetChild("group_Counter");
            if (contents != null && !contents.visible) continue;
            PlateBox box = ScreenBox(part, margin);
            box = new PlateBox(box.X + dx, box.Y + dy, box.W, box.H);
            if (box.X < feetX && box.Right > feetX) mark = mark.Union(box);
        }
        return mark;
    }

    // The same for effects in the scene. They follow the character, so their place next to the
    // head stays right until they are looked for again.
    private static void CarrySigns(PillSlot slot, Character owner, Camera camera, float margin)
    {
        HeadSpot spot = slot.Spot;
        PlayerHeadSigns.Find(owner.EffectContainer, camera, spot.X, spot.Width * .5f, margin, out PlateBox sign, out PlateBox thought);
        spot.Carry(ref spot.Sign, sign, 1.5f * margin);
        double now = ThinkingClock.RealSeconds();
        if (thought.W > 0f) slot.ThoughtUntil = now + ThoughtHoldSeconds;
        else if (now < slot.ThoughtUntil) return;
        spot.Carry(ref spot.Thought, thought, 1.5f * margin);
    }

    // The face is above the screen or behind the display of the game, so there is
    // hardly anybody left for a plate to belong to.
    private bool HeadOwnerHidden(float x, float face)
    {
        if (face < 0f) return true;
        foreach (var cover in _headCovers)
        {
            if (x > cover.X && x < cover.Right && face > cover.Y && face < cover.Bottom) return true;
        }
        return false;
    }

    private static bool TryGetBoardHeadAnchor(Character owner, PlayerHeadTop top, Camera camera,
        out Vector3 head, out Vector3 feet)
    {
        head = feet = default(Vector3);
        var animator = owner.characterAnimator;
        if (animator == null || animator.IsHide())
        {
            return false;
        }
        SpriteRenderer sr = animator.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null)
        {
            return false;
        }
        float normal = animator.defaultAnimationScale;
        if (!top.Track(sr.sprite, normal, Time.unscaledDeltaTime, out Vector2 local)) return false;
        // The pictures of a cheering character are drawn larger, and the game shrinks
        // the sprite for as long as it shows them. The height is the one of a standing
        // character, so it has to keep the normal scale.
        Vector3 now = sr.transform.localScale;
        head = camera.WorldToScreenPoint(sr.transform.TransformPoint(
            local.x * normal / Mathf.Abs(now.x), local.y * normal / Mathf.Abs(now.y), 0f));
        feet = camera.WorldToScreenPoint(sr.transform.position);
        return NativeHeadAnchor.Finite(head) && NativeHeadAnchor.Finite(feet) && head.z > camera.nearClipPlane;
    }

    // refreshText: time to read the values again.
    private void TickAvatarLayer(UIBattleInfoPanel battleInfoUi, bool refreshText)
    {
        if (!_showAvatar || (!_showCd && !_showAtkDef && !_showMove))
        {
            _strips.Clear();
            return;
        }
        if (battleInfoUi == null || !_stripGuard.Ready) return;
        try
        {
            _strips.Tick(new StripSettings { Dial = _showCd, Stats = _showAtkDef, Move = _showMove }, _readStrip ??= ReadStrip, refreshText);
        }
        catch (Exception ex)
        {
            _stripGuard.Report(ex);
            _strips.Clear();
        }
    }

    private StripReading ReadStrip(BattlePlayerData p)
    {
        var reading = new StripReading();
        if (_showCd)
        {
            reading.Dial = !ReadCooldown(p, out reading.Remaining, out reading.Rounds, out bool known) ? StripDial.Passive
                : !known ? StripDial.Unknown : reading.Remaining > 0 ? StripDial.Cooling : StripDial.Ready;
        }
        if (_showAtkDef)
        {
            var hero = p.player.Hero;
            reading.Attack = p.Property?.ATK != null ? p.Property.ATK.Value : hero.Attack;
            reading.Defense = p.Property?.DEF != null ? p.Property.DEF.Value : hero.Defense;
            reading.AttackChange = reading.Attack - hero.Attack;
            reading.DefenseChange = reading.Defense - hero.Defense;
            reading.HideDelta = !_showStripDelta;
        }
        if (_showMove) reading.Move = _moveSpeed.Read(p);
        return reading;
    }

    // False for somebody without an active skill. remaining: rounds until it can be used
    // again. known: whether that can be told, because the server does not always say it
    // about the others.
    private static bool ReadCooldown(BattlePlayerData p, out int remaining, out int rounds, out bool known)
    {
        remaining = rounds = 0;
        known = false;
        int skillId = p.player.GetBattleActiveSkillId();
        if (skillId <= 0 || StaticConfigure.Skill?.InfoDict == null
            || !StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out var skill) || skill == null || skill.Round <= 0)
        {
            return false;
        }
        long pid = p.player.Id;
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        var room = logic.room?.curRoomInfo;
        // Only of the player at this screen does the game keep the number itself. For all
        // the others, and for everybody while watching, it writes 0 when it is told nothing.
        bool own = logic.account != null && logic.account.IsSelf(pid) && !(logic.watch != null && logic.watch.PlayerIsWatcher());
        int round = room != null ? Math.Max(_cdRound, room.Round) : _cdRound;
        bool tracked = _heroCds.TryGetValue(pid, out var entry) && entry.SkillId == skillId && entry.Cd >= 0;
        int property = p.Property?.activeSkillCD != null ? p.Property.activeSkillCD.Value : -1;
        rounds = skill.Round;
        // Not BattlePlayerData.SkillCD: that stays as it was when somebody was looked up.
        // The same number has reached ObserveHeroInfo.
        remaining = Math.Max(0, PlayerCombatStatusPolicy.ResolveHeroActiveSkillCd(own, property, tracked,
            tracked ? PlayerCombatStatusPolicy.ProjectRoundCooldown(entry.Cd, entry.Round, round) : -1,
            room != null && room.IsPVE(), -1));
        // Every hero starts with the skill ready, and the server announces each use of
        // it. So nothing is unknown to somebody who has been there from before the first
        // round, or for as long as the skill needs.
        known = tracked || own && property >= 0
            || room?.info != null && _cdRoomId == room.info.Id && _cdRoomStartTime == room.info.StartTime
            && (_cdFirstRound < 1 || round - _cdFirstRound >= skill.Round);
        return true;
    }

    private static bool IsVisibleTree(GObject obj)
    {
        if (obj == null || obj.isDisposed || !obj.onStage) return false;
        for (GObject node = obj; node != null; node = node.parent)
        {
            if (node.isDisposed || !node.visible || node.alpha <= 0.01f || node.displayObject == null || !node.displayObject.visible)
            {
                return false;
            }
        }
        return true;
    }

    private void RefreshHead(BattlePlayerData p, PlayerHeadView view)
    {
        // Starts empty every time, so a reading that was switched off cannot stay behind.
        var reading = new HeadReading();
        if (_showCd)
        {
            ResolveCdShortText(p, out _, out reading.Cooldown, out reading.Remaining, out reading.Rounds, head: true);
            // A passive or unknown skill has no rounds to count, so it gets no stopwatch.
            reading.HasCooldown = reading.Rounds > 0;
        }
        if (_showHp)
        {
            reading.HasHealth = true;
            ResolveHpShortText(p, out _, out reading.Hp, out reading.MaxHp);
        }
        if (_showAtkDef)
        {
            var hero = p.player.Hero;
            reading.HasStats = true;
            reading.Attack = p.Property?.ATK != null ? p.Property.ATK.Value : hero.Attack;
            reading.Defense = p.Property?.DEF != null ? p.Property.DEF.Value : hero.Defense;
            reading.AttackChange = PlayerHeadLayout.Change(reading.Attack, hero.Attack);
            reading.DefenseChange = PlayerHeadLayout.Change(reading.Defense, hero.Defense);
        }
        if (_showMove)
        {
            reading.Move = _moveSpeed.Read(p);
            reading.HasMove = reading.Move != 0;
        }
        view.Show(reading, ResolveSlotAccentColor(p), _showFigure ? PlayerHeadFigure.Get(p.GetCharacterHeadUrl()) : null);
    }

    private static string ResolveHpShortText(BattlePlayerData p, out Color color, out int hp, out int maxHp)
    {
        var hero = p.player.Hero;
        hp = p.Property?.HP != null ? p.Property.HP.Value : hero.Hp;
        maxHp = (p.Property != null && p.Property.maxHP > 0) ? p.Property.maxHP : hero.MaxHp;
        color = hp <= 2 ? new Color(1f, 0.55f, 0.63f, 1f) : new Color(1f, 1f, 1f, 1f);
        return $"{hp}/{maxHp}";
    }

    // total stays 0 for a passive or unknown skill, remaining stays -1 until it is known.
    private static string ResolveCdShortText(BattlePlayerData p, out Color color, out HeadTone tone,
        out int remaining, out int total, bool head)
    {
        remaining = -1;
        total = 0;
        int skillId = p.player.GetBattleActiveSkillId();
        int maxCd = 0;
        bool passive = false;
        tone = HeadTone.Muted;
        if (skillId > 0)
        {
            try
            {
                if (StaticConfigure.Skill != null && StaticConfigure.Skill.InfoDict != null
                    && StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out var scfg) && scfg != null)
                {
                    maxCd = scfg.Round;
                    passive = scfg.SkillType == SkillType.Passive;
                }
            }
            catch { }
        }
        if (skillId > 0 && maxCd > 0 && !(head && passive))
        {
            total = maxCd;
            var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            long pid = p.player.Id;
            bool isSelf = logic?.account != null && logic.account.IsSelf(pid);
            bool isWatchedSelf = logic?.watch != null && logic.watch.PlayerIsWatcher() && pid == logic.watch.SubscribePlayerId.Value;
            var room = logic?.room?.curRoomInfo;
            bool isPve = room != null && room.IsPVE();
            int currentRound = room != null ? Math.Max(_cdRound, room.Round) : _cdRound;

            bool hasTracked = _heroCds.TryGetValue(pid, out var entry) && entry.SkillId == skillId && entry.Cd >= 0;
            int trackedCd = hasTracked ? PlayerCombatStatusPolicy.ProjectRoundCooldown(entry.Cd, entry.Round, currentRound) : -1;
            int propCd = p.Property?.activeSkillCD != null ? p.Property.activeSkillCD.Value : -1;
            int curCd = PlayerCombatStatusPolicy.ResolveHeroActiveSkillCd(
                isSelf || isWatchedSelf,
                propCd,
                hasTracked,
                trackedCd,
                isPve,
                p.SkillCD);
            color = curCd <= 0 ? new Color(0.49f, 1f, 0.61f, 1f) : new Color(1f, 0.78f, 0.34f, 1f);
            if (head)
            {
                // A zero in the default field of a remote player is not a
                // ready signal. Keep the existing avatar bar's fallback intact.
                bool known = ReadCooldown(p, out curCd, out _, out bool sure) && sure;
                if (!known) return $"?/{maxCd}";
                remaining = curCd;
                tone = PlayerHeadLayout.Cooldown(curCd, currentRound, hasTracked ? entry.LastUseRound : -1);
            }
            return $"{curCd}/{maxCd}";
        }
        color = new Color(0.72f, 0.78f, 0.86f, 1f);
        return !head || passive ? "被动" : "?";
    }

    private void EnsureBuffSignalBound(GameLogicManager logic)
    {
        var sig = logic?.buff?.buff;
        if (_boundBuffSignal == sig) return;
        if (_boundBuffSignal != null)
        {
            try { _boundBuffSignal.RemoveListener(OnBuffSignalChanged); } catch { }
        }
        _boundBuffSignal = sig;
        if (_boundBuffSignal != null)
        {
            _boundBuffSignal.AddListener(OnBuffSignalChanged);
        }
    }

    private void OnBuffSignalChanged()
    {
        _nextTextRefresh = 0f;
    }

    private static bool SyncCdSession(RoomInfo room)
    {
        if (room?.info == null || room.info.Id <= 0 || room.info.StartTime <= 0) return false;
        bool again = _cdRoomId == room.info.Id && _cdRoomStartTime == room.info.StartTime;
        if (!again)
        {
            _heroCds.Clear();
            _cdRoomId = room.info.Id;
            _cdRoomStartTime = room.info.StartTime;
            _cdRound = room.Round;
            _cdFirstRound = RoundOf(room);
            _cdSyncRpc = null;
            _cdSyncDeadlineReal = 0d;
            _nextCdSyncReal = 0d;
            _cdSyncCursor = 0;
        }
        else if (room.Round > _cdRound)
        {
            _cdRound = room.Round;
            foreach (var entry in _heroCds.Values)
            {
                entry.NeedsPveSync = true;
            }
        }
        if (!ReferenceEquals(_cdRoom, room))
        {
            _cdRoom = room;
            ReadRoomCds(room, again);
        }
        return true;
    }

    // The room comes anew when a match starts, after a lost connection, and with every jump
    // in a replay, and brings along what everybody's skill was doing at that moment.
    // again: the match has been followed before.
    private static void ReadRoomCds(RoomInfo room, bool again)
    {
        bool replay = SimpleSingletonProvider<GameLogicManager>.hasInstance
            && SimpleSingletonProvider<GameLogicManager>.inst.replay?.Session?.IsReplay == true;
        if (replay)
        {
            // It may have gone back, even to the start of a match that has just been played.
            _heroCds.Clear();
            _cdRound = room.Round;
        }
        else if (again)
        {
            // Whatever was ready before may have been used while the connection was lost.
            _cdFirstRound = RoundOf(room);
            foreach (var entry in _heroCds.Values)
            {
                if (PlayerCombatStatusPolicy.ProjectRoundCooldown(entry.Cd, entry.Round, room.Round) <= 0) entry.Cd = -1;
            }
        }
        foreach (RoomPlayer player in room.Players)
        {
            if (player?.Hero == null) continue;
            int skillId = player.GetBattleActiveSkillId(), cd = 0;
            if (skillId <= 0) continue;
            player.Hero.SkillCds?.TryGetValue(skillId, out cd);
            // Only what is cooling down is listed. In a match a missing number can also
            // mean that the server keeps it to itself.
            if (cd > 0 || replay) RecordHeroCd(player.Id, skillId, cd, _cdRound, ThinkingClock.RealSeconds(), needsPveSync: true);
        }
    }

    // RoomInfo.Round is 1 already before the first round. The room as the server sent it
    // still says 0 then.
    private static int RoundOf(RoomInfo room) => room.Round > 1 ? room.Round : room.info.Round;

    private static HeroCdEntry EnsureHeroCdEntry(long playerId, int skillId)
    {
        if (!_heroCds.TryGetValue(playerId, out var entry) || entry.SkillId != skillId)
        {
            entry = new HeroCdEntry { SkillId = skillId };
            _heroCds[playerId] = entry;
        }
        return entry;
    }

    private static void RecordHeroCd(long playerId, int skillId, int cd, int round, double nowReal, bool needsPveSync)
    {
        if (playerId <= 0 || skillId <= 0 || cd < 0) return;
        var entry = EnsureHeroCdEntry(playerId, skillId);
        entry.Cd = cd;
        if (cd == 0) entry.LastUseRound = -1;
        entry.Round = round;
        entry.ConfirmedAtReal = nowReal;
        entry.NeedsPveSync = needsPveSync;
        if (_instance != null) _instance._nextTextRefresh = 0f;
    }

    private static void TickPveTeammateCdSync(GameLogicManager logic, List<BattlePlayerData> players)
    {
        var room = logic?.room?.curRoomInfo;
        var battle = logic?.battle;
        if (room == null || battle == null || !SyncCdSession(room)) return;

        double nowReal = ThinkingClock.RealSeconds();
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero) continue;
            long pid = p.player.Id;
            if (logic.account != null && logic.account.IsSelf(pid)) continue;
            int skillId = p.player.GetBattleActiveSkillId();
            if (skillId <= 0) continue;
            if (!_heroCds.TryGetValue(pid, out var existing) || existing.SkillId != skillId)
            {
                if (p.player.Hero.SkillCds != null && p.player.Hero.SkillCds.TryGetValue(skillId, out int snapCd) && snapCd > 0)
                {
                    RecordHeroCd(pid, skillId, snapCd, Math.Max(_cdRound, room.Round), nowReal, needsPveSync: true);
                }
            }
        }

        if (!room.IsPVE() || room.MapType == 2
            || logic.replay?.Session?.IsReplay == true
            || logic.room?.roomController?.roomStateType != RoomStateType.RUNNING
            || !MonoSingletonProvider<NetManager>.hasInstance
            || !MonoSingletonProvider<NetManager>.inst.IsConnected)
        {
            return;
        }

        if (_cdSyncRpc != null)
        {
            if (_cdSyncRpc.keepWaiting && nowReal < _cdSyncDeadlineReal) return;
            _cdSyncRpc = null;
        }
        if (nowReal < _nextCdSyncReal) return;

        long targetPid = 0L;
        int bestTier = int.MaxValue;
        int count = players.Count;
        if (count == 0) return;

        for (int step = 0; step < count; step++)
        {
            int idx = (_cdSyncCursor + step) % count;
            var p = players[idx];
            if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero) continue;
            long pid = p.player.Id;
            if (logic.account != null && logic.account.IsSelf(pid)) continue;
            int skillId = p.player.GetBattleActiveSkillId();
            if (skillId <= 0) continue;

            int tier;
            if (!_heroCds.TryGetValue(pid, out var entry) || entry.SkillId != skillId || entry.Cd < 0)
            {
                tier = 0;
            }
            else if (entry.NeedsPveSync)
            {
                tier = 1;
            }
            else if ((nowReal - entry.ConfirmedAtReal) >= 12.0d)
            {
                tier = 2;
            }
            else
            {
                continue;
            }

            if (tier < bestTier)
            {
                bestTier = tier;
                targetPid = pid;
                _cdSyncCursor = (idx + 1) % count;
                if (tier == 0) break;
            }
        }

        if (targetPid <= 0) return;
        _cdSyncRpc = battle.RequestGetHeroInfoC2S(targetPid);
        _cdSyncDeadlineReal = nowReal + 10.0d;
        _nextCdSyncReal = nowReal + 1.5d;
    }

    internal static void ObserveHeroInfo(GetHeroInfoS2C model)
    {
        try
        {
            if (model == null || model.PlayerId <= 0 || model.Cd < 0) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            var room = logic?.room?.curRoomInfo;
            var battle = logic?.battle;
            if (room == null || battle == null || !SyncCdSession(room)) return;
            var p = battle.GetPlayerDataById(model.PlayerId);
            if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero) return;
            int skillId = p.player.GetBattleActiveSkillId();
            if (skillId <= 0) return;

            bool isPve = room.IsPVE();
            int currentRound = Math.Max(_cdRound, room.Round);
            bool hasExisting = _heroCds.TryGetValue(model.PlayerId, out var existing) && existing.SkillId == skillId && existing.Cd >= 0;
            int existingProjected = hasExisting ? PlayerCombatStatusPolicy.ProjectRoundCooldown(existing.Cd, existing.Round, currentRound) : -1;
            if (!PlayerCombatStatusPolicy.ShouldAcceptHeroInfoCd(isPve, model.Cd, hasExisting, existingProjected)) return;

            RecordHeroCd(model.PlayerId, skillId, model.Cd, currentRound, ThinkingClock.RealSeconds(), needsPveSync: false);
        }
        catch (Exception) { }
    }

    internal static void ObserveAttributes(UpdateHeroAttrS2C model)
    {
        try
        {
            if (model?.EffectDatas == null) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            var room = logic?.room?.curRoomInfo;
            var battle = logic?.battle;
            if (room == null || battle == null || !SyncCdSession(room)) return;
            double nowReal = ThinkingClock.RealSeconds();
            int currentRound = Math.Max(_cdRound, room.Round);
            for (int i = 0; i < model.EffectDatas.Count; i++)
            {
                var effect = model.EffectDatas[i];
                var cd = effect?.Cd;
                if (cd == null || cd.Cd < 0) continue;
                if (cd.PlayerId != 0 && effect.PlayerId != 0 && cd.PlayerId != effect.PlayerId) continue;
                long pid = cd.PlayerId != 0 ? cd.PlayerId : effect.PlayerId;
                if (pid <= 0) continue;
                var p = battle.GetPlayerDataById(pid);
                if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero) continue;
                int skillId = p.player.GetBattleActiveSkillId();
                if (skillId <= 0) continue;
                RecordHeroCd(pid, skillId, cd.Cd, currentRound, nowReal, needsPveSync: false);
            }
        }
        catch (Exception) { }
    }

    internal static void ObserveUse(UseEffectCardS2C model)
    {
        try
        {
            if (model == null || !model.UseSkill || model.PlayerId <= 0) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            var room = logic?.room?.curRoomInfo;
            var battle = logic?.battle;
            if (room == null || battle == null || !SyncCdSession(room)) return;
            var p = battle.GetPlayerDataById(model.PlayerId);
            if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero) return;
            int skillId = p.player.GetBattleActiveSkillId();
            if (skillId <= 0) return;

            double nowReal = ThinkingClock.RealSeconds();
            int currentRound = Math.Max(_cdRound, room.Round);
            // A snapshot can include unrelated skills. Only the matching cast
            // sets this marker, and later CD corrections must not move it.
            if (model.SkillId == skillId)
                EnsureHeroCdEntry(model.PlayerId, skillId).LastUseRound = currentRound;
            if (model.SkillCds != null && model.SkillCds.TryGetValue(skillId, out int explicitCd) && explicitCd >= 0)
            {
                RecordHeroCd(model.PlayerId, skillId, explicitCd, currentRound, nowReal, needsPveSync: false);
            }
            else if (model.SkillId == skillId
                && StaticConfigure.Skill?.InfoDict != null
                && StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out var scfg)
                && scfg != null && scfg.Round > 0)
            {
                RecordHeroCd(model.PlayerId, skillId, scfg.Round, currentRound, nowReal, needsPveSync: room.IsPVE());
            }
        }
        catch (Exception) { }
    }

    internal static void ObserveRound(RoundStartS2C model)
    {
        try
        {
            if (model == null) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            var room = logic?.room?.curRoomInfo;
            var battle = logic?.battle;
            if (room == null || battle == null || !SyncCdSession(room)) return;

            if (model.Round > _cdRound)
            {
                _cdRound = model.Round;
                foreach (var entry in _heroCds.Values)
                {
                    entry.NeedsPveSync = true;
                }
            }
            int currentRound = Math.Max(_cdRound, room.Round);
            ObserveSkillCds(battle, model.PlayerId, model.SkillCds, 0, currentRound);
            if (_instance != null) _instance._nextTextRefresh = 0f;
            ObserveEverybody(battle, model, currentRound);
        }
        catch (Exception) { }
    }

    // On its own because an older version of the game does not have this list, and then only
    // this fails. A zero in it can also mean that the server keeps the number to itself.
    private static void ObserveEverybody(BattleLogic battle, RoundStartS2C model, int round)
    {
        MonsterRoundCooldowns.Visit(model, (pid, map) => ObserveSkillCds(battle, pid, map, 1, round));
    }

    // least: smaller numbers than this do not count.
    private static void ObserveSkillCds(BattleLogic battle, long playerId, IDictionary<int, int> cds, int least, int round)
    {
        if (playerId <= 0 || cds == null) return;
        var p = battle.GetPlayerDataById(playerId);
        if (p == null || p.player?.Hero == null || p.characterType != CharacterType.Hero) return;
        int skillId = p.player.GetBattleActiveSkillId();
        if (skillId > 0 && cds.TryGetValue(skillId, out int cd) && cd >= least)
        {
            RecordHeroCd(playerId, skillId, cd, round, ThinkingClock.RealSeconds(), needsPveSync: false);
        }
    }

    private static Color ResolveSlotAccentColor(BattlePlayerData p)
    {
        switch (p.player.Slot)
        {
            case 0: return new Color(0.95f, 0.28f, 0.42f, 1f);
            case 1: return new Color(0.55f, 0.88f, 0.25f, 1f);
            case 2: return new Color(0.28f, 0.68f, 0.98f, 1f);
            case 3: return new Color(0.96f, 0.72f, 0.22f, 1f);
            default: return new Color(0.94f, 0.16f, 0.47f, 1f);
        }
    }

    private PillSlot EnsureHeadPill(GComponent headLayer, long playerId)
    {
        if (_headPills.TryGetValue(playerId, out var slot)
            && slot.Panel != null && !slot.Panel.isDisposed && slot.Panel.parent == headLayer)
        {
            return slot;
        }
        if (slot != null && slot.Panel != null && !slot.Panel.isDisposed)
        {
            slot.Panel.Dispose();
        }

        var panel = new GComponent
        {
            name = "XINGSHU_PlayerHeadHud_" + playerId,
            touchable = false,
            opaque = false,
            draggable = false,
            sortingOrder = 0,
        };
        panel.SetPivot(0f, 0f, false);

        slot = new PillSlot
        {
            PlayerId = playerId, Panel = panel, Head = new PlayerHeadView(panel), Top = new PlayerHeadTop(),
            Spot = new HeadSpot()
        };
        headLayer.AddChildAt(panel, 0);
        _headPills[playerId] = slot;
        return slot;
    }

    private static void BeginFrame(Dictionary<long, PillSlot> pool)
    {
        foreach (var kv in pool)
        {
            kv.Value.ActiveInFrame = false;
        }
    }

    private static void HideInactive(Dictionary<long, PillSlot> pool)
    {
        foreach (var kv in pool)
        {
            if (!kv.Value.ActiveInFrame && kv.Value.Panel != null && !kv.Value.Panel.isDisposed)
            {
                kv.Value.Panel.visible = false;
            }
        }
    }

    private static void HidePool(Dictionary<long, PillSlot> pool)
    {
        foreach (var kv in pool)
        {
            if (kv.Value.Panel != null && !kv.Value.Panel.isDisposed)
            {
                kv.Value.Panel.visible = false;
            }
        }
    }

    private static void DisposePool(Dictionary<long, PillSlot> pool)
    {
        foreach (var kv in pool)
        {
            if (kv.Value.Panel != null && !kv.Value.Panel.isDisposed)
            {
                kv.Value.Panel.Dispose();
            }
        }
        pool.Clear();
    }

    private void ClearAll()
    {
        _strips.Clear();
        _moveSpeed.Clear();
        if (_boundBuffSignal != null)
        {
            try { _boundBuffSignal.RemoveListener(OnBuffSignalChanged); } catch { }
            _boundBuffSignal = null;
        }
        _headsThisFrame.Clear();
        _headSpots.Clear();
        _headCovers.Clear();
        PlayerHeadTop.Forget();
        // The column on the left and the monsters show heads as well, also with this switched off.
        if (!PlayerPanelRows.InMatch) PlayerHeadFigure.Forget();
        DisposePool(_headPills);
        _attachedHeadLayer = null;
    }

    private void OnDestroy()
    {
        _cdSyncRpc = null;
        _names.Clear();
        ClearAll();
        if (_instance == this) _instance = null;
    }
}
