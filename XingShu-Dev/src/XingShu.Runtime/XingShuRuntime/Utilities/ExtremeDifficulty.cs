using System.Collections.Generic;
using GameLogic;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// The highest difficulty of the cooperative maps. A few maps have it, each for some weeks at a time, and an
    /// account has to unlock it first. When it is open is part of the data the game loads at every start, so this
    /// asks the game the way its own list of maps does instead of keeping dates.
    /// </summary>
    internal static class ExtremeDifficulty
    {
        internal const int Index = 4;

        private static readonly List<int> Maps = new List<int>();
        private static List<int> _open = new List<int>();
        private static GameLogicManager _of;
        private static float _askedAt = float.NegativeInfinity;

        internal static bool IsOpen(int mapId)
        {
            try
            {
                return StaticConfigure.Map?.MapLevelDict != null && StaticConfigure.Map.MapLevelDict.TryGetValue(mapId, out var levels) && levels != null
                    && levels.MapMapLevelConfigureItems.Count > Index
                    && TimeHelper.ValidityTime(levels.MapMapLevelConfigureItems[Index].BeginTime, levels.MapMapLevelConfigureItems[Index].EndTime);
            }
            catch { return false; }
        }

        internal static bool IsUnlocked(GameLogicManager logic)
        {
            try { return logic?.room != null && logic.room.IsVailDifficulty(Index); }
            catch { return false; }
        }

        // Why a room cannot be opened with it, in words for the player. Null if nothing speaks against it.
        internal static string Refusal(GameLogicManager logic, int mapId, int difficulty) =>
            difficulty < Index ? null
            : !IsOpen(mapId) ? "这张地图目前没有开放“极限”难度，请改选其他难度。"
            : !IsUnlocked(logic) ? "当前账号尚未解锁“极限”难度，请改选其他难度。"
            : null;

        // Where this account can open a room with it now. Looked up every few seconds.
        internal static List<int> OpenMaps(GameLogicManager logic)
        {
            float now = Time.realtimeSinceStartup;
            if (logic == _of && now - _askedAt < 5f) return _open;
            _of = logic;
            _askedAt = now;
            Maps.Clear();
            try
            {
                var all = StaticConfigure.Map?.MapLevels;
                if (all != null && IsUnlocked(logic))
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var entry = all[i];
                        if (entry != null && IsOpen(entry.Id)) Maps.Add(entry.Id);
                    }
                }
            }
            catch { Maps.Clear(); }
            Maps.Sort();
            return _open = new List<int>(Maps);
        }
    }
}
