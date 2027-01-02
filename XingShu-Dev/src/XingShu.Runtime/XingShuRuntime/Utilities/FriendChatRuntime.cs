using System;
using System.Collections.Generic;
using Core;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.UI;
using TouchScreenKeyboard = UnityEngine.TouchScreenKeyboard;

namespace XingShuRuntime.Utilities;

// The chat in the menu of a match: what was said in this match, and the chat of the game with friends, which it
// only has in the lobby. As soon as the
// player has to do something the game closes that menu. What has been typed stays, and the way back leads there.
[DisallowMultipleComponent]
public sealed class FriendChatRuntime : MonoBehaviour
{
    private const string Typist = "FriendChatRuntime";

    private static FriendChatRuntime _instance;

    private readonly PanelGuard _guard = new PanelGuard("friend chat");
    private readonly FriendChatSource _source = new FriendChatSource();
    private readonly MatchChatSource _match = new MatchChatSource();
    private readonly FriendChatDesk _desk = new FriendChatDesk();
    private readonly FriendChatHush _hush = new FriendChatHush();
    private readonly List<GObject> _aside = new List<GObject>();
    private FriendChatNotice _notice;
    private Action<ChatTab> _turn;
    private FriendChatPage _page;
    private SettingInBattleWindow _window;
    private BattleSignal _signal;
    // Open: the menu is there and not on its way out. Going: it is fading.
    private double _goingAt;
    private float _keys;
    private bool _covered, _open, _going, _stopped = true, _quiet, _still, _savedKeyControl, _visiting;

    public static bool IsEnabled
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.FriendChatEnabled, XingShuConfigKeys.FriendChatEnabledDefault);
        set => Set(XingShuConfigKeys.FriendChatEnabled, value);
    }

    public static bool ShowNotice
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.FriendChatNotice, XingShuConfigKeys.FriendChatNoticeDefault);
        set => Set(XingShuConfigKeys.FriendChatNotice, value);
    }

    // For somebody who streams: the note on the board says neither who writes nor what. It is the same as soon as
    // the game itself hides the names of the others.
    public static bool Discreet
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.FriendChatDiscreet, XingShuConfigKeys.FriendChatDiscreetDefault);
        set => Set(XingShuConfigKeys.FriendChatDiscreet, value);
    }

    // With everybody in the match who uses XingShu, through its server.
    public static bool Typing
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.FriendChatTyping, XingShuConfigKeys.FriendChatTypingDefault);
        set => Set(XingShuConfigKeys.FriendChatTyping, value);
    }

    // The page of the match shows nothing but what somebody has typed. Its own switch is on that page.
    public static bool OnlyTyped
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.FriendChatOnlyTyped, XingShuConfigKeys.FriendChatOnlyTypedDefault);
        set => Set(XingShuConfigKeys.FriendChatOnlyTyped, value);
    }

    private static void Set(string key, bool value)
    {
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
    }

    // The page lies over the whole menu. What others have added to that is not to be seen then, nor while the menu
    // fades out after it.
    internal static bool Covers => _instance != null && (_instance._open && _instance._desk.Page || _instance._going && _instance._covered);

    internal static void Occupied(List<PanelBox> boxes) => _instance?._notice?.Occupied(boxes);

    public static void Install(GameObject host)
    {
        if (host == null || !LauncherModules.CanLoad(nameof(FriendChatRuntime))) return;
        if (host.GetComponent<FriendChatRuntime>() == null) host.AddComponent<FriendChatRuntime>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        _notice = new FriendChatNotice(Visit);
        _turn = Turn;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready || _notice == null) return;
        try
        {
            if (!IsEnabled || !LauncherModules.CanLoad(nameof(FriendChatRuntime)) || !FriendChatSource.Possible)
            {
                if (!_stopped) Clear();
                return;
            }
            _stopped = false;
            Listen(SimpleSingletonProvider<GameLogicManager>.inst.battle?.signal);
            _match.Listen(SimpleSingletonProvider<GameLogicManager>.inst.communicate);
            Keys();
            _window = SimpleSingletonProvider<UIManager>.hasInstance ? ShownNativeWindows.Find<SettingInBattleWindow>(SimpleSingletonProvider<UIManager>.inst) : null;
            var pane = _window?.contentPane as UISettingInBattleWindow;
            // It takes a third of a second to fade. Opened again before that, it never goes.
            if (_going && ThinkingClock.RealSeconds() - _goingAt > 1d)
            {
                _going = false;
                Restore();
            }
            if (pane == null || pane.isDisposed) Left();
            else if (!_going) Menu(pane);
            else if (!_covered) MatchMenuPage.AskTabs(_turn, _match.Unread, _source.News.All);
            bool looked = _source.Tick(_open && _desk.Page && _page != null ? _page.Reading : 0L);
            _match.Tick(_source, Typing, _open && _desk.Page && _desk.Match);
            if (_open && _desk.Page) Page(pane, looked);
            if (_open || !ShowNotice) _notice.Hide();
            else Note();
            Still(_open && _desk.Page && _page != null && _page.Typing || _quiet);
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            try { Clear(true); }
            catch (Exception again) { _guard.Report(again); }
        }
    }

    // ── the menu ──

    private void Menu(UISettingInBattleWindow pane)
    {
        PlayerPanelRows.Find();
        bool phone = XingShuMobileUIHelper.IsMobile;
        if (_page != null && PanelParts.Lost(_page.Root, pane)) Drop();
        if (!_open)
        {
            _open = true;
            bool writing = _desk.Writing;
            _desk.Opened();
            if (_desk.Page) Enter(pane, phone, writing);
        }
        MatchMenuPage.AskTabs(_turn, _match.Unread, _source.News.All);
    }

    // From one of the tabs above the page of the menu.
    private void Turn(ChatTab tab)
    {
        if (tab == ChatTab.Menu || !_open || _desk.Page || !(_window?.contentPane is UISettingInBattleWindow pane)) return;
        _desk.Enter(tab == ChatTab.Match);
        Enter(pane, XingShuMobileUIHelper.IsMobile, false);
    }

    private void Enter(UISettingInBattleWindow pane, bool phone, bool writing)
    {
        _keys = 0f;
        if (_page == null || PanelParts.Lost(_page.Root, pane))
        {
            Drop();
            _page = new FriendChatPage(pane, _source, _match, _desk, Back, Leave);
        }
        _page.Open(phone, writing);
    }

    private void Page(UISettingInBattleWindow pane, bool looked)
    {
        // The game shows some of these only a moment after the menu itself.
        PutAside(pane.btn_MonsterLibrary);
        PutAside(pane.btn_OpenSetting);
        PutAside(pane.btn_LeaveRoom);
        PutAside(pane.btn_QuitGame);
        PutAside(pane.btn_AudienceMonsterLibrary);
        PutAside(pane.btn_AudienceOpenSetting);
        PutAside(pane.btn_AudienceLeaveRoom);
        PutAside(pane.btn_AudienceQuitGame);
        MatchMenuPage.Room(pane, out float left, out float right);
        float keys = 0f;
        if (Stage.keyboardInput && _page.Typing && TouchScreenKeyboard.visible)
        {
            keys = TouchScreenKeyboard.area.height / Mathf.Max(.01f, UIContentScaler.scaleFactor);
            // Many phones do not say how high it is.
            if (keys < pane.height * .2f) keys = pane.height * .52f;
        }
        // A finger on anything else closes the keyboard at once. Everything stays where it is until that finger is
        // gone, or it would be over something else by then.
        if (!Input.GetMouseButton(0) && Input.touchCount == 0) _keys = Mathf.Min(keys, pane.height * .65f);
        _page.Tick(pane.width, pane.height, left, right, _keys, looked);
    }

    private void PutAside(GObject part)
    {
        if (!PanelParts.Alive(part) || !part.visible) return;
        part.visible = false;
        if (!_aside.Contains(part)) _aside.Add(part);
    }

    private void Restore()
    {
        foreach (GObject part in _aside) PanelParts.Show(part, true);
        _aside.Clear();
    }

    // To the buttons of the menu.
    private void Back()
    {
        _desk.Page = false;
        _page?.Close();
        Restore();
    }

    // To the match, by the player.
    private void Leave()
    {
        SettingInBattleWindow window = _window;
        Close(true);
        window?.Hide();
    }

    // The menu is gone without a word, by its own button or with Esc.
    private void Left()
    {
        if (_open) Close(true);
        _going = false;
        Restore();
    }

    private void Close(bool byHand)
    {
        _going = _open;
        _covered = _open && _desk.Page;
        _goingAt = ThinkingClock.RealSeconds();
        _open = false;
        _desk.Closed(byHand);
        _page?.Close();
    }

    // ── the match ──

    private void Listen(BattleSignal signal)
    {
        if (_signal == signal) return;
        _signal?.curPlayerOperate?.RemoveListener(Called);
        _signal = signal;
        _signal?.curPlayerOperate?.AddListener(Called);
    }

    // The player has to do something, and the game closes the menu.
    private void Called()
    {
        if (!_open) return;
        try
        {
            bool page = _desk.Page, typing = page && _page != null && _page.Typing;
            _desk.Writing = typing;
            Close(false);
            if (!typing || Stage.keyboardInput) return;
            _hush.Begin(ThinkingClock.RealSeconds());
            Keys();
        }
        catch (Exception ex) { _guard.Report(ex); }
    }

    // Whoever was typing just now goes on for a moment, and every letter would do something on the board.
    private void Keys()
    {
        bool pressed = Input.anyKey && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2);
        bool quiet = _hush.On(ThinkingClock.RealSeconds(), pressed);
        // The game lets go of it by itself whenever it opens something.
        if (quiet)
        {
            if (Stage.inst != null) Stage.inst.onKeyDown.Retain();
        }
        else if (_quiet && !_visiting && Stage.inst != null)
        {
            Stage.inst.onKeyDown.Release();
        }
        if (quiet != _quiet)
        {
            if (quiet) XingShuCentralInputManager.BeginTextEntry(Typist);
            else XingShuCentralInputManager.EndTextEntry(Typist);
        }
        _quiet = quiet;
    }

    // W, A, S and D move the view, whatever has the cursor.
    private void Still(bool still)
    {
        if (still)
        {
            if (!_still) _savedKeyControl = GameSettings.KeyControl;
            GameSettings.KeyControl = false;
        }
        else if (_still)
        {
            GameSettings.KeyControl = _savedKeyControl;
        }
        _still = still;
    }

    private void Note()
    {
        PlayerPanelRows.Find();
        _notice.Tick(SimpleSingletonProvider<GameLogicManager>.inst.battle?.battleInfo?.UIObject, _source, _match, _desk, XingShuMobileUIHelper.IsMobile,
            Discreet || GameSettings.IncoverMode);
    }

    // From the note on the board straight into the conversation.
    private async void Visit(long id, bool writing)
    {
        if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
        UIManager manager = SimpleSingletonProvider<UIManager>.inst;
        if (_visiting || _window != null || manager.settingInBattle == null || manager.currentPanel is BattleSettlementPanel) return;
        // It takes some frames. The game does not open a second one on top of it either.
        _visiting = true;
        if (Stage.inst != null) Stage.inst.onKeyDown.Retain();
        try
        {
            _desk.Lead(id, writing);
            await manager.settingInBattle.ShowSettingInBattle();
        }
        catch (Exception ex) { _guard.Report(ex); }
        finally
        {
            _visiting = false;
            if (!_quiet && Stage.inst != null) Stage.inst.onKeyDown.Release();
        }
    }

    private void Drop()
    {
        if (_page == null) return;
        _page.Close();
        if (!_page.Root.isDisposed) _page.Root.Dispose();
        _page = null;
    }

    // stay: the match goes on, and the player with it.
    private void Clear(bool stay = false)
    {
        _stopped = true;
        _open = _going = false;
        if (_quiet)
        {
            _quiet = false;
            if (!_visiting && Stage.inst != null) Stage.inst.onKeyDown.Release();
            XingShuCentralInputManager.EndTextEntry(Typist);
        }
        Still(false);
        Restore();
        Drop();
        MatchMenuPage.NoTabs();
        _notice?.Clear();
        Listen(null);
        _match.Listen(null);
        _match.Rest();
        _window = null;
        _desk.Closed(true);
        if (stay) return;
        _desk.Forget();
        _source.Forget();
        _match.Forget();
    }

    private void OnDisable()
    {
        if (_instance != this) return;
        try { Clear(true); }
        catch (Exception ex) { _guard.Report(ex); }
    }

    private void OnDestroy()
    {
        if (_instance != this) return;
        _instance = null;
        try { Clear(); }
        catch (Exception ex) { _guard.Report(ex); }
    }
}
