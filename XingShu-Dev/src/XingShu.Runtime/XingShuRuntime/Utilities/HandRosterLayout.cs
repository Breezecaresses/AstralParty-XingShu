using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    // Expansion belongs to the player, not their current ranking/row or the old dock.
    // Supports optional per-player auto-collapse timers with hover-pause and snapshot extension.
    internal sealed class HandRosterState
    {
        private string _session;
        private string _autoExpandedSession;
        private readonly HashSet<long> _expanded = new HashSet<long>();
        private readonly HashSet<long> _hovered = new HashSet<long>();
        private readonly Dictionary<long, float> _offsets = new Dictionary<long, float>();
        private readonly Dictionary<long, float> _steps = new Dictionary<long, float>();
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
            _steps.Clear();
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

        // step: from one card to the next. When that changes, the same card stays the first one.
        internal void Measure(long player, float step)
        {
            if (!(step > 0f)) return;
            if (_steps.TryGetValue(player, out float before) && before != step && _offsets.TryGetValue(player, out float offset))
                _offsets[player] = (float)Math.Round(offset / before) * step;
            _steps[player] = step;
        }

        internal float Offset(long player, float maximum)
        {
            float offset; _offsets.TryGetValue(player, out offset);
            offset = Within(offset, maximum);
            _offsets[player] = offset; return offset;
        }

        internal void Scroll(long player, float delta, float maximum)
        {
            if (float.IsNaN(delta) || float.IsInfinity(delta)) return;
            _offsets[player] = Within(Offset(player, maximum) + delta, maximum);
        }

        private static float Within(float offset, float maximum) => Math.Max(0f, Math.Min(offset, maximum));
    }
}
