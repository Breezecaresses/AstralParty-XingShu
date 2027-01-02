using System;
using System.Collections.Generic;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;

namespace XingShuRuntime.Utilities;

// The page under everything in the menu of a match. Several modules put something on it, and each of them can be
// switched off at any time, so they ask for their part of it again and again, also while the chat lies over it: the
// page has to be complete at once when that goes. Nobody asks: the menu is as the game has it.
public sealed class MatchMenuPage : MonoBehaviour
{
    private struct Home
    {
        internal GObject Part;
        internal float X, Y;
    }

    private static readonly PanelNote PeopleAsked = new PanelNote(), MissionsAsked = new PanelNote(), TabsAsked = new PanelNote();
    private static MatchMenuPage _instance;
    private static Action<ChatTab> _turn;
    private static int _here, _unread;

    private readonly PanelGuard _guard = new PanelGuard("page of the menu");
    private readonly GObject[] _keys = new GObject[4];
    // Where the game has its buttons.
    private readonly List<Home> _homes = new List<Home>();
    private UISettingInBattleWindow _pane;
    private GComponent _root;
    private PanelCanvas _plate;
    private PanelLabel _title;
    private ChatTabs _tabs;
    private MenuPlan _plan;
    private float _wide, _high, _pixel;
    private int _drawnHere, _drawnUnread;
    private bool _phone;

    // The tabs above the page. here, unread: what nobody has read yet, of this match and of friends.
    internal static void AskTabs(Action<ChatTab> turn, int here, int unread)
    {
        _turn = turn;
        _here = here;
        _unread = unread;
        TabsAsked.Leave(1f);
        Ensure();
    }

    // Whoever has nothing for the page any more says so, or the place stays empty for a while.
    internal static void NoTabs()
    {
        TabsAsked.Drop();
        _turn = null;
    }
    internal static void NoPeople() => PeopleAsked.Drop();
    internal static void NoMissions() => MissionsAsked.Drop();

    // Each gets its column, from the corner of the window. False: there is no room for it.
    internal static bool AskPeople(UISettingInBattleWindow pane, out PanelBox column)
    {
        PeopleAsked.Leave(1f);
        Ensure();
        MenuPlan plan = Plan(pane);
        return Column(plan, plan.People, out column);
    }

    internal static bool AskMissions(UISettingInBattleWindow pane, out PanelBox column)
    {
        MissionsAsked.Leave(1f);
        Ensure();
        MenuPlan plan = Plan(pane);
        return Column(plan, plan.Missions, out column);
    }

    private static bool Column(MenuPlan plan, PanelBox part, out PanelBox column)
    {
        float pixel = PlayerPanelRows.Pixel;
        column = new PanelBox(PanelGrid.Snap(plan.Sheet.X + part.X, pixel), PanelGrid.Snap(plan.Sheet.Y + part.Y, pixel), PanelGrid.Snap(part.W, pixel), part.H);
        // Without the page the buttons are where the game has them, and nothing may lie on those.
        return part.W > 0f && (_instance == null || _instance._guard.Ready);
    }

    private static MenuPlan Plan(UISettingInBattleWindow pane)
    {
        Room(pane, out float left, out float right);
        return MenuPlan.Make(XingShuMobileUIHelper.IsMobile, pane.width, pane.height, left, right, TabsAsked.Value > 0f, PeopleAsked.Value > 0f, MissionsAsked.Value > 0f);
    }

    // left: what the notch of a phone takes away. right: where the heads to mute begin.
    internal static void Room(GComponent pane, out float left, out float right)
    {
        GObject bar = pane.GetChild("n62");
        float wide = GRoot.inst != null ? GRoot.inst.width : pane.width;
        left = Mathf.Max(0f, (wide - Screen.safeArea.width / Mathf.Max(.01f, UIContentScaler.scaleFactor)) * .5f);
        right = bar != null && bar.visible ? bar.x : pane.width - left;
    }

    private static void Ensure()
    {
        if (_instance != null) return;
        GameObject host = XSRuntimeBridge.GetCanonicalHostObject();
        if (host != null) _instance = host.AddComponent<MatchMenuPage>();
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            bool tabs = TabsAsked.Value > 0f, people = PeopleAsked.Value > 0f, missions = MissionsAsked.Value > 0f;
            UISettingInBattleWindow pane = null;
            if ((tabs || people || missions) && PlayerPanelRows.InMatch && !PlayerPanelRows.Tutorial && SimpleSingletonProvider<UIManager>.hasInstance)
                pane = ShownNativeWindows.Find<SettingInBattleWindow>(SimpleSingletonProvider<UIManager>.inst)?.contentPane as UISettingInBattleWindow;
            if (pane == null || pane.isDisposed) Leave();
            else if (FriendChatRuntime.Covers) PanelParts.Show(_root, false);
            else Tick(pane);
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            try { Leave(); }
            catch (Exception again) { _guard.Report(again); }
        }
    }

    private void Tick(UISettingInBattleWindow pane)
    {
        PlayerPanelRows.Find();
        bool watches = pane.playerType != null && pane.playerType.selectedIndex == 1;
        _keys[0] = watches ? pane.btn_AudienceMonsterLibrary : pane.btn_MonsterLibrary;
        _keys[1] = watches ? pane.btn_AudienceOpenSetting : pane.btn_OpenSetting;
        _keys[2] = watches ? pane.btn_AudienceLeaveRoom : pane.btn_LeaveRoom;
        _keys[3] = watches ? pane.btn_AudienceQuitGame : pane.btn_QuitGame;
        if (_pane != pane) Leave();
        _pane = pane;
        // The buttons fly in from below, and that would take them back to where the game has them. So they arrive
        // at once; the whole menu still comes up slowly.
        if (pane.CutIn != null && pane.CutIn.playing)
        {
            pane.CutIn.Stop(true, false);
            _homes.Clear();
        }
        if (_homes.Count == 0)
        {
            _wide = pane.width;
            _high = pane.height;
        }
        MenuPlan plan = Plan(pane);
        bool phone = XingShuMobileUIHelper.IsMobile, anew = PanelParts.Lost(_root, pane);
        if (anew) Build(pane);
        float pixel = PlayerPanelRows.Pixel;
        if (anew || phone != _phone || pixel != _pixel || _here != _drawnHere || _unread != _drawnUnread || !plan.Same(_plan))
        {
            _plan = plan;
            _phone = phone;
            _pixel = pixel;
            _drawnHere = _here;
            _drawnUnread = _unread;
            Draw();
        }
        PanelParts.Show(_root, true);
        int shown = 0;
        foreach (GObject key in _keys)
        {
            // Some of them are not there in every kind of match. The others close up.
            if (!PanelParts.Alive(key) || !key.visible) continue;
            Keep(key);
            PanelBox at = plan.KeyAt(shown++);
            float x = PanelGrid.Snap(_root.x + at.MiddleX - key.width * .5f, pixel), y = PanelGrid.Snap(_root.y + at.MiddleY - key.height * .5f, pixel);
            if (key.x != x || key.y != y) key.SetXY(x, y);
        }
    }

    private void Keep(GObject key)
    {
        foreach (Home home in _homes)
            if (home.Part == key) return;
        // The game keeps them in the middle of the window, whatever size that has by now.
        _homes.Add(new Home { Part = key, X = key.x - (_pane.width - _wide) * .5f, Y = key.y - (_pane.height - _high) * .5f });
    }

    private void Build(UISettingInBattleWindow pane)
    {
        // Under the buttons of the game, over what makes the match behind it dark.
        int at = pane.numChildren;
        foreach (GObject part in new[] { pane.GetChild("n62"), pane.btn_Continue, pane.btn_MonsterLibrary, pane.btn_OpenSetting, pane.btn_AudienceMonsterLibrary, pane.btn_AudienceOpenSetting })
            if (part != null && part.parent == pane) at = Math.Min(at, pane.GetChildIndex(part));
        _root = new GComponent { name = "XINGSHU_MatchMenu", opaque = false, visible = false };
        pane.AddChildAt(_root, at);
        _plate = new PanelCanvas(_root);
        _title = new PanelLabel(_root, PanelLabel.Words);
        _tabs = new ChatTabs(_root, tab => _turn?.Invoke(tab));
    }

    private void Draw()
    {
        PanelBox at = _plan.Sheet;
        _root.SetXY(PanelGrid.Snap(at.X, _pixel), PanelGrid.Snap(at.Y, _pixel));
        _root.SetSize(at.W, at.H);
        var sheet = new PanelBox(0f, 0f, at.W, at.H);
        PanelMesh mesh = _plate.Mesh;
        mesh.Clear(_pixel);
        ChatInk.Sheet(mesh, sheet);
        if (_plan.Tabs)
        {
            _tabs.Place(_plan.Chat);
            _tabs.Draw(mesh, _plan.Chat, ChatSize.Of(_phone), ChatTab.Menu, _plan.Body, _here, _unread);
        }
        else
        {
            _tabs.Hide();
            mesh.RoundRect(_plan.Body, 14f, ChatInk.Card);
        }
        int size = MenuPlan.Title(_phone);
        _title.Write("对局", size, PanelInk.Text);
        _title.Place(_plan.Keys.X + 10f, _plan.Keys.Y + MenuPlan.HeadMiddle + size * PanelLabel.HalfWord);
        _plate.Paint(sheet.Grow(3f + _pixel));
        PanelParts.Finish(_root);
    }

    // Everything as the game has it.
    private void Leave()
    {
        float right = PanelParts.Alive(_pane) ? (_pane.width - _wide) * .5f : 0f, down = PanelParts.Alive(_pane) ? (_pane.height - _high) * .5f : 0f;
        foreach (Home home in _homes)
            if (PanelParts.Alive(home.Part)) home.Part.SetXY(home.X + right, home.Y + down);
        _homes.Clear();
        _pane = null;
        PanelParts.Drop(ref _root);
    }

    private void OnDestroy()
    {
        try { Leave(); }
        catch (Exception ex) { _guard.Report(ex); }
        if (_instance == this) _instance = null;
    }
}
