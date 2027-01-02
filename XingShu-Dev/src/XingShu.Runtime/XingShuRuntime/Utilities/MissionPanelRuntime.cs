using System;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// How far the missions of the events that are open have come: in the menu of a match, and in a tab
// of its own where a room is set up, and behind a button while one waits in it.
[DisallowMultipleComponent]
public sealed class MissionPanelRuntime : MonoBehaviour
{
    private static MissionPanelRuntime _instance;

    private readonly PanelGuard _guard = new PanelGuard("missions");
    private readonly MissionPanelSource _source = new MissionPanelSource();
    private MissionRoomTab _tab;
    private MissionWaitPage _wait;
    private MissionPanelView _menu;
    private MissionBoard _board;
    private string _boardFor = "";
    private bool _stopped = true;

    public static bool IsEnabled
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.MissionPanelEnabled, XingShuConfigKeys.MissionPanelEnabledDefault);
        set => Set(XingShuConfigKeys.MissionPanelEnabled, value);
    }

    public static bool ShowInMenu
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.MissionPanelMenu, XingShuConfigKeys.MissionPanelMenuDefault);
        set => Set(XingShuConfigKeys.MissionPanelMenu, value);
    }

    public static bool ShowInRoom
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.MissionPanelRoom, XingShuConfigKeys.MissionPanelRoomDefault);
        set => Set(XingShuConfigKeys.MissionPanelRoom, value);
    }

    private static void Set(string key, bool value)
    {
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
    }

    public static void Install(GameObject host)
    {
        if (host == null || !LauncherModules.CanLoad(nameof(MissionPanelRuntime))) return;
        if (host.GetComponent<MissionPanelRuntime>() == null) host.AddComponent<MissionPanelRuntime>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        _tab = new MissionRoomTab(_source);
        _wait = new MissionWaitPage(_source);
    }

    private void LateUpdate()
    {
        if (!_guard.Ready || _tab == null) return;
        try
        {
            if (!IsEnabled || !LauncherModules.CanLoad(nameof(MissionPanelRuntime)))
            {
                if (!_stopped) Clear();
                return;
            }
            _stopped = false;
            // Also with nothing on the screen: whoever is defeated now is missing later on otherwise.
            _source.Tick();
            UISettingInBattleWindow pane = null;
            if (!ShowInMenu) MatchMenuPage.NoMissions();
            else if (PlayerPanelRows.InMatch && !PlayerPanelRows.Tutorial && SimpleSingletonProvider<UIManager>.hasInstance)
                pane = ShownNativeWindows.Find<SettingInBattleWindow>(SimpleSingletonProvider<UIManager>.inst)?.contentPane as UISettingInBattleWindow;
            if (pane == null || pane.isDisposed) ClearMenu();
            else TickMenu(pane);
            _tab.Tick(ShowInRoom);
            _wait.Tick(ShowInRoom);
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            // What has been counted in this match stays.
            try
            {
                ClearMenu();
                _tab.Clear();
                _wait.Clear();
            }
            catch (Exception again) { _guard.Report(again); }
        }
    }

    private void TickMenu(UISettingInBattleWindow pane)
    {
        // Loads the pictures as well.
        PlayerPanelRows.Find();
        MissionScene scene = MissionPanelSource.Match();
        if (scene == null)
        {
            MatchMenuPage.NoMissions();
            ClearMenu();
            return;
        }
        string about = scene.Map + "/" + scene.Mode + "/" + scene.Difficulty + "/" + scene.Aside + "/";
        _source.Facts();
        about += _source.Version + "/" + _source.Tally.Version;
        if (about != _boardFor)
        {
            _board = MissionPanelRules.Build(_source.Facts(), scene, _source, _source.Tally);
            _boardFor = about;
        }
        // Without anything to do the others get the room.
        if (_board.Lines.Count == 0)
        {
            MatchMenuPage.NoMissions();
            DropMenu();
            return;
        }
        // The place is kept under the chat as well.
        if (!MatchMenuPage.AskMissions(pane, out PanelBox column) || FriendChatRuntime.Covers)
        {
            DropMenu();
            return;
        }
        if (_menu == null || PanelParts.Lost(_menu.Root, pane))
        {
            _menu?.Root.Dispose();
            _menu = new MissionPanelView(pane, "XINGSHU_MissionPanel");
        }
        _menu.Show(_board, MissionSize.Of(true, XingShuMobileUIHelper.IsMobile), column.W, column.H, false, true);
        _menu.Root.SetXY(column.X, column.Y);
        PanelParts.Show(_menu.Root, true);
    }

    private void ClearMenu()
    {
        _boardFor = "";
        DropMenu();
    }

    private void DropMenu()
    {
        if (_menu == null) return;
        if (!_menu.Root.isDisposed) _menu.Root.Dispose();
        _menu = null;
    }

    private void Clear()
    {
        _stopped = true;
        MatchMenuPage.NoMissions();
        ClearMenu();
        _tab.Clear();
        _wait.Clear();
        _source.Stop();
    }

    private void OnDestroy()
    {
        if (_instance != this) return;
        _instance = null;
        try { Clear(); }
        catch (Exception ex) { _guard.Report(ex); }
    }
}
