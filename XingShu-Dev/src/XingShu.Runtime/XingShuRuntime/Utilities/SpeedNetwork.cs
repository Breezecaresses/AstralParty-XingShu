using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core.Net;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// With a faster system clock the game also believes sooner that the server does not answer: after three seconds instead of
/// fifteen at five times the speed. This gives requests and the heartbeat their real time back. Speeding up inside the game
/// does not touch these.
/// </summary>
internal sealed class SpeedNetwork
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly FieldInfo Heartbeat = typeof(NetManager).GetField("pingStartTime", Hidden);
    private static readonly FieldInfo Requests = typeof(CTimerSystem).GetField("m_AllTimers", Hidden);
    private static readonly FieldInfo Asked = typeof(CTimerSystem).Assembly.GetType("Tools.CTimerHandle")?.GetField("m_unLastCallTick", Hidden);

    // For what is shown only. Without them the rest still works.
    private static readonly FieldInfo Answered = typeof(NetManager).GetField("_clientUpdateServerTimeTick", Hidden);
    private static readonly MethodInfo Judge = typeof(NetManager).GetMethod("UpdatePingState", Hidden, null, new[] { typeof(float) }, null);
    private const int TooSlow = 300;

    private int? _answered;
    private HashSet<object> _known = new HashSet<object>(), _still = new HashSet<object>();
    private double _real = -1d, _rest;
    private float _game;

    internal void Tick(double real, float speed)
    {
        if (Heartbeat == null || Requests == null || Asked == null) throw new MissingFieldException("NetManager clocks");
        float game = Time.unscaledTime;
        double realDelta = _real < 0d ? 0d : real - _real;
        // Skip scene loads / pause stalls so a negative or huge delta never leaves debt in _rest.
        double ahead = _real < 0d || realDelta <= 0d || realDelta > 0.5d ? 0d : (game - _game) - realDelta;
        _real = real;
        _game = game;
        NetManager net = MonoSingletonProvider<NetManager>.hasInstance ? MonoSingletonProvider<NetManager>.inst : null;
        if (net == null || net.TimerSystem == null) return;

        // Frames are never exactly as long on both clocks, so what falls short is carried forward without building negative debt.
        _rest = Math.Max(0d, _rest + ahead);
        uint late = _rest >= .001d ? (uint)(_rest * 1000d) : 0u;
        _rest -= late / 1000d;
        if (late > 0u) Heartbeat.SetValue(net, (float)Heartbeat.GetValue(net) + late / 1000f);
        ShowReal(net, late, speed);

        _still.Clear();
        if (Requests.GetValue(net.TimerSystem) is IDictionary requests)
            foreach (object request in requests.Values)
            {
                _still.Add(request);
                if (late > 0u && _known.Contains(request)) Asked.SetValue(request, (uint)Asked.GetValue(request) + late);
            }
        HashSet<object> gone = _known;
        _known = _still;
        _still = gone;
    }

    /// <summary>The time of the server goes on from its last answer by the same clock, and the ping is measured with it.</summary>
    private void ShowReal(NetManager net, uint late, float speed)
    {
        if (Answered == null || Answered.FieldType != typeof(int)) return;
        int at = (int)Answered.GetValue(net);
        if (_answered != null && at != _answered && net.PingTime > 0)
        {
            net.PingTime = Math.Max(1, (int)(net.PingTime / speed));
            // A slow one makes the game connect again, which it has already looked into.
            if (net.PingTime < TooSlow) Judge?.Invoke(net, new object[] { (float)net.PingTime });
        }
        at = unchecked(at + (int)late);
        if (late > 0u) Answered.SetValue(net, at);
        _answered = at;
    }

    internal void Forget()
    {
        _answered = null;
        _known.Clear();
        _still.Clear();
        _real = -1d;
        _rest = 0d;
    }
}
