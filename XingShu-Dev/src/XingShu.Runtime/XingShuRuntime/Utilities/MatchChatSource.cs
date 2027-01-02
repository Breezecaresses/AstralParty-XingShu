using System;
using System.Collections.Generic;
using System.Text;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities;

// Somebody who plays in this match.
internal struct MatchPerson
{
    internal long Id;
    internal string Name, Head, Second;
    internal int Seat;
    // Friend: there is a conversation to go to. Reads: what one types here as well. Aimed: what one types is only for them.
    internal bool Friend, Reads, Aimed;

    // Something can be said to them alone.
    internal bool Talks => Friend || Reads || Aimed;
}

// What is said in the match that is being played. The game shows it beside the heads for a moment and forgets it, so
// it is written down here from the start, whether anybody looks at it or not. The sentences and expressions go the
// way of the game and reach everybody. It has none for what somebody types, unless they are friends, so that goes
// through the server of XingShu, and only to those who use it in this match.
internal sealed class MatchChatSource
{
    private const string Address = "https://astralparty-xingshu.lanxichaxu.cn/api/match-chat/sync";
    private const double Longest = 10;
    private const int Largest = 65536;

    private readonly PanelGuard _guard = new PanelGuard("match chat"), _typing = new PanelGuard("match typing");
    private readonly MatchLine _line = new MatchLine();
    private readonly List<long> _players = new List<long>();
    private readonly Queue<MatchHeard> _waiting = new Queue<MatchHeard>();
    private UnityWebRequest _request;
    private double _askedAt, _proxyBypassUntil;
    // The server knows the player by it as long as this match lasts, also after an interruption.
    private string _key = "";
    private long _keyFor, _keyMatch;
    private bool _opened, _proxyUsed;
    private readonly NTexture[] _signs = new NTexture[Enum.GetValues(typeof(MatchSign)).Length];
    private readonly List<ChatInfoConfigure> _listed = new List<ChatInfoConfigure>();
    private CommunicateSignal _signal;

    internal readonly MatchChatLog Log = new MatchChatLog();

    private readonly Dictionary<long, string> _drafts = new Dictionary<long, string>();

    // Only for this player is what one types, 0 for everybody. It stays so until the player changes it, even if
    // nobody is there to get it: what is meant for one must never reach all of them.
    internal long To { get; private set; }
    internal string ToName { get; private set; } = "";

    internal void Aim(long id, string name)
    {
        To = id;
        ToName = id == 0L ? "" : name;
    }

    // What has been typed and not been sent, to each on its own.
    internal string Draft
    {
        get => _drafts.TryGetValue(To, out string text) ? text : "";
        set => _drafts[To] = value;
    }

    // How many typed messages nobody has looked at, and the last one of them.
    internal int Unread { get; private set; }
    internal MatchWord Latest { get; private set; }
    internal double CameAt { get; private set; } = -100;

    private static GameLogicManager Logic => SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;

    private static RoomInfo Room => Logic?.room?.curRoomInfo;

    // Whoever watches, and whoever is being taught, has nothing to say here.
    internal static bool Says => !FriendChatSource.Watching && Room is RoomInfo room && !room.IsNovice() && Logic?.battle?.GetSelfPlayerData()?.player != null;

    // null: no longer.
    internal void Listen(CommunicateLogic communicate)
    {
        CommunicateSignal signal = communicate?.Signal;
        if (_signal == signal) return;
        _signal?.battleMessage?.RemoveListener(Heard);
        _signal = signal;
        _signal?.battleMessage?.AddListener(Heard);
    }

    // The game goes on telling others after this, so nothing may fail here.
    private void Heard(BattleMessage message)
    {
        if (!_guard.Ready) return;
        try
        {
            // The referee talks by itself all the time, and a chip that somebody got is nothing they have said.
            if (message?.Sender?.player == null || !message.ShowSenderAvatar || message.MsgType == MessageType.REFEREE) return;
            RoomPlayer player = message.Sender.player;
            bool mine = Logic?.account?.IsSelf(player.Id) == true;
            if (!mine && Muted(player.Id)) return;
            var word = new MatchWord
            {
                Who = player.Id, Mine = mine, Name = Named(player), Head = player.HeadURL() ?? "", Round = Room?.Round ?? 1
            };
            if (message.MsgType == MessageType.EXPRESSION)
            {
                if (message.expressionData == null) return;
                word.Expression = message.expressionData.expressionItemID;
            }
            else
            {
                word.Runs = MatchChatRules.Read(message.shortInfo);
                word.Sign = MatchChatRules.Sign((int)message.MsgType, message.SendMsg);
            }
            Log.Add(word);
        }
        catch (Exception ex) { _guard.Report(ex); }
    }

    // ── what is typed ──

    internal MatchLineState State => _line.State;

    // Somebody else is there who is no bot.
    internal bool Company => _players.Count > 1;

    internal bool CanType => Company && _line.State == MatchLineState.Open && (To == 0L || _line.IsHere(To) && !Muted(To));

    // How many of those who play here can read it.
    internal int Readers
    {
        get
        {
            int count = 0;
            foreach (long id in _players) if (_line.IsHere(id)) count++;
            return count;
        }
    }

    // In every frame. types: the player wants this. open: the page of the match is on the screen.
    internal void Tick(FriendChatSource words, bool types, bool open)
    {
        if (!_typing.Ready) return;
        // The friends have their own way, and go on when something is wrong with this one.
        try { Talk(words, types, open); }
        catch (Exception ex) { _typing.Report(ex); }
    }

    private void Talk(FriendChatSource words, bool types, bool open)
    {
        double now = ThinkingClock.RealSeconds();
        if (open) Unread = 0;
        RoomInfo room = Room;
        // The time comes with the match, and is the same for everybody in it.
        long match = room?.info?.StartTime ?? 0L;
        long self = FriendChatSource.Me;
        if (!types || !Says || match <= 0L)
        {
            Rest();
            return;
        }
        if (room.Id <= 0L || self <= 0L)
        {
            Rest();
            return;
        }
        if (!_line.On(room.Id, match))
        {
            Rest();
            if (_keyFor != room.Id || _keyMatch != match)
            {
                _key = Guid.NewGuid().ToString("N");
                _waiting.Clear();
                // Other people play now.
                string all = _drafts.TryGetValue(0L, out string begun) ? begun : "";
                _drafts.Clear();
                Aim(0L, "");
                Draft = all;
            }
            _keyFor = room.Id;
            _keyMatch = match;
            _line.Begin(room.Id, match, self, _key, now);
        }
        _players.Clear();
        foreach (RoomPlayer player in room.Players)
            if (player != null && player.Id != 0L && !player.IsBot) _players.Add(player.Id);
        Receive(open, now);
        Mark();
        foreach (MatchHeard heard in _line.Heard) _waiting.Enqueue(heard);
        _line.Heard.Clear();
        // The same list of words the game checks its own messages with. It may have to be loaded first.
        while (_waiting.Count > 0 && words.Ready(_waiting.Peek().Text)) Write(_waiting.Dequeue(), open);
        if (open && !_opened) _line.Hurry(now);
        _opened = open;
        if (_request != null || !Company) return;
        Dictionary<string, object> ask = _line.Ask(_players, open, now);
        if (ask != null) Post(ask, now);
    }

    // What has become of the own messages.
    private void Mark()
    {
        foreach (string id in _line.Failed) Log.Mark(id, true);
        foreach (string id in _line.Went) Log.Mark(id, false);
        _line.Failed.Clear();
        _line.Went.Clear();
    }

    private void Post(Dictionary<string, object> ask, double now)
    {
        ask["version"] = XingShuRuntimeHost.RuntimeVersion;
        ask["platform"] =
#if XINGSHU_ANDROID_PREVIEW
            "android";
#else
            "pc";
#endif
        bool viaProxy = CreditGuardRuntime.TryResolveMatchChatTransport(Address, now >= _proxyBypassUntil, out string targetUrl, out string proxyNonce, out string bearerToken);
        var request = new UnityWebRequest(targetUrl, "POST");
        try
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(BridgeJson.Serialize(ask)));
            request.downloadHandler = new DownloadHandlerBuffer();
            // Counted here, because the one of Unity runs with the speed of the game.
            request.timeout = 0;
            request.redirectLimit = 0;
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            if (viaProxy && !string.IsNullOrEmpty(proxyNonce))
            {
                request.SetRequestHeader("X-XingShu-Proxy-Nonce", proxyNonce);
            }
            else if (!string.IsNullOrEmpty(bearerToken))
            {
                request.SetRequestHeader("Authorization", "Bearer " + bearerToken);
            }
            request.SendWebRequest();
        }
        catch
        {
            request.Dispose();
            if (viaProxy) _proxyBypassUntil = now + 120d;
            _line.Answer(0, null, false, now);
            throw;
        }
        _request = request;
        _askedAt = now;
        _proxyUsed = viaProxy;
    }

    private void Receive(bool open, double now)
    {
        if (_request == null) return;
        bool late = now - _askedAt > Longest;
        bool oversized = _request.downloadedBytes > Largest;
        if (!_request.isDone && !late && !oversized) return;
        UnityWebRequest request = _request;
        bool usedProxy = _proxyUsed;
        _request = null;
        _proxyUsed = false;
        long code = 0;
        Dictionary<string, object> body = null;
        string raw = null;
        try
        {
            if (!request.isDone) request.Abort();
            else if (request.result != UnityWebRequest.Result.ConnectionError)
            {
                code = request.responseCode;
                if (request.result == UnityWebRequest.Result.Success && request.downloadedBytes <= Largest)
                {
                    string ct = request.GetResponseHeader("Content-Type");
                    if (string.IsNullOrEmpty(ct) || ct.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        raw = request.downloadHandler?.text;
                        if (code >= 200 && code < 300 && !string.IsNullOrEmpty(raw))
                            body = BridgeJson.Parse(raw) as Dictionary<string, object>;
                    }
                }
                else if (usedProxy && code == 403 && request.downloadedBytes <= 1024)
                {
                    raw = request.downloadHandler?.text;
                }
            }
            if (usedProxy && (code == 0 || code == 502 || code == 503 || code == 404 || (code == 403 && (raw == null || raw.IndexOf("taken", StringComparison.OrdinalIgnoreCase) < 0))))
            {
                _proxyBypassUntil = now + 120d;
                if (code == 403 || code == 404) code = 0;
            }
        }
        // Something in between has answered, and not with what was asked for.
        catch (Exception) { body = null; }
        finally
        {
            request.Dispose();
            _line.Answer(code, body, open, now);
        }
    }

    private void Write(MatchHeard heard, bool open)
    {
        RoomInfo room = Room;
        if (room?.Players == null) return;
        RoomPlayer who = null;
        foreach (RoomPlayer player in room.Players) if (player != null && player.Id == heard.Who) who = player;
        bool mine = Logic?.account?.IsSelf(heard.Who) == true;
        if (who == null || who.IsBot || Muted(heard.Who) || heard.To != 0L && !mine && Logic?.account?.IsSelf(heard.To) != true) return;
        string text = heard.Text.DealSensitiveWord();
        if (string.IsNullOrWhiteSpace(text)) return;
        string to = "";
        if (mine) foreach (RoomPlayer player in room.Players) if (player != null && player.Id == heard.To) to = Named(player);
        MatchWord word = Typed(who, text, mine, heard.To, to);
        Log.Add(word);
        if (mine || open || heard.Old) return;
        Unread++;
        Latest = word;
        CameAt = ThinkingClock.RealSeconds();
    }

    private static MatchWord Typed(RoomPlayer who, string text, bool mine, long to, string name)
    {
        var word = new MatchWord { Who = who.Id, Mine = mine, Name = Named(who), Head = who.HeadURL() ?? "", Round = Room?.Round ?? 1, Typed = true, To = to, ToName = name };
        word.Runs.Add(new MatchRun { Text = text });
        return word;
    }

    private static bool Muted(long id) => Logic?.lockExpressionPlayerID?.Contains(id) == true || Logic?.friend != null && Logic.friend.IsBlack(id);

    // False if it stays in the box: nobody is there, or it is too soon after the last one.
    internal bool Type(string text)
    {
        double now = ThinkingClock.RealSeconds();
        if (!Says || !CanType || !FriendChatRules.CanSend(text)) return false;
        if (_line.TooSoon(now))
        {
            if (SimpleSingletonProvider<UIManager>.hasInstance) SimpleSingletonProvider<UIManager>.inst?.systemTips?.ShowTips(1144);
            return false;
        }
        text = FriendChatRules.Clean(text.Trim().DealSensitiveWord(), MatchLine.Limit).Trim();
        if (!FriendChatRules.CanSend(text)) return false;
        RoomPlayer self = Logic?.battle?.GetSelfPlayerData()?.player;
        if (self == null) return false;
        string id = _line.Say(text, now, To);
        if (id == null) return false;
        MatchWord word = Typed(self, text, true, To, ToName);
        word.Id = id;
        Log.Add(word);
        return true;
    }

    // Nothing goes to the server any more.
    internal void Rest()
    {
        if (_request != null)
        {
            try { _request.Abort(); }
            finally
            {
                _request.Dispose();
                _request = null;
                _proxyUsed = false;
            }
        }
        if (_line.Running)
        {
            _line.End();
            Mark();
        }
        _players.Clear();
        _opened = false;
        Unread = 0;
        Latest = null;
    }

    // ── who is there, and what there is to say ──

    private static string Named(RoomPlayer player) => ColorNamePolicy.StripRichTags(player.GetNick() ?? "");

    // types: what the others see of what one types is of interest.
    internal void People(List<MatchPerson> into, bool types)
    {
        into.Clear();
        for (int i = 0; i < PlayerPanelRows.All.Length; i++)
        {
            RoomPlayer player = PlayerPanelRows.All[i].Player?.player;
            if (player == null || player.Id == 0L || PlayerPanelRows.All[i].Id != player.Id) continue;
            bool self = Logic?.account?.IsSelf(player.Id) == true, friend = !self && FriendChatSource.Friend(player.Id, out _);
            bool muted = !self && Muted(player.Id), knows = types && !self && !player.IsBot && _line.State == MatchLineState.Open, reads = knows && _line.IsHere(player.Id);
            into.Add(new MatchPerson
            {
                Id = player.Id, Name = Named(player), Head = player.HeadURL() ?? "", Seat = i, Friend = friend, Reads = reads && !muted, Aimed = To == player.Id,
                Second = self ? "你" : muted ? "已屏蔽" : player.IsBot ? "人机" : reads ? "能看到你打的字" : knows ? "只看得到短语" : friend ? "好友" : "不是好友"
            });
        }
    }

    // What the game lists for this map, and with it what we add to that list.
    internal void Sentences(List<MatchSay> into)
    {
        into.Clear();
        RoomInfo room = Room;
        if (room == null || StaticConfigure.Chat == null) return;
        _listed.Clear();
        _listed.AddRange(StaticConfigure.Chat.GetBattleChats((MapModeType)room.MapType, room.MapId));
        int own = _listed.Count;
        QuickPhraseRuntime.AddMore(_listed);
        for (int i = 0; i < _listed.Count; i++)
            into.Add(new MatchSay
            {
                Id = _listed[i].ChatID, Text = (_listed[i].ChatInfo ?? "").Trim(),
                Group = i >= own ? MatchGroup.More : MatchChatRules.Together(_listed[i].ChatID) ? MatchGroup.Team : MatchGroup.Everyday
            });
    }

    // Those of one's own hero, like in the game. The others would not know any other ones.
    internal static void Expressions(List<int> into)
    {
        into.Clear();
        BattlePlayerData self = Logic?.battle?.GetSelfPlayerData();
        if (self?.player?.Hero == null || !SimpleSingletonProvider<CharacterAssetManager>.hasInstance) return;
        CharacterExpression pack = SimpleSingletonProvider<CharacterAssetManager>.inst.GetExpression(self.player.Hero.HeroId);
        if (pack?.expressionDict == null) return;
        foreach (KeyValuePair<int, ExpressionData> one in pack.expressionDict)
            if (one.Value?.expressionConfig != null && (one.Value.expressionConfig.IsDefault || Logic?.bag?.ExistItem(one.Key) == true)) into.Add(one.Key);
    }

    // False if it is too soon after the last one. The game says so itself.
    internal static bool Say(int sentence)
    {
        if (!Ready(out BattlePlayerData self)) return false;
        Logic.communicate.Signal?.battleMessage?.Dispatch(new BattleMessage(MessageType.SHORTINFO, self, sentence));
        Logic.communicate.RequestRoomShortChatC2S(sentence);
        return true;
    }

    internal static bool Express(int expression)
    {
        if (!Ready(out BattlePlayerData self)) return false;
        Logic.communicate.Signal?.battleMessage?.Dispatch(new BattleMessage(MessageType.EXPRESSION, self, expression));
        Logic.communicate.RequestSendChatC2S(expression);
        return true;
    }

    private static bool Ready(out BattlePlayerData self)
    {
        self = null;
        if (!Says || Logic?.communicate == null) return false;
        self = Logic.battle?.GetSelfPlayerData();
        return self != null && Logic.communicate.SendChatLicense();
    }

    // The signs as the game has them in its wheel, null as long as that is not there.
    internal NTexture Sign(MatchSign sign)
    {
        if (sign == MatchSign.None) return null;
        NTexture known = _signs[(int)sign];
        if (known != null && !known.disposed && known.nativeTexture != null) return known;
        UIExpression_Com_ChatMenu wheel = (SideColumn.Window()?.contentPane as UIExpressionWindow)?.com_ChatMenu;
        GImage image = wheel == null || wheel.isDisposed ? null : sign switch
        {
            MatchSign.Look => wheel.image_Exclamation,
            MatchSign.Go => wheel.image_Move,
            MatchSign.Fight => wheel.image_Attack,
            MatchSign.Praise => wheel.image_Praise,
            MatchSign.Heal => wheel.image_HP,
            MatchSign.Coin => wheel.image_Gold,
            MatchSign.Card => wheel.image_Card,
            _ => wheel.image_Skill
        };
        return _signs[(int)sign] = image?.texture;
    }

    // The match is over.
    internal void Forget()
    {
        Rest();
        _waiting.Clear();
        _line.Forget();
        Log.Clear();
        _drafts.Clear();
        Aim(0L, "");
        Unread = 0;
        Latest = null;
        CameAt = -100;
        Array.Clear(_signs, 0, _signs.Length);
    }
}
