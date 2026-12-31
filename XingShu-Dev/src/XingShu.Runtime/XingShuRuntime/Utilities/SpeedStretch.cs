using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Waits that were made longer so that a faster game still leaves the time to read, and marks on the board. The game counts
/// both on its own clock and fixes their length when they start. When the speed changes on the way, what is left of them is
/// adjusted here; otherwise a banner from five times the speed would stay for many seconds after slowing down.
/// </summary>
internal static class SpeedStretch
{
    private const float Same = .0006f, Matters = .03f;
    private const int Most = 64;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    /// <summary>How long something takes on the clock of the game, and how fast that ran when this was worked out.</summary>
    internal struct Span
    {
        internal float Seconds, Clock;
    }

    private static readonly FieldInfo Runners = typeof(PlayerLoopHelper).GetField("runners", Hidden);
    private static readonly FieldInfo Items = Runners?.FieldType.GetElementType()?.GetField("loopItems", Hidden);
    private static readonly Type Promise = typeof(UniTask).GetNestedType("DelayPromise", Hidden);
    private static readonly FieldInfo Length = Promise?.GetField("delayTimeSpan", Hidden);
    private static readonly FieldInfo Passed = Promise?.GetField("elapsed", Hidden);

    private static List<Span> _waits = new List<Span>(), _marks = new List<Span>(), _next = new List<Span>();
    private static float _clock = 1f;
    private static bool _failed;

    /// <summary>Without this, nothing may be made longer than the game has it.</summary>
    internal static bool Works => !_failed && Runners != null && Items != null && Length != null && Passed != null;

    internal static void NoteWait(int milliseconds, float clock) => Note(_waits, milliseconds / 1000f, clock);

    internal static void NoteMark(float seconds, float clock) => Note(_marks, seconds, clock);

    private static void Note(List<Span> spans, float seconds, float clock)
    {
        // Most of them are long over. They are only sorted out when the speed changes.
        if (spans.Count >= Most) spans.RemoveAt(0);
        spans.Add(new Span { Seconds = seconds, Clock = Math.Max(1f, clock) });
    }

    /// <summary>In every frame, with the speed the game runs at from now on.</summary>
    internal static void Follow(float clock)
    {
        clock = Math.Max(1f, clock);
        if (Math.Abs(clock / _clock - 1f) < Matters) return;
        _clock = clock;
        if (_failed) return;
        try
        {
            if (_waits.Count > 0 && Works) Waits(clock);
            if (_marks.Count > 0) _marks = SpeedClocks.Stretch(_marks, clock);
        }
        catch (Exception ex)
        {
            _failed = true;
            Debug.LogWarning("[XingShu GameSpeed] 变速时不再调整停留时间: " + ex.GetType().Name + " " + ex.Message);
        }
    }

    private static void Waits(float clock)
    {
        _next.Clear();
        foreach (object runner in (IEnumerable)Runners.GetValue(null))
        {
            if (runner == null || !(Items.GetValue(runner) is Array items)) continue;
            foreach (object item in items)
            {
                if (item == null || item.GetType() != Promise) continue;
                if (!Find(_waits, (float)Length.GetValue(item), out Span span)) continue;
                span.Seconds = Left(span, (float)Passed.GetValue(item), clock);
                span.Clock = clock;
                Length.SetValue(item, span.Seconds);
                _next.Add(span);
            }
        }
        List<Span> old = _waits;
        _waits = _next;
        _next = old;
    }

    internal static bool Find(List<Span> spans, float seconds, out Span found)
    {
        for (int i = spans.Count - 1; i >= 0; i--)
        {
            if (Math.Abs(spans[i].Seconds - seconds) > Same) continue;
            found = spans[i];
            return true;
        }
        found = default;
        return false;
    }

    /// <summary>The new length: what has passed stays, the rest takes as long in real time as it would have.</summary>
    internal static float Left(Span span, float passed, float clock) => SpeedRules.Stretched(span.Seconds, passed, span.Clock, clock);
}
