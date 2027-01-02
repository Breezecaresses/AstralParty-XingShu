using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>Somebody whose credit is known, or being asked for: from the room, or from the own blacklist.</summary>
internal sealed class CenterPerson
{
    internal string Id, Name;
    // From 1 on, as the game numbers them, 0 if it does not. Figure is the number of the character, 0 for none yet.
    internal int Seat, Figure;
    internal bool Host, Liked;
    // The same facts and the same rules as on the tabs where everybody picks a character.
    internal PickPlayer Credit = new PickPlayer();
    internal int Quits, Likes, Blocks;
    internal string Tags, Note;
    // The match it is about, if it is somebody from one of the last ones. Gone: was not there any more when it ended.
    internal CreditMatch Past;
    internal bool Gone;
    // Looked up by number. Stranger: and there has been no match with this one.
    internal bool Looked, Stranger;

    // The same one can have been in several matches.
    internal string Key => Past == null || Looked ? Id : Id + "@" + Past.Replay;
}

/// <summary>One of the last matches, with the others who have played it.</summary>
internal sealed class CenterMatch
{
    internal string Title, When;
    internal List<CenterPerson> People = new List<CenterPerson>();
}

/// <summary>A room that looks for people of good credit.</summary>
internal sealed class CenterTeam
{
    internal string Id, Name, Host, HostId, Map, Level;
    internal int People, Most, LeastScore, MostQuits, Average;
    // Why one cannot get in, null if one can.
    internal string Barred;
    // Somebody is in there whom the player has blocked.
    internal bool Blocked;
}

/// <summary>People who go from room to room together.</summary>
internal sealed class CenterSquad
{
    internal string Name, Code;
    internal int Most;
    internal bool Leads, Ready;
    internal List<CenterMate> Mates = new List<CenterMate>();
}

internal sealed class CenterMate
{
    internal string Name;
    internal bool Leads, Ready, Me;
    internal int Score;
}

// Shared: signed in by the launcher or by the phone, which the game cannot sign out.
internal enum CenterAccount { SignedOut, Waiting, Own, Shared }

/// <summary>
/// The credit of the players, as its page sees it. Whatever takes a while says at the end what went wrong, or null.
/// </summary>
internal abstract class CenterCreditSource
{
    // The people of the room, or of the last one (Before).
    internal abstract List<CenterPerson> People { get; }
    internal abstract bool Before { get; }
    // The player, in a room or not. Null while nobody has signed in to the game.
    internal abstract CenterPerson Me { get; }
    // The newest one first.
    internal abstract List<CenterMatch> Matches { get; }
    // Who has been looked up lately, the last one first.
    internal abstract List<CenterPerson> Looked { get; }
    internal abstract void LookUp(string id, Action<string> done);
    // Somebody who is not among them any more, with what is known now.
    internal abstract void Renew(CenterPerson who);
    // The player is the host and the match has not begun.
    internal abstract bool CanRemove { get; }
    internal abstract int LeastScore { get; }
    internal abstract int MostQuits { get; }

    internal abstract CenterAccount Account { get; }
    // Why it did not work the last time.
    internal abstract string SignInTrouble { get; }
    // Opens the page for it again while it waits.
    internal abstract void SignIn();
    internal abstract void CancelSignIn();

    // Asks for what is missing. Part: 0 the people, 1 the rooms, 2 the squad, 3 the blacklist, 4 the last matches,
    // 5 who has been looked up. Anew: it has just been opened.
    internal abstract void Look(int part, bool anew);

    internal abstract void Like(CenterPerson who, Action<string> done);
    // With the reason. Whoever is blocked already gets a new one.
    internal abstract void Block(CenterPerson who, bool block, string note, Action<string> done);
    internal abstract void Report(CenterPerson who, string reason, string words, Action<string> done);
    internal abstract void Remove(CenterPerson who, Action<string> done);
    // There is a match with this one, so its replay goes along with what is reported.
    internal abstract bool HasReplay(CenterPerson who);

    // Null as long as nobody has answered. Trouble: why not.
    internal abstract List<CenterTeam> Teams { get; }
    internal abstract string TeamsTrouble { get; }
    internal abstract void AskTeams(Action<string> done);
    internal abstract void Join(CenterTeam team, Action<string> done);

    internal abstract bool InRoom { get; }
    internal abstract bool Hosts { get; }
    // The own room can be seen by others.
    internal abstract bool Offers { get; }
    // Why the others cannot see it for now. It is tried again by itself.
    internal abstract string OfferTrouble { get; }
    internal abstract string[] Maps { get; }
    internal abstract int Map { get; set; }
    internal abstract string[] Levels { get; }
    internal abstract int Level { get; set; }
    // Makes a room, or offers the one the player is the host of.
    internal abstract void Offer(Action<string> done);
    internal abstract void StopOffering();

    // The name of whom is followed, or the number as long as that is not known. Null for nobody. And what stopped that the last time.
    internal abstract string Follows { get; }
    internal abstract string FollowsId { get; }
    internal abstract string FollowTrouble { get; }
    internal abstract void Follow(string id, Action<string> done);
    internal abstract void StopFollowing();

    internal abstract CenterSquad Squad { get; }
    internal abstract void MakeSquad(Action<string> done);
    internal abstract void JoinSquad(string code, Action<string> done);
    internal abstract void LeaveSquad();
    internal abstract void SetReady(Action<string> done);
    internal abstract void CallSquad(Action<string> done);
    internal abstract void Copy(string text);

    // Null as long as nobody has answered. Trouble: why not.
    internal abstract List<CenterPerson> Blocked { get; }
    internal abstract string BlockedTrouble { get; }
}
