using System;
using System.Collections.Generic;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Single directional exit arrow specification at a map fork intersection.
    /// Pure C# (no Unity dependency) for deterministic unit testing.
    /// Priority semantics: 0 = 红 (第1优先), 1 = 黄 (第2优先), 2 = 绿 (第3优先), 3 = 蓝 (四岔口第4优先).
    /// </summary>
    public struct ForkArrowSpec
    {
        public int ForkNodeId;
        public int ExitNodeId;
        public int PriorityRank;
        public BranchColor Color;
        public string RankLabel;
        public string ColorNameZh;

        public ForkArrowSpec(int forkNodeId, int exitNodeId, int priorityRank, BranchColor color)
        {
            ForkNodeId = forkNodeId;
            ExitNodeId = exitNodeId;
            PriorityRank = priorityRank;
            Color = color;
            RankLabel = (priorityRank + 1).ToString();
            switch (color)
            {
                case BranchColor.Red: ColorNameZh = "红"; break;
                case BranchColor.Yellow: ColorNameZh = "黄"; break;
                case BranchColor.Green: ColorNameZh = "绿"; break;
                case BranchColor.Fourth: ColorNameZh = "蓝"; break;
                default: ColorNameZh = "?"; break;
            }
        }
    }

    /// <summary>
    /// Pure math helper for resolving board fork priority arrows (红 &gt; 黄 &gt; 绿) and projecting
    /// 2D screen-space arrow transforms cleanly across camera zoom and rotation.
    /// </summary>
    public static class MonsterForkArrowMath
    {
        public const float CanonicalArrowWidth = 42f;
        public const float CanonicalArrowHeight = 26f;
        public const float MinRenderedLengthPx = 22f;
        public const float MaxRenderedLengthPx = 64f;

        /// <summary>
        /// Builds the ordered list of directional arrows for every fork intersection on the current board.
        /// Validates that every exit node exists in <paramref name="graphEdges"/>.
        /// </summary>
        public static List<ForkArrowSpec> BuildForkArrows(
            IReadOnlyDictionary<int, List<int>> graphEdges,
            out string sceneName,
            out string displayName,
            out bool usedLiveFallback,
            out int forkCount)
        {
            sceneName = "";
            displayName = "";
            usedLiveFallback = false;
            forkCount = 0;

            var arrows = new List<ForkArrowSpec>();
            if (graphEdges == null || graphEdges.Count == 0) return arrows;

            var priorities = MonsterBranchProfiles.ResolveForLiveBoard(
                graphEdges, out sceneName, out displayName, out usedLiveFallback);
            if (priorities == null || priorities.Count == 0) return arrows;

            var forkNodes = new List<int>(priorities.Keys);
            forkNodes.Sort();

            for (int i = 0; i < forkNodes.Count; i++)
            {
                int forkNode = forkNodes[i];
                List<int> exits;
                if (!graphEdges.TryGetValue(forkNode, out exits) || exits == null || exits.Count < 3) continue;

                BranchPriorityEntry entry = priorities[forkNode];
                var ordered = entry.GetOrderedExits();
                int addedForFork = 0;

                for (int r = 0; r < ordered.Count; r++)
                {
                    int exitId = ordered[r];
                    if (exitId < 0 || exitId == forkNode || !exits.Contains(exitId) || !graphEdges.ContainsKey(exitId))
                    {
                        continue;
                    }
                    BranchColor color = entry.GetColor(exitId);
                    arrows.Add(new ForkArrowSpec(forkNode, exitId, addedForFork, color));
                    addedForFork++;
                }

                if (addedForFork >= 2)
                {
                    forkCount++;
                }
            }

            return arrows;
        }

        /// <summary>
        /// Computes FairyGUI Y-down screen-space rotation, length scale, thickness scale, and rank-badge
        /// center for an arrow projected from <c>(sx, sy)</c> to <c>(tx, ty)</c>.
        /// Returns false if start and tip collapse to the same screen pixel.
        /// </summary>
        public static bool ComputeScreenArrowTransform(
            float sx,
            float sy,
            float tx,
            float ty,
            float userScale,
            out float angleDeg,
            out float scaleX,
            out float scaleY,
            out float badgeX,
            out float badgeY)
        {
            float dx = tx - sx;
            float dy = ty - sy;
            float distSq = dx * dx + dy * dy;
            if (distSq < 1.0f)
            {
                angleDeg = 0f;
                scaleX = 1f;
                scaleY = 1f;
                badgeX = sx;
                badgeY = sy;
                return false;
            }

            float dist = (float)Math.Sqrt(distSq);
            float clampedUserScale = Math.Max(0.50f, Math.Min(2.00f, userScale));
            float renderedLen = Math.Max(MinRenderedLengthPx, Math.Min(MaxRenderedLengthPx, dist)) * clampedUserScale;

            angleDeg = (float)(Math.Atan2(dy, dx) * (180.0 / Math.PI));
            scaleX = renderedLen / CanonicalArrowWidth;
            // Thickness scales slightly gentler than length so very short or long foreshortened arrows stay crisp
            scaleY = Math.Max(0.55f, Math.Min(1.75f, (0.45f + 0.55f * (renderedLen / CanonicalArrowWidth))));

            // Place the rank badge cleanly near the rear-middle of the arrow shaft (34% from tail to tip)
            float invDist = 1f / dist;
            float badgeOffset = renderedLen * 0.34f;
            badgeX = sx + dx * invDist * badgeOffset;
            badgeY = sy + dy * invDist * badgeOffset;
            return true;
        }

        /// <summary>
        /// Formats a concise multi-line fork priority list for the in-game settings panel.
        /// </summary>
        public static string FormatForkOverview(
            IReadOnlyList<ForkArrowSpec> arrows,
            string displayName,
            bool usedLiveFallback,
            int forkCount)
        {
            if (arrows == null || arrows.Count == 0 || forkCount <= 0)
            {
                return "当前地图暂无 3 岔及以上路口";
            }

            var sb = new System.Text.StringBuilder();
            string title = string.IsNullOrEmpty(displayName) ? "当前地图" : displayName;
            sb.Append("地图：").Append(title)
              .Append("（共 ").Append(forkCount).Append(" 处分叉口 · ")
              .Append(usedLiveFallback ? "实时邻接顺位" : "官服拓扑库核验").Append("）");

            int currentFork = int.MinValue;
            int shownForks = 0;
            for (int i = 0; i < arrows.Count; i++)
            {
                var a = arrows[i];
                if (a.ForkNodeId != currentFork)
                {
                    if (shownForks >= 8)
                    {
                        sb.Append("\n… 其余分叉口已同步标注在地图上");
                        break;
                    }
                    currentFork = a.ForkNodeId;
                    shownForks++;
                    sb.Append("\n• #").Append(a.ForkNodeId).Append("：");
                }
                else
                {
                    sb.Append(" ＞ ");
                }
                sb.Append(a.ColorNameZh).Append('#').Append(a.ExitNodeId);
            }

            return sb.ToString();
        }
    }
}
