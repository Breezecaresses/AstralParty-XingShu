using System;
using System.Collections.Generic;
using UnityEngine;

namespace XingShuRuntime.Utilities
{
    // Pixel coordinates, with the origin at the top left, just like FairyGUI.
    // Each row gets its own bounds so the space between players stays clickable.
    internal struct HandRosterPlan
    {
        internal bool Valid;
        internal Rect Bounds;
        internal float Unit, Cell, Gap, ToggleWidth, ToggleHeight, ToggleX, ToggleY, GridX, GridY, GridWidth, GridHeight, Step, ContentWidth, MaxOffset;
        internal float CardWidth, CardHeight, RowGap;
        internal int Count, Rows, PerRow;
    }

    internal static class HandRosterLayout
    {
        internal static HandRosterPlan Build(Rect head, Rect safe, float lane, int items, float size, bool expanded, bool mobile,
            float toggleOffsetX = 0f, float toggleOffsetY = 0f, float gridOffsetX = 0f, float gridOffsetY = 0f, bool doubleRow = false)
        {
            var result = new HandRosterPlan();
            if (!Finite(head.x) || !Finite(head.y) || !Finite(head.width) || !Finite(head.height) ||
                !Finite(safe.x) || !Finite(safe.y) || !Finite(safe.width) || !Finite(safe.height) ||
                head.width <= 0 || head.height <= 0 || safe.width < 240 || safe.height < 160) return result;
            float unit = Clamp(Math.Min(safe.width / 1600f, safe.height / 900f), .55f, 2f);
            // Native panels briefly scale almost to zero during battle transitions.
            if (head.width < 64 * unit || head.height < 24 * unit) return result;
            float gap = 4 * unit, toggleWidth = (mobile ? 40 : 34) * unit, toggleHeight = (mobile ? 58 : 50) * unit;
            if (!Finite(toggleOffsetX)) toggleOffsetX = 0f;
            if (!Finite(toggleOffsetY)) toggleOffsetY = 0f;
            if (!Finite(gridOffsetX)) gridOffsetX = 0f;
            if (!Finite(gridOffsetY)) gridOffsetY = 0f;
            float baseLeft = Math.Max(safe.xMin + gap, head.xMin - 6 * unit - toggleWidth);
            // Leave the right-hand action controls and the player's own hand unobstructed.
            float right = Math.Min(safe.xMax - gap, safe.xMin + safe.width * .64f);
            float toggleX = Clamp(baseLeft + toggleOffsetX * unit, safe.xMin + gap, Math.Max(safe.xMin + gap, right - toggleWidth));
            if (toggleX + toggleWidth > right) return result;
            float baseGridLeft = baseLeft + toggleWidth + gap;
            if (!Finite(size)) size = 1;
            float clampedSize = Clamp(size, .6f, 1.5f);
            if (!Finite(lane) || lane < 1) lane = head.height;
            float maxHeight = Math.Min(safe.height, Math.Max(toggleHeight, lane - 8 * unit));

            int count = Math.Max(1, items);
            bool useDoubleRow = doubleRow && count > 1;
            int rows = useDoubleRow ? 2 : 1;
            int perRow = HandRosterPolicy.CardsPerRow(count, useDoubleRow);
            float rowGap = useDoubleRow ? 2f * unit : 0f;

            float cell, cardW, cardH, stripInnerH;
            if (useDoubleRow)
            {
                float targetStripH = Math.Max(toggleHeight, 88f * unit * clampedSize);
                stripInnerH = Math.Min(targetStripH, Math.Max(44f * unit, maxHeight - 2 * gap));
                cardH = Math.Max(20f * unit, (stripInnerH - rowGap) * 0.5f);
                cardW = cardH;
                cell = stripInnerH;
            }
            else
            {
                cell = 58 * unit * clampedSize;
                cell = Math.Min(cell, Math.Max(24 * unit, maxHeight - 2 * gap));
                cardW = cell;
                cardH = cell;
                stripInnerH = cell;
            }

            if (right - baseGridLeft - 2 * gap < cardW) return result;
            float gridLeft = Clamp(baseGridLeft + gridOffsetX * unit, safe.xMin + gap, right - cardW - 2 * gap);
            float available = right - gridLeft - 2 * gap;
            if (available < cardW) return result;

            int visibleSlots = useDoubleRow ? 8 : 6;
            float viewport = Math.Max(cardW, Math.Min(available, visibleSlots * cardW + (visibleSlots - 1) * gap));
            float step = cardW + gap;
            if (perRow > 1 && cardW + (perRow - 1) * step > viewport)
                step = Math.Max(cardW * .72f, (viewport - cardW) / (perRow - 1));
            float contentWidth = cardW + (perRow - 1) * step;
            float gridWidth = Math.Min(contentWidth, viewport) + 2 * gap;
            float gridHeight = stripInnerH + 2 * gap;
            float toggleY = Clamp(head.center.y - toggleHeight * .5f + toggleOffsetY * unit, safe.yMin, safe.yMax - toggleHeight);
            float gridY = Clamp(head.center.y - gridHeight * .5f + gridOffsetY * unit, safe.yMin, safe.yMax - gridHeight);
            float minX = expanded ? Math.Min(toggleX, gridLeft) : toggleX;
            float maxX = expanded ? Math.Max(toggleX + toggleWidth, gridLeft + gridWidth) : toggleX + toggleWidth;
            float minY = expanded ? Math.Min(toggleY, gridY) : toggleY;
            float maxY = expanded ? Math.Max(toggleY + toggleHeight, gridY + gridHeight) : toggleY + toggleHeight;

            result.Valid = true;
            result.Bounds = new Rect(minX, minY, maxX - minX, maxY - minY);
            result.Unit = unit; result.Cell = cell; result.Gap = gap;
            result.CardWidth = cardW; result.CardHeight = cardH; result.RowGap = rowGap;
            result.ToggleWidth = toggleWidth; result.ToggleHeight = toggleHeight;
            result.ToggleX = toggleX - minX; result.ToggleY = toggleY - minY;
            result.GridX = gridLeft - minX; result.GridY = gridY - minY;
            result.GridWidth = gridWidth; result.GridHeight = gridHeight;
            result.Step = step; result.Count = count; result.Rows = rows; result.PerRow = perRow;
            result.ContentWidth = contentWidth; result.MaxOffset = Math.Max(0, contentWidth - viewport);
            return result;
        }

        internal static float CardX(HandRosterPlan plan, int index, float offset)
        {
            int col = plan.Rows > 1 ? index % Math.Max(1, plan.PerRow) : index;
            return plan.Gap + col * plan.Step - Clamp(offset, 0, plan.MaxOffset);
        }

        internal static float CardY(HandRosterPlan plan, int index)
        {
            if (plan.Rows <= 1) return plan.Gap;
            int row = index / Math.Max(1, plan.PerRow);
            return plan.Gap + row * (plan.CardHeight + plan.RowGap);
        }

        internal static Rect StabilizeAnchor(Rect candidate, Rect baseline, Rect safe, Rect lastSafe, float lane, float unit)
        {
            if (!FiniteRect(candidate) || candidate.width <= 0 || candidate.height <= 0)
                return FiniteRect(baseline) && baseline.width > 0 && baseline.height > 0 ? baseline : new Rect();
            if (!FiniteRect(baseline) || baseline.width <= 0 || baseline.height <= 0 || SafeChanged(safe, lastSafe))
                return candidate;
            float safeUnit = Finite(unit) && unit > 0 ? unit : 1f;
            float safeLane = Finite(lane) && lane > 0 ? lane : baseline.height;
            float yThreshold = Math.Max(16f * safeUnit, safeLane * .35f);
            float xThreshold = 24f * safeUnit;
            if (Math.Abs(candidate.center.y - baseline.center.y) >= yThreshold ||
                Math.Abs(candidate.x - baseline.x) >= xThreshold)
                return candidate;
            if (candidate.width > baseline.width + 8f * safeUnit ||
                candidate.height > baseline.height + 8f * safeUnit)
                return candidate;
            return baseline;
        }

        internal static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool FiniteRect(Rect r) => Finite(r.x) && Finite(r.y) && Finite(r.width) && Finite(r.height);
        private static bool SafeChanged(Rect a, Rect b) =>
            !FiniteRect(b) || b.width <= 0 || b.height <= 0 ||
            Math.Abs(a.x - b.x) > 1f || Math.Abs(a.y - b.y) > 1f ||
            Math.Abs(a.width - b.width) > 1f || Math.Abs(a.height - b.height) > 1f;
    }

    // Expansion belongs to the player, not their current ranking/row or the old dock.
    // Supports optional per-player auto-collapse timers with hover-pause and snapshot extension.
    internal sealed class HandRosterState
    {
        private string _session;
        private string _autoExpandedSession;
        private readonly HashSet<long> _expanded = new HashSet<long>();
        private readonly HashSet<long> _hovered = new HashSet<long>();
        private readonly Dictionary<long, float> _offsets = new Dictionary<long, float>();
        private readonly Dictionary<long, float> _closeAt = new Dictionary<long, float>();
        private readonly Dictionary<long, float> _remainingOnPause = new Dictionary<long, float>();
        private readonly Dictionary<long, int> _activeCollapseSec = new Dictionary<long, int>();

        internal bool BeginSession(string session)
        {
            if (_session == session) return false;
            _session = session;
            _autoExpandedSession = null;
            _expanded.Clear();
            _hovered.Clear();
            _offsets.Clear();
            _closeAt.Clear();
            _remainingOnPause.Clear();
            _activeCollapseSec.Clear();
            return true;
        }

        internal bool ShouldAutoExpandSession(string session)
        {
            return !string.IsNullOrEmpty(session) && _autoExpandedSession != session;
        }

        internal void MarkSessionAutoExpanded(string session)
        {
            _autoExpandedSession = session;
        }

        internal bool IsExpanded(long player) => player > 0 && _expanded.Contains(player);

        internal bool Toggle(long player) => Toggle(player, 0f, 0);

        internal bool Toggle(long player, float now, int autoCollapseSeconds)
        {
            if (player <= 0) return false;
            _offsets.Remove(player);
            if (_expanded.Remove(player))
            {
                ClearTimer(player);
                return false;
            }
            _expanded.Add(player);
            ArmTimer(player, now, autoCollapseSeconds);
            return true;
        }

        internal void OpenForEntry(long player, float now, int collapseSeconds)
        {
            if (player <= 0) return;
            _expanded.Add(player);
            ArmTimer(player, now, collapseSeconds);
        }

        internal void SetHovered(long player, bool hovered, float now)
        {
            if (player <= 0) return;
            bool wasHovered = _hovered.Contains(player);
            if (wasHovered == hovered) return;

            if (hovered) _hovered.Add(player);
            else _hovered.Remove(player);

            if (!_expanded.Contains(player)) return;
            if (!_activeCollapseSec.TryGetValue(player, out int sec) || sec <= 0) return;

            if (hovered)
            {
                if (_closeAt.TryGetValue(player, out float deadline) && deadline > 0f)
                {
                    _remainingOnPause[player] = Math.Max(HandRosterPolicy.HoverResumeGraceSeconds, deadline - now);
                    _closeAt.Remove(player);
                }
            }
            else if (_remainingOnPause.TryGetValue(player, out float remaining) && remaining > 0f)
            {
                _closeAt[player] = now + remaining;
                _remainingOnPause.Remove(player);
            }
        }

        internal void ExtendOnSnapshot(long player, float now)
        {
            if (player <= 0 || !_expanded.Contains(player)) return;
            if (!_activeCollapseSec.TryGetValue(player, out int sec) || sec <= 0) return;
            float duration = sec;
            if (_hovered.Contains(player))
            {
                _remainingOnPause.TryGetValue(player, out float curRem);
                _remainingOnPause[player] = Math.Max(curRem, duration);
            }
            else if (_closeAt.TryGetValue(player, out float deadline) && deadline > 0f)
            {
                _closeAt[player] = Math.Max(deadline, now + duration);
            }
        }

        internal bool TickTimers(float now)
        {
            if (_closeAt.Count == 0) return false;
            List<long> expired = null;
            foreach (var kv in _closeAt)
            {
                if (kv.Value > 0f && now >= kv.Value && !_hovered.Contains(kv.Key))
                {
                    if (expired == null) expired = new List<long>();
                    expired.Add(kv.Key);
                }
            }
            if (expired == null) return false;
            for (int i = 0; i < expired.Count; i++)
            {
                long pid = expired[i];
                _expanded.Remove(pid);
                _offsets.Remove(pid);
                ClearTimer(pid);
            }
            return true;
        }

        internal void ClearAllTimers()
        {
            _closeAt.Clear();
            _remainingOnPause.Clear();
            _activeCollapseSec.Clear();
        }

        private void ArmTimer(long player, float now, int collapseSeconds)
        {
            _remainingOnPause.Remove(player);
            if (collapseSeconds <= 0)
            {
                _activeCollapseSec.Remove(player);
                _closeAt.Remove(player);
                return;
            }
            _activeCollapseSec[player] = collapseSeconds;
            if (_hovered.Contains(player))
            {
                _closeAt.Remove(player);
                _remainingOnPause[player] = collapseSeconds;
            }
            else
            {
                _closeAt[player] = now + collapseSeconds;
            }
        }

        private void ClearTimer(long player)
        {
            _hovered.Remove(player);
            _closeAt.Remove(player);
            _remainingOnPause.Remove(player);
            _activeCollapseSec.Remove(player);
        }

        internal float Offset(long player, float maximum)
        {
            float offset; _offsets.TryGetValue(player, out offset);
            offset = HandRosterLayout.Clamp(offset, 0, Math.Max(0, maximum));
            _offsets[player] = offset; return offset;
        }

        internal void Scroll(long player, float delta, float maximum)
        {
            if (float.IsNaN(delta) || float.IsInfinity(delta)) return;
            _offsets[player] = HandRosterLayout.Clamp(Offset(player, maximum) + delta, 0, Math.Max(0, maximum));
        }
    }
}
