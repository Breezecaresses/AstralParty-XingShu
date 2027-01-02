using System;
using System.Collections.Generic;
using System.Globalization;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities
{
    // With whom the last matches were, who has been looked up, and the likes after a match.
    internal sealed partial class CreditGuardRuntime
    {
        private const string PrefMatches = "XingShu_CreditMatches_";
        // In seconds. Somebody from an old match is not asked for as often as those in the room.
        private const double OldEnough = 600d, LookAtPraise = .4d;
        private const int AskAtOnce = 12, MostTrouble = 3;

        private readonly CreditLikes _likes = new CreditLikes();
        private CreditStickerView _stickers;
        private readonly List<UIBattleSettlement_Com_Item> _praiseItems = new List<UIBattleSettlement_Com_Item>();
        private readonly List<long> _praisedNow = new List<long>();
        private CreditMatches _matches;
        private long _matchesOf;
        private double _nextPraiseAt;
        private int _likeTrouble;
        private bool _likeAlong = true, _signed;

        // Whoever is praised in the game gets a like of XingShu along with that.
        internal bool LikeAlong
        {
            get => _likeAlong;
            set
            {
                if (_likeAlong == value) return;
                _likeAlong = value;
                XingShuConfigService.SetBool(XingShuConfigKeys.CreditGuardLikeAlong, value);
                XingShuConfigService.Save();
            }
        }

        internal string LocalNick => _localNick;

        // Those of the account that is playing now.
        internal CreditMatches Matches
        {
            get
            {
                long me = LocalUid;
                if (_matches != null && _matchesOf == me) return _matches;
                _matchesOf = me;
                return _matches = CreditMatches.Read(me > 0 ? PlayerPrefs.GetString(PrefMatches + me.ToString(CultureInfo.InvariantCulture), string.Empty) : string.Empty);
            }
        }

        private void KeepMatches()
        {
            if (_matches == null || _matchesOf <= 0) return;
            PlayerPrefs.SetString(PrefMatches + _matchesOf.ToString(CultureInfo.InvariantCulture), _matches.Write());
            PlayerPrefs.Save();
        }

        // Called with the own match only: neither for a replay nor for one that is watched.
        internal static void KeepMatch(party.protocol.GameFinishS2C finish, RoomInfo room, long me)
        {
            CreditGuardRuntime self = _instance;
            if (self == null || !self._enabled) return;
            var match = new CreditMatch
            {
                Replay = finish.ReplayId.Trim(), Room = finish.RoomId.ToString(CultureInfo.InvariantCulture), Time = finish.FinishTime,
                Map = SelectRoleMapNameHint.ResolveMapName(room.MapId) ?? string.Empty, Won = BallGreetingGame.Won(finish)
            };
            foreach (RoomPlayer player in room.Players)
            {
                if (player == null || player.IsBot || player.Id <= 0 || player.Id == me) continue;
                match.Mates.Add(new CreditMate
                {
                    Id = player.Id.ToString(CultureInfo.InvariantCulture), Name = StripRichTags(player.GetNick(false) ?? string.Empty),
                    // OffLine is only brought up to date together with the whole room.
                    Seat = player.Slot + 1, Figure = player.Hero?.HeroId ?? 0, Gone = player.Property?.Online != null ? !player.Property.Online.Value : player.OffLine
                });
            }
            // The same message a second time must not ask for everything again.
            if (self._likes.Match?.Replay != match.Replay)
            {
                self._likeTrouble = 0;
                self._likes.Begin(match.Mates.Count > 0 ? match : null);
            }
            self.Matches.Add(match);
            self.KeepMatches();
        }

        // Asks for some of them, those that have never been asked for first.
        internal void EnsureLoaded(List<string> uids)
        {
            double now = ThinkingClock.RealSeconds();
            if (_profileFetchInFlight || now < _nextProfileRetryAt || now - _lastProfileFetchAt < 2d) return;
            var needed = uids.FindAll(uid => !_profiles.ContainsKey(uid));
            if (needed.Count == 0) needed = uids.FindAll(uid => now - _profiles[uid].FetchedAt > OldEnough);
            if (needed.Count > AskAtOnce) needed.RemoveRange(AskAtOnce, needed.Count - AskAtOnce);
            if (needed.Count > 0) FetchProfiles(needed, manual: false);
        }

        internal void LookUp(string uid, Action<string> done)
        {
            bool signed = HasAuthToken;
            SendJsonRequest("POST", "/api/credit/profiles", new Dictionary<string, object> { ["uids"] = new List<string> { uid } }, requireAuth: false, (ok, code, text) =>
            {
                if (!ok)
                {
                    done(ExtractError(text, "没有查到，请稍后再试"));
                    return;
                }
                object found = null;
                if (BridgeJson.Parse(text) is Dictionary<string, object> root && root.TryGetValue("profiles", out object all) && all is Dictionary<string, object> map) map.TryGetValue(uid, out found);
                if (!(found is Dictionary<string, object> fields))
                {
                    done("没有查到，请稍后再试");
                    return;
                }
                CreditProfileModel known = ParseProfile(fields, ThinkingClock.RealSeconds(), signed);
                // A number that nobody has comes back with a full score as well.
                string name = known.Nick.Length > 0 ? known.Nick : Matches.With(uid)?.Mates.Find(mate => mate.Id == uid).Name ?? string.Empty;
                if (name.Length == 0 && known.RecordedMatches == 0 && known.LikesCount == 0 && known.BlacklistCount == 0)
                {
                    done("星枢没有这名玩家的记录，请核对编号");
                    return;
                }
                _profiles[uid] = known;
                Matches.Look(uid, name);
                KeepMatches();
                done(null);
            });
        }

        // ── Likes after a match ──

        private LikeStand StandOf(string uid)
        {
            CreditProfileModel known = GetCachedProfile(uid);
            return known == null || !known.Signed ? LikeStand.Unknown : known.BlacklistedByMe ? LikeStand.Blocked : known.LikedByMe ? LikeStand.Liked : LikeStand.Open;
        }

        // After everything else of the frame, so that the stickers are gone when a picture of the page is taken.
        private void LateUpdate()
        {
            if (_enabled) TickLikes(ThinkingClock.RealSeconds());
        }

        // Once there is a login, what was asked for without one is asked for again.
        private void NoticeLogin()
        {
            bool signed = HasAuthToken;
            if (signed && !_signed) foreach (CreditProfileModel known in _profiles.Values) if (!known.Signed) known.FetchedAt = double.MinValue;
            _signed = signed;
        }

        private void TickLikes(double now)
        {
            bool look = now >= _nextPraiseAt;
            if (look)
            {
                _nextPraiseAt = now + LookAtPraise;
                NoticeLogin();
            }
            CreditMatch match = _likes.Match;
            if (match == null || _likeTrouble >= MostTrouble)
            {
                _stickers?.Clear();
                return;
            }
            try
            {
                if (look)
                {
                    UIBattleSettlementPanel pages = PagesOf(match);
                    _praiseItems.Clear();
                    _likes.Pages(pages != null);
                    if (pages != null)
                    {
                        _praisedNow.Clear();
                        XingShuAutoPraise.Praised(pages, _praiseItems, _praisedNow);
                        foreach (long uid in _praisedNow) _likes.Praised(uid.ToString(CultureInfo.InvariantCulture));
                    }
                    (_stickers ??= new CreditStickerView(TakeBack)).Look(_praiseItems, XingShuAutoPraise.WhoIs);
                }
                while (_signed && _likes.Next(StandOf, _likeAlong, now, out int call) is string next)
                    LikePlayer(long.Parse(next, CultureInfo.InvariantCulture), wrong => _likes.Answer(match, next, call, wrong == null, ThinkingClock.RealSeconds()), match);
                int lost = _signed ? _likes.Lost(StandOf, _likeAlong, now) : 0;
                if (lost > 0) TellPlayer("有 " + lost + " 人的信誉赞没有送到，可以到信誉页的“前几局”里补");
                _stickers?.Tick(id => _signed ? _likes.Mark(id, StandOf, _likeAlong, now) : LikeMark.None, LikesOf, id => _likes.Left(id, now), now, SettlementScreenshot.Capturing);
            }
            catch (Exception ex)
            {
                _likeTrouble++;
                _stickers?.Clear();
                XingShuRuntimeHost.LogLifecycle("[XingShu CreditGuard] The likes after a match: " + ex);
            }
        }

        private void TakeBack(string uid) => _likes.TakeBack(uid, StandOf, _likeAlong, ThinkingClock.RealSeconds());

        // With the one that is on its way. 0 if it is not known.
        private int LikesOf(string uid)
        {
            CreditProfileModel known = GetCachedProfile(uid);
            return known == null ? 0 : known.LikesCount + (known.LikedByMe ? 0 : 1);
        }

        // The pages after this match, and not those of a replay.
        private UIBattleSettlementPanel PagesOf(CreditMatch match)
        {
            UIBattleSettlementPanel pages = StatsBoardSource.Settlement;
            if (pages == null || _currentRoomId.ToString(CultureInfo.InvariantCulture) != match.Room) return null;
            GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            return logic == null || logic.replay?.Session?.IsReplay == true || logic.watch?.PlayerIsWatcher() == true ? null : pages;
        }
    }
}
