using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

// One shared button, also available with only hero heads, only the spawn forecast, only the
// arrows at the forks or only the notes at the landing tiles. It is the first one below those of the game at the right edge of the screen.
internal sealed class MonsterHudToggle
{
    // In a place of SideColumnPlace.Cell.
    private const int LowOrder = 521;
    private const float EyeWide = 62f, EyeY = -15f, WordSize = 27f, WordY = 28f, Blink = .2f;

    private readonly MonsterHudSession _session = new MonsterHudSession();
    // What can be seen of it grows a little under the pointer. The area to click does not.
    private GComponent _button, _face;
    private PanelCanvas _plate;
    private PanelLabel _caption;
    private SideColumnMove _move;
    private bool _onBoard, _shut;
    private float _size, _pixel, _open, _blinked = -1f;

    internal bool Collapsed => _onBoard && _session.Collapsed;
    internal GComponent VisibleButton => _button != null && !_button.isDisposed && _button.visible ? _button : null;

    private static bool HasHints => MonsterHeadBadgeHost.HasPluginHints || PlayerCombatStatusHud.HasBoardHints ||
        MonsterTargetRuntime.HasBoardHints || MonsterCooldownRuntime.HasBoardHints ||
        EventMonsterSpawnRuntime.HasBoardHints || MonsterForkArrowRuntime.HasBoardHints || LandingThreatRuntime.HasBoardHints ||
        ChipPriceRuntime.HasBoardHints || MutatorAidRuntime.HasBoardHints ||
        (MonsterKillProbability.Instance != null &&
        MonsterKillProbability.Instance.isActiveAndEnabled && MonsterKillProbability.IsEnabled);

    internal void LeaveBoard()
    {
        _onBoard = false;
        _move.Leave();
        PanelTip.Leave(_button);
        if (_button != null && !_button.isDisposed) _button.Dispose();
        _button = null;
    }

    internal void Refresh(GameLogicManager logic, bool covered)
    {
        try
        {
            var info = logic.room?.curRoomInfo?.info;
            // The arrows can be had in every match, and have no other button.
            _onBoard = info != null && _session.Observe(info.Id, info.StartTime) &&
                logic.replay?.Session?.IsReplay != true &&
                (HandCardDisplayManager.IsPVEMode() || MonsterForkArrowRuntime.HasBoardHints);
            bool wanted = _onBoard && (Collapsed || HasHints);
            if (wanted) SideColumn.TakeFirst();
            else _move.Leave();
            if (!wanted || !Allowed(logic, covered) || !TryPlace())
            {
                if (_button != null && !_button.isDisposed) _button.visible = false;
            }
            // With the hints away there may be nobody else to do so.
            PanelTip.Tick();
        }
        catch
        {
            // A recycled panel must neither leave an invisible hit area nor lock the HUD shut.
            LeaveBoard();
        }
    }

    // As long as the game keeps its own buttons over what it shows of a turn, this one stays too. In a match
    // without those it goes by the board.
    private static bool Allowed(GameLogicManager logic, bool covered)
    {
        if (SideColumn.Stays) return true;
        var fight = logic.fight?.battleFightData;
        var panel = logic.battle?.handCard;
        // The hand is there as long as the board can be played, also between turns.
        if (covered || (fight != null && !fight.isEnd) || panel == null || !panel.IsOpen()) return false;
        var hand = panel.UIObject;
        return hand != null && !hand.isDisposed && MonsterHeadBadgeHost.OnScreen(hand.btn_Move);
    }

    private bool TryPlace()
    {
        var root = GRoot.inst;
        if (root == null || root.isDisposed || !SideColumn.TryPlace(0, ref _move, out PanelBox place) || SideColumn.Pressed(0, place)) return false;

        if (_button == null || _button.isDisposed || _button.parent != root)
            Create(root);
        float open = Open(out bool shut);
        if (Mathf.Abs(_size - place.H) > .05f || _shut != shut || _open != open || _pixel != PlayerPanelRows.Pixel)
            Paint(place.H, shut, open);
        _button.SetXY(PanelGrid.Snap(place.X, _pixel), PanelGrid.Snap(place.Y, _pixel));
        SideColumn.Raise(_button, SideColumn.FirstOrder, LowOrder);
        _button.visible = true;
        return true;
    }

    private void Create(GRoot root)
    {
        if (_button != null && !_button.isDisposed) _button.Dispose();
        _button = new GComponent
        {
            name = "XINGSHU_MonsterHudToggle", opaque = true, touchable = true,
            visible = false, sortingOrder = LowOrder
        };
        GComponent face = _face = PanelParts.Group(_button);
        _plate = new PanelCanvas(face);
        _caption = new PanelLabel(face, PanelLabel.Words);
        _size = 0f;
        XingShuOverlayInput.Protect(_button);
        PanelTip.Attach(_button, Say, PanelTip.Side.Left);
        _button.onClick.Add((EventCallback1)OnClick);
        _button.onRollOver.Add((EventCallback0)(() => face.SetScale(1.06f, 1.06f)));
        _button.onRollOut.Add((EventCallback0)(() => face.SetScale(1f, 1f)));
        // Nobody says so when the pointer leaves something that is gone.
        _button.onRemovedFromStage.Add((EventCallback0)(() =>
        {
            if (!face.isDisposed) face.SetScale(1f, 1f);
        }));
        root.AddChild(_button);
    }

    private void OnClick(EventContext context)
    {
        context.StopPropagation();
        if (VisibleButton == null || !_onBoard || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
        try
        {
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var info = logic?.room?.curRoomInfo?.info;
            if (info == null || logic.replay?.Session?.IsReplay == true || !Allowed(logic, MonsterHeadBadgeHost.BadgesCovered()) || !TryPlace()) return;
            // On a phone one holds a finger on it to read, and lets go of it again.
            if (Stage.touchScreen && PanelTip.Open) return;
            // A new scene can replace the root between press and release.
            if (ReferenceEquals(context.sender, _button) && _session.Toggle(info.Id, info.StartTime))
                _blinked = Time.unscaledTime;
        }
        catch
        {
            LeaveBoard();
        }
    }

    // The eye opens when the button has come, and blinks when it is clicked: what changes does so
    // while it is closed.
    private float Open(out bool shut)
    {
        float now = Time.unscaledTime, part = (now - _blinked) / Blink;
        bool closing = part >= 0f && part < .5f;
        shut = _session.Collapsed != closing;
        return part >= 0f && part < 1f ? Mathf.Abs(2f * part - 1f) : _move.Grown(0, now);
    }

    private void Paint(float size, bool shut, float open)
    {
        _size = size;
        _shut = shut;
        _open = open;
        _pixel = PlayerPanelRows.Pixel;
        float scale = size / SideColumnPlace.Cell;
        // Bright as long as something is hidden that can be brought back.
        int ink = _shut ? SideColumnDraw.LitInk : SideColumnDraw.Ink, face = _shut ? SideColumnDraw.LitFace : SideColumnDraw.Face;
        _button.SetSize(size, size);
        // Everything lies around the middle of the frame.
        _face.SetXY(PanelGrid.Snap(size * .5f + SideColumnDraw.AsideX * scale, _pixel),
            PanelGrid.Snap(size * .5f + SideColumnDraw.AsideY * scale, _pixel));
        _plate.Mesh.Clear(_pixel);
        PanelBox frame = SideColumnDraw.Frame(_plate.Mesh, scale, _shut);
        SideColumnDraw.Eye(_plate.Mesh, 0f, EyeY * scale, EyeWide * scale, ink, face, _shut, open);
        _plate.Paint(frame.Grow(_pixel));
        int words = Mathf.RoundToInt(WordSize * scale);
        float wide = _caption.Write("提示", words, ink);
        _caption.Place(-wide * .5f, WordY * scale + words * PanelLabel.HalfWord);
    }

    private string Say() => _session.Collapsed
        ? "棋盘上的提示已收起，点击恢复显示。"
        : "点击收起棋盘上的角色状态、怪物提示、刷怪预警、落点预警和分叉箭头，仅对当前对局有效。";
}
