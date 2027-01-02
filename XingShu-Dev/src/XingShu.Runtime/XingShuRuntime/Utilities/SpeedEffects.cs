using System;
using GameLogic;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>Everything that has to be looked after while the game runs faster. One part failing takes none of the others down.</summary>
internal sealed class SpeedEffects
{
    private enum Part { Interface, EventCard, Videos, Countdowns, Network, Engine, Count }

    private readonly SpeedFollow _interface = new SpeedFollow();
    private readonly SpeedEventCard _card = new SpeedEventCard();
    private readonly SpeedVideos _videos = new SpeedVideos();
    private readonly SpeedClocks _countdowns = new SpeedClocks();
    private readonly SpeedNetwork _network = new SpeedNetwork();
    private readonly SpeedEngine _engine = new SpeedEngine();
    private readonly bool[] _failed = new bool[(int)Part.Count], _running = new bool[(int)Part.Count];

    internal bool AnyFailed { get; private set; }

    /// <param name="own">The speed set on the game's own clock.</param>
    /// <param name="system">The speed of the system clock.</param>
    /// <param name="videos">The part of it that videos follow by themselves.</param>
    internal void Tick(float own, float system, float videos, double real)
    {
        float all = own * system, film = all / Math.Max(.01f, videos);
        Run(Part.Interface, own > 1f, own, real);
        Run(Part.EventCard, all > 1f && SpeedSettings.KeepReadable, all, real);
        Run(Part.Videos, film > 1.005f, film, real);
        Run(Part.Countdowns, !SpeedRules.IsNormal(all) && !InReplay(), all, real);
        Run(Part.Network, system > 1f, system, real);
        Run(Part.Engine, all > 1f, all, real);
    }

    private static bool InReplay()
    {
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
        return logic?.replay?.Session != null && logic.replay.Session.IsReplay;
    }

    private void Run(Part part, bool wanted, float speed, double real)
    {
        int i = (int)part;
        if (!wanted || _failed[i])
        {
            Stop(part);
            return;
        }
        _running[i] = true;
        try
        {
            switch (part)
            {
                case Part.Interface: _interface.Tick(); break;
                case Part.EventCard: _card.Tick(speed); break;
                case Part.Videos: _videos.Tick(speed); break;
                case Part.Countdowns: _countdowns.Tick(real, SpeedSettings.RealClocks); break;
                case Part.Network: _network.Tick(real, speed); break;
                case Part.Engine: _engine.Tick(speed); break;
            }
        }
        catch (Exception ex)
        {
            _failed[i] = true;
            AnyFailed = true;
            Debug.LogWarning("[XingShu GameSpeed] " + part + " 不再跟随加速: " + ex.GetType().Name + " " + ex.Message);
            Stop(part);
        }
    }

    private void Stop(Part part)
    {
        int i = (int)part;
        if (!_running[i]) return;
        _running[i] = false;
        try
        {
            switch (part)
            {
                case Part.Interface: _interface.Release(); break;
                case Part.EventCard: _card.Release(); break;
                case Part.Videos: _videos.Release(); break;
                case Part.Countdowns: _countdowns.Forget(); break;
                case Part.Network: _network.Forget(); break;
                case Part.Engine: _engine.Release(); break;
            }
        }
        catch (Exception ex) { Debug.LogWarning("[XingShu GameSpeed] " + part + " 恢复原速时出错: " + ex.Message); }
    }

    internal void Release()
    {
        for (int i = 0; i < (int)Part.Count; i++) Stop((Part)i);
    }
}
