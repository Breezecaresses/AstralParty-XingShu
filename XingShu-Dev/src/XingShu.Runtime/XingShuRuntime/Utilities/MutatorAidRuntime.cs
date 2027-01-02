using System;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Google.Protobuf.Collections;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Says what the mutators of this match do to what the player is about to choose, at the place where they choose it. In full it is a slip
/// with a sentence beside that place, in brief a small one with a number on it.
/// </summary>
[DefaultExecutionOrder(122)] // After everything on the board that it makes room for; the last of those are the prices of the chips (121).
internal sealed class MutatorAidRuntime : MonoBehaviour
{
    private const string BadgeId = "xingshu:fold:1:mutator-aid";
    private const float LookAgain = .25f, BetweenLooks = .1f, RollStays = 3.5f, Margin = 6f;
    // How much larger it is on a phone.
    private const float Phone = 1.3f;
    private const int NoCards = int.MaxValue;

    // A tile where the player may stop, with what is said about it.
    private sealed class Stop
    {
        internal UnitLand Land;
        internal readonly List<MutatorSaying> Sayings = new List<MutatorSaying>(2);
        internal readonly MutatorSlips Slips = new MutatorSlips();
        internal int Place;
    }

    // Slips that belong to one place of the screen, and make room for whatever else comes up there.
    private sealed class Spot
    {
        internal readonly List<MutatorSaying> Sayings = new List<MutatorSaying>(2);
        internal readonly MutatorSlips Slips = new MutatorSlips();
        internal readonly StepAside Aside = new StepAside();
        internal double Next;

        internal void Hide()
        {
            Slips.Hide();
            Aside.Leave();
        }

        internal void Drop()
        {
            Sayings.Clear();
            Slips.Drop();
            Aside.Leave();
        }
    }

    // A card in the hand, with what is on its corner.
    private sealed class Corner
    {
        internal UIHandCard_Button_Card Card;
        internal readonly List<MutatorSlipView> Slips = new List<MutatorSlipView>(2);
        internal bool Kept;

        internal void Drop()
        {
            foreach (MutatorSlipView slip in Slips) slip.Drop();
            Slips.Clear();
        }
    }

    private static readonly FieldInfo Ways = typeof(RoadLineManager).GetField("_SearchPossiblePaths", BindingFlags.Instance | BindingFlags.NonPublic);

    private static MutatorAidRuntime _instance;

    private readonly PanelGuard _guard = new PanelGuard("mutator aid"), _boardGuard = new PanelGuard("mutator aid board");
    private readonly bool[] _shows = new bool[MutatorAidPolicy.Count], _on = new bool[MutatorAidPolicy.Count];
    private readonly RepeatedField<int>[] _terms = new RepeatedField<int>[MutatorAidPolicy.Count];
    private readonly string[] _icons = new string[MutatorAidPolicy.Count];
    private readonly List<PanelBox> _taken = new List<PanelBox>(), _around = new List<PanelBox>();
    // In the window of a shop, beside the button that matters there.
    private readonly Spot _till = new Spot();
    // Those on the board, in this order: a later one makes room for those before it.
    private readonly Spot _hand = new Spot(), _roll = new Spot(), _vote = new Spot();
    private readonly Spot[] _spots;
    private readonly List<Stop> _stops = new List<Stop>();
    private readonly List<Corner> _corners = new List<Corner>();
    private readonly CopyRound _copy = new CopyRound();
    private readonly TurnedCards _turned = new TurnedCards();
    private readonly List<BattlePlayerData> _order = new List<BattlePlayerData>(4);
    private readonly MonsterHeadBadgeProvider _badge;

    private static readonly double _clockOrigin = ThinkingClock.RealSeconds();
    private bool _enabled, _brief, _active, _voteLeft;
    private float _scale;
    private double _again, _rollUntil;
    private static float RealFloat(double now) => (float)Math.Max(0d, now - _clockOrigin);
    // _forEffects: how many of the sayings about the hand are about every effect card. After them comes the one about single cards.
    private int _stopCount, _points, _offered, _forEffects;
    private long _room, _started, _self;
    private BattleLogic _battle;
    private RoomInfo _info;
    private Signal<long, int, int, bool> _throw;
    // _placed: the one for which the slips have made room.
    private Window _shop, _placed;
    private GObject _button;
    // In full and in brief: with the skill ready, and one round before.
    private readonly string[] _bossTexts = new string[4];
    // By its health, doubled, and one more in brief.
    private readonly Dictionary<int, string> _barrelTexts = new Dictionary<int, string>();

    public MutatorAidRuntime()
    {
        _badge = Badge;
        _spots = new[] { _hand, _roll, _vote };
    }

    // ── the settings ──

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.MutatorAidEnabled, XingShuConfigKeys.MutatorAidEnabledDefault);

    // 0: slips with a sentence. 1: numbers on what the game shows.
    internal static int Style => _instance != null ? _instance._brief ? 1 : 0 : ReadStyle();

    internal static float Scale => _instance != null ? _instance._scale : ReadScale();

    internal static bool Shows(MutatorAid aid) => _instance != null ? _instance._shows[(int)aid] : ReadShows((int)aid);

    // Whether the button that puts the hints of the board away has something to do here, put away or not.
    internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled && _instance._active && _instance._stopCount > 0;

    public static void Install(GameObject host)
    {
        if (!LauncherModules.CanLoad(nameof(MutatorAidRuntime))) return;
        if (host != null && host.GetComponent<MutatorAidRuntime>() == null) host.AddComponent<MutatorAidRuntime>();
    }

    internal static void SetEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MutatorAidEnabled, value);
        XingShuConfigService.Save();
        if (_instance == null) return;
        _instance._enabled = value;
        _instance._again = 0f;
    }

    internal static void SetStyle(int value)
    {
        value = value == 1 ? 1 : 0;
        XingShuConfigService.SetInt(XingShuConfigKeys.MutatorAidStyle, value);
        XingShuConfigService.Save();
        if (_instance == null) return;
        _instance._brief = value == 1;
        _instance._again = 0f;
    }

    internal static void SetScale(float value)
    {
        value = Mathf.Clamp(value, XingShuConfigKeys.MutatorAidScaleMin, XingShuConfigKeys.MutatorAidScaleMax);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MutatorAidScale, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._scale = value;
    }

    internal static void SetShows(MutatorAid aid, bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MutatorAidShow[(int)aid], value);
        XingShuConfigService.Save();
        if (_instance == null) return;
        _instance._shows[(int)aid] = value;
        _instance._again = 0f;
    }

    private static int ReadStyle() =>
        XingShuConfigService.GetInt(XingShuConfigKeys.MutatorAidStyle, XingShuConfigKeys.MutatorAidStyleDefault) == 1 ? 1 : 0;

    private static bool ReadShows(int aid) => XingShuConfigService.GetBool(XingShuConfigKeys.MutatorAidShow[aid], XingShuConfigKeys.MutatorAidShowDefault);

    private static float ReadScale() => Mathf.Clamp(
        XingShuConfigService.GetFloat(XingShuConfigKeys.MutatorAidScale, XingShuConfigKeys.MutatorAidScaleDefault),
        XingShuConfigKeys.MutatorAidScaleMin, XingShuConfigKeys.MutatorAidScaleMax);

    // ── what the server says ──

    // MonsterCooldownRuntime passes these two on.
    internal static void ObserveUse(UseEffectCardS2C model)
    {
        MutatorAidRuntime self = _instance;
        if (self == null || model == null || model.UseSkill || model.CardId == 0) return;
        if (self._self == 0L)
        {
            // Not in the match yet, or put away: it may have been ours.
            self._copy.Forget();
            return;
        }
        if (model.PlayerId != self._self) return;
        try
        {
            if (!IsEffect(model.CardId)) return;
            self._copy.Play(self._offered, Number(self._terms[(int)MutatorAid.Copy], 1, 4), Number(self._terms[(int)MutatorAid.Copy], 4, 5));
            self._again = 0f;
        }
        catch (Exception ex) { self._guard.Report(ex); }
    }

    internal static void ObserveRound(RoundStartS2C model)
    {
        MutatorAidRuntime self = _instance;
        if (self == null || model == null) return;
        if (self._enabled) self._copy.Begin();
        else self._copy.Forget();
        self._again = 0f;
    }

    private void OnThrow(long player, int dice, int points, bool controlled)
    {
        if (player == 0L || player != _self) return;
        _points = points;
        _rollUntil = ThinkingClock.RealSeconds() + RollStays;
        _again = 0d;
    }

    private void Hear(Signal<long, int, int, bool> signal)
    {
        if (ReferenceEquals(_throw, signal)) return;
        _throw?.RemoveListener(OnThrow);
        _throw = signal;
        _throw?.AddListener(OnThrow);
    }

    // ── the frame ──

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        // It knows what else is on the board, and may not be there without a monster module.
        MonsterHeadBadgeHost.Install(gameObject);
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.MutatorAidEnabled, XingShuConfigKeys.MutatorAidEnabledDefault);
        _brief = ReadStyle() == 1;
        _scale = ReadScale();
        for (int i = 0; i < _shows.Length; i++) _shows[i] = ReadShows(i);
    }

    private void OnEnable()
    {
        if (_instance == this) MonsterHeadBadgeHost.RegisterProvider(BadgeId, 5, _badge);
    }

    private void OnDisable()
    {
        MonsterHeadBadgeHost.UnregisterProviderIfMatch(BadgeId, _badge);
        Leave();
    }

    private void OnDestroy()
    {
        Leave();
        if (_instance == this) _instance = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            double now = ThinkingClock.RealSeconds();
            if (now >= _again)
            {
                _again = now + LookAgain;
                Look();
            }
            if (!_active || GRoot.inst == null || GRoot.inst.isDisposed) return;
            float scale = _scale * (XingShuMobileUIHelper.IsMobile ? Phone : 1f);
            PresentTill(scale);
            bool covered = MonsterHeadBadgeHost.BadgesCovered() || Fighting();
            PresentHand(scale, covered);
            PresentVote(scale, covered);
            PresentRoll(scale, covered);
            PresentStops(scale, covered || MonsterHeadBadgeHost.HintsCollapsed);
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    // What there is to say, a few times in a second.
    private void Look()
    {
        GameLogicManager logic = _enabled && SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
        SceneManager scene = SimpleSingletonProvider<SceneManager>.hasInstance ? SimpleSingletonProvider<SceneManager>.inst : null;
        RoomInfo info = logic?.room?.curRoomInfo;
        if (logic?.battle == null || info == null || scene?.currentType == null || scene.currentType.Value != SceneType.Battle ||
            logic.room.roomController?.roomStateType != RoomStateType.RUNNING || logic.replay?.Session?.IsReplay == true ||
            logic.watch?.PlayerIsWatcher() == true || XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession())
        {
            Leave();
            return;
        }
        BattlePlayerData self = logic.battle.GetSelfPlayerData();
        if (self?.player == null || self.Property?.gold == null)
        {
            Leave();
            return;
        }
        if (_room != info.Id || _started != info.StartTime || _self != self.player.Id)
        {
            Leave();
            _room = info.Id;
            _started = info.StartTime;
            _self = self.player.Id;
        }
        _battle = logic.battle;
        _info = info;
        if (!ReadTerms(info))
        {
            Drop();
            return;
        }
        _active = true;
        Hear(logic.battle.signal?.ThrowDice);
        LookTill(self);
        LookHand(logic, self);
        LookRoll(logic, self);
        LookVote();
        LookStops(logic, self);
    }

    // The mutators can still be added during a match.
    private bool ReadTerms(RoomInfo info)
    {
        bool any = false;
        for (int i = 0; i < _on.Length; i++)
        {
            int id = MutatorAidPolicy.Term((MutatorAid)i);
            _on[i] = _shows[i] && info.RoomTerms != null && info.RoomTerms.Contains(id);
            if (!_on[i]) continue;
            any = true;
            if (_terms[i] != null) continue;
            if (StaticConfigure.Mutator?.InfoDict == null || !StaticConfigure.Mutator.InfoDict.TryGetValue(id, out var term) || term == null)
            {
                _on[i] = false;
                continue;
            }
            _terms[i] = term.Params;
            _icons[i] = term.Icon;
        }
        // Nobody follows the hand meanwhile.
        if (!_on[(int)MutatorAid.Copy]) _copy.Forget();
        if (!_on[(int)MutatorAid.Homework]) _turned.Forget();
        return any;
    }

    internal static string Icon(MutatorAid aid) => _instance?._icons[(int)aid];

    private bool On(MutatorAid aid) => _on[(int)aid];

    private static int Number(RepeatedField<int> numbers, int at, int otherwise) => numbers != null && at < numbers.Count ? numbers[at] : otherwise;

    private int Param(MutatorAid aid, int at, int otherwise) => Number(_terms[(int)aid], at, otherwise);

    private static bool Fighting()
    {
        var fight = SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData;
        return fight != null && !fight.isEnd || ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst) != null;
    }

    // ── what a shop costs, and what is left ──

    private void LookTill(BattlePlayerData self)
    {
        _till.Sayings.Clear();
        _shop = null;
        _button = null;
        bool fee = On(MutatorAid.Fee), gift = On(MutatorAid.Gift), interest = On(MutatorAid.Interest);
        if (!fee && !gift && !interest || _battle.curPlayerId != _self) return;
        UIManager ui = SimpleSingletonProvider<UIManager>.inst;
        int gold = self.Property.gold.Value;
        // The bank is opened from the card shop, which goes on behind it.
        ShopOffer offer = OwnShops.Get(ShopKind.Cards);
        if (ShownNativeWindows.Find<ATMWindow>(ui) is ATMWindow bank)
        {
            if (!gift || !Open(offer) || offer.GiftFrom < 0) return;
            if (MutatorAidPolicy.Gift(Param(MutatorAid.Gift, 0, 300), Param(MutatorAid.Gift, 1, 8), out MutatorSaying more)) _till.Sayings.Add(more);
            At(bank, (bank.contentPane as UIATMWindow)?.btn_ATM);
            return;
        }
        int owed = 0;
        if (ShownNativeWindows.Find<LandShopWindow>(ui) is LandShopWindow cards)
        {
            // The window of somebody else's shop is the same one. Then there is no offer for us.
            if (!Open(offer)) return;
            At(cards, (cards.contentPane as UILandShopWindow)?.btn_Leave);
            int cheapest = offer.Prices.Count == 0 ? NoCards : offer.Cheapest;
            // When the auto-skip question is already standing beside the leave button with the fee, do not repeat it on top of it.
            bool askShown = GRoot.inst?.GetChild("XINGSHU_SkipAsk") is GComponent ask && PanelParts.OnScreen(ask);
            if (fee && !offer.Remote && !askShown && MutatorAidPolicy.Fee(Param(MutatorAid.Fee, 0, -2), gold, cheapest, offer.Bought, out MutatorSaying lost)) _till.Sayings.Add(lost);
            // Whether or not that is said, it is taken before the end of the turn.
            if (!offer.Remote && !offer.Bought && _info.RoomTerms.Contains(MutatorAidPolicy.Term(MutatorAid.Fee))) owed = Param(MutatorAid.Fee, 0, -2);
        }
        else if (ShownNativeWindows.Find<LandRelicWindow>(ui) is LandRelicWindow chips)
        {
            if (!Open(OwnShops.Get(ShopKind.Chips))) return;
            At(chips, (chips.contentPane as UILandRelicWindow)?.btn_Cancel);
        }
        else return;
        if (interest && MutatorAidPolicy.Interest(gold, Param(MutatorAid.Interest, 0, 100), owed, out MutatorSaying rest)) _till.Sayings.Add(rest);
    }

    private static bool Open(ShopOffer offer) => offer != null && !OwnShops.Answered(offer.Sn);

    private void At(Window shop, GObject button)
    {
        _shop = shop;
        _button = button;
    }

    private void PresentTill(float scale)
    {
        if (_till.Sayings.Count == 0 || _shop == null || _shop.isDisposed || !_shop.isShowing || _button == null || !_button.touchable ||
            !PanelParts.OnScreen(_button) || NativeHideUiHelper.IsWindowInHideUi(_shop))
        {
            _till.Hide();
            return;
        }
        if (!ReferenceEquals(_shop, _placed)) _till.Aside.Leave();
        _placed = _shop;
        PanelBox button = Box(_button);
        _till.Slips.Write(_till.Sayings, _shop.sortingOrder + 1, _brief, scale);
        float width = _till.Slips.Width, height = _till.Slips.Height;
        // In the bank and in the chip shop two round buttons stand side by side. There is room to the right of both, and above them.
        if (_shop is ATMWindow) Settle(_till, button.Right + 20f * scale, button.MiddleY - height * .5f, 0f, scale);
        else if (_shop is LandRelicWindow) Settle(_till, Mathf.Max(Margin * 2f, button.MiddleX - width * .5f), button.Y - 16f * scale - height, .5f, scale);
        // In full beside the button. In brief on its left end, where it covers neither a letter of it nor the cards above.
        // Two of them, large as they are on a phone, would reach the cards.
        else Settle(_till, Mathf.Max(Margin * 2f, (_brief ? button.X + 18f : button.X - 12f) - width),
            Mathf.Max(button.Y + 7f * scale, button.MiddleY - height * .5f), 1f, scale);
    }

    // ── playing an effect card ──

    private static bool IsEffect(int card) =>
        StaticConfigure.Card?.InfoDict != null && StaticConfigure.Card.InfoDict.TryGetValue(card, out var config) && config != null && config.CardType == CardType.Effect;

    private void LookHand(GameLogicManager logic, BattlePlayerData self)
    {
        _hand.Sayings.Clear();
        _forEffects = 0;
        List<HandCardData> cards = self.cardContainer?._HandCards;
        bool homework = On(MutatorAid.Homework);
        for (int i = 0; homework && cards != null && i < cards.Count; i++) if (cards[i] != null) _turned.See(cards[i].Guid, cards[i].IsTemp);
        if (cards == null || !Choosing(logic) || logic.action.UsableCards == null) return;
        _offered = cards.Count;
        // A window for a card, like the one that asks for a target, belongs to a card that has been chosen already.
        if (ShownNativeWindows.Find<CardWindow>(SimpleSingletonProvider<UIManager>.inst) != null) return;
        bool playable = false;
        foreach (HandCardData card in cards)
            if (card != null && logic.action.UsableCards.Contains(card.CardId) && IsEffect(card.CardId)) playable = true;
        if (playable && On(MutatorAid.Rain) && MutatorAidPolicy.Rain(Param(MutatorAid.Rain, 0, 1), Param(MutatorAid.Rain, 1, 1), Body(self), out MutatorSaying rain))
            _hand.Sayings.Add(rain);
        if (playable && On(MutatorAid.Copy) && _copy.Say(cards.Count, Param(MutatorAid.Copy, 1, 4), Param(MutatorAid.Copy, 4, 5), out MutatorSaying copy))
            _hand.Sayings.Add(copy);
        _forEffects = _hand.Sayings.Count;
        if (!homework) return;
        int turned = 0;
        HandCardData last = null;
        foreach (HandCardData card in cards)
        {
            if (card == null || !_turned.Has(card.Guid)) continue;
            turned++;
            last = card;
        }
        // In brief it is written on each of them.
        if (turned > 0) _hand.Sayings.Add(MutatorAidPolicy.Homework(_brief ? 1 : turned, _brief ? null : last.Config?.NameID.GetLocal(UIStringType.Card)));
    }

    // It is our turn, and we may play a card or throw the die.
    private bool Choosing(GameLogicManager logic) => logic.action != null && logic.action.CardSN != 0L && _battle.curPlayerId == _self;

    private void PresentHand(float scale, bool covered)
    {
        UIHandCardPanel panel = _battle.handCard?.UIObject;
        bool shown = _hand.Sayings.Count > 0 && !covered && PanelReady(panel) && PanelParts.OnScreen(panel.container_Card);
        if (!shown || !_brief) DropCorners();
        if (!shown || _brief) _hand.Hide();
        if (!shown) return;
        if (_brief)
        {
            Corners(panel.container_Card, scale);
            return;
        }
        _hand.Slips.Write(_hand.Sayings, 0, false, scale);
        // Above the cards, and above the bookmarks that our own panel puts over them.
        float top = GRoot.inst.height;
        for (int i = 0; i < panel.container_Card.numChildren; i++)
            if (panel.container_Card.GetChildAt(i) is UIHandCard_Button_Card card && card.visible && !card.selected) top = Mathf.Min(top, Box(card).Y);
        GObject marks = panel.GetChild("XINGSHU_HandPanelTouch");
        if (marks != null && MonsterHeadBadgeHost.OnScreen(marks)) top = Mathf.Min(top, Box(marks).Y);
        top = Mathf.Max(top, GRoot.inst.height * .55f);
        Settle(_hand, (GRoot.inst.width - _hand.Slips.Width) * .5f, top - _hand.Slips.Height - 14f, .5f, scale);
    }

    // At the top of every effect card that can be played and of every card that has become temporary, inside its frame: the glow of the card
    // and the bookmarks of our own panel are on the edge. The corner on the left has the kind of the card and how many there are.
    private void Corners(GComponent hand, float scale)
    {
        foreach (Corner corner in _corners) corner.Kept = false;
        for (int i = 0; i < hand.numChildren; i++)
        {
            if (!(hand.GetChildAt(i) is UIHandCard_Button_Card card) || !card.visible || card.CardData?.Config == null || card.com_Card == null ||
                card.com_Card.isDisposed) continue;
            int from = card.draggable && card.CardData.Config.CardType == CardType.Effect ? 0 : _forEffects;
            int to = _turned.Has(card.CardData.Guid) ? _hand.Sayings.Count : _forEffects;
            if (from >= to) continue;
            Corner corner = null;
            foreach (Corner other in _corners) if (ReferenceEquals(other.Card, card)) corner = other;
            if (corner == null) _corners.Add(corner = new Corner { Card = card });
            corner.Kept = true;
            // The face is larger than what is seen of it, and a raised card is larger again.
            const float seen = .5f;
            float size = scale / seen;
            float y = 24f;
            for (int k = from; k < to; k++)
            {
                if (corner.Slips.Count == k - from) corner.Slips.Add(new MutatorSlipView());
                MutatorSlipView slip = corner.Slips[k - from];
                slip.Write(card.com_Card, 40, _hand.Sayings[k], Icon(_hand.Sayings[k].Aid), true, size, PlayerPanelRows.Pixel / seen);
                slip.Put(card.com_Card.width * .58f - slip.Width * .5f, y);
                y += slip.Tall + 9f * size;
            }
            for (int k = to - from; k < corner.Slips.Count; k++) corner.Slips[k].Hide();
        }
        for (int i = _corners.Count - 1; i >= 0; i--)
        {
            if (_corners[i].Kept) continue;
            _corners[i].Drop();
            _corners.RemoveAt(i);
        }
    }

    private void DropCorners()
    {
        foreach (Corner corner in _corners) corner.Drop();
        _corners.Clear();
    }

    // For a fight the game folds the panel away by its scale.
    private static bool PanelReady(UIHandCardPanel panel) =>
        panel != null && !panel.isDisposed && panel.visible && panel.scaleX > .01f && panel.container_Card != null && !panel.container_Card.isDisposed;

    // ── before and after the die ──

    private void LookRoll(GameLogicManager logic, BattlePlayerData self)
    {
        _roll.Sayings.Clear();
        if (_points <= 0)
        {
            if (On(MutatorAid.Baton) && Choosing(logic)) LookBaton(self);
            return;
        }
        bool walks = self.CharacterInst != null && self.CharacterInst.canStep > 0;
        if (_battle.curPlayerId != _self || !walks && ThinkingClock.RealSeconds() > _rollUntil)
        {
            _points = 0;
            return;
        }
        if (On(MutatorAid.Wind) && MutatorAidPolicy.Wind(_points, Param(MutatorAid.Wind, 1, 10), Param(MutatorAid.Wind, 2, -1),
            self.player.GetBattleActiveSkillId() > 0, out MutatorSaying wind)) _roll.Sayings.Add(wind);
        if (On(MutatorAid.Seasick) && MutatorAidPolicy.Seasick(_points, Param(MutatorAid.Seasick, 0, 8), out MutatorSaying sick)) _roll.Sayings.Add(sick);
    }

    // The players move in the order of their ChangeSlot, which can change during a match.
    private void LookBaton(BattlePlayerData self)
    {
        _order.Clear();
        foreach (BattlePlayerData player in _battle.PlayerDatas)
            if (player?.player != null && player.characterType == CharacterType.Hero) _order.Add(player);
        _order.Sort((a, b) => a.player.ChangeSlot.CompareTo(b.player.ChangeSlot));
        for (int i = 0; i < _order.Count && _order.Count > 1; i++)
        {
            BattlePlayerData holder = _order[i], next = _order[(i + 1) % _order.Count];
            if (holder.buffContainer?.Contain(MutatorAidPolicy.BatonState) != true) continue;
            bool mine = holder.player.Id == _self, toMe = next.player.Id == _self;
            if (mine || toMe)
                _roll.Sayings.Add(MutatorAidPolicy.Baton(toMe ? null : MatchPort.GameTextResolver.GetHeroName(next.player.characterConfig?.Id ?? 0),
                    next.Property?.HP != null && next.Property.HP.Value > 0, Param(MutatorAid.Baton, 0, 2)));
            break;
        }
        _order.Clear();
    }

    // Where the button for the die is, at the right: that is where the player has just pressed.
    private void PresentRoll(float scale, bool covered)
    {
        if (_roll.Sayings.Count == 0 || covered)
        {
            _roll.Hide();
            return;
        }
        _roll.Slips.Write(_roll.Sayings, 0, _brief, scale);
        Settle(_roll, GRoot.inst.width - 90f - _roll.Slips.Width, GRoot.inst.height - 330f - _roll.Slips.Height, 1f, scale);
    }

    // ── the election ──

    private void LookVote()
    {
        _vote.Sayings.Clear();
        if (!On(MutatorAid.Vote) || !UIBattle_Btn_Election.ShouldShowEntry(_info)) return;
        int shield = 0, sweet = 0;
        foreach (RoomPlayer monster in _info.Monsters)
        {
            if (monster?.Property?.HP == null || monster.Property.HP.Value <= 0 || monster.characterConfig == null) continue;
            if (monster.characterConfig.Id == MutatorAidPolicy.ShieldParty) shield++;
            else if (monster.characterConfig.Id == MutatorAidPolicy.SweetParty) sweet++;
        }
        if (!MutatorAidPolicy.Vote(shield, sweet, Param(MutatorAid.Vote, 1, 5), out _voteLeft, out MutatorSaying say, out MutatorSaying boss)) return;
        _vote.Sayings.Add(say);
        if (!_brief) _vote.Sayings.Add(boss);
    }

    private void PresentVote(float scale, bool covered)
    {
        UIBattle_Btn_Election button = _vote.Sayings.Count > 0 && !covered ? Election() : null;
        if (button == null || !MonsterHeadBadgeHost.OnScreen(button))
        {
            _vote.Hide();
            return;
        }
        PanelBox box = Box(button);
        _vote.Slips.Write(_vote.Sayings, 0, _brief, scale);
        float x = box.MiddleX;
        if (_brief)
        {
            // Below the number of the side that is ahead.
            GTextField votes = _voteLeft ? button.txt_leftCount : button.txt_rightCount;
            if (votes != null && !votes.isDisposed) x = Box(votes).MiddleX;
        }
        x = PanelGrid.Clamp(x - _vote.Slips.Width * .5f, Margin * 2f, GRoot.inst.width - _vote.Slips.Width - Margin * 2f);
        Settle(_vote, x, box.Bottom + 10f, .5f, scale);
    }

    private UIBattle_Btn_Election Election()
    {
        UIBattleInfoPanel panel = _battle.battleInfo?.UIObject;
        if (panel == null || panel.isDisposed || !(panel.GetChild("com_btns") is GComponent buttons) || !(buttons.GetChild("list_btns") is GComponent list)) return null;
        for (int i = 0; i < list.numChildren; i++) if (list.GetChildAt(i) is UIBattle_Btn_Election button && button.visible) return button;
        return null;
    }

    // ── making room ──

    // x, y: where they are as long as nothing else is there.
    private void Settle(Spot spot, float x, float y, float lean, float scale)
    {
        double now = ThinkingClock.RealSeconds();
        if (!spot.Aside.There || now >= spot.Next)
        {
            spot.Next = now + BetweenLooks;
            LookAround(spot);
            float rim = 7f * scale;
            // In a shop the players on the left are hidden. In that for cards, they are higher up.
            bool shop = ReferenceEquals(spot, _till);
            spot.Aside.Choose(new PanelBox(x - rim, y - rim, spot.Slips.Width + 2f * rim, spot.Slips.Height + 2f * rim), _around,
                shop ? Margin * 2f : TeamPickLook.RowsRight + TeamPickLook.FromHand, GRoot.inst.width, shop && _shop is LandShopWindow, RealFloat(now));
        }
        spot.Aside.Move(Time.unscaledDeltaTime);
        spot.Slips.Put(x + spot.Aside.X, y + spot.Aside.Y, lean, scale);
    }

    // Everything that stands still on the screen or comes up on it for a while. What moves along with the board makes room for the slips.
    private void LookAround(Spot spot)
    {
        _around.Clear();
        RightEdge.Messages(_around);
        RightEdge.Lists(_around);
        VoiceSubtitle.VoiceSubtitleRuntime.Occupied(_around);
        // The window of the shop hides the rest.
        if (ReferenceEquals(spot, _till))
        {
            // The buttons beside which it is. In the shop for cards it may lie on the end of one.
            if (_shop is ATMWindow bank && bank.contentPane is UIATMWindow account)
            {
                Block(account.btn_ATM, _around);
                Block(account.btn_Leave, _around);
                Block(account.txt_Token, _around);
            }
            else if (_shop is LandRelicWindow relics && relics.contentPane is UILandRelicWindow chips)
            {
                Block(chips.btn_Cancel, _around);
                Block(chips.btn_Sure, _around);
            }
            else if (_shop is LandShopWindow && GRoot.inst.GetChild("XINGSHU_SkipAsk") is GComponent ask && PanelParts.OnScreen(ask) && ask.numChildren > 0)
            {
                Block(ask.GetChildAt(0), _around);
            }
            return;
        }
        RightEdge.Statistics(_around);
        RightEdge.Table(_around);
        RightEdge.Clues(_around);
        RightEdge.Chips(_around);
        RightEdge.Tiles(_around);
        // The game has up to four buttons there, and ours go on below them.
        if (SideColumn.TryPlace(0, out PanelBox column))
            _around.Add(new PanelBox(column.X, column.Y - 4f * column.H, column.W, (4f + SideColumn.End) * column.H));
        GComponent choices = TeamPickView.Cover;
        for (int i = 0; choices != null && i < choices.numChildren; i++) Block(choices.GetChildAt(i), _around);
        Block(GRoot.inst.GetChild("__xs_action_nav_bar__"), _around);
        Block(GRoot.inst.GetChild("XINGSHU_EventSpawnBannerRoot"), _around);
        Block(PlayerPanelRows.OpenTasks, _around);
        UIHandCardPanel hand = _battle.handCard?.UIObject;
        if (PanelReady(hand))
        {
            Block(hand.btn_Move, _around);
            Block(hand.com_Skill, _around);
        }
        foreach (Spot other in _spots)
        {
            if (ReferenceEquals(other, spot)) break;
            other.Slips.Occupied(_around);
        }
    }

    // For the plates on the board: where the slips lie that do not belong to a tile.
    internal static void Occupied(List<PanelBox> boxes)
    {
        if (_instance == null || !_instance._active) return;
        foreach (Spot spot in _instance._spots) spot.Slips.Occupied(boxes);
    }

    // ── the tiles at a fork ──

    private void LookStops(GameLogicManager logic, BattlePlayerData self)
    {
        _stopCount = 0;
        bool steal = On(MutatorAid.Steal), sick = On(MutatorAid.Seasick);
        if ((!steal && !sick) || _battle.curPlayerId != _self || !ActionAssistRouteBridge.IsForkSelecting() ||
            !SimpleSingletonProvider<LandManager>.hasInstance || !SimpleSingletonProvider<RoadLineManager>.hasInstance || self.CharacterInst?.standLand == null)
        {
            HideStops(0);
            return;
        }
        List<LandBuffData> oddities = sick ? _battle.summon?.GetSummonById(MutatorAidPolicy.Oddity) : null;
        int hurt = 3;
        if (sick && StaticConfigure.Summon?.InfoDict != null && StaticConfigure.Summon.InfoDict.TryGetValue(MutatorAidPolicy.Oddity, out var trap) &&
            trap?.Params != null && trap.Params.Count > 0) hurt = Mathf.Abs(trap.Params[0]);
        MutatorHurt body = Body(self);
        int stolen = Param(MutatorAid.Steal, 0, 1);
        // Without that mutator, nobody on the way does anything.
        bool thieves = _info.RoomTerms?.Contains(MutatorAidPolicy.Term(MutatorAid.Steal)) == true;
        var ways = Ways?.GetValue(SimpleSingletonProvider<RoadLineManager>.inst) as List<RoadLineData>;
        int from = self.CharacterInst.standLand.Id;
        foreach (int node in ActionAssistRouteBridge.ReadNativeStopTerminals())
        {
            if (!Passed(ways, node, from, self, out int fewest, out int most)) continue;
            if (!SimpleSingletonProvider<LandManager>.inst.NodeDict.TryGetValue(node, out UnitLand land) || land == null) continue;
            if (_stopCount == _stops.Count) _stops.Add(new Stop());
            Stop stop = _stops[_stopCount];
            stop.Sayings.Clear();
            if (steal && MutatorAidPolicy.Steal(fewest, most, stolen, body, out MutatorSaying say)) stop.Sayings.Add(say);
            if (oddities != null && Lies(oddities, node) && MutatorAidPolicy.OddityAt(hurt, thieves ? most : 0, stolen, body, out MutatorSaying odd)) stop.Sayings.Add(odd);
            if (stop.Sayings.Count == 0) continue;
            if (!ReferenceEquals(stop.Land, land)) stop.Place = 0;
            stop.Land = land;
            _stopCount++;
        }
        HideStops(_stopCount);
    }

    private static MutatorHurt Body(BattlePlayerData self)
    {
        MonsterHitRules rules = MonsterKillProbability.ReadMonsterRules(null, self, true);
        var body = new MutatorHurt { Health = self.Property?.HP?.Value ?? 0, Less = rules.Less, More = rules.More, Immune = rules.Immune, CapOne = rules.CapOne };
        if (self.buffContainer?._buffDict != null)
            foreach (var pair in self.buffContainer._buffDict) if (pair.Value != null) body.Observe(pair.Value.BuffId);
        return body;
    }

    private static bool Lies(List<LandBuffData> summons, int node)
    {
        foreach (LandBuffData summon in summons) if (summon != null && summon.LandId == node) return true;
        return false;
    }

    // How many teammates stand on the way to a tile, without its two ends: the fewest and the most of all ways there. The game can list
    // these ways too, but it takes two for one when only their beginnings differ. False when no way leads there from where the player is:
    // for a moment after a fork, the ways are still those of the one before.
    private bool Passed(List<RoadLineData> lines, int node, int from, BattlePlayerData self, out int fewest, out int most)
    {
        fewest = int.MaxValue;
        most = 0;
        for (int i = 0; lines != null && i < lines.Count; i++)
        {
            RoadLineData last = lines[i];
            if (last?.Path == null || last.Step != 0 || last.Tail != node) continue;
            RoadLineData first = last;
            while (first.PreLines != null) first = first.PreLines;
            if (first.Path == null || first.Path.Count < 2 || first.Path[0] != from) continue;
            int count = 0;
            foreach (BattlePlayerData mate in _battle.PlayerDatas)
            {
                if (mate?.player == null || mate.player.Id == _self || mate.characterType != CharacterType.Hero || mate.player.TeamId != self.player.TeamId ||
                    mate.Property?.HP == null || mate.Property.HP.Value <= 0 || mate.CharacterInst?.standLand == null) continue;
                if (Passes(last, mate.CharacterInst.standLand.Id)) count++;
            }
            fewest = Math.Min(fewest, count);
            most = Math.Max(most, count);
        }
        return fewest != int.MaxValue;
    }

    // A way is cut at every fork, and each piece begins with the tile where the one before it ended.
    private static bool Passes(RoadLineData last, int node)
    {
        for (RoadLineData line = last; line?.Path != null; line = line.PreLines)
            for (int i = 1; i < line.Path.Count; i++)
                if (line.Path[i] == node && (line != last || i < line.Path.Count - 1)) return true;
        return false;
    }

    private void HideStops(int from)
    {
        for (int i = from; i < _stops.Count; i++) _stops[i].Slips.Hide();
    }

    private void PresentStops(float scale, bool covered)
    {
        Camera camera = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null ? BattleSceneController.inst.mainCamera : Camera.main;
        if (_stopCount == 0) return;
        if (covered || camera == null || !_boardGuard.Ready || !ActionAssistRouteBridge.IsForkSelecting())
        {
            HideStops(0);
            return;
        }
        _taken.Clear();
        MonsterHeadBadgeHost.Occupied(_taken);
        EventMonsterSpawnRuntime.Occupied(_taken);
        LandingThreatRuntime.Occupied(_taken);
        ChipPriceRuntime.Occupied(_taken);
        foreach (Spot spot in _spots) spot.Slips.Occupied(_taken);
        VoiceSubtitle.VoiceSubtitleRuntime.Occupied(_taken);
        Blocked();
        // On the board they lie beside the notes of the landings, which are smaller than the slips elsewhere.
        scale *= .84f;
        for (int i = 0; i < _stopCount; i++)
        {
            Stop stop = _stops[i];
            if (!ChipPriceRuntime.TileBox(camera, stop.Land, out PanelBox tile))
            {
                stop.Slips.Hide();
                continue;
            }
            stop.Slips.Write(stop.Sayings, 0, _brief, scale);
            float width = stop.Slips.Width, height = stop.Slips.Height, rim = 7f * scale;
            bool found = false;
            for (int k = 0; k < MutatorSlip.Places && !found; k++)
            {
                // It stays where it is as long as it can.
                int place = k == 0 ? stop.Place : k <= stop.Place ? k - 1 : k;
                MutatorSlip.Beside(tile, width, height, place, out float x, out float y);
                var box = new PanelBox(x - rim, y - rim, width + 2f * rim, height + 2f * rim);
                if (!ChipPriceRuntime.Free(box, _taken)) continue;
                stop.Place = place;
                stop.Slips.Put(x, y, place % 4 == 0 ? 0f : place % 4 == 1 ? 1f : .5f, scale);
                _taken.Add(box);
                found = true;
            }
            if (!found) stop.Slips.Hide();
        }
    }

    // What the plates of the board do not know of: the hand, and the two buttons beside it.
    private void Blocked()
    {
        UIHandCardPanel hand = _battle.handCard?.UIObject;
        if (!PanelReady(hand)) return;
        Block(hand.btn_Move, _taken);
        Block(hand.com_Skill, _taken);
        Block(hand.GetChild("XINGSHU_HandPanelTouch"), _taken);
        for (int i = 0; i < hand.container_Card.numChildren; i++)
            if (hand.container_Card.GetChildAt(i) is UIHandCard_Button_Card card) Block(card, _taken);
    }

    private static void Block(GObject part, List<PanelBox> into)
    {
        if (part != null && MonsterHeadBadgeHost.OnScreen(part)) into.Add(Box(part));
    }

    private static PanelBox Box(GObject part)
    {
        // The local origin is the pivot when that is the anchor.
        var size = new Vector2(part.width, part.height);
        Vector2 corner = part.pivotAsAnchor ? -Vector2.Scale(part.pivot, size) : Vector2.zero;
        Vector2 a = GRoot.inst.GlobalToLocal(part.LocalToGlobal(corner)), b = GRoot.inst.GlobalToLocal(part.LocalToGlobal(corner + size));
        return new PanelBox(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
    }

    // ── the plates of the boss and of the treasure ──

    private string Badge(BattlePlayerData monster)
    {
        if (!_active || monster?.player?.characterConfig == null) return null;
        if (monster.player.characterConfig.Id == MonsterHitRules.TreasureBarrel) return On(MutatorAid.Barrel) ? Barrel(monster.Property?.HP?.Value ?? 0) : null;
        if (!On(MutatorAid.Boss) || monster.player.characterConfig.MonsterType != MonsterType.Boss) return null;
        int rounds = MonsterCooldownRuntime.UntilSkill(monster);
        if (rounds < 0 || rounds > 1) return null;
        int which = (_brief ? 2 : 0) + rounds;
        return _bossTexts[which] ??= MutatorAidPolicy.Boss(rounds, Param(MutatorAid.Boss, 2, 3), _brief);
    }

    private string Barrel(int health)
    {
        int key = health * 2 + (_brief ? 1 : 0);
        if (!_barrelTexts.TryGetValue(key, out string text)) _barrelTexts[key] = text = MutatorAidPolicy.Barrel(health, _brief);
        return text;
    }

    // ── the end ──

    // Out of the match, or into another one.
    private void Leave()
    {
        Drop();
        Hear(null);
        // The first round can have begun while the match was still loading.
        if (_self != 0L) _copy.Forget();
        _turned.Forget();
        _room = _started = _self = 0L;
        _points = _offered = 0;
        _battle = null;
        _info = null;
        Array.Clear(_bossTexts, 0, _bossTexts.Length);
    }

    private void Drop()
    {
        _active = false;
        _shop = _placed = null;
        _button = null;
        _stopCount = _forEffects = 0;
        _till.Drop();
        foreach (Spot spot in _spots) spot.Drop();
        foreach (Stop stop in _stops) stop.Slips.Drop();
        _stops.Clear();
        DropCorners();
    }
}
