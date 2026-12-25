using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

// One shared button, also available with only hero heads or only the spawn forecast.
// Keep the control outside the native move button so it stays usable between turns.
internal sealed class MonsterHudToggle
{
    private readonly MonsterHudSession _session = new MonsterHudSession();
    // What can be seen of it grows a little under the pointer. The area to click does not.
    private GComponent _button, _face;
    private PanelCanvas _plate;
    private PanelLabel _caption;
    private bool _onBoard;
    private bool _mobile;
    private float _pixel;

    internal bool Collapsed => _onBoard && _session.Collapsed;
    internal GComponent VisibleButton => _button != null && !_button.isDisposed && _button.visible ? _button : null;

    private static bool HasHints => PlayerCombatStatusHud.HasBoardHints ||
        MonsterTargetRuntime.HasBoardHints || MonsterCooldownRuntime.HasBoardHints ||
        EventMonsterSpawnRuntime.HasBoardHints || (MonsterKillProbability.Instance != null &&
        MonsterKillProbability.Instance.isActiveAndEnabled && MonsterKillProbability.IsEnabled);

    internal void LeaveBoard()
    {
        _onBoard = false;
        if (_button != null && !_button.isDisposed) _button.Dispose();
        _button = null;
    }

    internal void Refresh(GameLogicManager logic, bool covered)
    {
        try
        {
            var info = logic.room?.curRoomInfo?.info;
            _onBoard = info != null && _session.Observe(info.Id, info.StartTime) &&
                logic.replay?.Session?.IsReplay != true && HandCardDisplayManager.IsPVEMode();
            if (!_onBoard || covered || (!Collapsed && !HasHints) || !TryPlace(logic))
            {
                if (_button != null && !_button.isDisposed) _button.visible = false;
            }
        }
        catch
        {
            // A recycled panel must neither leave an invisible hit area nor lock the HUD shut.
            LeaveBoard();
        }
    }

    private bool TryPlace(GameLogicManager logic)
    {
        var root = GRoot.inst;
        var fight = logic.fight?.battleFightData;
        var panel = logic.battle?.handCard;
        if (root == null || root.isDisposed || (fight != null && !fight.isEnd) ||
            panel == null || !panel.IsOpen()) return false;
        var hand = panel.UIObject;
        if (hand == null || hand.isDisposed || !MonsterHeadBadgeHost.OnScreen(hand.btn_Move)) return false;
        // The tutorial creates this callout dynamically in the same gap.
        for (int i = 0; i < hand.numChildren; i++)
            if (hand.GetChildAt(i) is UICom_SuggestMove prompt && MonsterHeadBadgeHost.OnScreen(prompt))
                return false;

        bool mobile = XingShuMobileUIHelper.IsMobile;
        if (_button == null || _button.isDisposed || _button.parent != root)
            Create(root);
        if (_caption.Field.text != _session.Caption || _mobile != mobile || _pixel != PlayerPanelRows.Pixel) Paint(mobile);
        var move = InRoot(hand.btn_Move, root);
        if (!MonsterHudSession.TryAbove(move, root.width, root.height, _button.width, _button.height,
                mobile ? 16f : 12f, out var box)) return false;
        if (Overlaps(box, hand.com_Skill, root) || Overlaps(box, hand.txt_CardState, root)) return false;
        _button.SetXY(box.X, box.Y);
        _button.visible = true;
        return true;
    }

    private static bool Overlaps(PlateBox box, GObject obj, GRoot root) =>
        MonsterHeadBadgeHost.OnScreen(obj) && box.Intersects(InRoot(obj, root));

    private static PlateBox InRoot(GObject obj, GRoot root)
    {
        float x = obj.pivotAsAnchor ? -obj.pivotX * obj.width : 0f;
        float y = obj.pivotAsAnchor ? -obj.pivotY * obj.height : 0f;
        var a = obj.TransformPoint(new Vector2(x, y), root);
        var b = obj.TransformPoint(new Vector2(x + obj.width, y + obj.height), root);
        return new PlateBox(a.x, a.y, b.x - a.x, b.y - a.y);
    }

    private void Create(GRoot root)
    {
        if (_button != null && !_button.isDisposed) _button.Dispose();
        _button = new GComponent
        {
            name = "XINGSHU_MonsterHudToggle", opaque = true, touchable = true,
            visible = false, sortingOrder = 521
        };
        GComponent face = _face = PanelParts.Group(_button);
        _plate = new PanelCanvas(face);
        _caption = new PanelLabel(face, PanelLabel.Words);
        XingShuOverlayInput.Protect(_button);
        _button.onClick.Add((EventCallback1)OnClick);
        _button.onRollOver.Add((EventCallback0)(() => face.SetScale(1.06f, 1.06f)));
        _button.onRollOut.Add((EventCallback0)(() => face.SetScale(1f, 1f)));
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
            if (info == null || MonsterHeadBadgeHost.BadgesCovered() || logic.replay?.Session?.IsReplay == true ||
                !TryPlace(logic)) return;
            // A new scene can replace the root between press and release.
            if (ReferenceEquals(context.sender, _button) && _session.Toggle(info.Id, info.StartTime))
                Paint(_mobile);
        }
        catch
        {
            LeaveBoard();
        }
    }

    private void Paint(bool mobile)
    {
        _mobile = mobile;
        _pixel = PlayerPanelRows.Pixel;
        int size = mobile ? 21 : 18;
        // Bright as long as something is hidden that can be brought back.
        float wide = _caption.Write(_session.Caption, size, Collapsed ? PanelInk.Ink : PanelInk.Text);
        float w = Mathf.Max(mobile ? 116f : 100f, wide + 28f), h = mobile ? 52f : 38f;
        _button.SetSize(w, h);
        // Everything lies around its middle.
        _face.SetXY(w * .5f, h * .5f);
        _plate.Mesh.Clear(_pixel);
        BadgeDraw.Button(_plate.Mesh, w, h, Collapsed);
        _plate.Paint(new PanelBox(-w * .5f, -h * .5f, w, h).Grow(1f));
        _caption.Place(-wide * .5f, size * PanelLabel.HalfWord);
    }
}
