#if !XINGSHU_ANDROID_PREVIEW
using System;
using System.Collections.Generic;
using UnityEngine;
using XingShu.Bridge;
using XingShuRuntime.Core;
using XingShuRuntime.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The ball sits on the desk of the computer while the player is in another window. The launcher draws it there and decides
/// where it is; here it is told how the ball is, and done what it asks for. There is nothing of it on phones.
/// </summary>
internal static class DeskBallLink
{
    private const double LookEvery = .25;
    // While the window is minimized the game can have a screen of next to nothing.
    private const int LeastScreen = 200;

    private static readonly DeskBallNews News = new DeskBallNews(BridgeProtocol.ProhibitedCredentialKeys);
    private static readonly DeskBallReturn Return = new DeskBallReturn();
    private static readonly PanelGuard Guard = new PanelGuard("DeskBall"), Parts = new PanelGuard("DeskBall part");

    private static double _looked = -1;
    // The launcher has heard that there is no ball yet, and then there was one.
    private static bool _greeted, _met;
    private static Rect _place;

    /// <summary>A launcher is there. What it asks for comes after this.</summary>
    internal static void Linked() => Begin();

    /// <summary>The launcher is gone, and the ball on the desk with it.</summary>
    internal static void Lost() => Begin();

    private static void Begin()
    {
        News.Forget();
        AutoFrontRuntime.ForgetWaiting();
        _looked = -1;
        _greeted = false;
        _met = false;
        try
        {
            if (AssistBallGUI.Instance != null) AssistBallGUI.Instance.SetAway(false);
        }
        catch (Exception ex) { Guard.Report(ex); }
    }

    internal static void Tick()
    {
        try
        {
            bool linked = XingShuBridgeClient.Instance.HubHasDeskBall;
            double now = ThinkingClock.RealSeconds();
            AssistBallGUI ball = AssistBallGUI.Instance;
            // While it cannot be drawn there is nothing to bring back, and the one on the desk waits for it.
            if (ball != null && Return.Due(ball.IsAway, linked, Application.isFocused && ball.IsReady, now)) ball.SetAway(false);
            if (!linked || !Guard.Ready || _looked >= 0 && Math.Abs(now - _looked) < LookEvery && !(ball != null && IsNew)) return;
            _looked = now;
            Say(false);
        }
        catch (Exception ex) { Guard.Report(ex); }
    }

    internal static void Execute(BridgeEnvelope message)
    {
        if (!XingShuBridgeClient.Instance.HubHasDeskBall) return;
        DeskBallOrder order = DeskBallOrder.Read(message?.payload, KnowsLook, KnowsFigure);
        if (order.Look != null) Safely(() => WearLook(order.Look));
        if (order.Figure != null) Safely(() => BallFigures.Chosen = order.Figure.Value);
        foreach (KeyValuePair<string, bool> one in order.Switches) Safely(() => XingShuUICenter.TurnSwitch(one.Key, one.Value));
        if (order.Shown != null) Safely(() =>
        {
            if (AssistBallGUI.Instance != null) AssistBallGUI.Instance.SetAway(!order.Shown.Value);
        });
        if (order.Tell) News.Forget();
        Safely(() => Say(true));
    }

    private static bool KnowsLook(string id) => Array.Exists(BallLook.All, look => look.Id == id);

    // Until the game has read its tables nobody knows who there is. The ball itself passes over a number that means nobody.
    private static bool KnowsFigure(int id) => BallFigures.All.Count == 0 || BallFigures.Find(id) != null;

    private static void WearLook(string id)
    {
        XingShuConfigService.SetString(XingShuConfigKeys.AssistLook, id);
        XingShuConfigService.Save();
        AssistBallGUI.RefreshLook();
    }

    // The launcher was told that there is no ball, and has not heard of one since.
    private static bool IsNew => _greeted && !_met;

    private static void Say(bool anyway)
    {
        AssistBallGUI ball = AssistBallGUI.Instance;
        if (ball == null)
        {
            // There is none yet. An older version says nothing at all, and the launcher has to tell the two apart.
            if (!_greeted) _greeted = XingShuBridgeClient.Instance.SendEnvelope(BridgeProtocol.TypeBallState, new Dictionary<string, object> { ["ready"] = false });
            return;
        }
        // The one on the desk has been waiting for it and jumps in. Until the launcher answers there would be two.
        bool first = IsNew;
        _met = true;
        if (first) ball.SetAway(true);
        Dictionary<string, object> said = News.Tell(See(ball), anyway);
        if (said != null && !XingShuBridgeClient.Instance.SendEnvelope(BridgeProtocol.TypeBallState, said)) News.Forget();
    }

    private static DeskBallSight See(AssistBallGUI ball)
    {
        var sight = new DeskBallSight
        {
            Ready = ball.IsReady, Shown = ball.IsReady && ball.IsHere, Hidden = !ball.IsVisible,
            Look = ball.LookNow.Id, Size = ball.Size, Alpha = ball.Alpha,
            Sits = BallFigures.Now, Figure = BallFigures.Chosen, Usual = BallFigures.Usual,
        };
        sight.Ink = BallFigures.Get(sight.Sits)?.Ink;
        // Known from an earlier time, while the game has not read its tables.
        if (sight.Usual == 0) sight.Usual = XingShuConfigService.GetInt(XingShuConfigKeys.AssistFigureUsual, 0);
        Safely(() => sight.Speed = AssistBallGUI.SpeedNow());
        Safely(() => sight.Quick = Switches());
        // Asked for in any case: it has to see how long something waits.
        Safely(() => sight.Turn = AutoFrontRuntime.WaitsForPlayer() && !Application.isFocused);

        // Away it stands where it was, and only the screen can have changed.
        if ((ball.IsHere || _place.width <= 0f) && Mathf.Min(Screen.width, Screen.height) >= LeastScreen) _place = ball.BallOnScreen;
        sight.X = _place.x;
        sight.Y = _place.y;
        sight.W = _place.width;
        sight.H = _place.height;
        return sight;
    }

    private static List<DeskSwitch> Switches()
    {
        List<KeyValuePair<CenterFeature, bool>> quick = XingShuUICenter.QuickSwitches();
        return quick?.ConvertAll(one => new DeskSwitch { Id = one.Key.Id, Name = one.Key.Name, On = one.Value });
    }

    // One part that fails must not keep the others from the launcher.
    private static void Safely(Action what)
    {
        try
        {
            what();
        }
        catch (Exception ex) { Parts.Report(ex); }
    }
}
#endif
