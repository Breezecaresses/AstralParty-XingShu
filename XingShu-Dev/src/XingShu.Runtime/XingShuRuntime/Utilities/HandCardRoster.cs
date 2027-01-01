using System;
using System.Collections.Generic;
using System.Text;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Cards;
using XingShu.Runtime;
using XingShu.Spectator;
using XingShu.Truth;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// The hands of all four players in the player panel, in PVE matches and for spectators.
// HandCardDisplayManager knows the cards. This decides what of them is shown and when a
// hand opens or closes, and PlayerPanelHands draws it.
public sealed class HandCardRoster : MonoBehaviour
{
    // A card that has just been drawn or played is known a moment later. Only what
    // takes longer than Patience is worth telling.
    private const float Pause = .25f, Patience = 1f, FetchPause = 1.5f;

    // One of the four cards of the panel.
    private sealed class Seat
    {
        internal readonly PanelHolding Shown = new PanelHolding();
        internal TrackedPlayerHand Hand;
        internal long Player;
        internal string Cards, Look;
        internal float LateSince;
        // Unseen: at least some of the cards of somebody else cannot be seen. Arrived: all of them could be seen at least
        // once. That stays while only the last one is late.
        internal bool Differs, Unseen, Arrived;
    }

    private static HandCardRoster _instance;

    private readonly PanelGuard _guard = new PanelGuard("hands");
    private readonly HandRosterState _state = new HandRosterState();
    private readonly Seat[] _seats = { new Seat(), new Seat(), new Seat(), new Seat() };
    private readonly List<HandRosterCardItem> _items = new List<HandRosterCardItem>();
    private readonly StringBuilder _text = new StringBuilder();
    private PlayerPanelHands _panel;
    private HandsTag _tag;
    private string _session;
    private float _nextSession, _nextLook, _nextFetch;
    private bool _active;

    internal static bool Enabled
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterEnabled, true);
        set
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterEnabled, value);
            XingShuConfigService.Save();
            if (value) HandCardDisplayManager.IsEnabled = true;
        }
    }

    // The names on the pictures.
    internal static bool ShowNames
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterShowNames, XingShuConfigKeys.HandRosterShowNamesDefault);
        set
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterShowNames, value);
            XingShuConfigService.Save();
        }
    }

    // One line of larger pictures, which scrolls, in place of two lines.
    internal static bool OneLine
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterOneLine, XingShuConfigKeys.HandRosterOneLineDefault);
        set
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterOneLine, value);
            XingShuConfigService.Save();
        }
    }

    internal static bool MergeSameCards
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterMergeSameCards, XingShuConfigKeys.HandRosterMergeSameCardsDefault);
        set
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterMergeSameCards, value);
            XingShuConfigService.Save();
        }
    }

    internal static bool AutoExpandOnEnter
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterAutoExpandOnEnter, XingShuConfigKeys.HandRosterAutoExpandOnEnterDefault);
        set
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterAutoExpandOnEnter, value);
            XingShuConfigService.Save();
        }
    }

    internal static int AutoCollapseSeconds
    {
        get => Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.HandRosterAutoCollapseSeconds, XingShuConfigKeys.HandRosterAutoCollapseSecondsDefault), 0, 60);
        set
        {
            int clamped = Mathf.Clamp(value, 0, 60);
            XingShuConfigService.SetInt(XingShuConfigKeys.HandRosterAutoCollapseSeconds, clamped);
            XingShuConfigService.Save();
            if (clamped == 0 && _instance != null) _instance._state.ClearAllTimers();
        }
    }

    // The player knows by now that a click on a card back opens the hand.
    private static bool OpenedOnce
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterOpenedOnce, XingShuConfigKeys.HandRosterOpenedOnceDefault);
        set
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterOpenedOnce, value);
            XingShuConfigService.Save();
        }
    }

    internal static bool IsExpanded(long player) => _instance != null && _instance._active && _instance._state.IsExpanded(player);

    internal static bool HasExpanded
    {
        get
        {
            if (_instance == null || !_instance._active) return false;
            foreach (Seat seat in _instance._seats) if (seat.Shown.There && seat.Shown.Open) return true;
            return false;
        }
    }

    internal static void Ensure(GameObject host)
    {
        if (host != null && host.GetComponent<HandCardRoster>() == null) host.AddComponent<HandCardRoster>();
    }

    private void Awake()
    {
        _instance = this;
        PanelHolding[] hands = Array.ConvertAll(_seats, seat => seat.Shown);
        _panel = new PlayerPanelHands(hands, _state, Toggle, SayHand, SayCard, SayRest);
        _tag = new HandsTag(hands, Toggle);
        XingShuRuntimeHost.LogLifecycle("[HandRoster] ready as part of the player panel");
    }

    private void LateUpdate()
    {
#if XINGSHU_ANDROID_PREVIEW
        HandsPhonePage.Tick();
#endif
        if (!_guard.Ready) return;
        try
        {
            if (!Run()) Leave();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            Leave();
        }
    }

    // False when there are no hands to show.
    private bool Run()
    {
        float now = Time.unscaledTime;
        if (now >= _nextSession)
        {
            _nextSession = now + Pause;
            _session = Session();
            if (_state.BeginSession(_session)) Forget();
        }
        if (_session == null || StreamPrivacyHands.Enabled || PlayerPanelRows.Tutorial) return false;
        // The panel is out of sight for a moment.
        if (!PlayerPanelRows.Find()) return true;
        _active = true;
        bool look = _state.TickTimers(now) || now >= _nextLook;
        foreach (PanelRow row in PlayerPanelRows.All) look |= row.Shown && row.Id != _seats[row.Index].Player;
        if (look)
        {
            _nextLook = now + Pause;
            Look(now);
        }
        _panel.Tick(ShowNames, OneLine, look);
        PanelRow unseen = First(seat => seat.Unseen), arrived = First(seat => seat.Arrived);
        bool playing = !HandSessionLifecycle.Watching() && !HandSessionLifecycle.Replaying();
        int topic = HandsHelp.Topic(HandTruthSource.GetHandsHelpState(), MobileCloudPollPolicy.OnPhone, playing, unseen != null, arrived != null,
            AutoExpandOnEnter || OpenedOnce);
        _tag.Tick(_session, topic, unseen, arrived, HandTruthSource.CloudState, OneLine);
        return true;
    }

    // Where the tag belongs.
    private PanelRow First(Predicate<Seat> fits)
    {
        foreach (PanelRow row in PlayerPanelRows.All)
        {
            Seat seat = _seats[row.Index];
            if (row.Shown && seat.Player == row.Id && seat.Shown.There && fits(seat)) return row;
        }
        return null;
    }

    // What tells one match from the next. Null without a match whose hands can be seen.
    private static string Session()
    {
        if (!Enabled || !HandCardDisplayManager.IsEnabled || !PlayerPanelRows.InMatch) return null;
        long room = HandSessionLifecycle.ActiveRoomId();
        if (room <= 0L || !HandCardDisplayManager.IsPVEMode() && !SpectatorStateStore.IsInSpectatorSession()) return null;
        return room + "/" + SimpleSingletonProvider<GameLogicManager>.inst.room?.curRoomInfo?.info?.StartTime;
    }

    private void Look(float now)
    {
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        IReadOnlyDictionary<long, TrackedPlayerHand> hands = HandCardDisplayManager.PlayerHands;
        HashSet<long> present = HandTruthSource.GetActiveRoomPlayerIds();
        foreach (PanelRow row in PlayerPanelRows.All)
        {
            if (!row.Shown) continue;
            Seat seat = _seats[row.Index];
            if (seat.Player != row.Id)
            {
                seat.Player = row.Id;
                seat.Cards = null;
                seat.LateSince = 0f;
                seat.Arrived = false;
            }
            int slot = row.Player.player.Slot;
            seat.Hand = slot >= 0 && slot <= 3 && (present == null || present.Count == 0 || present.Contains(row.Id))
                && hands.TryGetValue(row.Id, out TrackedPlayerHand hand) && hand != null && hand.PlayerId == row.Id ? hand : null;
        }
        if (AutoExpandOnEnter && _state.ShouldAutoExpandSession(_session)) OpenOthers(logic, now);
        bool fetch = false;
        foreach (PanelRow row in PlayerPanelRows.All)
        {
            if (!row.Shown) continue;
            Seat seat = _seats[row.Index];
            Read(row, seat, logic, now);
            fetch |= seat.Shown.There && seat.Shown.Open && seat.Differs;
        }
        if (!fetch || now < _nextFetch) return;
        _nextFetch = now + FetchPause;
        HandCardDisplayManager.TriggerFetchCards("RosterLiveCountMismatch");
    }

    // Once in a match, as soon as the hands of the others are there.
    private void OpenOthers(GameLogicManager logic, float now)
    {
        long self = logic.account != null ? logic.account.GetPlayerID() : 0L;
        if (self <= 0L) return;
        int opened = 0, seconds = HandRosterPolicy.EntryCollapseSeconds(AutoCollapseSeconds);
        foreach (PanelRow row in PlayerPanelRows.All)
        {
            if (!row.Shown || row.Id == self || _seats[row.Index].Hand == null) continue;
            _state.OpenForEntry(row.Id, now, seconds);
            opened++;
        }
        if (opened == 0) return;
        _state.MarkSessionAutoExpanded(_session);
        if (HandCardDisplayManager.NeedFetchFromServer) HandCardDisplayManager.TriggerFetchCards("RosterAutoExpandOnEnter");
        XingShuRuntimeHost.LogLifecycle("[HandRoster] opened the hands of the others: count=" + opened + ", seconds=" + seconds);
    }

    // Compares the cards that are known with the number of cards this game counts.
    private void Read(PanelRow row, Seat seat, GameLogicManager logic, float now)
    {
        PanelHolding shown = seat.Shown;
        TrackedPlayerHand hand = seat.Hand;
        if (hand == null)
        {
            Empty(seat);
            return;
        }
        int masked = ReadCards(hand);
        string cards = _text.ToString();
        if (seat.Cards != null && seat.Cards != cards && _items.Count > 0) _state.ExtendOnSnapshot(row.Id, now);
        seat.Cards = cards;

        bool self = logic.account != null && logic.account.IsSelf(row.Id), latest = hand.SyncState == HandSyncState.Latest;
        bool fetching = HandCardDisplayManager.NeedFetchFromServer && !latest;
        int? counted = Counted(row);
        // There is nothing left to see in an empty hand, whether the cards can be seen or not.
        bool none = counted == 0 && _items.Count == 0;
        HandRosterSyncView view = HandRosterPolicy.EvaluateSync(_items.Count, Math.Max(hand.Cards.Count, hand.MaskedHandCount),
            counted, latest, fetching, self);
        int unseen = view.UnknownTailCount, gone = view.MissingFromLocalCount;
        seat.Differs = unseen > 0 || gone > 0;
        seat.Unseen = !self && !none && (unseen > 0 || !latest);
        seat.Arrived = !self && _items.Count > 0 && (seat.Arrived || !seat.Unseen);
        bool late = !self && !none && (!latest || gone > 0);
        if (!late) seat.LateSince = 0f;
        else if (seat.LateSince <= 0f) seat.LateSince = now;
        late = late && now - seat.LateSince >= Patience;

        bool open = _state.IsExpanded(row.Id), merge = MergeSameCards;
        int number = counted.HasValue || latest || self || view.LiveCount > 0 ? view.LiveCount : -1;
        string word = "", nothing = "", status = "";
        _text.Append('#').Append(row.Id).Append('/').Append(number).Append('/').Append(unseen);
        if (open)
        {
            CloudHandDiagnosticState state = HandTruthSource.GetHandsHelpState();
            word = MobileCloudPollPolicy.ShortUnknownTailCaption(state);
            nothing = MobileCloudPollPolicy.ShortRosterTileLabel(state, HandTruthSource.AllTeammatesBotInActiveRoom(),
                Math.Max(masked, unseen), latest || none);
            // The picture for the cards nobody has seen says the same, and so does the one in place of an empty hand.
            if (late && unseen == 0 && _items.Count > 0) status = gone > 0 ? "已减少 " + gone + " 张" : fetching ? "同步中…" : "待更新";
            _text.Append('/').Append(late).Append(merge).Append(latest).Append(Angel()).Append(word).Append(nothing).Append(status);
        }
        string look = _text.ToString();
        if (seat.Look == look) return;
        seat.Look = look;
        shown.There = true;
        shown.Open = open;
        shown.Number = number;
        shown.Unseen = unseen;
        shown.UnseenWord = word;
        shown.Nothing = nothing;
        shown.Status = status;
        shown.Late = late;
        shown.Alarm = _items.Count == 0 && unseen == 0 ? !latest && !none : gone > 0;
        shown.Cards.Clear();
        if (open)
            foreach (HandRosterCardGroup group in HandRosterPolicy.GroupCards(_items, merge)) shown.Cards.Add(Card(group, hand, self));
        shown.Version++;
    }

    // Fills _items with the cards that are known, and _text with what tells them apart.
    // Returns how many others there are.
    private int ReadCards(TrackedPlayerHand hand)
    {
        int masked = 0;
        _items.Clear();
        _text.Length = 0;
        for (int i = 0; i < hand.Cards.Count; i++)
        {
            TrackedCard card = hand.Cards[i];
            if (card == null || card.CardId <= 0)
            {
                masked++;
                continue;
            }
            CardInfoConfigure cfg = card.Config;
            int cost = Cost(hand.PlayerId, card, cfg);
            _items.Add(new HandRosterCardItem
            {
                OriginalIndex = i, CardId = card.CardId, PurifyNum = card.PurifyNum, IsTemp = card.IsTemp, BattleCost = cost
            });
            _text.Append(card.CardId).Append(':').Append(cost).Append(':').Append(card.PurifyNum).Append(card.IsTemp ? "t|" : "|");
        }
        return masked;
    }

    // What it costs this player. Some heroes pay less for a certain card.
    private static int Cost(long player, TrackedCard card, CardInfoConfigure cfg)
    {
        int cost = HandRosterPolicy.NormalizeEffectiveCost(card.BattleCost, cfg != null ? cfg.Cost : -1);
        if (cfg == null || (int)cfg.CardType != 1 && (int)cfg.CardType != 2) return cost;
        try
        {
            var actions = SimpleSingletonProvider<GameLogicManager>.inst.card?.cardActions;
            if (actions != null && actions.TryGetValue(card.CardId, out var action) && action != null)
                return action.GetCostValue(player, new HandCardData(card.CardId, 0, card.PurifyNum, card.IsTemp, cost));
        }
        catch
        {
            // The game does not know this player any more.
        }
        return cost;
    }

    private static int? Counted(PanelRow row)
    {
        try
        {
            return row.Player.cardContainer?.CardCount;
        }
        catch
        {
            return null;
        }
    }

    // The milder pictures of some cards.
    private static bool Angel()
    {
        try
        {
            return global::Core.GameSettings.angelMode;
        }
        catch
        {
            return false;
        }
    }

    private static PanelCard Card(HandRosterCardGroup group, TrackedPlayerHand hand, bool self)
    {
        CardInfoConfigure cfg = Configuration(group.CardId);
        CardRegistryGenerated.TryGetCard(group.CardId, out CardDefinition known);
        List<string> pictures = HandCardDisplayManager.GetCardImageCandidates(cfg, hand, self, out _, out _);
        if (pictures.Count == 0 && known != null && !string.IsNullOrEmpty(known.ImageKey)) pictures.Add(known.ImageKey);
        string name = cfg != null && cfg.NameID > 0 ? cfg.NameID.GetLocal(UIStringType.Card) : CardRegistryGenerated.GetCardName(group.CardId);
        return new PanelCard
        {
            Id = group.CardId, Kind = cfg != null ? (int)cfg.CardType : known != null ? known.CardType : 0,
            Cost = group.BattleCost, Count = group.Count, Purify = group.PurifyNum, Temporary = group.IsTemp,
            Name = HandCardDock.PlainCardText(name).Trim(), Pictures = pictures
        };
    }

    private static CardInfoConfigure Configuration(int card)
    {
        try
        {
            return card.GetCardConfigure();
        }
        catch
        {
            return null;
        }
    }

    private void Toggle(PanelRow row)
    {
        Seat seat = _seats[row.Index];
        if (!_active || seat.Hand == null || seat.Player != row.Id) return;
        bool open = _state.Toggle(row.Id, Time.unscaledTime, AutoCollapseSeconds);
        if (open && !OpenedOnce && SimpleSingletonProvider<GameLogicManager>.inst.account?.IsSelf(row.Id) != true) OpenedOnce = true;
        _nextLook = 0f;
        if (open && (HandCardDisplayManager.NeedFetchFromServer || seat.Hand.SyncState != HandSyncState.Latest || seat.Differs))
            HandCardDisplayManager.TriggerFetchCards("RosterGridExpanded");
        // The tag already says it beside one of them.
        if (open && FairyGUI.Stage.touchScreen && seat.Unseen && !_tag.At(row)) _panel.Tell(row);
        XingShuRuntimeHost.LogLifecycle("[HandRoster] slot=" + (seat.Hand.Slot + 1) + "; expanded=" + open + "; cards=" + seat.Shown.Number);
    }

    private string SayHand(PanelRow row)
    {
        Seat seat = _seats[row.Index];
        PanelHolding hand = seat.Shown;
        if (!hand.There) return null;
        string line = PanelTip.Line(hand.Number >= 0 ? "手牌 " + hand.Number + " 张" : "手牌", PanelInk.Text,
            hand.Open ? "点击收起" : "点击展开", Outdated(hand));
        return seat.Unseen ? line + "\n" + Why() : line;
    }

    // Why cards cannot be seen, and what to do about it.
    private static string Why()
    {
        HandsHelp help = HandsHelp.For(HandTruthSource.GetHandsHelpState(), MobileCloudPollPolicy.OnPhone, HandTruthSource.CloudState);
        return PanelTip.Reason(help.Title, help.Text);
    }

    private static string Outdated(PanelHolding hand) => hand.Status.Length > 0 ? "牌面可能已过时：" + hand.Status : null;

    private string SayCard(PanelRow row, PanelCard card)
    {
        string note = Kind(card.Kind);
        if (card.HasCost) note = Join(note, "费用 " + card.Cost);
        if (card.Purify > 0) note = Join(note, "净化 " + card.Purify);
        if (card.Temporary) note = Join(note, "临时牌");
        return PanelTip.Compose(card.Count > 1 ? card.Name + " ×" + card.Count : card.Name, PanelInk.Text, note,
            PanelTip.Body(Describe(row.Id, card)), Outdated(_seats[row.Index].Shown));
    }

    private static string Join(string a, string b) => a.Length > 0 ? a + " · " + b : b;

    private static string Kind(int kind)
    {
        switch (kind)
        {
            case 1: return "攻击牌";
            case 2: return "防御牌";
            case 3: return "效果牌";
            case 4: return "反制牌";
            case 8: return "诅咒牌";
            case 9: return "建筑牌";
            default: return "";
        }
    }

    // What the game writes on the card, with the numbers it has for this player.
    private static string Describe(long player, PanelCard card)
    {
        string text = "";
        CardInfoConfigure cfg = Configuration(card.Id);
        if (cfg == null) return text;
        try
        {
            if (cfg.DescId > 0) text = cfg.DescId.GetLocal(UIStringType.Card);
            var actions = SimpleSingletonProvider<GameLogicManager>.inst.card?.cardActions;
            if (actions != null && actions.TryGetValue(card.Id, out var action) && action != null)
            {
                string own = action.CardDescription(player, new HandCardData(card.Id, 0, card.Purify, card.Temporary, card.Cost));
                if (!string.IsNullOrEmpty(own)) text = own;
            }
        }
        catch
        {
            // The plain text of the card will do.
        }
        return text;
    }

    // About the cards nobody has seen, or why there are none.
    private string SayRest(PanelRow row)
    {
        Seat seat = _seats[row.Index];
        if (seat.Hand == null || !seat.Unseen) return null;
        return seat.Shown.Unseen > 0 ? "还有 " + seat.Shown.Unseen + " 张手牌看不到\n" + Why() : Why();
    }

    private static void Empty(Seat seat)
    {
        seat.Cards = seat.Look = null;
        seat.LateSince = 0f;
        seat.Differs = seat.Unseen = seat.Arrived = false;
        PanelHolding shown = seat.Shown;
        if (!shown.There) return;
        shown.There = shown.Open = false;
        shown.Number = -1;
        shown.Version++;
    }

    // Another match, or none.
    private void Forget()
    {
        foreach (Seat seat in _seats)
        {
            Empty(seat);
            seat.Hand = null;
            seat.Player = 0L;
        }
        _nextLook = _nextFetch = 0f;
    }

    private void Leave()
    {
        _active = false;
        _panel?.Clear();
        _tag?.Clear();
    }

    private void OnDisable() => Leave();

    private void OnDestroy()
    {
        Leave();
        if (_instance != this) return;
#if XINGSHU_ANDROID_PREVIEW
        HandsPhonePage.Forget();
#endif
        _instance = null;
        NativeHandCardAssets.Reset();
    }
}
