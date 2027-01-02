using System;
using System.Collections.Generic;
using System.Threading;
using GameLogic;
using Tools;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShu.Spectator;
using XingShu.Transport;
using XingShu.Truth;
using XingShuRuntime.Utilities;
using S = XingShu.Runtime.CloudHandDiagnosticState;

// Standalone with the bridge client and the stores of the hands, both as they are: how the hands of the own
// spectating account come, how they end, and what is said afterwards. Only the game around them is made up.
internal static class HandsRelayTests
{
    private const long Self = 1001, Mate = 2002, Alt = 3003, Room = 71;
    private static readonly Launcher Hub = new Launcher();
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        XingShuBridgeClient.LogHandler = _ => { };
        SpectatorStateStore.OnSessionReset += () => _resets++;
        typeof(XingShuBridgeClient).GetField("_instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .SetValue(null, new XingShuBridgeClient(Hub));

        Match(Room, 100);
        Check(HandTruthSource.GetHandsHelpState() == S.HubDisconnected, "without the launcher that is the reason");
        XingShuBridgeClient.Instance.Start();
        Greet("\"feedback_form\"");
        Check(!XingShuBridgeClient.Instance.HubHasHandsGuide, "an older launcher has no guide");
        HandsGuideLink.Open();
        Check(UnityEngine.Application.Opened == "xingshu://mod/hand-monitor", "and shows the page of the module");
        Hang();
        Greet("\"feedback_form\",\"hands_guide\"");
        Check(XingShuBridgeClient.Instance.HubHasHandsGuide, "hands_guide is understood");
        HandsGuideLink.Open();
        Check(UnityEngine.Application.Opened == "xingshu://hands", "and the guide opens");

        Desk();
        Status();
        Ends();
        Watching();
        Versus();
        NewMatch();
        Gone();
        Again();
        Replay();
        XingShuBridgeClient.Instance.Stop();
        Console.WriteLine("PASS: " + _checks + " checks of the hands the launcher passes on");
    }

    private static int _resets;

    // What the ball on the desk is told and asks for, in the words that go over the line.
    private static void Desk()
    {
        XingShuBridgeClient client = XingShuBridgeClient.Instance;
        Check(!client.HubHasDeskBall, "this launcher has no ball");
        Hang();
        Greet("\"hands_guide\",\"desk_ball\"");
        Check(client.HubHasDeskBall && client.HubHasHandsGuide, "desk_ball is understood");
        Hub.Say("BALL_COMMAND", "{\"shown\":false,\"figure\":107,\"switches\":{\"game-speed\":true}}");
        BridgeEnvelope message = null;
        Until(() => client.TryTakeMainThreadMessage(out message) && message.messageType == BridgeProtocol.TypeBallCommand, "it asks for something");
        DeskBallOrder order = DeskBallOrder.Read(message.payload, _ => true, id => id == 107);
        Check(order.Shown == false && order.Figure == 107 && order.Switches.Count == 1 && order.Switches[0].Value, "and is understood");

        int[] ink = new int[256];
        for (int i = 0; i < ink.Length; i++) ink[i] = 0xFFFFFF;
        var sight = new DeskBallSight { Ready = true, X = .5f, Sits = 107, Ink = ink, Quick = new List<DeskSwitch> { new DeskSwitch { Id = "game-speed", Name = "加速", On = true } } };
        string line = BridgeJson.Serialize(BridgeEnvelope.Create(BridgeProtocol.TypeBallState, new DeskBallNews(BridgeProtocol.ProhibitedCredentialKeys).Tell(sight, false)));
        Check(line.Contains("\"ready\":true") && line.Contains("\"x\":0.5,") && line.Contains("\"quick\":[{\"id\":\"game-speed\",\"name\":\"加速\",\"on\":true}]"), "the state in words");
        Check(line.Contains("\"cells\":{\"id\":107,\"cells\":\"FFFFFF") && line.Length < 4000, "with the cells");
        Check(!line.Contains("generation") && !Array.Exists(BridgeProtocol.ProhibitedCredentialKeys, line.Contains), "without the words the launcher stops at");
    }

    private static void Status()
    {
        Check(HandTruthSource.GetHandsHelpState() == S.None, "nothing is known at first");
        Hub.Say("CLOUD_HAND_STATUS", "{\"roomId\":71,\"status\":\"signed_out\"}");
        Drain(1);
        Check(HandTruthSource.GetHandsHelpState() == S.Unbound, "signed out without a reason");
        Hub.Say("CLOUD_HAND_STATUS", "{\"roomId\":71,\"status\":\"signed_out\",\"reason\":\"expired\"}");
        Drain(1);
        Check(HandTruthSource.GetHandsHelpState() == S.LoginExpired, "the login has expired");
        Hub.Say("CLOUD_HAND_STATUS", "{\"roomId\":71,\"status\":\"busy\"}");
        Drain(1);
        Check(HandTruthSource.GetHandsHelpState() == S.Busy, "the public accounts are all in use");
    }

    private static void Ends()
    {
        End(71);
        Check(!HandTruthSource.OwnAltLost, "an end without any hands before it says nothing");
        Check(Mirror(71, 500, 1, 11, 12), "the hands of the own account are taken");
        Check(Seen(11, 12) && HandTruthSource.CurrentMode == HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR, "and shown");
        Check(HandTruthSource.GetHandsHelpState() == S.Ready, "nothing is in the way then, whatever the cloud says");

        End(72);
        Check(Seen(11, 12) && !HandTruthSource.OwnAltLost, "the end of another room leaves them");
        Hub.Say("HAND_TRUTH_MIRROR_END", "{}");
        Drain(1);
        Check(Seen(11, 12), "and so does one without a room");

        int resets = _resets;
        HandCardDisplayManager.Refreshed = 0;
        End(71);
        Check(Blind && !SpectatorStateStore.IsInSpectatorSession() && !HandTruthSource.IsInSession, "the end of this room clears them");
        Check(HandTruthSource.OwnAltLost && HandTruthSource.GetHandsHelpState() == S.OwnAltLost, "the own account has gone");
        Check(HandCardDisplayManager.Refreshed == 1 && _resets == resets, "the display looks again, but does not start a new match");
        End(71);
        Check(HandCardDisplayManager.Refreshed == 1, "a second end changes nothing");

        // The display starts over in the middle of the match. The reason stays.
        HandTruthSource.ResetSession("PVERoomChanged:Room=71");
        Check(HandTruthSource.OwnAltLost, "it is still the same match");

        Hub.Say("CLOUD_HAND_STATUS", "{\"roomId\":71,\"status\":\"signed_out\",\"reason\":\"expired\"}");
        Drain(1);
        Check(HandTruthSource.GetHandsHelpState() == S.LoginExpired, "an expired login comes first");
        Check(Cloud(21) && Seen(21), "hands from the cloud take over");
        Check(!HandTruthSource.OwnAltLost && HandTruthSource.GetHandsHelpState() == S.Ready, "and nobody misses the own account");

        Check(Mirror(71, 500, 2, 13) && Seen(13), "the same session may come back");
        End(71);
        Check(Seen(21), "the cloud hands are still there when it goes");
        Check(HandTruthSource.OwnAltLost && HandTruthSource.GetHandsHelpState() == S.Ready, "so there is nothing to tell");
        HandTruthSource.ResetSession("PVERoomChanged:Room=71");
        Check(Seen(21), "not even when the display starts over");
        Check(Mirror(71, 501, 1, 14) && Seen(14) && !HandTruthSource.OwnAltLost, "the own account is back");
        End(71);
    }

    private static void Watching()
    {
        SpectatorStateStore.Reset();
        HandTruthSource.ResetSession("MatchLifecycle");
        Game.watch.Watching = true;
        SpectatorStateStore.RecordJoin(71, 900);
        SpectatorStateStore.RecordSnapshot(Hands(71, 900, 1, 31));
        End(71);
        Check(Seen(31) && SpectatorStateStore.IsInSpectatorSession(), "what this game watches itself is never cleared");
        Check(!Mirror(71, 901, 1, 32) && Seen(31), "nor replaced by what another game saw");
        // The session of its own starts while the hands of another one are still there.
        Game.watch.Watching = false;
        SpectatorStateStore.Reset();
        Check(Mirror(71, 902, 1, 33), "hands of the own account before watching");
        Game.watch.Watching = true;
        SpectatorStateStore.RecordJoin(71, 903);
        SpectatorStateStore.RecordSnapshot(Hands(71, 903, 1, 34));
        End(71);
        Check(Seen(34), "a join of its own takes the store over");
        Game.watch.Watching = false;
        SpectatorStateStore.Reset();
        HandTruthSource.ResetSession("MatchLifecycle");
    }

    private static void Versus()
    {
        HandCardDisplayManager.Pve = false;
        Check(!XingShuBridgeClient.Instance.HandleHandTruthMirror(Envelope(71, 910, 1, 41), out string why) && why.Contains("co-op"),
            "in a versus match they are refused: " + why);
        Check(!SpectatorStateStore.IsInSpectatorSession() && !HandTruthSource.IsInSession && Blind, "and the game does not take itself for a spectator");
        // Watching a versus match does not go through the launcher at all.
        SpectatorStateStore.RecordJoin(71, 911);
        SpectatorStateStore.RecordSnapshot(Hands(71, 911, 1, 42));
        Check(Seen(42), "somebody who watches a versus match still sees the hands");
        SpectatorStateStore.Reset();
        HandCardDisplayManager.Pve = true;
        Check(!XingShuBridgeClient.Instance.HandleHandTruthMirror(Envelope(99, 912, 1, 43), out why) && why.Contains("Room ID"), "another room is refused as before");
    }

    private static void NewMatch()
    {
        Check(Mirror(71, 920, 1, 51), "a match with the own account");
        End(71);
        Check(HandTruthSource.OwnAltLost, "which goes");
        Match(Room, 200);
        Check(!HandTruthSource.OwnAltLost, "the next match in the same room starts without that");
        Check(!Mirror(71, 920, 2, 52), "and refuses what is left of the last one");
        Check(Mirror(71, 921, 1, 53), "but takes the new session");
        End(71);
        Game.room.roomController.roomStateType = RoomStateType.SETTLEMENT;
        HandSessionLifecycle.Observe();
        Check(!HandTruthSource.OwnAltLost, "the end of the match ends it too");
        Match(Room, 300);
    }

    // The connection ends on a thread of its own. The hands go with the next look of the main thread.
    private static void Gone()
    {
        Check(Mirror(71, 930, 1, 61) && Seen(61), "hands before the launcher closes");
        Hang();
        Check(Seen(61), "no other thread touches them");
        Drain(1);
        Check(Blind && !SpectatorStateStore.IsInSpectatorSession(), "they end without the launcher");
        Check(!HandTruthSource.OwnAltLost && HandTruthSource.GetHandsHelpState() == S.HubDisconnected, "and the launcher is the reason");
        Greet("\"hands_guide\"");
        Check(Mirror(71, 930, 1, 62) && Seen(62), "the next launcher can begin with the same session");
        End(71);

        SpectatorStateStore.RecordJoin(71, 940);
        SpectatorStateStore.RecordSnapshot(Hands(71, 940, 1, 63));
        Hang();
        Drain(1);
        Check(Seen(63), "watching needs no launcher");
        SpectatorStateStore.Reset();
    }

    // The launcher gives the last hands once more, as they were, to a game that may have lost them.
    private static void Again()
    {
        Greet("\"hands_guide\"");
        Match(Room, 400);
        Check(Mirror(71, 950, 7, 71) && Seen(71), "hands before the connection is lost");
        Check(!Mirror(71, 950, 7, 71) && Seen(71), "the same ones once more change nothing while they are there");
        Hang();
        // The next attempt fails before the main thread has looked.
        Thread.Sleep(1200);
        Drain(1);
        Check(Blind, "they go with the launcher");
        Greet("\"hands_guide\"");
        Check(Mirror(71, 950, 7, 71) && Seen(71), "the very same ones are taken again after that");
        End(71);
        Check(Mirror(71, 950, 7, 71) && Seen(71), "and after an end");

        // They came before this game was in the match, and were refused.
        End(71);
        HandCardDisplayManager.Pve = false;
        Check(!Mirror(71, 951, 3, 72) && Blind, "too early");
        HandCardDisplayManager.Pve = true;
        Check(Mirror(71, 951, 3, 72) && Seen(72), "once it is a co-op match they are taken");

        // The game itself loses its connection and comes back into the match.
        SimpleSingletonProvider<Core.Scene.SceneManager>.inst.currentType.Value = Core.Scene.SceneType.Home;
        HandSessionLifecycle.Observe();
        Check(Blind && !Mirror(71, 951, 3, 72), "not while it is outside");
        HandSessionLifecycle.Observe();
        Match(Room, 400);
        Check(Mirror(71, 951, 3, 72) && Seen(72), "back in the same match the same hands are taken");
        Match(Room, 500);
        Check(Blind && !Mirror(71, 951, 4, 73), "but not in the next one");
    }

    // A replay has the room, the number and the time of the match it shows, and nobody can do anything about its hands.
    private static void Replay()
    {
        Match(Room, 600);
        Check(Mirror(71, 960, 1, 81), "the match itself");
        Game.room.roomController.roomStateType = RoomStateType.SETTLEMENT;
        HandSessionLifecycle.Observe();
        Game.replay.Session.IsReplay = true;
        Match(Room, 600);
        Check(HandTruthSource.GetHandsHelpState() == S.Replay && !HandsHelp.For(S.Replay, false).HasTag && !HandsHelp.For(S.Replay, true).HasTag, "no tag, whatever the launcher does");
        Check(!Mirror(71, 960, 1, 81) && !Mirror(71, 961, 1, 82) && Blind, "nothing that is passed on belongs into it");
        Check(!Cloud(83) && Blind, "nor what the cloud sees");
        Hang();
        Drain(1);
        Check(HandTruthSource.GetHandsHelpState() == S.Replay, "without the launcher it is a replay as well");
        Game.replay.Session.IsReplay = false;

        Match(Room, 700);
        Check(HandTruthSource.GetHandsHelpState() == S.HubDisconnected, "in a match of one's own the launcher is missed");
        Game.watch.Watching = true;
        Check(!HandsHelp.For(HandTruthSource.GetHandsHelpState(), false).HasTag, "but not while watching, not even before the first hands");
        Game.watch.Watching = false;
        Greet("\"hands_guide\"");
    }

    // ── the match ──

    private static GameLogicManager Game => SimpleSingletonProvider<GameLogicManager>.inst;

    private static void Match(long room, long started)
    {
        SimpleSingletonProvider<Core.Scene.SceneManager>.inst.currentType.Value = Core.Scene.SceneType.Battle;
        Game.room.curRoomInfo = new RoomInfo { Id = room, info = new Info { StartTime = started } };
        Game.room.curRoomInfo.Players.Add(new Player { Id = Self });
        Game.room.curRoomInfo.Players.Add(new Player { Id = Mate });
        Game.room.roomController.roomStateType = RoomStateType.RUNNING;
        HandSessionLifecycle.Observe();
    }

    private static bool Blind => !HandTruthSource.TryGetTeammateMirrorHand(Room, Mate, out _);

    private static bool Seen(params int[] cards) =>
        HandTruthSource.TryGetTeammateMirrorHand(Room, Mate, out IReadOnlyList<int> hand) && string.Join(",", hand) == string.Join(",", cards);

    // ── the launcher ──

    private static SpectatorHandPayload Hands(long room, long epoch, long sequence, params int[] cards) => new SpectatorHandPayload(
        room, epoch, Alt, sequence, Mate, cards, roomPlayers: new Dictionary<string, PlayerHandSummary>
        {
            ["1001"] = new PlayerHandSummary(Self, new[] { 1 }), ["2002"] = new PlayerHandSummary(Mate, cards)
        });

    private static BridgeEnvelope Envelope(long room, long epoch, long sequence, params int[] cards) =>
        BridgeEnvelope.Create(BridgeProtocol.TypeHandTruthMirror, Hands(room, epoch, sequence, cards));

    private static bool Mirror(long room, long epoch, long sequence, params int[] cards)
    {
        Hub.Lines.Add(BridgeJson.Serialize(Envelope(room, epoch, sequence, cards)));
        return Drain(1);
    }

    private static bool Cloud(params int[] cards)
    {
        XingShuBridgeClient.Instance.PublishRuntimeMatchContext(71, true, true, Self);
        XingShuBridgeClient.Instance.PublishRuntimeMatchContext(71, true, true, Self);
        SpectatorHandPayload hands = Hands(71, 1, 1, cards);
        hands.playerId = Self;
        hands.sourcePlatform = "CLOUD_OFFICIAL";
        return XingShuBridgeClient.Instance.HandleHandTruthMirror(BridgeEnvelope.Create(BridgeProtocol.TypeHandTruthMirror, hands));
    }

    private static void End(long room)
    {
        Hub.Say("HAND_TRUTH_MIRROR_END", "{\"roomId\":" + room + "}");
        Drain(1);
    }

    private static void Greet(string can)
    {
        Hub.Open = true;
        Hub.Say("HELLO_ACK", "{\"status\":\"ACCEPTED\",\"protocolVersion\":\"0.1\",\"capabilities\":[" + can + "]}");
        Until(() => XingShuBridgeClient.Instance.IsHandshakeComplete, "the launcher answers");
    }

    // Until the message of the client itself is there, which is the last thing it does with a lost launcher.
    private static void Hang()
    {
        Hub.Open = false;
        Hub.Lines.Add(null);
        Until(() => !XingShuBridgeClient.Instance.IsHandshakeComplete, "the launcher is gone");
        Thread.Sleep(50);
    }

    // As XingShuRuntimeHost does on the main thread.
    private static bool Drain(int count)
    {
        bool taken = false;
        while (count > 0)
        {
            BridgeEnvelope message = null;
            Until(() => XingShuBridgeClient.Instance.TryTakeMainThreadMessage(out message), "a message arrives");
            if (message.messageType == XingShuBridgeClient.LinkLost) XingShuBridgeClient.Instance.HandleLinkLost();
            else if (message.messageType == BridgeProtocol.TypeHandTruthMirror) taken = XingShuBridgeClient.Instance.HandleHandTruthMirror(message);
            else if (message.messageType == BridgeProtocol.TypeHandTruthMirrorEnd) XingShuBridgeClient.Instance.HandleHandTruthMirrorEnd(message);
            else if (message.messageType == BridgeProtocol.TypeCloudHandStatus) XingShuBridgeClient.Instance.HandleCloudHandStatus(message);
            // One launcher after another leaves its farewell in front of what is awaited here.
            if (message.messageType != XingShuBridgeClient.LinkLost || !Hub.Open) count--;
        }
        return taken;
    }

    private static void Until(Func<bool> done, string what)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(15);
        while (!done())
        {
            if (DateTime.UtcNow > end) throw new Exception("waited in vain: " + what);
            Thread.Sleep(1);
        }
    }

    private sealed class Launcher : IXingShuTransport
    {
        internal readonly System.Collections.Concurrent.BlockingCollection<string> Lines = new System.Collections.Concurrent.BlockingCollection<string>();
        internal volatile bool Open;
        public bool IsConnected => Open;

        internal void Say(string type, string payload) =>
            Lines.Add("{\"protocolVersion\":\"0.1\",\"messageType\":\"" + type + "\",\"requestId\":\"r\",\"timestamp\":1,\"payload\":" + payload + "}");

        public void Connect(string target, int timeoutMs) { if (!Open) throw new TimeoutException(); }
        public void WriteFrame(byte[] frame, int offset, int count) { }
        public string ReadLine(int timeoutMs) => ReadLine();
        public string ReadLine()
        {
            string line;
            while (!Lines.TryTake(out line, 20))
                if (!XingShuBridgeClient.Instance.IsRunning) return null;
            return line;
        }
        public void Disconnect() { }
        public void Dispose() { }
    }
}

// The game and the rest of the runtime, as far as these files reach.
namespace UnityEngine
{
    public enum RuntimePlatform { WindowsPlayer, Android }
    public static class Application
    {
        internal static string Opened;
        public static string identifier => "";
        public static string dataPath => "";
        public static string version => "0";
        public static RuntimePlatform platform => RuntimePlatform.WindowsPlayer;
        public static void OpenURL(string url) { Opened = url; }
    }
    public static class Debug { public static void Log(object _) { } public static void LogWarning(object _) { } }
}
namespace Tools
{
    public static class SimpleSingletonProvider<T> where T : new() { public static T inst = new T(); public static bool hasInstance => true; }
}
namespace Core.Scene
{
    public enum SceneType { Home, Battle }
    public class CurrentScene { public SceneType Value; }
    public class SceneManager { public CurrentScene currentType = new CurrentScene(); }
}
namespace GameLogic
{
    public enum RoomStateType { RUNNING, SETTLEMENT }
    public enum CharacterType { Hero, Monster }
    public class Info { public long StartTime; }
    public class Player { public long Id; public bool IsBot; public int Slot; public string GetNick() => ""; }
    public class RoomInfo { public long Id; public int Round; public Info info; public List<Player> Players = new List<Player>(); public bool IsPVE() => true; }
    public class Controller { public RoomStateType roomStateType; }
    public class RoomLogic { public RoomInfo curRoomInfo; public Controller roomController = new Controller(); }
    public class Watch { public bool Watching; public bool PlayerIsWatcher() => Watching; }
    public class Session { public bool IsReplay; }
    public class ReplayLogic { public Session Session = new Session(); }
    public class AccountLogic { public bool IsSelf(long id) => id == 1001; public long GetPlayerID() => 1001; }
    public class CardConfig { public int Id; }
    public class HandCard { public int CardId; public CardConfig Config; }
    public class CardContainer { public List<HandCard> _HandCards; public int CardCount; }
    public class BattlePlayerData { public Player player; public CharacterType characterType; public CardContainer cardContainer; }
    public class BattleLogic { public List<BattlePlayerData> PlayerDatas; public BattlePlayerData GetSelfPlayerData() => null; }
    public class GameLogicManager
    {
        public RoomLogic room = new RoomLogic();
        public Watch watch = new Watch();
        public ReplayLogic replay = new ReplayLogic();
        public AccountLogic account = new AccountLogic();
        public BattleLogic battle = new BattleLogic();
    }
}
namespace XingShu.Platform
{
    public class PlatformProfile
    {
        public string platformId, bundleRelativePath, gameRuntimeDllSha256;
        public static List<PlatformProfile> GetDefaultProfiles() => null;
        public static void Serialize(object _, System.Text.StringBuilder to) { }
    }
}
namespace XingShu.Runtime
{
    public class XingShuRuntimeHost
    {
        public static readonly XingShuRuntimeHost Instance = null;
        public const string RuntimeVersion = "test";
        public static long CurrentLocalPlayerId => 1001;
        public static void LogLifecycle(string _) { }
        public void EvaluateAndPublishMatchContext(bool force = false) { }
    }
}
namespace XingShuRuntime.Utilities
{
    public class TrackedPlayerHand { }
    public static class HandCardDisplayManager
    {
        internal static bool Pve = true;
        internal static int Refreshed;
        public static bool OverlayRenderDirty { get; set; }
        public static bool IsPVEMode() => Pve;
        public static void MarkOverlayDirty(string _) { }
        public static void RefreshAllWidgets() { Refreshed++; }
    }
}
