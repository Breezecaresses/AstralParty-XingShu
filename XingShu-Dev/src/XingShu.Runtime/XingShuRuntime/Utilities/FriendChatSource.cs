using System;
using System.Collections.Generic;
using Core;
using Core.Net;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities;

// The friends and conversations as the game has them. Everything goes through its own chat, so what is
// written here can be read there later on.
internal sealed class FriendChatSource
{
    internal const double Look = .35d;
    private const double Refresh = 30d;
    // How often it asks by itself for the names of the friends.
    private const int Tries = 3;
    private const double Again = 8d, WordsWithin = 3d;

    private static readonly List<CommunicateExpressionPack> EmptyPacks = new List<CommunicateExpressionPack>();

    private readonly Dictionary<long, SessionData> _sessions = new Dictionary<long, SessionData>();
    private readonly List<long> _ids = new List<long>();
    // When a conversation was asked for last, and how long it was at the last look.
    private readonly Dictionary<long, double> _asked = new Dictionary<long, double>();
    private readonly Dictionary<long, int> _long = new Dictionary<long, int>();
    // Local send timestamps keep newly messaged friends at the top of "最近" without mutating SessionData.lastTime/readTime.
    private readonly Dictionary<long, long> _localLast = new Dictionary<long, long>();
    private double _lookAt, _refreshAt, _namesAt, _sentAt = double.NegativeInfinity, _wordsAt;
    private bool _words, _wordsCame;
    private int _tries;

    // Who has written just now, and when.
    internal long Came { get; private set; }
    internal double CameAt { get; private set; } = double.NegativeInfinity;

    internal readonly FriendChatNews News = new FriendChatNews();

    private static GameLogicManager Logic => SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;

    internal static long Me => Logic?.account?.GetPlayerID() ?? 0L;

    // In a match that is being played or watched right now, not in a recorded or a practice one.
    internal static bool Possible
    {
        get
        {
            GameLogicManager logic = Logic;
            return logic?.communicate != null && logic.friend != null && logic.account != null && PlayerPanelRows.InMatch
                && !PlayerPanelRows.Tutorial && logic.replay?.Session?.IsReplay != true;
        }
    }

    internal static bool Watching => Logic?.watch?.PlayerIsWatcher() == true;

    // Returns whether there was a look at all. reading: whose messages are on the screen.
    internal bool Tick(long reading, bool now = false)
    {
        if (!Possible) return false;
        double at = ThinkingClock.RealSeconds();
        if (!now && at < _lookAt) return false;
        _lookAt = at + Look;
        _sessions.Clear();
        List<SessionData> sessions = Logic.communicate.GetSessionList();
        if (sessions != null)
        {
            foreach (SessionData session in sessions)
            {
                if (session == null) continue;
                long id = session.targetPlayerId;
                _sessions[id] = session;
                int count = session.messages != null ? session.messages.Count : 0;
                bool unread = session.isHaveUnReadMsg, here = id == reading, came = !_long.TryGetValue(id, out int before) || count > before;
                _long[id] = count;
                if (News.Look(id, count, session.lastTime, unread, here))
                {
                    Came = id;
                    CameAt = at;
                }
                if (!here || !unread) continue;
                // After the connection was lost the game only learns that there is something new, not what.
                if (came) Logic.communicate.RequestReadChatMsgC2S(id);
                else Ask(id);
                News.Read(id);
            }
        }
        News.Begun();
        _wordsCame |= _words && DFAAlgorithm.IsValid();
        Names();
        return true;
    }

    // The game only learns the names and heads of the friends when the list of them is opened in the lobby. Whoever
    // has come straight into the match, or back into it, would see nobody here.
    private void Names()
    {
        double at = ThinkingClock.RealSeconds();
        if (_tries >= Tries || at < _namesAt || Logic?.friend?.FriendList == null) return;
        foreach (long id in Logic.friend.FriendList)
        {
            if (Logic.friend.TryGetFriendData(id, out FriendData data) && data != null) continue;
            _tries++;
            _namesAt = at + Again;
            _refreshAt = 0d;
            RefreshFriends();
            return;
        }
        _tries = 0;
    }

    // The whole conversation once more. With the answer the game takes it as read.
    private void Ask(long id)
    {
        if (Logic?.communicate == null) return;
        double now = ThinkingClock.RealSeconds();
        if (_asked.TryGetValue(id, out double at) && now - at < Again) return;
        _asked[id] = now;
        Logic.communicate.RequestGetChatMsgC2S(id);
    }

    internal SessionData Session(long id) => _sessions.TryGetValue(id, out SessionData session) ? session : null;

    // The conversation with this friend comes onto the screen.
    internal SessionData Open(long id)
    {
        if (id == 0L || Logic?.communicate == null) return null;
        SessionData session = Logic.communicate.TryGetSessionByPlayerId(id);
        if (session == null) return null;
        _sessions[id] = session;
        int count = session.messages != null ? session.messages.Count : 0;
        // Whoever has never been written to has nothing to load. Asking would only put them on top of the list.
        if (session.isHaveUnReadMsg || count == 0 && session.lastTime > 0) Ask(id);
        News.Read(id);
        return session;
    }

    internal static bool Friend(long id, out ChatFriend friend)
    {
        friend = default;
        // The game keeps the names of those who are no friends any more.
        if (Logic?.friend == null || !Logic.friend.IsFriend(id) || Logic.friend.IsBlack(id)) return false;
        friend.Id = id;
        if (!Logic.friend.TryGetFriendData(id, out FriendData data) || data == null)
        {
            friend.Name = "正在读取";
            friend.Note = ColorNamePolicy.StripRichTags(Logic.friend.GetFriendNote(id) ?? "");
            friend.Head = "";
            return true;
        }
        friend.Name = ColorNamePolicy.StripRichTags(data.Nick ?? "");
        friend.Note = ColorNamePolicy.StripRichTags(Logic.friend.GetFriendNote(id) ?? "");
        friend.Head = data.HeadURL ?? "";
        friend.Online = data.IsOnline;
        friend.Busy = data.IsBusy;
        if (!data.IsOnline && data._Time > 0) friend.Away = Math.Max(0L, Now - data._Time);
        return true;
    }

    internal static long Now => Today.DateTimeToStampForSeconds();

    internal static DateTime Today => MonoSingletonProvider<NetManager>.hasInstance ? MonoSingletonProvider<NetManager>.inst.ServerTime : DateTime.Now;

    internal static string MyHead
    {
        get
        {
            List<SessionData> sessions = Logic?.communicate?.GetSessionList();
            if (sessions == null) return "";
            SessionData any = null;
            foreach (SessionData session in sessions)
            {
                any = session;
                break;
            }
            return any?.myHeadURL ?? "";
        }
    }

    internal void Everyone(List<ChatFriend> into, string wanted)
    {
        into.Clear();
        if (Logic?.friend?.FriendList == null) return;
        foreach (long id in Logic.friend.FriendList)
            if (Friend(id, out ChatFriend friend) && FriendChatRules.Matches(friend, wanted)) into.Add(friend);
        FriendChatRules.Sort(into);
    }

    // Everybody there is a conversation with. They stay where they are while one looks at them.
    internal void Recent(List<ChatFriend> into, FriendChatDesk desk)
    {
        _ids.Clear();
        foreach (KeyValuePair<long, SessionData> one in _sessions)
        {
            SessionData session = one.Value;
            int count = session.messages != null ? session.messages.Count : 0;
            if (session.lastTime > 0 || count > 0 || !string.IsNullOrEmpty(session.draft) || one.Key == desk.With) _ids.Add(one.Key);
        }
        _ids.Sort(Later);
        desk.Arrange(_ids);
        into.Clear();
        foreach (long id in desk.Order)
            if (Friend(id, out ChatFriend friend)) into.Add(friend);
    }

    private int Later(long one, long other)
    {
        SessionData a = _sessions[one], b = _sessions[other];
        if (a.isHaveUnReadMsg != b.isHaveUnReadMsg) return a.isHaveUnReadMsg ? -1 : 1;
        long timeA = Math.Max(a.lastTime, _localLast.TryGetValue(one, out long la) ? la : 0L);
        long timeB = Math.Max(b.lastTime, _localLast.TryGetValue(other, out long lb) ? lb : 0L);
        int order = timeB.CompareTo(timeA);
        return order != 0 ? order : one.CompareTo(other);
    }

    // The list of the game is as old as the last look at it in the lobby.
    internal void RefreshFriends()
    {
        if (Logic?.friend == null) return;
        double at = ThinkingClock.RealSeconds();
        if (at < _refreshAt) return;
        _refreshAt = at + Refresh;
        Logic.friend.RequestFriendListC2S();
    }

    internal static void Lines(SessionData session, List<ChatLine> into)
    {
        into.Clear();
        if (session?.messages == null) return;
        foreach (ChatMessage message in session.messages)
        {
            if (message == null) continue;
            var line = new ChatLine { Mine = message.fromMe, Text = message.msg ?? "", Time = message._FormatTime };
            if (message.Type == MessageType.EXPRESSION && int.TryParse(message.msg, out int id)) line.Expression = id;
            into.Add(line);
        }
    }

    // What came last, in one line.
    internal static string Last(SessionData session, bool theirs = false)
    {
        if (session?.messages == null) return "";
        for (int i = session.messages.Count - 1; i >= 0; i--)
        {
            ChatMessage message = session.messages[i];
            if (message == null || theirs && message.fromMe) continue;
            return message.Type == MessageType.EXPRESSION ? "[表情]" : FriendChatRules.Clean(message.msg, 60);
        }
        return "";
    }

    internal static int Limit
    {
        get
        {
            int limit = StaticGlobalData.FRIEND_CHAT_BYTES_LIMIT;
            return limit > 0 ? limit : 100;
        }
    }

    internal void Keep(long id, string draft)
    {
        if (id == 0L) return;
        SessionData session = Session(id);
        if (session != null) session.draft = draft;
    }

    internal string Draft(long id) => Session(id)?.draft ?? "";

    // The list the game checks every message with. It comes with the first page that is opened.
    internal void LoadWords()
    {
        if (DFAAlgorithm.IsValid() || _words && !_wordsCame) return;
        _words = true;
        _wordsCame = false;
        _wordsAt = ThinkingClock.RealSeconds();
        StaticConfigure.LoadSensitiveWords();
    }

    // Whether a message can go out now. Other windows of the game take that list away when they close.
    internal bool Ready(string text)
    {
        if (FriendChatRules.IsExpression(text) || DFAAlgorithm.IsValid()) return true;
        LoadWords();
        // Should it never come, the server still has its own.
        return ThinkingClock.RealSeconds() - _wordsAt >= WordsWithin;
    }

    // False if it has to wait a moment. The game says so itself then.
    internal bool Send(long id, string text)
    {
        if (id == 0L || !Possible || !FriendChatRules.CanSend(text) || !Friend(id, out _)) return false;
        double at = ThinkingClock.RealSeconds();
        if (at - _sentAt <= FriendChatRules.Between)
        {
            if (SimpleSingletonProvider<UIManager>.hasInstance) SimpleSingletonProvider<UIManager>.inst.systemTips?.ShowTips(1144);
            return false;
        }
        _sentAt = at;
        SessionData session = Logic.communicate.TryGetSessionByPlayerId(id);
        if (session == null) return false;
        _sessions[id] = session;
        if (!FriendChatRules.IsExpression(text)) text = text.DealSensitiveWord();
        long sent = Now;
        session.UpdateChatMsg(Me, id, text, sent);
        _localLast[id] = sent;
        Logic.communicate.RequestFriendSendMsgC2S(id, text);
        return true;
    }

    internal static List<CommunicateExpressionPack> Packs => Logic?.communicate?.GetSortedPackList() ?? EmptyPacks;

    internal static bool Starred(int pack) => Logic?.communicate != null && pack == Logic.communicate.COLLECTED_PACK_ID;

    internal static bool Pinned(int pack) => Logic?.communicate != null && Logic.communicate.IsTop(pack);

    internal static bool Fresh(int pack) => Logic?.communicate != null && Logic.communicate.IsPackShowRedPoint(pack);

    internal static void Pin(int pack)
    {
        if (Logic?.communicate != null) Logic.communicate.ChangeExpressionPackPinState(pack);
    }

    internal static void Seen(int pack)
    {
        if (Logic?.communicate != null && Fresh(pack)) Logic.communicate.RemovePackRedPoint(pack);
    }

    internal static string Title(int pack)
    {
        if (Starred(pack)) return 1300002.GetLocal(UIStringType.GUI);
        CharacterInfoConfigure who = pack.GetCharacterConfigure();
        return who == null ? "" : string.Format(1300001.GetLocal(UIStringType.GUI), who.NickID.GetLocal(UIStringType.Character));
    }

    internal static string Icon(int expression) => expression == 0 ? "" : expression.GetItemInfoConfigure()?.ShowIcon ?? "";

    // In the story and when a hero is tried out there is no time to keep to, and the game leaves the menu alone.
    internal static bool Returns => Logic?.room?.curRoomInfo is RoomInfo room && !room.IsCampaign() && !room.IsHeroTrial() && room.MapType != 10;

    // Whose turn it is. seat: -1 for a monster.
    internal static bool Turn(out string name, out int seat, out bool mine)
    {
        name = "";
        seat = -1;
        mine = false;
        BattlePlayerData now = Logic?.battle?.GetCurrentPlayer();
        if (now?.player == null || Logic?.account == null) return false;
        mine = Logic.account.IsSelf(now.player.Id);
        name = ColorNamePolicy.StripRichTags(now.characterType == CharacterType.Hero ? now.player.GetNick() ?? "" : CharacterHandle.GetCharacterName(now.player.characterConfig?.Id ?? 0, now.characterType) ?? "");
        for (int i = 0; i < PlayerPanelRows.All.Length; i++)
            if (PlayerPanelRows.All[i].Id == now.player.Id) seat = i;
        return name.Length > 0;
    }

    // The match is over.
    internal void Forget()
    {
        News.Forget();
        _sessions.Clear();
        _asked.Clear();
        _long.Clear();
        _localLast.Clear();
        Came = 0L;
        CameAt = double.NegativeInfinity;
        _lookAt = _refreshAt = _namesAt = 0d;
        _tries = 0;
        if (!_words) return;
        _words = _wordsCame = false;
        // The game gives back a list that has not come yet as well, and that fails. A window that needs it takes it
        // away by itself.
        if (StaticConfigure.SensitiveWords == null) return;
        UIManager windows = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
        if (ShownNativeWindows.Find<PlayerRenameWindow>(windows) == null && ShownNativeWindows.Find<ChatWindow>(windows) == null) StaticConfigure.UnloadSensitiveWords();
    }
}
