using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.Social
{
    internal enum RoomDifficultyStrategy
    {
        Remember = 0,
        AutoHighest = 1,
        Off = 2
    }

    internal enum RoomThinkTimeStrategy
    {
        Remember = 0,
        AutoLongest = 1,
        Off = 2
    }

    internal enum RoomSkipStoryStrategy
    {
        Remember = 0,
        AutoSkip = 1,
        Off = 2
    }

    internal enum RoomPasswordStrategy
    {
        Remember = 0,
        Fixed = 1,
        Off = 2
    }

    internal sealed class RoomQuickPreset
    {
        internal string Name = "";
        internal int Mode;
        internal int MapId;
        internal int Difficulty;
        internal int ThinkTimeIndex;
        internal int TimePlan;
        internal int UpgradeIndex;
        internal int UpgradePlan;
        internal int GameSpeedIndex;
        internal int SpeedType;
        internal int RoomLabelIndex;
        internal bool SkipStory;
        internal string Password = "";
        internal bool NoBot;

        internal RoomQuickPreset Clone()
        {
            return new RoomQuickPreset
            {
                Name = Name ?? "",
                Mode = Mode,
                MapId = MapId,
                Difficulty = Difficulty,
                ThinkTimeIndex = ThinkTimeIndex,
                TimePlan = TimePlan,
                UpgradeIndex = UpgradeIndex,
                UpgradePlan = UpgradePlan,
                GameSpeedIndex = GameSpeedIndex,
                SpeedType = SpeedType,
                RoomLabelIndex = RoomLabelIndex,
                SkipStory = SkipStory,
                Password = Password ?? "",
                NoBot = NoBot
            };
        }
    }

    internal sealed class RoomModeMemory
    {
        internal int Mode;
        internal int MapId;
        internal int Difficulty = -1;
        internal int ThinkTimeIndex = -1;
        internal int UpgradeIndex = -1;
        internal int GameSpeedIndex = -1;
        internal int RoomLabelIndex = -1;
        internal bool SkipStory;
        internal bool HasSkipStory;
        internal string Password = "";
        internal bool HasPassword;
    }

    /// <summary>
    /// Pure, Unity-free decision and persistence policy for <c>room-record-helper</c>.
    /// Covers 1-6 digit password rules, longest thinking-time / highest difficulty selection,
    /// No-Bot start gating, room setting row layout math, and compact preset serialization.
    /// </summary>
    internal static class RoomRecordPolicy
    {
        internal const int DefaultMaxPasswordLength = 6;
        internal const int MaxSavedPresets = 4;
        internal const int AsymmetricalBattleMode = 7;

        internal static bool IsPveLobbyMode(int mode) => mode == 4 || mode == 12;

        internal static bool IsValidPassword(string password, int maxLength = DefaultMaxPasswordLength)
        {
            if (string.IsNullOrEmpty(password)) return false;
            int limit = maxLength > 0 ? maxLength : DefaultMaxPasswordLength;
            if (password.Length > limit) return false;
            for (int i = 0; i < password.Length; i++)
            {
                char c = password[i];
                if (c < '0' || c > '9') return false;
            }
            return true;
        }

        internal static string SanitizePassword(string raw, int maxLength = DefaultMaxPasswordLength)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            int limit = maxLength > 0 ? maxLength : DefaultMaxPasswordLength;
            var sb = new StringBuilder(Math.Min(raw.Length, limit));
            for (int i = 0; i < raw.Length && sb.Length < limit; i++)
            {
                char c = raw[i];
                if (c >= '0' && c <= '9') sb.Append(c);
            }
            return sb.ToString();
        }

        internal static string ResolveEffectivePassword(
            RoomPasswordStrategy strategy,
            string fixedPassword,
            string rememberedPassword,
            int maxLength = DefaultMaxPasswordLength)
        {
            if (strategy == RoomPasswordStrategy.Off) return "";
            if (strategy == RoomPasswordStrategy.Fixed)
            {
                string clean = SanitizePassword(fixedPassword, maxLength);
                return IsValidPassword(clean, maxLength) ? clean : "";
            }
            string mem = SanitizePassword(rememberedPassword, maxLength);
            return IsValidPassword(mem, maxLength) ? mem : "";
        }

        /// <summary>
        /// Only auto-fills the password box when entering the create screen, switching modes,
        /// or explicitly applying a quick preset. Never overwrites a password the user manually
        /// edited or cleared during the current create-room visit.
        /// </summary>
        internal static bool ShouldAutoFillPassword(
            RoomPasswordStrategy strategy,
            bool isInitOrModeSwitch,
            bool userEditedThisVisit)
        {
            if (strategy == RoomPasswordStrategy.Off) return false;
            if (!isInitOrModeSwitch) return false;
            return !userEditedThisVisit;
        }

        internal static int PickLongestThinkTimeIndex(IReadOnlyList<(int CardLimit, int OtherLimit, int Extra)> options)
        {
            if (options == null || options.Count == 0) return -1;
            int bestIndex = 0;
            int bestPrimary = int.MinValue;
            int bestSecondary = int.MinValue;
            for (int i = 0; i < options.Count; i++)
            {
                int primary = options[i].CardLimit + options[i].Extra;
                int secondary = options[i].OtherLimit + options[i].Extra;
                if (primary > bestPrimary || (primary == bestPrimary && secondary > bestSecondary))
                {
                    bestPrimary = primary;
                    bestSecondary = secondary;
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        internal static bool TryPickHighestValidDifficulty(
            IReadOnlyList<int> difficultyValues,
            Func<int, bool> isValid,
            out int listIndex,
            out int difficultyValue)
        {
            listIndex = -1;
            difficultyValue = -1;
            if (difficultyValues == null || difficultyValues.Count == 0) return false;
            for (int i = 0; i < difficultyValues.Count; i++)
            {
                int val = difficultyValues[i];
                if (isValid != null && !isValid(val)) continue;
                if (listIndex < 0 || val > difficultyValue)
                {
                    listIndex = i;
                    difficultyValue = val;
                }
            }
            return listIndex >= 0;
        }

        internal static bool TryFindDifficultyListIndex(
            IReadOnlyList<int> difficultyValues,
            int targetDifficultyValue,
            Func<int, bool> isValid,
            out int listIndex)
        {
            listIndex = -1;
            if (difficultyValues == null || targetDifficultyValue < 0) return false;
            for (int i = 0; i < difficultyValues.Count; i++)
            {
                int val = difficultyValues[i];
                if (val == targetDifficultyValue && (isValid == null || isValid(val)))
                {
                    listIndex = i;
                    return true;
                }
            }
            return false;
        }

        internal static bool ShouldOverrideStartGameIsAddBot(
            bool moduleEnabled,
            bool noBotEnabled,
            bool isMatchRoom,
            bool suppressOverride)
        {
            return moduleEnabled && noBotEnabled && !isMatchRoom && !suppressOverride;
        }

        internal static bool ShouldShowNoBotRow(
            bool moduleEnabled,
            bool inWaitRoom,
            bool isMaster,
            bool isMatchRoom,
            int mapType)
        {
            return moduleEnabled && inWaitRoom && isMaster && !isMatchRoom && mapType != AsymmetricalBattleMode;
        }

        /// <summary>
        /// Places the native No-Bot toggle row cleanly below <c>list_Setting</c> without
        /// overlapping the last list item when 7 rows (including Skip Story) are shown.
        /// </summary>
        internal static float ComputeNoBotRowY(
            float listBottomY,
            float panelHeight,
            float rowHeight,
            float gap = 8f,
            float bottomMargin = 6f)
        {
            float preferred = listBottomY + gap;
            if (panelHeight <= 0f || rowHeight <= 0f) return preferred;
            float maxY = panelHeight - rowHeight - bottomMargin;
            if (preferred <= maxY) return preferred;
            // Tight panel (7 setting rows): keep flush below listBottomY without crossing into the row above.
            float tight = listBottomY + 2f;
            return tight <= maxY ? tight : Math.Max(listBottomY + 2f, maxY);
        }

        internal static string QuickBarTitle(bool busy, bool failed) => busy ? "正在创建" : failed ? "没有建成" : "一键建房";

        // A room in as few words as tell it apart: the name it was given, or how hard it is and where.
        internal static string QuickRoomName(RoomQuickPreset p, string modeLabel, string mapLabel, string diffLabel)
        {
            if (p == null) return "";
            if (!string.IsNullOrEmpty(p.Name)) return p.Name;
            string first = IsPveLobbyMode(p.Mode) ? diffLabel : modeLabel;
            return string.IsNullOrEmpty(first) ? mapLabel : first + " " + mapLabel;
        }

        internal static string FormatPresetLine(RoomQuickPreset p, string modeLabel, string mapLabel, string diffLabel)
        {
            if (p == null) return "未记录";
            string m = string.IsNullOrEmpty(modeLabel) ? ("模式#" + p.Mode) : modeLabel;
            string map = string.IsNullOrEmpty(mapLabel) ? ("地图#" + p.MapId) : mapLabel;
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(p.Name))
            {
                sb.Append(p.Name).Append(" · ");
            }
            sb.Append(m).Append(" · ").Append(map);
            if (IsPveLobbyMode(p.Mode) && !string.IsNullOrEmpty(diffLabel))
            {
                sb.Append(" · ").Append(diffLabel);
            }
            sb.Append(string.IsNullOrEmpty(p.Password) ? " · 公开" : (" · 密:" + p.Password));
            if (p.NoBot) sb.Append(" · 不补人机");
            return sb.ToString();
        }

        internal static string SerializePreset(RoomQuickPreset p)
        {
            if (p == null) return "";
            return string.Join("|", new[]
            {
                Escape(p.Name),
                p.Mode.ToString(CultureInfo.InvariantCulture),
                p.MapId.ToString(CultureInfo.InvariantCulture),
                p.Difficulty.ToString(CultureInfo.InvariantCulture),
                p.ThinkTimeIndex.ToString(CultureInfo.InvariantCulture),
                p.TimePlan.ToString(CultureInfo.InvariantCulture),
                p.UpgradeIndex.ToString(CultureInfo.InvariantCulture),
                p.UpgradePlan.ToString(CultureInfo.InvariantCulture),
                p.GameSpeedIndex.ToString(CultureInfo.InvariantCulture),
                p.SpeedType.ToString(CultureInfo.InvariantCulture),
                p.RoomLabelIndex.ToString(CultureInfo.InvariantCulture),
                p.SkipStory ? "1" : "0",
                Escape(SanitizePassword(p.Password)),
                p.NoBot ? "1" : "0"
            });
        }

        internal static RoomQuickPreset DeserializePreset(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string[] parts = line.Split('|');
            if (parts.Length < 13) return null;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mode) || mode <= 0)
                return null;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mapId) || mapId <= 0)
                return null;
            return new RoomQuickPreset
            {
                Name = Unescape(parts[0]),
                Mode = mode,
                MapId = mapId,
                Difficulty = ParseInt(parts[3], 0),
                ThinkTimeIndex = ParseInt(parts[4], 0),
                TimePlan = ParseInt(parts[5], 2),
                UpgradeIndex = ParseInt(parts[6], 0),
                UpgradePlan = ParseInt(parts[7], 1),
                GameSpeedIndex = ParseInt(parts[8], 0),
                SpeedType = ParseInt(parts[9], 2),
                RoomLabelIndex = ParseInt(parts[10], 0),
                SkipStory = parts[11] == "1",
                Password = SanitizePassword(Unescape(parts[12])),
                NoBot = parts.Length > 13 && parts[13] == "1"
            };
        }

        internal static string SerializePresets(IReadOnlyList<RoomQuickPreset> presets)
        {
            if (presets == null || presets.Count == 0) return "";
            var sb = new StringBuilder();
            int count = Math.Min(presets.Count, MaxSavedPresets);
            for (int i = 0; i < count; i++)
            {
                string row = SerializePreset(presets[i]);
                if (string.IsNullOrEmpty(row)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(row);
            }
            return sb.ToString();
        }

        internal static List<RoomQuickPreset> DeserializePresets(string raw)
        {
            var list = new List<RoomQuickPreset>();
            if (string.IsNullOrEmpty(raw)) return list;
            string[] lines = raw.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length && list.Count < MaxSavedPresets; i++)
            {
                RoomQuickPreset item = DeserializePreset(lines[i]);
                if (item != null) list.Add(item);
            }
            return list;
        }

        internal static string SerializeModeMemories(IDictionary<int, RoomModeMemory> memories)
        {
            if (memories == null || memories.Count == 0) return "";
            var sb = new StringBuilder();
            foreach (var kv in memories)
            {
                RoomModeMemory m = kv.Value;
                if (m == null || m.Mode <= 0) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(m.Mode.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.MapId.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.Difficulty.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.ThinkTimeIndex.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.UpgradeIndex.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.GameSpeedIndex.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.RoomLabelIndex.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.HasSkipStory ? (m.SkipStory ? "1" : "0") : "-1").Append('|')
                  .Append(m.HasPassword ? "1" : "0").Append('|')
                  .Append(Escape(SanitizePassword(m.Password)));
            }
            return sb.ToString();
        }

        internal static Dictionary<int, RoomModeMemory> DeserializeModeMemories(string raw)
        {
            var dict = new Dictionary<int, RoomModeMemory>();
            if (string.IsNullOrEmpty(raw)) return dict;
            string[] lines = raw.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('|');
                if (parts.Length < 10) continue;
                int mode = ParseInt(parts[0], 0);
                if (mode <= 0) continue;
                int skipVal = ParseInt(parts[7], -1);
                dict[mode] = new RoomModeMemory
                {
                    Mode = mode,
                    MapId = ParseInt(parts[1], 0),
                    Difficulty = ParseInt(parts[2], -1),
                    ThinkTimeIndex = ParseInt(parts[3], -1),
                    UpgradeIndex = ParseInt(parts[4], -1),
                    GameSpeedIndex = ParseInt(parts[5], -1),
                    RoomLabelIndex = ParseInt(parts[6], -1),
                    HasSkipStory = skipVal >= 0,
                    SkipStory = skipVal == 1,
                    HasPassword = parts[8] == "1",
                    Password = SanitizePassword(Unescape(parts[9]))
                };
            }
            return dict;
        }

        // Where it is now, or -1 for one that names no room.
        internal static int UpsertPreset(List<RoomQuickPreset> presets, RoomQuickPreset item)
        {
            if (presets == null || item == null || item.Mode <= 0 || item.MapId <= 0) return -1;
            RoomQuickPreset copy = item.Clone();
            copy.Password = SanitizePassword(copy.Password);
            for (int i = 0; i < presets.Count; i++)
            {
                RoomQuickPreset cur = presets[i];
                if (cur.Mode == copy.Mode && cur.MapId == copy.MapId && cur.Difficulty == copy.Difficulty
                    && string.Equals(cur.Password ?? "", copy.Password ?? "", StringComparison.Ordinal))
                {
                    presets[i] = copy;
                    return i;
                }
            }
            if (presets.Count >= MaxSavedPresets)
            {
                presets.RemoveAt(presets.Count - 1);
            }
            presets.Insert(0, copy);
            return 0;
        }

        private static int ParseInt(string s, int fallback)
        {
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value
                .Replace("%", "%25")
                .Replace("|", "%7C")
                .Replace("\n", "%0A")
                .Replace("\r", "");
        }

        private static string Unescape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value
                .Replace("%0A", " ")
                .Replace("%7C", "|")
                .Replace("%25", "%");
        }
    }
}
