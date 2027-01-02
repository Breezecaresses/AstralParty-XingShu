using System;
using System.Collections.Generic;
using Core;
using GameLogic;
using Tools;
using UI;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Ball;

/// <summary>Who can sit in the ball: the characters and monsters of the game's gallery, each with its own little figure.</summary>
internal static class BallFigures
{
    private const double AskAgain = 5, LookAgain = 10, LogInAgain = 1;
    private const int MaxRetries = 3;
    // The large monsters have a picture with the card around it. The one without is drawn like all others.
    private const string OnCard = "UT_Item_PlayerPhoto_Boss_03", WithoutCard = "UT_AccountHeadShot_Boss_03";

    private static readonly List<BallSitter> Entries = new List<BallSitter>();
    private static readonly Dictionary<int, BallSitter> ById = new Dictionary<int, BallSitter>();
    private static readonly Dictionary<int, BallFigure> Figures = new Dictionary<int, BallFigure>();
    private static readonly Dictionary<int, double> Asked = new Dictionary<int, double>();
    private static readonly Dictionary<int, int> Retries = new Dictionary<int, int>();
    private static double _lookedAt = -LookAgain;
    private static bool _chosenLoaded, _usualLoaded, _starterLoaded;
    private static int _chosenCached, _usualCached, _starterCached;
    // A page full of them would make the game wait if they were all read in the same moment.
    private const int MostAtOnce = 3;
    private static int _askedIn = -1, _askedNow;

    /// <summary>The characters first, then the monsters. Empty until the game has read its tables.</summary>
    internal static List<BallSitter> All
    {
        get
        {
            if (Entries.Count == 0) Fill();
            return Entries;
        }
    }

    internal static BallSitter Find(int id) => All.Count > 0 && ById.TryGetValue(id, out BallSitter entry) ? entry : null;

    private static void Fill()
    {
        try
        {
            // The language comes after all tables. Without it nobody has a name.
            if (GameSettings.languageType == LanguageType.None) return;
            if (StaticConfigure.Character?.InfoDict == null || StaticConfigure.Monster?.InfoDict == null) return;
            var seen = new HashSet<string>();
            foreach (KeyValuePair<int, CharacterInfoConfigure> one in StaticConfigure.Character.InfoDict)
                if (one.Value != null && one.Value.IsGalleryShow) Add(one.Key, false, one.Value.CharacterMap);
            Entries.Sort(ByNumber);
            int heroes = Entries.Count;
            foreach (KeyValuePair<int, MonsterInfoConfigure> one in StaticConfigure.Monster.InfoDict)
                if (one.Value != null && one.Value.IsGalleryShow) Add(one.Key, true, one.Value.CharacterMap);
            Entries.Sort(heroes, Entries.Count - heroes, Comparer<BallSitter>.Create(ByNumber));
            // Many monsters differ in their numbers only.
            Entries.RemoveAll(entry => !seen.Add(entry.Picture));
            foreach (BallSitter entry in Entries)
            {
                entry.Name = NameOf(entry);
                ById[entry.Id] = entry;
            }
            _starterLoaded = false;
        }
        catch (Exception)
        {
            // The tables are not there yet.
            Entries.Clear();
            ById.Clear();
            _starterLoaded = false;
        }
    }

    private static int ByNumber(BallSitter a, BallSitter b) => a.Id.CompareTo(b.Id);

    private static void Add(int id, bool monster, string picture)
    {
        if (string.IsNullOrEmpty(picture)) return;
        Entries.Add(new BallSitter { Id = id, Monster = monster, Picture = picture.Replace(OnCard, WithoutCard) });
    }

    private static string NameOf(BallSitter entry)
    {
        if (!entry.Monster) return GameTextResolver.GetHeroName(entry.Id);
        string name = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(StaticConfigure.Monster.InfoDict[entry.Id].NameID, UIStringType.Monster));
        return string.IsNullOrEmpty(name) ? "怪物" + entry.Id : name;
    }

    /// <summary>Its figure, or null as long as the game loads the picture. Ask again later.</summary>
    internal static BallFigure Get(int id)
    {
        if (Figures.TryGetValue(id, out BallFigure figure)) return figure;
        BallSitter entry = Find(id);
        if (entry == null) return null;
        try
        {
            if (!Asked.ContainsKey(id))
            {
                int frame = UnityEngine.Time.frameCount;
                if (_askedIn != frame) _askedNow = 0;
                _askedIn = frame;
                if (++_askedNow > MostAtOnce) return null;
            }
            int[] ink = PlayerHeadFigure.Get(entry.Picture);
            if (ink != null && ink.Length >= BallFigure.Side * BallFigure.Side) return Figures[id] = new BallFigure(id, ink);
            // It may have been asked for before the game was ready to give it.
            double now = ThinkingClock.RealSeconds();
            if (!Asked.TryGetValue(id, out double asked))
            {
                Asked[id] = now;
            }
            else if (now - asked > AskAgain)
            {
                Retries.TryGetValue(id, out int tries);
                if (tries < MaxRetries)
                {
                    Retries[id] = tries + 1;
                    Asked[id] = now;
                    PlayerHeadFigure.Forget(entry.Picture);
                }
            }
        }
        catch (Exception)
        {
            // Without a picture the ball is there all the same.
        }
        return null;
    }

    // ── Who sits in it ──

    /// <summary>What the player has chosen, or 0 for the character they play most.</summary>
    internal static int Chosen
    {
        get
        {
            if (!_chosenLoaded)
            {
                _chosenCached = XingShuConfigService.GetInt(XingShuConfigKeys.AssistFigure, XingShuConfigKeys.AssistFigureDefault);
                _chosenLoaded = true;
            }
            return _chosenCached;
        }
        set
        {
            if (Chosen == value) return;
            _chosenCached = value;
            _chosenLoaded = true;
            XingShuConfigService.SetInt(XingShuConfigKeys.AssistFigure, value);
            XingShuConfigService.Save();
        }
    }

    internal static int Now
    {
        get
        {
            int chosen = Chosen;
            return chosen > 0 && Find(chosen) != null ? chosen : Usual;
        }
    }

    /// <summary>The character played most. It is remembered, as it is only known once the player has logged in.</summary>
    internal static int Usual
    {
        get
        {
            if (!_usualLoaded)
            {
                _usualCached = XingShuConfigService.GetInt(XingShuConfigKeys.AssistFigureUsual, 0);
                _usualLoaded = true;
            }
            double now = ThinkingClock.RealSeconds();
            if (now - _lookedAt >= (UsualAsked ? LookAgain : LogInAgain))
            {
                _lookedAt = now;
                int most = MostPlayed(_usualCached);
                if (most > 0 && most != _usualCached)
                {
                    _usualCached = most;
                    XingShuConfigService.SetInt(XingShuConfigKeys.AssistFigureUsual, _usualCached);
                    XingShuConfigService.Save();
                }
            }
            return Find(_usualCached) != null ? _usualCached : Starter;
        }
    }

    /// <summary>The player has logged in since the game began. If none is known then, no match was played yet.</summary>
    internal static bool UsualAsked { get; private set; }

    /// <summary>The player has played matches, so that there is a character played most.</summary>
    internal static bool UsualKnown
    {
        get
        {
            if (!_usualLoaded)
            {
                _usualCached = XingShuConfigService.GetInt(XingShuConfigKeys.AssistFigureUsual, 0);
                _usualLoaded = true;
            }
            return _usualCached > 0;
        }
    }

    // The first of those everybody has from the beginning.
    private static int Starter
    {
        get
        {
            List<BallSitter> entries = All;
            if (entries.Count == 0) return 0;
            if (_starterLoaded) return _starterCached;
            int first = 0, place = int.MaxValue;
            var infoDict = StaticConfigure.Character?.InfoDict;
            if (infoDict == null) return 0;
            foreach (BallSitter entry in entries)
            {
                if (entry.Monster || !infoDict.TryGetValue(entry.Id, out CharacterInfoConfigure hero) || hero == null || !hero.IsDefault || hero.OrderWeight >= place) continue;
                first = entry.Id;
                place = hero.OrderWeight;
            }
            _starterCached = first;
            _starterLoaded = true;
            return first;
        }
    }

    private static int MostPlayed(int before)
    {
        try
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return 0;
            var account = SimpleSingletonProvider<GameLogicManager>.inst.account;
            if (account == null || !account.online) return 0;
            party.model.Player player = account.GetPlayerInfo();
            if (player == null || player.Id != account.GetPlayerID() || player.RoleCard == null) return 0;
            var times = new Dictionary<int, long>();
            foreach (var card in player.RoleCard)
            {
                if (card.Value != null) times[card.Key] = card.Value.FightCount;
            }
            UsualAsked = true;
            // Those played without owning them are only counted here.
            if (player.Task?.Condition1 != null && player.Task.Condition1.TryGetValue(17, out var counted) && counted?.Params != null)
                foreach (var one in counted.Params)
                    if (one.Param1 > 0 && !times.ContainsKey(one.Param1)) times[one.Param1] = one.Param;
            int best = 0;
            long most = 0;
            foreach (KeyValuePair<int, long> one in times)
            {
                if (one.Value < most || one.Value <= 0 || one.Value == most && one.Key != before || Find(one.Key) == null) continue;
                best = one.Key;
                most = one.Value;
            }
            return best;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
