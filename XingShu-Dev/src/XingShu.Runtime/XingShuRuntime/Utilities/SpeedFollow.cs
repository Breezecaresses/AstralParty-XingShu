using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Makes the interface keep up with the rest of the game. Its transitions, tweens and frame animations (the dice) run on
/// the unscaled clock by default, and the match waits for them to end.
/// </summary>
internal sealed class SpeedFollow
{
    private const float ClipsEvery = .1f;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly Type Tweens = typeof(GTweener).Assembly.GetType("FairyGUI.TweenManager");
    private static readonly FieldInfo ActiveTweens = Tweens?.GetField("_activeTweens", Hidden);
    private static readonly FieldInfo TweenCount = Tweens?.GetField("_totalActiveTweens", Hidden);
    private static readonly FieldInfo TimerItems = typeof(Timers).GetField("_items", Hidden);

    private readonly List<MovieClip> _clips = new List<MovieClip>();
    private float _nextClips;

    internal void Tick()
    {
        FollowTweens();
        if (Time.unscaledTime >= _nextClips)
        {
            _nextClips = Time.unscaledTime + ClipsEvery;
            FollowClips();
        }
    }

    // A tween takes its setting anew every time it starts, so there is nothing to put back.
    private static void FollowTweens()
    {
        if (ActiveTweens == null || TweenCount == null) throw new MissingFieldException("FairyGUI.TweenManager");
        // The game replaces the array when it grows.
        var tweens = (GTweener[])ActiveTweens.GetValue(null);
        int count = Math.Min((int)TweenCount.GetValue(null), tweens.Length);
        for (int i = 0; i < count; i++) tweens[i]?.SetIgnoreEngineTimeScale(false);
    }

    private void FollowClips()
    {
        if (TimerItems == null) throw new MissingFieldException("FairyGUI.Timers._items");
        for (int i = _clips.Count - 1; i >= 0; i--)
            if (_clips[i].isDisposed) _clips.RemoveAt(i);
        foreach (object key in ((IDictionary)TimerItems.GetValue(Timers.inst)).Keys)
        {
            if (!((key as Delegate)?.Target is MovieClip clip) || !clip.ignoreEngineTimeScale) continue;
            clip.ignoreEngineTimeScale = false;
            _clips.Add(clip);
        }
    }

    internal void Release()
    {
        foreach (MovieClip clip in _clips)
            if (!clip.isDisposed) clip.ignoreEngineTimeScale = true;
        _clips.Clear();
        _nextClips = 0f;
    }
}
