using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// A third tab beside the map and its monsters, where a room is set up. The native tabs have to become
// narrower for it: they get their own size back when it goes away.
internal sealed class MissionRoomTab
{
    private const float Wide = 256f, Step = 272f, Aside = 5f, Top = 92f;
    // The black strip along the lower edge is a panel of its own above this one. The button for the settings
    // at its right end takes clicks well above it, and the buttons to turn the pages must stay clear of that.
    private const float Strip = 74f, Settings = 112f, SettingsWide = 117f;

    private readonly MissionPanelSource _source;
    private readonly List<KeyValuePair<GObject, Rect>> _native = new List<KeyValuePair<GObject, Rect>>();
    private readonly EventCallback1 _picked;
    private UICom_CreateRoom _page;
    private UIButton_MapInfoSelect _tab;
    private MissionPanelView _view;
    private MissionBoard _board;
    private string _boardFor = "", _place = "";
    private bool _open;

    internal MissionRoomTab(MissionPanelSource source)
    {
        _source = source;
        // Changing the map makes the game press its own tab. Only then there is nothing in it.
        _picked = context =>
        {
            if (context.data != null) Close();
        };
    }

    internal void Tick(bool wanted)
    {
        UICom_CreateRoom page = wanted ? Page() : null;
        if (page == null)
        {
            Clear();
            return;
        }
        MissionScene scene = Scene(page);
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
        if (_page != page || PanelParts.Lost(_tab, page)) Build(page);
        Place();
        if (_open) Cover();
    }

    // Where a room is set up, while it can be seen.
    private static UICom_CreateRoom Page()
    {
        if (!SimpleSingletonProvider<UIManager>.hasInstance || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
        if (!(SimpleSingletonProvider<UIManager>.inst.currentPanel is RoomListPanel panel)) return null;
        UIRoomListPanel ui = panel.UIObject;
        if (ui == null || ui.isDisposed || ui.tab == null || ui.tab.selectedIndex != 1) return null;
        var page = ui.com_CreateRoom as UICom_CreateRoom;
        return page == null || page.isDisposed || page.com_RoomSetting == null || page.com_RoomSetting.isDisposed || page.btn_MapInfo == null
            || page.btn_MonsterInfo == null || page.com_MapInfo == null ? null : page;
    }

    private static MissionScene Scene(UICom_CreateRoom page) => MissionPanelSource.Room(page.com_RoomSetting.GetCurrentMap(),
        SimpleSingletonProvider<GameLogicManager>.inst.roomList.mapModeType, page.com_RoomSetting.GetCurrentDifficultyIndex());

    private void Build(UICom_CreateRoom page)
    {
        Clear();
        _page = page;
        Remember(page.btn_MapInfo);
        Remember(page.btn_MonsterInfo);
        _tab = UIButton_MapInfoSelect.CreateInstance();
        _tab.name = "XINGSHU_MissionTab";
        _tab.title = "任务";
        _tab.selected = false;
        page.AddChildAt(_tab, page.GetChildIndex(page.btn_MonsterInfo) + 1);
        _tab.onClick.Add((EventCallback0)Open);
        page.btn_MapInfo.onClick.Add(_picked);
        page.btn_MonsterInfo.onClick.Add(_picked);
    }

    // The parts of a tab do not follow its width.
    private void Remember(GComponent tab)
    {
        // The page moves with the width of the window, and everything in it at once.
        _native.Add(new KeyValuePair<GObject, Rect>(tab, new Rect(tab.x - _page.com_MapInfo.x, tab.y, tab.width, tab.height)));
        for (int i = 0; i < tab.numChildren; i++)
        {
            GObject part = tab.GetChildAt(i);
            _native.Add(new KeyValuePair<GObject, Rect>(part, new Rect(part.x, part.y, part.width, part.height)));
        }
    }

    private void Place()
    {
        bool monsters = _page.btn_MonsterInfo.visible;
        string place = _page.com_MapInfo.x + "/" + monsters;
        if (place == _place) return;
        _place = place;
        float left = _page.com_MapInfo.x + Aside;
        Narrow(_page.btn_MapInfo, left);
        Narrow(_page.btn_MonsterInfo, left + Step);
        Narrow(_tab, left + (monsters ? 2f : 1f) * Step);
        _tab.y = _page.btn_MapInfo.y;
    }

    private static void Narrow(GComponent tab, float x)
    {
        float before = tab.width;
        if (before != Wide)
        {
            var wide = new float[tab.numChildren];
            for (int i = 0; i < wide.Length; i++) wide[i] = tab.GetChildAt(i).width;
            tab.width = Wide;
            for (int i = 0; i < wide.Length; i++)
            {
                GObject part = tab.GetChildAt(i);
                if (wide[i] >= before * .6f) part.width = wide[i] - (before - Wide);
            }
        }
        tab.x = x;
    }

    private void Open()
    {
        _open = true;
        _view?.FirstPage();
    }

    // The map and the monsters out of the way, in every frame: the game opens one of them again with every change.
    private void Cover()
    {
        Uncover(false);
        _page.btn_MapInfo.selected = _page.btn_MonsterInfo.selected = false;
        _tab.selected = true;
        // Loads the pictures.
        PlayerPanelArt.Pump();
        if (_view == null || PanelParts.Lost(_view.Root, _page)) _view = new MissionPanelView(_page, "XINGSHU_MissionPage");
        MissionSize size = MissionSize.Of(false, XingShuMobileUIHelper.IsMobile);
        float pixel = PlayerPanelRows.Pixel, x = _page.com_MapInfo.x, width = Mathf.Min(size.Widest, _page.width - x - 16f);
        float below = x + width > _page.width - SettingsWide ? Settings : Strip;
        float high = _page.height - Top - below;
        if (width < 260f || high < 120f) return;
        _view.Show(_board, size, PanelGrid.Snap(width, pixel), high, true, false);
        _view.Root.SetXY(PanelGrid.Snap(x, pixel), PanelGrid.Snap(Top, pixel));
        PanelParts.Show(_view.Root, true);
    }

    private void Uncover(bool shown)
    {
        PanelParts.Show(_page.com_MapInfo, shown);
        // The picture of a monster and the arrows beside it are one group.
        GObject monsters = _page.GetChild("n147");
        if (monsters != null) PanelParts.Show(monsters, shown);
    }

    private void Close()
    {
        if (!_open) return;
        _open = false;
        if (_view != null) PanelParts.Show(_view.Root, false);
        if (_page == null || _page.isDisposed) return;
        Uncover(true);
        if (_tab != null && !_tab.isDisposed) _tab.selected = false;
        // The game lights a tab only when it changes to another one.
        _page.btn_MapInfo.selected = _page.InfoType.selectedIndex == 0;
        _page.btn_MonsterInfo.selected = _page.InfoType.selectedIndex == 1;
    }

    internal void Clear()
    {
        if (_page == null) return;
        Close();
        if (!_page.isDisposed)
        {
            _page.btn_MapInfo.onClick.Remove(_picked);
            _page.btn_MonsterInfo.onClick.Remove(_picked);
        }
        if (!_page.isDisposed && _page.com_MapInfo != null && !_page.com_MapInfo.isDisposed)
        {
            foreach (KeyValuePair<GObject, Rect> part in _native)
            {
                if (!PanelParts.Alive(part.Key)) continue;
                part.Key.SetSize(part.Value.width, part.Value.height);
                part.Key.SetXY(part.Value.x + (part.Key.parent == _page ? _page.com_MapInfo.x : 0f), part.Value.y);
            }
        }
        _native.Clear();
        if (_view != null && !_view.Root.isDisposed) _view.Root.Dispose();
        if (_tab != null && !_tab.isDisposed) _tab.Dispose();
        _view = null;
        _tab = null;
        _page = null;
        _board = null;
        _boardFor = _place = "";
    }
}
