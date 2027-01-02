using System;
using FairyGUI;
using UI;

namespace XingShuRuntime.Utilities;

// The button below those of the menu.
internal sealed class FriendChatKey
{
    // As far apart as the others are, and how much of the picture of those is the button itself.
    private const float Step = 114f, Wide = 304f, High = 80f;

    private GComponent _root, _face;
    private PanelCanvas _plate, _over;
    private PanelLabel _words, _number;
    private PanelButton _button;
    private Action _click;
    private int _unread = -1;
    private float _pixel;

    internal FriendChatKey(Action click) => _click = click;

    internal void Show(UISettingInBattleWindow pane, Action click, int unread)
    {
        _click = click;
        // Somebody who watches has buttons of their own in the same place.
        bool watches = pane.playerType != null && pane.playerType.selectedIndex == 1;
        GObject lowest = null;
        if (watches)
        {
            LowestOf(pane.btn_AudienceMonsterLibrary, ref lowest);
            LowestOf(pane.btn_AudienceOpenSetting, ref lowest);
            LowestOf(pane.btn_AudienceLeaveRoom, ref lowest);
            LowestOf(pane.btn_AudienceQuitGame, ref lowest);
        }
        else
        {
            LowestOf(pane.btn_MonsterLibrary, ref lowest);
            LowestOf(pane.btn_OpenSetting, ref lowest);
            LowestOf(pane.btn_LeaveRoom, ref lowest);
            LowestOf(pane.btn_QuitGame, ref lowest);
        }
        if (lowest == null)
        {
            Hide();
            return;
        }
        if (PanelParts.Lost(_root, pane))
        {
            Clear();
            Build(pane);
        }
        float pixel = PlayerPanelRows.Pixel;
        if (unread != _unread || pixel != _pixel)
        {
            _unread = unread;
            _pixel = pixel;
            Draw();
        }
        float x = PanelGrid.Snap(lowest.x + lowest.width * .5f, pixel), y = PanelGrid.Snap(lowest.y + lowest.height * .5f + Step, pixel);
        _face.SetXY(x, y);
        _button.Show(new PanelBox(x - Wide * .5f, y - High * .5f, Wide, High));
        PanelParts.Show(_root, true);
    }

    private static void LowestOf(GObject part, ref GObject lowest)
    {
        if (PanelParts.Alive(part) && part.visible && (lowest == null || part.y > lowest.y)) lowest = part;
    }

    private void Build(GComponent pane)
    {
        _root = new GComponent { name = "XINGSHU_FriendChatKey", opaque = false, visible = false };
        pane.AddChild(_root);
        _face = PanelParts.Group(_root);
        _plate = new PanelCanvas(_face);
        _words = new PanelLabel(_face, PanelLabel.Words, false, PanelInk.Ink);
        _over = new PanelCanvas(_face);
        _number = new PanelLabel(_face, PanelLabel.Digits);
        _button = new PanelButton(_root, _face, () => 1L, null, () => _click());
        _unread = -1;
    }

    private void Draw()
    {
        var box = new PanelBox(-Wide * .5f, -High * .5f, Wide, High);
        PanelMesh mesh = _plate.Mesh;
        mesh.Clear(_pixel);
        mesh.RoundRect(new PanelBox(box.X, box.Y + 4f, Wide, High), 30f, 0x1E1B28);
        mesh.RoundRect(box, 30f, ChatInk.Blue);
        _plate.Paint(box.Grow(6f));
        const int size = 38;
        float wide = _words.Write("好友聊天", size, PanelInk.Text, 4f);
        _words.Place(-wide * .5f, size * PanelLabel.HalfWord);
        mesh = _over.Mesh;
        mesh.Clear(_pixel);
        ChatInk.Badge(mesh, _number, _unread, box.Right + 8f, box.Y + 6f, 46f);
        _over.Paint(new PanelBox(box.Right - 110f, box.Y - 20f, 122f, 52f));
        PanelParts.Finish(_root);
    }

    internal void Hide() => PanelParts.Show(_root, false);

    internal void Clear() => PanelParts.Drop(ref _root);
}
