using Core.Scene;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>What the engine itself does for each second of the game, see SpeedRules.PhysicsStep and LongestFrame.</summary>
internal sealed class SpeedEngine
{
    private float _step, _longest;

    internal void Tick(float speed)
    {
        if (_step <= 0f)
        {
            _step = Time.fixedDeltaTime;
            _longest = Time.maximumDeltaTime;
        }
        SceneManager scenes = SimpleSingletonProvider<SceneManager>.hasInstance ? SimpleSingletonProvider<SceneManager>.inst : null;
        bool inMatch = scenes?.currentType != null && scenes.currentType.Value == SceneType.Battle;
        // First the longest frame, since a step is not allowed to be longer than that.
        float longest = SpeedRules.LongestFrame(_longest, speed), step = SpeedRules.PhysicsStep(_step, speed, inMatch);
        if (Mathf.Abs(Time.maximumDeltaTime - longest) > .001f) Time.maximumDeltaTime = longest;
        if (Mathf.Abs(Time.fixedDeltaTime - step) > .001f) Time.fixedDeltaTime = step;
    }

    internal void Release()
    {
        if (_step <= 0f) return;
        Time.fixedDeltaTime = _step;
        Time.maximumDeltaTime = _longest;
        _step = 0f;
    }
}

/// <summary>Writes the speed into the log whenever it has settled, so a report of a problem tells how fast the game was.</summary>
internal sealed class SpeedLog
{
    private const double Quiet = 1d;
    private float _seen = 1f, _said = 1f;
    private bool _system, _saidSystem;
    private double _since;

    internal void Tick(float speed, bool system, double real)
    {
        if (Mathf.Abs(speed - _seen) > .05f * Mathf.Max(1f, speed) || system != _system)
        {
            _seen = speed;
            _system = system;
            _since = real;
            return;
        }
        if (real - _since < Quiet || _seen == _said && _system == _saidSystem) return;
        _said = _seen;
        _saidSystem = _system;
        Debug.Log("[XingShu GameSpeed] 现在 " + SpeedRules.Name(Mathf.Round(_seen * 100f) / 100f) + "，加速方式：" + (_system ? "系统组件" : "游戏内"));
    }
}
