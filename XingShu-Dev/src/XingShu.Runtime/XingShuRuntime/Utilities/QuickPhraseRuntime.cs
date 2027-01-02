using System;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Mark;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Adds to what the game offers for talking to one's team, with the means of the game: a key that says at once what its wheel says about whoever
/// is under the pointer, the same wheel under a finger that rests on somebody, the same for teammates in the middle of it, and more of the game's own sentences below those in its list.
/// </summary>
[DefaultExecutionOrder(130)]
internal sealed class QuickPhraseRuntime : MonoBehaviour
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Sentences = 2; // The page of the controller on which the list of them is open.
    private const float MiddleSize = 92f, SignSize = 62f;
    private static readonly Color Dark = new Color32(38, 50, 66, 255), Lit = new Color32(216, 31, 104, 255);

    private static readonly FieldInfo Listed = typeof(ExpressionWindow).GetField("ChatConfigs", Fields);
    // Older builds of the game do not let the player choose its keys.
    private static readonly MethodInfo KeyOf = typeof(GameSettings).GetMethod("GetShortcutKey", BindingFlags.Static | BindingFlags.Public);

    // What the game marks under the pointer when the interface has nothing there.
    private static readonly MethodInfo OnBoard = typeof(MarkDetectionSystem).GetMethod("DetectWorld", Fields);
    private static readonly MarkDetectionSystem Marks = new MarkDetectionSystem();

    private static QuickPhraseRuntime _instance;
    private static bool _enabled, _focus, _more, _read;

    private readonly PanelGuard _guard = new PanelGuard("quick phrases");
    private readonly RestingFinger _finger = new RestingFinger();
    // The list as we have left it: what is in it, and whether a finger has moved it since it was last put down.
    private List<ChatInfoConfigure> _ours;
    private GList _list;
    private Controller _style;
    private bool _moved, _rollOutHooked;
    // What we have put in the middle of the wheel, and whom it is about.
    private GComponent _middle;
    private long _mate;

    // ── the settings ──

    internal static bool IsEnabled { get { Read(); return _enabled; } }
    internal static bool Focuses { get { Read(); return _focus; } }
    internal static bool AddsMore { get { Read(); return _more; } }

    internal static void SetEnabled(bool value) => Write(XingShuConfigKeys.QuickPhrasesEnabled, ref _enabled, value);
    internal static void SetFocuses(bool value) => Write(XingShuConfigKeys.QuickPhrasesFocus, ref _focus, value);
    internal static void SetAddsMore(bool value) => Write(XingShuConfigKeys.QuickPhrasesMore, ref _more, value);

    private static void Read()
    {
        if (_read) return;
        _read = true;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.QuickPhrasesEnabled, XingShuConfigKeys.QuickPhrasesEnabledDefault);
        _focus = XingShuConfigService.GetBool(XingShuConfigKeys.QuickPhrasesFocus, XingShuConfigKeys.QuickPhrasesFocusDefault);
        _more = XingShuConfigService.GetBool(XingShuConfigKeys.QuickPhrasesMore, XingShuConfigKeys.QuickPhrasesMoreDefault);
    }

    private static void Write(string key, ref bool field, bool value)
    {
        Read();
        field = value;
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
    }

    public static void Install(GameObject host)
    {
        if (!LauncherModules.CanLoad(nameof(QuickPhraseRuntime))) return;
        if (host != null && host.GetComponent<QuickPhraseRuntime>() == null) host.AddComponent<QuickPhraseRuntime>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        Read();
    }

    private void OnDisable()
    {
        Leave();
        if (_middle != null && !_middle.isDisposed) _middle.visible = false;
        _mate = 0;
    }

    private void OnDestroy()
    {
        Leave();
        if (_instance == this) _instance = null;
        if (_middle != null && !_middle.isDisposed) _middle.Dispose();
        _middle = null;
        _mate = 0;
    }

    // ── the frame ──

    private void Update()
    {
        if (!_enabled || !_focus || !_guard.Ready || !LauncherModules.CanLoad(nameof(QuickPhraseRuntime))) return;
        try
        {
            // It asks for the key only where it has a use for it.
            if (XingShuMobileUIHelper.IsMobile) Hold();
            else if (KeyIsOurs() && CanMark(out BattleLogic battle) && XingShuHotkeys.TryConsume(XingShuShortcut.QuickFocus, "XingShu.QuickPhrases"))
                Say(battle, Under(battle, Stage.inst.touchPosition, false));
        }
        catch (Exception ex) { _guard.Report(ex); }
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        if (!LauncherModules.CanLoad(nameof(QuickPhraseRuntime)))
        {
            Leave();
            if (_middle != null && !_middle.isDisposed) _middle.visible = false;
            _mate = 0;
            return;
        }
        try
        {
            Fill();
            Extend();
        }
        catch (Exception ex) { _guard.Report(ex); }
    }

    // ── one key ──

    private static bool KeyIsOurs()
    {
        XingShuHotkeys.Binding key = XingShuHotkeys.Get(XingShuShortcut.QuickFocus);
        if (key.Key == KeyCode.None || !Input.GetKeyDown(key.Key)) return false;
        // The player may have given it to something of the game; chords with modifiers never clash with bare game keys.
        if (key.Modifiers == XingShuHotkeyModifiers.None && KeyOf != null && KeyOf.GetParameters().Length == 1 && KeyOf.GetParameters()[0].ParameterType.IsEnum)
            foreach (object one in Enum.GetValues(KeyOf.GetParameters()[0].ParameterType))
                if (KeyOf.Invoke(null, new[] { one }) is KeyCode theirs && theirs == key.Key) return false;
        return true;
    }

    // Where the game itself lets one mark something, and nothing is in front of the board.
    private static bool CanMark(out BattleLogic battle)
    {
        battle = null;
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<UIManager>.hasInstance ||
            !SimpleSingletonProvider<SceneManager>.hasInstance || BattleSceneController.inst == null || Stage.inst == null) return false;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        RoomInfo room = logic.room?.curRoomInfo;
        SceneManager scene = SimpleSingletonProvider<SceneManager>.inst;
        if (room == null || logic.battle == null || !logic.battle.clientFinishReady || scene.currentType == null || scene.currentType.Value != SceneType.Battle ||
            !Together(logic, room) || SimpleSingletonProvider<UIManager>.inst.currentPanel is BattleSettlementPanel) return false;
        // Marking by the button of the game goes on as it is.
        if (BattleSceneController.inst.MarkManager != null && BattleSceneController.inst.MarkManager.IsActive) return false;
        if (MonsterHeadBadgeHost.BadgesCovered()) return false;
        battle = logic.battle;
        return true;
    }

    // In a cooperative match with others, as one of the players.
    private static bool Together(GameLogicManager logic, RoomInfo room) =>
        room.IsPVE() && !room.IsSingleGameModel() && logic.watch?.PlayerIsWatcher() != true && logic.replay?.Session?.IsReplay != true &&
        !XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession();

    // at: on the screen, from its top. Whoever is there. A finger that rests on what we say on a plate wants to read it, and it opens what a
    // tap on the column at the left opens.
    private static BattlePlayerData Under(BattleLogic battle, Vector2 at, bool finger)
    {
        GObject front = GRoot.inst?.touchTarget;
        if (front != null)
        {
            if (!finger)
                for (GObject part = front; part != null; part = part.parent)
                    if (part is UIBattleInfo_Button_PlayerInfo row) return row.PlayerData;
            if (!OnPlates(battle)) return null;
        }
        if (MonsterHeadBadgeHost.TryPlateAt(at, out BattlePlayerData monster, out bool ours)) return finger && ours ? null : monster;
        // The same look at the board as when one marks with the button of the game. It can find a tile as well.
        Character owner = (OnBoard?.Invoke(Marks, null) as CharacterAnimator)?.owner;
        if (owner?.player != null) return battle.GetPlayerDataById(owner.player.Id);
        // Around the name there is more of a plate than one sees.
        for (GObject part = front; part != null; part = part.parent)
            if (part is UICom_AttrInfo plate) return plate.PlayerData;
        return null;
    }

    // The plates of the monsters and players belong to the board, though the interface draws them.
    private static bool OnPlates(BattleLogic battle) => battle.battleInfo?.AttrContainerIsAncestorOf(Stage.inst.touchTarget) == true;

    private static bool Alive(BattlePlayerData who) => who?.player != null && who.Property?.HP != null &&
        (who.characterType != CharacterType.Monster || who.Property.HP.Value > 0);

    private static void Say(BattleLogic battle, BattlePlayerData who)
    {
        BattlePlayerData self = battle.GetSelfPlayerData();
        if (self?.player == null || !Alive(who)) return;
        int mark = QuickPhrasePolicy.MarkFor(who.player.Id == self.player.Id);
        CommunicateLogic talk = SimpleSingletonProvider<GameLogicManager>.inst.communicate;
        // The message shows its sign as soon as there is one. So the game is asked first whether it is too soon, which it tells the player.
        if (talk == null || !talk.SendChatLicense()) return;
        talk.RequestSendMessageC2S(new BattlePlayerMarkMessage(self, who.player.Id, mark), mark, false);
    }

    // ── a finger that rests ──

    private void Hold()
    {
        bool down = Input.touchCount > 0 ? Input.touchCount == 1 : Input.GetMouseButton(0);
        if (!down)
        {
            // Two fingers move the board. The one that is left afterwards does not rest.
            if (Input.touchCount > 1) _finger.Forget();
            else _finger.Step(false, false, 0f, 0f, 0f);
            return;
        }
        if (Stage.inst == null || GRoot.inst == null) return;
        Vector2 at = Stage.inst.touchPosition;
        float unit = PlayerPanelRows.Pixel;
        bool free = !Stage.isTouchOnUI || SimpleSingletonProvider<GameLogicManager>.hasInstance &&
            SimpleSingletonProvider<GameLogicManager>.inst.battle is BattleLogic now && OnPlates(now);
        if (!_finger.Step(true, free, at.x * unit, at.y * unit, Time.unscaledTime) || !CanMark(out BattleLogic battle)) return;
        // It is being told what lies there. That opens a little earlier.
        if (PanelTip.Open) return;
        BattlePlayerData who = Under(battle, at, true);
        if (!Alive(who)) return;
        IMarkTarget target = who.CharacterInst?.characterAnimator;
        if (target == null) return;
        // Lifted again, the finger does not open the states of the monster as well.
        for (int i = 0; i < Input.touchCount; i++) Stage.inst.CancelClick(Input.GetTouch(i).fingerId);
        SimpleSingletonProvider<UIManager>.inst.expression.ShowPlayerMenu(target, who.player.Id);
    }

    // ── the wheel for a teammate ──

    // However it was opened. What the game has on its petals differs between its builds, but the middle is always free.
    private void Fill()
    {
        UIExpression_Com_ChatMenu menu = (SideColumn.Window()?.contentPane as UIExpressionWindow)?.com_ChatMenu;
        BattlePlayerData mate = _enabled && _focus && menu != null && menu.visible ? Teammate(menu.MarkTarget) : null;
        if (mate == null)
        {
            if (_middle != null && !_middle.isDisposed) _middle.visible = false;
            _mate = 0;
            return;
        }
        if (_middle == null || _middle.isDisposed || _middle.parent != menu)
        {
            if (_middle != null && !_middle.isDisposed) _middle.Dispose();
            _middle = Middle(menu);
        }
        _mate = mate.player.Id;
        _middle.visible = true;
    }

    private static BattlePlayerData Teammate(IMarkTarget target)
    {
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
        BattlePlayerData who = target is UIBattleInfo_Button_PlayerInfo row ? row.PlayerData : null;
        RoomPlayer player = who != null ? who.player : (target as CharacterAnimator)?.owner?.player;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        RoomInfo room = logic.room?.curRoomInfo;
        RoomPlayer self = logic.battle?.GetSelfPlayerData()?.player;
        if (player == null || self == null || room == null || !Together(logic, room) || player.TeamId != self.TeamId || player.Id == self.Id) return null;
        return who ?? logic.battle.GetPlayerDataById(player.Id);
    }

    // The sign of the game for it, in the circle in the middle of its wheel.
    private GComponent Middle(UIExpression_Com_ChatMenu menu)
    {
        var middle = new GComponent { opaque = true };
        middle.SetSize(MiddleSize, MiddleSize);
        middle.SetPivot(.5f, .5f, true);
        var disc = new GGraph { touchable = false };
        disc.SetSize(MiddleSize, MiddleSize);
        disc.DrawEllipse(MiddleSize, MiddleSize, Dark);
        var lit = new GGraph { touchable = false, visible = false };
        lit.SetSize(MiddleSize, MiddleSize);
        lit.DrawEllipse(MiddleSize, MiddleSize, Lit);
        var sign = new GImage { texture = menu.image_Attack.texture, touchable = false };
        sign.SetSize(SignSize, SignSize);
        sign.SetXY((MiddleSize - SignSize) * .5f, (MiddleSize - SignSize) * .5f);
        middle.AddChild(disc);
        middle.AddChild(lit);
        middle.AddChild(sign);
        middle.onRollOver.Add(() =>
        {
            lit.visible = true;
            menu.com_Preview.txt_Tip.text = BattlePlayerMarkMessage.GetMsg(QuickPhrasePolicy.Focus, _mate);
            menu.showTip.selectedIndex = 1;
        });
        middle.onRollOut.Add(() =>
        {
            lit.visible = false;
            menu.showTip.selectedIndex = 0;
        });
        middle.onRemovedFromStage.Add(() =>
        {
            if (!lit.isDisposed) lit.visible = false;
        });
        middle.onClick.Add(() =>
        {
            long mate = _mate;
            if (!lit.isDisposed) lit.visible = false;
            menu.visible = false;
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            BattleLogic battle = SimpleSingletonProvider<GameLogicManager>.inst.battle;
            BattlePlayerData who = battle?.GetPlayerDataById(mate);
            if (who != null) Say(battle, who);
        });
        GComponent wheel = menu.com_TabFour;
        middle.SetXY(wheel.x + wheel.width * .5f, wheel.y + wheel.height * .5f);
        menu.AddChild(middle);
        return middle;
    }

    // ── more sentences ──

    private void Extend()
    {
        if (!_enabled || !_more || Listed == null)
        {
            Leave();
            return;
        }
        ExpressionWindow window = SideColumn.Window();
        if (!(window?.contentPane is UIExpressionWindow content))
        {
            Leave();
            return;
        }
        bool phone = content.com_Interact_Mobile != null && content.com_Interact_Mobile.visible;
        GList list = phone ? content.com_Interact_Mobile.list_Chat : content.com_Interact_PC?.list_Chat;
        Controller style = phone ? content.com_Interact_Mobile.style : content.com_Interact_PC?.style;
        if (list == null || style == null || style.selectedIndex != Sentences)
        {
            Leave();
            return;
        }
        if (!(Listed.GetValue(window) is List<ChatInfoConfigure> listed) || listed.Count == 0) return;
        // The game makes its list anew each time that it is opened.
        if (!ReferenceEquals(listed, _ours) || _list != list)
        {
            Leave();
            Add(window, content, list, style, listed, phone);
        }
        else if (_moved && Input.GetMouseButtonDown(0) && !Within(GRoot.inst?.touchTarget, list)) style.selectedIndex = 0;
    }

    private void Add(ExpressionWindow window, UIExpressionWindow content, GList list, Controller style, List<ChatInfoConfigure> listed, bool phone)
    {
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        RoomInfo room = logic.room?.curRoomInfo;
        if (room == null || !Together(logic, room) || list.scrollPane == null || list.numItems != listed.Count) return;
        // A list of its own: the one after a match belongs to the game.
        var longer = new List<ChatInfoConfigure>(listed);
        AddOthers(longer, room);
        if (longer.Count == listed.Count) return;
        Listed.SetValue(window, longer);
        Lengthen(list, style, listed.Count, longer, phone, content.height);
    }

    // The same sentences for whoever else lists them, as long as the player wants to have them.
    internal static void AddMore(List<ChatInfoConfigure> listed)
    {
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        RoomInfo room = logic.room?.curRoomInfo;
        if (IsEnabled && AddsMore && LauncherModules.CanLoad(nameof(QuickPhraseRuntime)) && room != null && Together(logic, room)) AddOthers(listed, room);
    }

    private static void AddOthers(List<ChatInfoConfigure> longer, RoomInfo room)
    {
        var known = new List<ChatInfoConfigure>();
        var all = new List<QuickPhrase>();
        foreach (ChatInfoConfigure one in StaticConfigure.Chat.Infos)
        {
            known.Add(one);
            all.Add(Phrase(one, room.MapId));
        }
        var own = new List<QuickPhrase>();
        foreach (ChatInfoConfigure one in longer) own.Add(Phrase(one, room.MapId));
        foreach (int i in QuickPhrasePolicy.Missing(own, all)) longer.Add(known[i]);
    }

    // listed: how many of them the game shows.
    private void Lengthen(GList list, Controller style, int listed, List<ChatInfoConfigure> longer, bool phone, float contentHeight)
    {
        list.numItems = longer.Count;
        list.EnsureBoundsCorrect();
        GObject row = list.GetChildAt(0);
        float unit = list.LocalToGlobal(Vector2.up).y - list.LocalToGlobal(Vector2.zero).y;
        float down = Screen.height - QuickPhrasePolicy.Below / PlayerPanelRows.Pixel - list.LocalToGlobal(Vector2.zero).y;
        float room = unit > 0f ? down / unit : float.MaxValue;
        // Mobile's native chat list caps at 60% of the window height so it never covers controls below.
        if (phone && contentHeight > 0f) room = Mathf.Min(room, contentHeight * 0.6f);
        list.viewHeight = QuickPhrasePolicy.Height(listed, longer.Count, row.height, list.lineGap, room);
        list.scrollPane.touchEffect = true;
        list.scrollPane.mouseWheelEnabled = true;
        list.scrollPane.SetPercY(0f, false);
        _ours = longer;
        _list = list;
        _style = style;
        _moved = false;
        list.scrollPane.onScroll.Add(Moved);
        list.onTouchBegin.Add(Touched);
        // Desktop closes the list when the pointer leaves it; mobile native code attaches no onRollOut.
        if (!phone)
        {
            list.onRollOut.Set((EventCallback0)Left);
            _rollOutHooked = true;
        }
    }

    private static QuickPhrase Phrase(ChatInfoConfigure one, int map) =>
        new QuickPhrase(one.ChatID, one.ChatInfo, one.MapLimit.Count > 0 && !one.MapLimit.Contains(map));

    private void Moved() => _moved = true;

    // One that stops a list on the run has moved it, too.
    private void Touched() => _moved = _list?.scrollPane?.isDragged == true;

    private void Left()
    {
        if (_style == null || _style.selectedIndex != Sentences || _moved && Stage.touchScreen) return;
        _style.selectedIndex = 0;
    }

    private void Leave()
    {
        if (_list != null && !_list.isDisposed)
        {
            _list.scrollPane?.onScroll.Remove(Moved);
            _list.onTouchBegin.Remove(Touched);
            if (_rollOutHooked) _list.onRollOut.Remove((EventCallback0)Left);
        }
        _list = null;
        _style = null;
        _ours = null;
        _moved = false;
        _rollOutHooked = false;
    }

    private static bool Within(GObject part, GObject whole)
    {
        for (; part != null; part = part.parent)
            if (part == whole) return true;
        return false;
    }
}
