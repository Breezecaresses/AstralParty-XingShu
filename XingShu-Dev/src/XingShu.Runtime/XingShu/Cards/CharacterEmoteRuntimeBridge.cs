using System;
using System.Collections.Generic;
using GameLogic;
using XingShuRuntime.MatchPort;

namespace XingShu.Cards
{
    /// <summary>
    /// Bridges CharacterEmoteRegistry with live game StaticConfigure tables so newly released characters
    /// automatically discover their official static emotes and names at runtime without waiting for a catalog rebuild.
    /// </summary>
    internal static class CharacterEmoteRuntimeBridge
    {
        private static bool _installed;

        internal static void EnsureInstalled()
        {
            if (_installed) return;
            _installed = true;
            CharacterEmoteRegistry.RuntimeEmotesProvider = ResolveRuntimeStaticEmotes;
        }

        internal static string[] ResolveRuntimeStaticEmotes(int heroId)
        {
            if (heroId <= 0) return null;
            try
            {
                var charCfg = StaticConfigure.Character;
                var itemCfg = StaticConfigure.Item;
                if (charCfg == null || charCfg.InfoDict == null || charCfg.ExpressionPackDict == null ||
                    itemCfg == null || itemCfg.InfoDict == null)
                {
                    return null;
                }

                CharacterInfoConfigure info;
                if (!charCfg.InfoDict.TryGetValue(heroId, out info) || info == null || info.ExpressionPackID <= 0)
                {
                    return null;
                }

                CharacterExpressionPackConfigure pack;
                if (!charCfg.ExpressionPackDict.TryGetValue(info.ExpressionPackID, out pack) ||
                    pack == null || pack.CharacterExpressionPackConfigureItems == null)
                {
                    return null;
                }

                var items = pack.CharacterExpressionPackConfigureItems;
                var result = new List<string>(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    var entry = items[i];
                    if (entry == null || entry.ItemID <= 0) continue;
                    // Skip animated video emotes; RawImage stats avatars require static textures.
                    if (!string.IsNullOrEmpty(entry.VideoKey)) continue;

                    ItemInfoConfigure itemInfo;
                    if (!itemCfg.InfoDict.TryGetValue(entry.ItemID, out itemInfo) || itemInfo == null) continue;
                    string icon = itemInfo.Icon;
                    if (string.IsNullOrEmpty(icon)) continue;
                    if (!result.Contains(icon))
                    {
                        result.Add(icon);
                    }
                }
                return result.Count > 0 ? result.ToArray() : null;
            }
            catch
            {
                return null;
            }
        }

        internal static string ResolveHeroName(RoomPlayer player, int heroId)
        {
            if (player != null && player.characterConfig != null)
            {
                try
                {
                    string name = CharacterHandle.GetCharacterName(player.characterConfig.Id, player.characterConfig.CharacterType);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
                catch
                {
                }
            }
            if (heroId > 0)
            {
                try
                {
                    string name = CharacterHandle.GetCharacterName(heroId, CharacterType.Hero);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
                catch
                {
                }
                try
                {
                    string local = GameTextResolver.GetHeroName(heroId);
                    if (!string.IsNullOrEmpty(local)) return local;
                }
                catch
                {
                }
                return "角色#" + heroId;
            }
            return "未知角色";
        }
    }
}
