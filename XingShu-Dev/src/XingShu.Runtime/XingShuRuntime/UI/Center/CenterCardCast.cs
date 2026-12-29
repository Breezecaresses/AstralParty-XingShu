using System;
using System.Collections.Generic;
using Core;
using GameLogic;
using UI;
using XingShu.Runtime;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// Dynamically reads all hand cards and event cards from the live game tables (<see cref="StaticConfigure.Card"/> and
/// <see cref="StaticConfigure.Event"/>) so <see cref="CenterWindow"/> always reflects the current game version.
/// Mirrors <see cref="CenterCast"/>.
/// </summary>
internal static class CenterCardCast
{
    private const double LookAgain = 20, TryAgain = 2;

    private static object _cardTable, _eventTable;
    private static LanguageType _language;
    private static double _lookedAt, _notBefore;
    private static int _lastFileScanVersion = -1;
    private static bool _told;

    internal static List<CenterCard> All { get; private set; } = new List<CenterCard>();
    internal static List<string> CustomFiles { get; private set; } = new List<string>();

    internal static string Note =>
        _cardTable != null ? "当前游戏版本没有读取到可替换的卡牌数据。" : "游戏还没有准备好，进入大厅后再来看看。";

    internal static bool Look(bool forceFiles = false)
    {
        bool changed = false;
        if (forceFiles || _lastFileScanVersion != CardArtChoiceRuntime.FileScanVersion)
        {
            CustomFiles = CardArtChoiceRuntime.ScanCustomFiles(forceFiles);
            _lastFileScanVersion = CardArtChoiceRuntime.FileScanVersion;
            changed = true;
        }

        double now = ThinkingClock.RealSeconds();
        if (now < _notBefore) return changed;
        try
        {
            if (GameSettings.languageType == LanguageType.None || StaticConfigure.Card?.Infos == null)
                return changed;
            if (ReferenceEquals(_cardTable, StaticConfigure.Card)
                && ReferenceEquals(_eventTable, StaticConfigure.Event)
                && _language == GameSettings.languageType
                && now - _lookedAt < LookAgain)
            {
                return changed;
            }
            _lookedAt = now;
            List<CenterCard> list = Read();
            _cardTable = StaticConfigure.Card;
            _eventTable = StaticConfigure.Event;
            _language = GameSettings.languageType;
            if (!Same(list, All))
            {
                All = list;
                changed = true;
            }
            return changed;
        }
        catch (Exception ex)
        {
            _notBefore = now + TryAgain;
            if (!_told) XingShuRuntimeHost.LogLifecycle("[XingShu CardArtChoice] The cards cannot be listed yet: " + ex);
            _told = true;
            return changed;
        }
    }

    private static List<CenterCard> Read()
    {
        var result = new List<CenterCard>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (StaticConfigure.Card?.Infos != null)
        {
            foreach (CardInfoConfigure info in StaticConfigure.Card.Infos)
            {
                if (info == null) continue;
                string key = CardArtChoicePolicy.CanonicalKey(info.Image);
                if (string.IsNullOrEmpty(key) || !key.StartsWith("UT_HandCard_", StringComparison.OrdinalIgnoreCase)) continue;
                if (!seenKeys.Add(key)) continue;

                string sfw = string.IsNullOrEmpty(info.ImageSfw) ? "" : info.ImageSfw.Trim();
                if (!string.IsNullOrEmpty(sfw)) CardArtChoiceRuntime.RegisterCardAlias(key, sfw);

                string name = ResolveCardName(info.Id, info.NameID);
                string desc = ResolveCardDesc(info.DescId);
                int kind = ClassifyCard(info.CardType, info.IsDedicated);
                result.Add(new CenterCard
                {
                    Id = info.Id,
                    ImageKey = key,
                    ImageSfw = sfw,
                    Name = name,
                    Desc = desc,
                    Kind = kind,
                    Cost = info.Cost,
                    HasModImg = ModImgTextureLoader.HasLooseFile(key),
                });
            }
        }

        if (StaticConfigure.Event?.Infos != null)
        {
            foreach (EventInfoConfigure ev in StaticConfigure.Event.Infos)
            {
                if (ev == null) continue;
                string key = CardArtChoicePolicy.CanonicalKey(ev.Image);
                if (string.IsNullOrEmpty(key) || !key.StartsWith("UT_Event_", StringComparison.OrdinalIgnoreCase)) continue;
                if (!seenKeys.Add(key)) continue;

                string sfw = string.IsNullOrEmpty(ev.ImageSfw) ? "" : ev.ImageSfw.Trim();
                if (!string.IsNullOrEmpty(sfw)) CardArtChoiceRuntime.RegisterCardAlias(key, sfw);

                string name = ResolveEventName(ev.Id, ev.NameID);
                string desc = ResolveEventDesc(ev.DescId);
                result.Add(new CenterCard
                {
                    Id = ev.Id,
                    ImageKey = key,
                    ImageSfw = sfw,
                    Name = name,
                    Desc = desc,
                    Kind = CenterCard.Event,
                    Cost = -1,
                    HasModImg = ModImgTextureLoader.HasLooseFile(key),
                });
            }
        }

        result.Sort((a, b) =>
        {
            int k = a.Kind.CompareTo(b.Kind);
            if (k != 0) return k;
            return a.Id.CompareTo(b.Id);
        });
        return result;
    }

    private static int ClassifyCard(CardType type, bool dedicated)
    {
        if (dedicated) return CenterCard.Dedicated;
        switch (type)
        {
            case CardType.Attack: return CenterCard.Attack;
            case CardType.Defend:
            case CardType.Counter: return CenterCard.Defense;
            case CardType.Effect: return CenterCard.Effect;
            default: return CenterCard.Effect;
        }
    }

    private static string ResolveCardName(int id, int nameId)
    {
        string name = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(nameId > 0 ? nameId : id, UIStringType.Card));
        if (string.IsNullOrEmpty(name)) name = GameTextResolver.GetCardName(id);
        return string.IsNullOrEmpty(name) ? ("手牌 " + id) : name.Trim();
    }

    private static string ResolveCardDesc(int descId)
    {
        if (descId <= 0) return "";
        string desc = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(descId, UIStringType.Card));
        return string.IsNullOrEmpty(desc) ? "" : desc.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private static string ResolveEventName(int id, int nameId)
    {
        string name = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(nameId > 0 ? nameId : id, UIStringType.Event));
        if (string.IsNullOrEmpty(name)) name = GameTextResolver.GetEventName(id);
        return string.IsNullOrEmpty(name) ? ("事件 " + id) : name.Trim();
    }

    private static string ResolveEventDesc(int descId)
    {
        if (descId <= 0) return "";
        string desc = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(descId, UIStringType.Event));
        return string.IsNullOrEmpty(desc) ? "" : desc.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private static bool Same(List<CenterCard> a, List<CenterCard> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            CenterCard x = a[i], y = b[i];
            if (x.Id != y.Id || x.ImageKey != y.ImageKey || x.ImageSfw != y.ImageSfw
                || x.Name != y.Name || x.Desc != y.Desc || x.Kind != y.Kind
                || x.Cost != y.Cost || x.HasModImg != y.HasModImg)
                return false;
        }
        return true;
    }
}
