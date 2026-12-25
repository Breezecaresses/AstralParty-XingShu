using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Targeting
{
    public struct MonsterPathMarker
    {
        public int NodeId;
        public int StepIndex;
        public bool IsDestination;
        public bool IsPursuitTarget;
    }

    // MoveS2C.NodeIds contains future tiles, not a path prefixed with the
    // starting tile. Keep a monotonic cursor: revisiting a tile is legal.
    internal sealed class MonsterPathCursor
    {
        internal readonly List<int> Path;
        internal int Next { get; private set; }
        internal bool Active { get { return Next < Path.Count; } }
        private int _lastNode, _lastSteps;

        internal MonsterPathCursor(IEnumerable<int> nodes, int origin, int steps)
        {
            Path = nodes == null ? new List<int>() : new List<int>(nodes);
            _lastNode = origin;
            _lastSteps = steps;
        }

        internal void Advance(int node, int steps)
        {
            if (!Active || node < 0) return;
            // CharacterMove decrements canStep and changes standLand together.
            // A whole loop may pass between refresh ticks, leaving the same tile.
            int consumed = _lastSteps - steps;
            if (steps >= 0 && consumed > 0 && consumed <= Path.Count - Next &&
                Path[Next + consumed - 1] == node)
            {
                Next += consumed;
            }
            else if (node != _lastNode)
            {
                int landed = Path.IndexOf(node, Next);
                // A teleport or a replacement path invalidates all old markers.
                Next = landed < 0 ? Path.Count : landed + 1;
            }
            _lastNode = node;
            _lastSteps = steps;
        }

        internal void Finish() { Next = Path.Count; }
    }

    /// <summary>
    /// Pure formatting and path-marker policy for Monster Action Visualization (dice roll + movement choice).
    /// Kept dependency-free (C# 5 compatible) for direct unit testing.
    /// </summary>
    public static class MonsterActionPolicy
    {
        public static string FormatRollSummary(IList<int> diceVals, int movePoint, int remainingSteps)
        {
            int count = diceVals != null ? diceVals.Count : 0;
            int diceSum = 0;
            StringBuilder diceSb = null;
            if (count > 0)
            {
                diceSb = new StringBuilder();
                int valid = 0;
                for (int i = 0; i < count; i++)
                {
                    int v = diceVals[i];
                    if (v < 0) v = 0;
                    diceSum += v;
                    if (valid > 0) diceSb.Append('+');
                    diceSb.Append(v);
                    valid++;
                }
            }

            var result = new StringBuilder();
            if (count > 0)
            {
                result.Append("骰 ");
                result.Append(diceSb.ToString());
                if (count > 1)
                {
                    result.Append('=').Append(diceSum);
                }
                if (movePoint > 0 && movePoint != diceSum)
                {
                    result.Append("→").Append(movePoint).Append("步");
                }
            }
            else if (movePoint > 0)
            {
                result.Append("步数 ").Append(movePoint);
            }
            else if (remainingSteps > 0)
            {
                result.Append("移动中");
            }
            else
            {
                return "";
            }

            if (remainingSteps > 0)
            {
                result.Append("（剩").Append(remainingSteps).Append("步）");
            }
            return result.ToString();
        }

        public static string FormatPathChoiceSummary(IList<int> pathNodes, int pursuitNodeId, int maxNodes)
        {
            int limit = maxNodes > 0 ? maxNodes : 6;
            int count = pathNodes != null ? pathNodes.Count : 0;
            if (count <= 0 && pursuitNodeId < 0)
            {
                return "";
            }

            var sb = new StringBuilder();
            if (count > 0)
            {
                sb.Append("选路 ");
                int shown = Math.Min(count, limit);
                for (int i = 0; i < shown; i++)
                {
                    if (i > 0) sb.Append("→");
                    sb.Append('#').Append(pathNodes[i]);
                }
                if (count > shown)
                {
                    sb.Append("…(共").Append(count).Append("格)");
                }
            }

            if (pursuitNodeId >= 0)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append("追击#").Append(pursuitNodeId);
            }

            return sb.ToString();
        }

        public static List<MonsterPathMarker> BuildStepMarkers(IList<int> pathNodes, int currentNodeId, int pursuitNodeId)
        {
            // Legacy callers provide a full path. The live overlay uses a
            // cursor instead so repeated visits are distinguished.
            int start = pathNodes != null && currentNodeId >= 0 ? pathNodes.IndexOf(currentNodeId) + 1 : 0;
            return BuildRemainingMarkers(pathNodes, start, pursuitNodeId);
        }

        internal static List<MonsterPathMarker> BuildRemainingMarkers(IList<int> pathNodes, int startIndex, int pursuitNodeId)
        {
            var markers = new List<MonsterPathMarker>();
            if (pathNodes == null || startIndex < 0 || startIndex >= pathNodes.Count) return markers;
            int step = 0;
            var shown = new HashSet<int>();
            for (int i = startIndex; i < pathNodes.Count; i++)
            {
                int nodeId = pathNodes[i];
                if (nodeId < 0) continue;
                step++;
                if (!shown.Add(nodeId)) continue; // Only the next visit can fit on a tile.
                markers.Add(new MonsterPathMarker
                {
                    NodeId = nodeId,
                    StepIndex = step,
                    IsDestination = i == pathNodes.Count - 1,
                    IsPursuitTarget = pursuitNodeId >= 0 && nodeId == pursuitNodeId,
                });
            }
            return markers;
        }
    }
}
