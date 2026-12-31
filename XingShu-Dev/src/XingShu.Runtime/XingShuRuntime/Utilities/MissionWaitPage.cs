using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// In the room, until the match begins: a button beside the number of the room puts the missions over
// the settings. Who comes in and the buttons to start and to leave can be seen and used all the time.
internal sealed class MissionWaitPage
{
    // From the corner of the settings. What marks a team reaches out this far from the players.
    private const float Panel = 76f, Line = 35f, Team = 221f, Edge = 65f;
    // The button of the game below is empty at its rim.
    private const float Rim = 16f, Gap = 14f;
    private const string Look = "任务", Back = "看设置";

    private readonly MissionPanelSource _source;
    private UIRoomWaitPanel _page;
    private GComponent _layer, _face;
    private PanelCanvas _plate;
    private PanelLabel _label;
    private PanelButton _button;
    private MissionPanelView _view;
    private MissionBoard _board;
    private string _boardFor = "";
    private float _wide, _high, _pixel;
    private bool _open, _drawn;

    internal MissionWaitPage(MissionPanelSource source) => _source = source;

    internal void Tick(bool wanted)
    {
        UIRoomWaitPanel page = wanted ? Page() : null;
        MissionScene scene = page == null ? null : MissionPanelSource.Waiting();
        if (scene == null)
        {
            Clear();
            return;
        }
        _source.Facts();
        string about = scene.Map + "/" + scene.Mode + "/" + scene.Difficulty + "/" + _source.Version;
        if (_board == null || about != _boardFor)
        {
            _boardFor = about;
            _board = MissionPanelRules.Build(_source.Facts(), scene, _source, null);
        }
        if (_board.Lines.Count == 0)
        {
            Clear();
            return;
        }
        if (_page != page || PanelParts.Lost(_layer, page)) Build(page);
        // The game turns off and on whatever lies directly in it.
        if (!_layer.touchable) _layer.touchable = true;
        Door();
        if (_open) Cover();
    }

    private static UIRoomWaitPanel Page()
    {
        if (!SimpleSingletonProvider<UIManager>.hasInstance
            || !(SimpleSingletonProvider<UIManager>.inst.currentPanel is RoomWaitPanel screen) || !screen.IsOpen()) return null;
        UIRoomWaitPanel page = screen.UIObject;
        return page != null && !page.isDisposed && page.visible && page.onStage && page.com_SetRoom is UICom_RoomSetting settings
            && !settings.isDisposed && page.com_Player != null && page.btn_Return != null ? page : null;
    }

    private void Build(UIRoomWaitPanel page)
    {
        Clear(false);
        _page = page;
        // Below everything that belongs to the players.
        _layer = new GComponent { name = "XINGSHU_MissionDoor", opaque = false };
        page.AddChildAt(_layer, page.GetChildIndex(page.com_SetRoom) + 1);
        _face = PanelParts.Group(_layer);
        _plate = new PanelCanvas(_face);
        _label = new PanelLabel(_face, PanelLabel.Words);
        _button = new PanelButton(_layer, _face, () => 0L, null, Turn);
        _drawn = false;
    }

    private void Turn()
    {
        if (_open)
        {
            Close();
            return;
        }
        _open = true;
        _drawn = false;
        _view?.FirstPage();
    }

    private float Right => _page.com_Player.x - Team;

    private void Door()
    {
        bool phone = XingShuMobileUIHelper.IsMobile;
        float pixel = PlayerPanelRows.Pixel, high = phone ? 66f : 56f;
        GComponent settings = _page.com_SetRoom;
        if (!_drawn || pixel != _pixel || high != _high)
        {
            _drawn = true;
            _pixel = pixel;
            _high = high;
            int size = phone ? 32 : 28;
            float words = MissionPanelLook.DoorPicture(high) + high * .4f;
            // As wide in both states, it is pressed twice in the same place.
            _wide = PanelGrid.Snap(words + Mathf.Max(StatsRuler.Measure(Look, false, size), StatsRuler.Measure(Back, false, size)) + 20f, pixel);
            string say = _open ? Back : Look;
            var mesh = new PanelMesh();
            mesh.Clear(pixel);
            MissionPanelLook.Door(mesh, _wide, high, _open);
            _plate.Paint(mesh, new PanelBox(-_wide * .5f, -high * .5f, _wide, high).Grow(pixel));
            float room = _wide - words - 20f, wide = _label.Write(say, size, _open ? PanelInk.Text : PanelInk.Ink);
            _label.Place(-_wide * .5f + words + (room - wide) * .5f, size * PanelLabel.HalfWord);
            PanelParts.Finish(_layer);
        }
        // They come in from the side together.
        float x = PanelGrid.Snap(Right - _wide * .5f, pixel), y = PanelGrid.Snap(settings.y + Line, pixel);
        _face.SetXY(x, y);
        _button.Show(new PanelBox(x - _wide * .5f, y - high * .5f, _wide, high));
        _layer.alpha = settings.alpha;
    }

    private void Cover()
    {
        Uncover(false);
        // Loads the pictures.
        PlayerPanelArt.Pump();
        if (_view == null || PanelParts.Lost(_view.Root, _layer)) _view = new MissionPanelView(_layer, "XINGSHU_MissionWait");
        MissionSize size = MissionSize.Of(false, XingShuMobileUIHelper.IsMobile);
        GComponent settings = _page.com_SetRoom;
        float pixel = PlayerPanelRows.Pixel, top = settings.y + Panel;
        float width = PanelGrid.Snap(Mathf.Min(size.Widest, Right - settings.x + Edge), pixel);
        float high = _page.btn_Return.y + Rim - Gap - top;
        if (width < 260f || high < 120f) return;
        _view.Show(_board, size, width, high, true, false);
        _view.Root.SetXY(PanelGrid.Snap(Right - width, pixel), PanelGrid.Snap(top, pixel));
        PanelParts.Show(_view.Root, true);
    }

    // Only what is wider than the panel. The rest lies below it, and the plate takes the clicks.
    private void Uncover(bool shown)
    {
        if (!(_page.com_SetRoom is UICom_RoomSetting settings) || settings.isDisposed) return;
        PanelParts.Show(settings.list_Setting, shown);
        PanelParts.Show(settings.btn_SurePSW, shown);
        PanelParts.Show(settings.txtField_PSW, shown);
        // The black field behind it.
        PanelParts.Show(settings.GetChild("n81"), shown);
    }

    private void Close()
    {
        if (!_open) return;
        _open = _drawn = false;
        if (_view != null) PanelParts.Show(_view.Root, false);
        if (_page != null && !_page.isDisposed) Uncover(true);
    }

    internal void Clear() => Clear(true);

    private void Clear(bool board)
    {
        if (board)
        {
            _board = null;
            _boardFor = "";
        }
        if (_page == null) return;
        Close();
        if (_layer != null && !_layer.isDisposed) _layer.Dispose();
        _layer = _face = null;
        _view = null;
        _page = null;
    }
}
