using System;
using System.Collections.Generic;
using System.Reflection;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Lets characters and monsters appear on the spot. Which performance an entrance plays is written in the skin, and
/// nothing else reads that field, so for as long as this is on the skins point to a performance of ours that shows the
/// character at once. The performances of the game are left as they are: some of them are used for other things too.
/// </summary>
internal sealed class SkipAnimationEntrances
{
    // The game counts its performances upwards from 1.
    private const int OpeningId = -4301;
    private const int MonsterId = -4302;

    private readonly List<KeyValuePair<SkinStandingPaintingConfigureItem, int>> _skins = new List<KeyValuePair<SkinStandingPaintingConfigureItem, int>>();
    private readonly List<KeyValuePair<SkinSkinPendantConfigure, int>> _pendants = new List<KeyValuePair<SkinSkinPendantConfigure, int>>();
    private SkipPart? _now;
    private int _nowId;

    internal void Apply(SkipPart? wanted)
    {
        if (wanted == _now) return;
        Restore();
        if (wanted == null || StaticConfigure.Skin == null || StaticConfigure.Perform == null) return;

        bool opening = wanted == SkipPart.Opening;
        _nowId = opening ? OpeningId : MonsterId;
        // From here on Restore has something to do, whatever happens below.
        _now = wanted;
        StaticConfigure.Perform.InfoDict[_nowId] = OnTheSpot(_nowId, opening);
        foreach (SkinStandingPaintingConfigure painting in StaticConfigure.Skin.StandingPaintings)
        {
            foreach (SkinStandingPaintingConfigureItem skin in painting.SkinStandingPaintingConfigureItems)
            {
                int own = skin.FanfarePerform;
                if (!OnlyAppears(own)) continue;
                _skins.Add(new KeyValuePair<SkinStandingPaintingConfigureItem, int>(skin, own));
                Write(skin, nameof(skin.FanfarePerform), _nowId);
            }
        }
        if (!opening || StaticConfigure.Skin.SkinPendants == null) return;
        for (int i = 0; i < StaticConfigure.Skin.SkinPendants.Count; i++)
        {
            SkinSkinPendantConfigure pendant = StaticConfigure.Skin.SkinPendants[i];
            if (pendant == null) continue;
            int own = pendant.ReplacePerform;
            if (!OnlyAppears(own)) continue;
            _pendants.Add(new KeyValuePair<SkinSkinPendantConfigure, int>(pendant, own));
            Write(pendant, nameof(pendant.ReplacePerform), _nowId);
        }
    }

    internal void Restore()
    {
        if (_now == null) return;
        _now = null;
        foreach (KeyValuePair<SkinStandingPaintingConfigureItem, int> skin in _skins)
        {
            if (skin.Key.FanfarePerform == _nowId) Write(skin.Key, nameof(skin.Key.FanfarePerform), skin.Value);
        }
        foreach (KeyValuePair<SkinSkinPendantConfigure, int> pendant in _pendants)
        {
            if (pendant.Key.ReplacePerform == _nowId) Write(pendant.Key, nameof(pendant.Key.ReplacePerform), pendant.Value);
        }
        _skins.Clear();
        _pendants.Clear();
        // Our performance stays in the table: at the start the game takes its number before a video and looks it up after,
        // and the match would not begin if it were gone by then. Nothing points to it any more.
    }

    /// <summary>
    /// No time at all, so the game goes on in the same frame. At the start the camera still goes from one player to the
    /// next, as the match begins where it ends up; a monster does not pull it away.
    /// </summary>
    private static PerformInfoConfigure OnTheSpot(int id, bool follow)
    {
        PerformInfoConfigure perform = new PerformInfoConfigure();
        Write(perform, nameof(perform.Id), id);
        Write(perform, nameof(perform.IsFollow), follow);
        Write(perform, nameof(perform.SwitchTime), StaticGlobalData.GAME_CAMERA_SWITCH_TIME);
        perform.CustomShows["FlashShow"] = 0;
        return perform;
    }

    /// <summary>The tables of the game can only be read from outside.</summary>
    private static void Write(object table, string name, object value)
    {
        PropertyInfo property = table.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMemberException(table.GetType().Name + "." + name);
        property.SetValue(table, value);
    }

    /// <summary>A performance that changes points or does more than bringing somebody in has to be played.</summary>
    private static bool OnlyAppears(int performId)
    {
        if (performId <= 0 || !StaticConfigure.Perform.InfoDict.TryGetValue(performId, out PerformInfoConfigure perform) || perform == null) return false;
        if (perform.UpdateAttribute != 0 || perform.CustomShows == null || perform.CustomShows.Count != 1) return false;
        foreach (KeyValuePair<string, int> kv in perform.CustomShows)
        {
            if (kv.Key == "FlashShow" || kv.Key == "ComeBackLand") return true;
        }
        return false;
    }
}
