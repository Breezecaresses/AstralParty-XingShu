using System;
using Core.Scene;
using GameLogic;
using Tools;
using XingShu.Spectator;

namespace XingShu.Truth
{
    // Runs on Unity's main thread before any queued mirror is consumed, including
    // when Hub is disconnected. Room ID alone is insufficient for same-room rematches.
    public static class HandSessionLifecycle
    {
        private static string _match;
        private static bool _observing;
        // The match that was there last, and what had been retired before it ended.
        private static string _lastMatch;
        private static long _retiredBefore;
        public static long RetiredMirrorEpoch { get; private set; }
#if XINGSHU_ANDROID_PREVIEW
        internal static long AndroidMatchEpoch { get; private set; }
#endif

        public static long ActiveRoomId()
        {
            try
            {
                var manager = SimpleSingletonProvider<GameLogicManager>.inst;
                var room = manager?.room?.curRoomInfo;
                var state = manager?.room?.roomController?.roomStateType;
                bool watching = manager?.watch?.PlayerIsWatcher() == true;
                bool battle = SimpleSingletonProvider<SceneManager>.inst?.currentType?.Value == SceneType.Battle;
                return room != null && room.Id > 0 && state == RoomStateType.RUNNING && (battle || watching) ? room.Id : 0;
            }
            catch { return 0; }
        }

        /// <summary>This game itself is watching others play.</summary>
        internal static bool Watching()
        {
            try { return SimpleSingletonProvider<GameLogicManager>.inst?.watch?.PlayerIsWatcher() == true; }
            catch { return false; }
        }

        /// <summary>This game shows a recording. It has the room of the match, with its number and its time.</summary>
        internal static bool Replaying()
        {
            try { return SimpleSingletonProvider<GameLogicManager>.inst?.replay?.Session?.IsReplay == true; }
            catch { return false; }
        }

        public static void Observe()
        {
            // Reset notifications synchronously reach UI observers. They must not
            // start another transition while either store is still being cleared.
            if (_observing) return;
            _observing = true;
            try
            {
                long roomId = ActiveRoomId();
                string token = null;
                bool dated = false;
                if (roomId > 0)
                {
                    var room = SimpleSingletonProvider<GameLogicManager>.inst.room.curRoomInfo;
                    token = roomId + "/" + room.info?.StartTime;
                    dated = room.info?.StartTime > 0;
                }
                if (token != _match || (token == null &&
                    (HandTruthSource.IsInSession || SpectatorStateStore.IsInSpectatorSession())))
                {
                    // An initial official watch snapshot may precede the scene transition.
                    bool initialWatch = _match == null && token != null &&
                        SpectatorStateStore.RoomId == roomId &&
                        SimpleSingletonProvider<GameLogicManager>.inst.watch.PlayerIsWatcher();
                    // Back in the same match after the game had lost its connection: its hands are not over.
                    bool resumed = _match == null && dated && token == _lastMatch && !Replaying();
                    if (_match != null)
                    {
                        _lastMatch = _match;
                        _retiredBefore = RetiredMirrorEpoch;
                    }
                    _match = token;
#if XINGSHU_ANDROID_PREVIEW
                    AndroidMatchEpoch++;
#endif
                    if (!initialWatch)
                    {
                        // Hands that were passed on may have ended before the match did.
                        if (!Watching())
                            RetiredMirrorEpoch = Math.Max(RetiredMirrorEpoch,
                                Math.Max(SpectatorStateStore.SpectatorSessionEpoch, SpectatorStateStore.LastRelayedEpoch));
                        HandTruthSource.ResetSession("MatchLifecycle");
                        SpectatorStateStore.Reset();
                    }
                    if (resumed) RetiredMirrorEpoch = _retiredBefore;
                }
            }
            finally { _observing = false; }
        }
    }
}
