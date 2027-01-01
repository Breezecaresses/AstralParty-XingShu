using FairyGUI;
using System.Reflection;
using Tools;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The card of an event comes in, stays and leaves in one transition, so no wait can be made longer for it. Whichever way
/// the game is sped up, this slows that transition down until there is time to read.
/// </summary>
internal sealed class SpeedEventCard
{
    private static readonly FieldInfo Seconds = typeof(Transition).GetField("_totalDuration", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private Transition _card;
    private float _own = 1f;

    internal void Tick(float clock)
    {
        UIManager ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
        Transition card = (ShownNativeWindows.Find<LandEventWindow>(ui)?.contentPane as UILandEventWindow)?.showCard;
        if (!ReferenceEquals(card, _card)) Release();
        if (card == null) return;
        if (_card == null)
        {
            _card = card;
            _own = card.timeScale;
        }
        float rate = _own * SpeedRules.HoldingRate(Seconds?.GetValue(card) is float seconds ? seconds : 0f, clock);
        if (!Mathf.Approximately(card.timeScale, rate)) card.timeScale = rate;
    }

    internal void Release()
    {
        Transition card = _card;
        _card = null;
        if (card == null) return;
        // The window may be gone by now.
        try { card.timeScale = _own; }
        catch { }
    }
}
