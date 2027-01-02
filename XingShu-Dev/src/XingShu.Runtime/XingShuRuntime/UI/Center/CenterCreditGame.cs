using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>The credit guard, as the page about it sees it. It is only there while the guard is.</summary>
internal sealed class CenterCreditGame : CenterCreditSource
{
    // In seconds. Nobody has answered yet, or it does not come by itself.
    private const double AskAgain = 6;

    private readonly CenterWorld _world;
    private double _asked;

    internal CenterCreditGame(CenterWorld world)
    {
        _world = world;
    }

    private static CreditGuardRuntime Guard => CreditGuardRuntime.Instance;

    // ── People ──

    internal override List<CenterPerson> People
    {
        get
        {
            var all = new List<CenterPerson>();
            foreach (CreditGuardRuntime.RoomPeerModel peer in Guard.ActivePeers)
            {
                CenterPerson who = Of(peer.UidStr, peer.PlainNick);
                who.Seat = peer.Seat;
                who.Figure = Known(peer.HeroId);
                who.Host = peer.IsHost;
                who.Credit.Me |= peer.IsSelf;
                all.Add(who);
            }
            all.Sort((a, b) => a.Seat.CompareTo(b.Seat));
            return all;
        }
    }

    private static CenterPerson Of(string id, string name)
    {
        var who = new CenterPerson { Id = id, Name = string.IsNullOrEmpty(name) ? "没有名字的玩家" : name };
        Fill(who);
        return who;
    }

    private static void Fill(CenterPerson who)
    {
        who.Credit.There = true;
        Guard.Rate(who.Credit, Number(who.Id));
        CreditGuardRuntime.CreditProfileModel known = Guard.GetCachedProfile(who.Id);
        if (known == null) return;
        who.Liked = known.LikedByMe;
        who.Quits = known.GiveUpCount;
        who.Likes = known.LikesCount;
        who.Blocks = known.BlacklistCount;
        who.Note = who.Credit.Note;
        who.Tags = known.TagsText.Replace(" · ", "，");
    }

    private static long Number(string id) => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : 0L;

    internal override CenterPerson Me
    {
        get
        {
            long me = Guard.LocalUid;
            if (me <= 0) return null;
            CenterPerson who = Of(me.ToString(CultureInfo.InvariantCulture), Guard.LocalNick);
            who.Credit.Me = true;
            who.Figure = Known(_world.UsualSitter);
            return who;
        }
    }

    private int Known(int figure) => _world.Sitters.Exists(sitter => sitter.Id == figure) ? figure : 0;

    internal override List<CenterMatch> Matches
    {
        get
        {
            var all = new List<CenterMatch>();
            foreach (CreditMatch match in Guard.Matches.All)
            {
                string map = match.Map.Length > 0 ? match.Map : "一局对战";
                var one = new CenterMatch { Title = map + (match.Won ? "，赢了" : "，输了"), When = CreditMatches.Ago(Now - match.Time) };
                foreach (CreditMate mate in match.Mates)
                {
                    CenterPerson who = Of(mate.Id, mate.Name);
                    who.Seat = mate.Seat;
                    who.Figure = Known(mate.Figure);
                    who.Past = match;
                    who.Gone = mate.Gone;
                    one.People.Add(who);
                }
                all.Add(one);
            }
            return all;
        }
    }

    private static long Now => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

    internal override List<CenterPerson> Looked
    {
        get
        {
            var all = new List<CenterPerson>();
            foreach (CreditMate mate in Guard.Matches.Looked)
            {
                CreditMatch met = Guard.Matches.With(mate.Id);
                CenterPerson who = Of(mate.Id, mate.Name);
                who.Looked = true;
                who.Figure = Known(met?.Mates.Find(one => one.Id == mate.Id).Figure ?? 0);
                // Somebody in the room is asked about because of the room.
                bool here = InRoomWith(mate.Id);
                who.Past = here ? null : met;
                who.Stranger = met == null && !here;
                all.Add(who);
            }
            return all;
        }
    }

    private static bool InRoomWith(string id)
    {
        foreach (CreditGuardRuntime.RoomPeerModel peer in Guard.ActivePeers) if (peer.UidStr == id) return true;
        return false;
    }

    internal override void LookUp(string id, Action<string> done) => Guard.LookUp(id, done);

    internal override void Renew(CenterPerson who)
    {
        Guard.EnsureActivePeersLoaded(who.Id);
        who.Credit = new PickPlayer { Me = who.Credit.Me };
        Fill(who);
    }

    internal override bool Before => !Guard.InRoom;
    internal override bool CanRemove => Guard.InRoom && Guard.IsRoomHost && Guard.InWaitRoom;
    internal override int LeastScore => Guard.MinCredit;
    internal override int MostQuits => Guard.MaxGiveUpRate;

    // ── Account ──

    internal override CenterAccount Account => CenterBindings.CreditAccount();
    internal override string SignInTrouble => Guard.SignInTrouble;
    internal override void SignIn() => Guard.StartDeviceLogin();
    internal override void CancelSignIn() => Guard.CancelDeviceLogin();

    internal override void Look(int part, bool anew)
    {
        CreditGuardRuntime guard = Guard;
        if (part == 0)
        {
            guard.EnsureActivePeersLoaded(guard.LocalUid > 0 ? guard.LocalUid.ToString(CultureInfo.InvariantCulture) : null);
            return;
        }
        if (part > 3)
        {
            var ids = new List<string>();
            if (part == 5) foreach (CreditMate mate in guard.Matches.Looked) ids.Add(mate.Id);
            else foreach (CreditMatch match in guard.Matches.All) foreach (CreditMate mate in match.Mates) if (!ids.Contains(mate.Id)) ids.Add(mate.Id);
            guard.EnsureLoaded(ids);
            return;
        }
        // The rooms stay where they are until somebody asks for others: one would press the wrong one.
        if (!anew && (part == 1 ? guard.FleetRooms != null : part == 2 ? guard.CurrentSquad != null : guard.BlacklistEntries != null)) return;
        double now = ThinkingClock.RealSeconds();
        if (!anew && now - _asked < AskAgain) return;
        _asked = now;
        if (part == 1) guard.RefreshFleetRooms();
        else if (part == 2) guard.PollSquadState();
        else guard.RefreshBlacklist();
    }

    // ── What can be done ──

    internal override void Like(CenterPerson who, Action<string> done) => Guard.LikePlayer(Number(who.Id), done, who.Past);
    internal override void Block(CenterPerson who, bool block, string note, Action<string> done) => Guard.SetBlacklisted(Number(who.Id), block, note ?? "", done);
    internal override void Report(CenterPerson who, string reason, string words, Action<string> done) => Guard.SubmitFeedback(Number(who.Id), who.Name, reason, words, done, who.Past);
    internal override void Remove(CenterPerson who, Action<string> done) => done(Guard.KickPeer(Number(who.Id)));
    internal override bool HasReplay(CenterPerson who) => who.Past != null || Guard.HasReplayWith(Number(who.Id));

    // ── Rooms ──

    internal override List<CenterTeam> Teams
    {
        get
        {
            IList<CreditGuardRuntime.FleetRoomModel> rooms = Guard.FleetRooms;
            if (rooms == null) return null;
            var all = new List<CenterTeam>();
            foreach (CreditGuardRuntime.FleetRoomModel room in rooms)
            {
                int map = Array.IndexOf(CreditGuardRuntime.FleetPveMapIds, room.MapId);
                string[] levels = CreditGuardRuntime.FleetDifficultyNames;
                all.Add(new CenterTeam
                {
                    Id = room.RoomId, Name = string.IsNullOrEmpty(room.RoomName) ? "没有名字的房间" : room.RoomName, Host = room.HostNick, HostId = room.HostUid,
                    Map = !string.IsNullOrEmpty(room.MapName) ? room.MapName : map >= 0 ? CreditGuardRuntime.FleetPveMapNames[map] : null,
                    Level = room.Mode == "PVE" && room.Difficulty >= 0 && room.Difficulty < levels.Length ? levels[room.Difficulty] : null,
                    People = room.PlayerCount, Most = room.MaxPlayers, LeastScore = room.MinCredit, MostQuits = (int)Math.Round(room.MaxGiveUpRate),
                    Average = (int)Math.Round(room.AvgCredit), Blocked = room.HasBlacklistedMember,
                    Barred = room.PlayerCount >= room.MaxPlayers ? "人已经满了" : room.Eligible ? null : string.IsNullOrEmpty(room.IneligibleReason) ? "不符合这间房的要求" : room.IneligibleReason,
                });
            }
            return all;
        }
    }

    internal override string TeamsTrouble => Guard.FleetRoomsTrouble;
    internal override void AskTeams(Action<string> done) => Guard.RefreshFleetRooms(done);
    internal override void Join(CenterTeam team, Action<string> done) => Guard.JoinFleetRoom(team.Id, done);

    internal override bool InRoom => Guard.InRoom;
    internal override bool Hosts => Guard.InRoom && Guard.IsRoomHost;
    internal override bool Offers => Guard.InRoom && Guard.HostingFleetRoom;
    internal override string OfferTrouble => Guard.FleetOfferTrouble;
    internal override string[] Maps => CreditGuardRuntime.FleetPveMapNames;
    internal override int Map
    {
        get => Array.IndexOf(CreditGuardRuntime.FleetPveMapIds, Guard.FleetMapId);
        set => Guard.FleetMapId = CreditGuardRuntime.FleetPveMapIds[value];
    }
    internal override string[] Levels
    {
        get
        {
            var levels = new string[Guard.FleetLevels];
            Array.Copy(CreditGuardRuntime.FleetDifficultyNames, levels, levels.Length);
            return levels;
        }
    }
    internal override int Level { get => Guard.FleetDifficulty; set => Guard.FleetDifficulty = value; }
    internal override void Offer(Action<string> done) => Guard.CreateHighCreditRoom(done: done);
    internal override void StopOffering() => Guard.StopHostingFleetRoom();

    // ── Following and the squad ──

    internal override string Follows
    {
        get
        {
            CreditGuardRuntime guard = Guard;
            if (!guard.AutoFollowActive) return null;
            string id = guard.AutoFollowHostUid;
            if (guard.FleetRooms != null)
                foreach (CreditGuardRuntime.FleetRoomModel room in guard.FleetRooms)
                    if (room.HostUid == id && !string.IsNullOrEmpty(room.HostNick)) return room.HostNick;
            if (guard.CurrentSquad != null)
                foreach (CreditGuardRuntime.SquadMemberModel mate in guard.CurrentSquad.Members)
                    if (mate.Uid == id && !string.IsNullOrEmpty(mate.Nick)) return mate.Nick;
            string name = guard.GetCachedProfile(id)?.Nick;
            return string.IsNullOrEmpty(name) ? id : name;
        }
    }

    internal override string FollowsId => Guard.AutoFollowActive ? Guard.AutoFollowHostUid : null;
    internal override string FollowTrouble => Guard.AutoFollowTrouble;
    internal override void Follow(string id, Action<string> done) => done(Guard.StartAutoFollowHost(id));
    internal override void StopFollowing() => Guard.StopAutoFollowHost();

    internal override CenterSquad Squad
    {
        get
        {
            CreditGuardRuntime.SquadModel squad = Guard.CurrentSquad;
            if (squad == null) return null;
            string me = Guard.LocalUid.ToString(CultureInfo.InvariantCulture);
            var now = new CenterSquad { Name = string.IsNullOrEmpty(squad.Title) ? "小队" : squad.Title, Code = squad.JoinCode, Most = Math.Max(squad.MaxMembers, squad.Members.Count), Leads = squad.LeaderUid == me };
            foreach (CreditGuardRuntime.SquadMemberModel mate in squad.Members)
            {
                bool own = mate.Uid == me;
                if (own) now.Ready = mate.Ready;
                now.Mates.Add(new CenterMate { Name = string.IsNullOrEmpty(mate.Nick) ? "没有名字的玩家" : mate.Nick, Leads = mate.IsLeader, Ready = mate.Ready, Me = own, Score = mate.Score });
            }
            return now;
        }
    }

    internal override void MakeSquad(Action<string> done) => Guard.CreateSquad(done: done);
    internal override void JoinSquad(string code, Action<string> done) => Guard.JoinSquadByCode(code, done);
    internal override void LeaveSquad() => Guard.LeaveSquad();
    internal override void SetReady(Action<string> done) => Guard.ToggleSquadReady(done);
    internal override void CallSquad(Action<string> done) => Guard.PublishSquadRoomToTeam(done);
    internal override void Copy(string text) => GUIUtility.systemCopyBuffer = text;

    // ── Blacklist ──

    internal override string BlockedTrouble => Guard.BlacklistTrouble;

    internal override List<CenterPerson> Blocked
    {
        get
        {
            IList<CreditGuardRuntime.BlacklistEntryModel> entries = Guard.BlacklistEntries;
            if (entries == null) return null;
            var all = new List<CenterPerson>();
            foreach (CreditGuardRuntime.BlacklistEntryModel entry in entries)
            {
                CenterPerson who = Of(entry.TargetUid, entry.TargetNick);
                who.Note = who.Credit.Note = entry.Note;
                who.Credit.Blacklisted = true;
                all.Add(who);
            }
            return all;
        }
    }
}
