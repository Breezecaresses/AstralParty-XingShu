using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using GameLogic;
using Tools;

class ThinkingTimeTests {
    static void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS " + text); }
    static void Main() {
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;

        // 1. Default server-cap calibration (<= 145s) prevents half-bar server timeouts
        Check(ThinkingTime.ServerCapEnabled, "server-cap calibration is enabled by default");
        Check(ThinkingTime.ScaleSeconds(30) == 145, "default 10x on 30s base caps safely at 145s");
        Check(ThinkingTime.ScaleSeconds(20) == 145, "default 10x on 20s base caps safely at 145s");
        Check(ThinkingTime.ScaleSeconds(12.5f) == 125f, "12.5s * 10x = 125s stays below 145s cap");
        Check(ThinkingTime.ScaleSeconds(200) == 200, "vanilla base larger than 145s is never shortened");
        Check(ThinkingTime.ScaleSeconds(0) == 0 && ThinkingTime.ScaleSeconds(-1) == -1, "disabled timer sentinels remain unchanged");

        // 2. Disabling server cap restores raw 10x / 20x scaling
        ThinkingTime.ServerCapEnabled = false;
        Check(ThinkingTime.ScaleSeconds(30) == 300 && ThinkingTime.ScaleSeconds(12.5f) == 125f, "uncapped hero and operation timer values scale tenfold");

        XingShuConfigService.Enabled = false;
        Check(ThinkingTime.ScaleSeconds(30) == 30, "user can disable multiplier");
        XingShuConfigService.Enabled = true; logic.watch.Watching = true;
        Check(ThinkingTime.ScaleSeconds(30) == 30, "spectators keep official timers");
        logic.watch.Watching = false; logic.replay.Session.IsReplay = true;
        Check(ThinkingTime.ScaleSeconds(30) == 30, "replays keep official timers");
        logic.replay.Session.IsReplay = false;

        // 3. GameSpeed module integration: ThinkingTime loads under GameSpeedControllerGUI without standalone thinking-time
        LauncherModules.AllowThinkingTime = false;
        LauncherModules.AllowGameSpeed = true;
        Check(ThinkingTime.Enabled, "ThinkingTime is enabled when only game-speed module is installed");
        LauncherModules.AllowGameSpeed = false;
        Check(!ThinkingTime.Enabled, "ThinkingTime is disabled when neither game-speed nor thinking-time is installed");
        LauncherModules.AllowGameSpeed = true;

        // 4. Progress ownership & stale callback isolation
        var window = new UI.OperateTimeWindow();
        object first = new object(), second = new object();
        ThinkingTime.ScaleSeconds(30f); // sets lastBase=30, lastEff=300 (uncapped)
        ThinkingTime.BeginProgress(first, 300);
        ThinkingTime.UpdateProgress(window, 300, 15, "first", false, first);
        Check(window.Calls == 1 && window.Total == 300 && window.Elapsed == 15 && !ThinkingTime.AllowRemoteProgress(),
            "local real-clock progress excludes remote repainting");
        ThinkingTime.BeginProgress(second, 450);
        ThinkingTime.UpdateProgress(window, 450, 7, "second", false, second);
        ThinkingTime.UpdateProgress(window, 300, 290, "old first", false, first);
        Check(window.Calls == 2 && window.Total == 450 && window.Elapsed == 7,
            "old operation callback cannot repaint the current window");
        ThinkingTime.UpdateProgress(window, 450, 3, "second", false, second);
        Check(window.Elapsed == 7, "same operation cannot move displayed progress backwards");
        ThinkingTime.UpdateProgress(window, 0, 0, "old first ended", false, first);
        Check(window.Calls == 3 && !ThinkingTime.AllowRemoteProgress(), "old operation completion cannot clear a newer progress bar");
        ThinkingTime.UpdateProgress(window, 0, 0, "second ended", false, second);
        Check(window.Calls == 4 && window.Total == 0 && ThinkingTime.AllowRemoteProgress(), "current operation completion releases progress ownership");
        ThinkingTime.BeginProgress(first, 300);
        ThinkingTime.ClearProgress();
        ThinkingTime.UpdateProgress(window, 300, 20, "disposed", false, first);
        Check(window.Calls == 4 && ThinkingTime.AllowRemoteProgress(), "room disposal blocks late local callbacks");
        logic.watch.Watching = true;
        ThinkingTime.BeginProgress(first, 30);
        ThinkingTime.UpdateProgress(window, 30, 2, "official spectator", false, second);
        Check(window.Calls == 5 && window.Total == 30 && ThinkingTime.AllowRemoteProgress(), "spectator progress remains owned by official timers");
        logic.watch.Watching = false; XingShuConfigService.Enabled = false;
        ThinkingTime.BeginProgress(first, 30);
        ThinkingTime.UpdateProgress(window, 30, 3, "official disabled", false, second);
        Check(window.Calls == 6 && window.Elapsed == 3 && ThinkingTime.AllowRemoteProgress(), "disabling tenfold thinking restores official progress updates");

        // 5. Scale bounds (uncapped)
        XingShuConfigService.Enabled = true; XingShuConfigService.Scale = 10f;
        Check(ThinkingTime.ScaleMultiplier == 10f, "default thinking time scale is 10x");
        ThinkingTime.ScaleMultiplier = 1f;
        Check(ThinkingTime.ScaleMultiplier == 1f && ThinkingTime.ScaleSeconds(30) == 30, "minimum 1x matches original speed");
        ThinkingTime.ScaleMultiplier = 20f;
        Check(ThinkingTime.ScaleMultiplier == 20f && ThinkingTime.ScaleSeconds(30) == 600, "maximum 20x uncapped scales twentyfold");
        ThinkingTime.ScaleMultiplier = 0.2f;
        Check(ThinkingTime.ScaleMultiplier == 1f, "below-minimum clamps to 1x");
        ThinkingTime.ScaleMultiplier = 99f;
        Check(ThinkingTime.ScaleMultiplier == 20f, "above-maximum clamps to 20x");
        ThinkingTime.ScaleMultiplier = 10f;
        Check(ThinkingTime.ScaleSeconds(30) == 300, "restores 10x uncapped scale cleanly");

        // 6. Live mid-turn capped full-bar completion + mid-turn cap toggle + mid-turn scale down
        ThinkingTime.ServerCapEnabled = true;
        ThinkingTime.ScaleMultiplier = 20f;
        var capWin = new UI.OperateTimeWindow();
        object capOwner = new object();
        double capNow = 500d;
        float capClockVal = 0f;
        bool capDone = false;
        float effDur = ThinkingTime.ScaleSeconds(30f); // 145f (base=30f)
        Check(Math.Abs(effDur - 145f) < 0.01f, "20x with server cap enabled produces 145s effective duration");
        ThinkingTime.BeginProgress(capOwner, effDur);
        Check(ThinkingTime.ActiveCappedByServerLimit && Math.Abs(ThinkingTime.ActiveBaseDuration - 30f) < 0.01f,
            "Progress records true 30s base duration and ActiveCappedByServerLimit=true");
        var capClock = new ThinkingClock(
            0f, effDur, () => capDone = true, () => {}, v => capClockVal = v,
            () => capNow, () => ThinkingTime.ActiveScale,
            ThinkingClock.PendingBaseDurationResolver, ThinkingClock.LiveDurationResolver);

        // Advance 72.5s (halfway of 145s)
        capNow += 72.5d;
        capClock.Tick(0f);
        ThinkingTime.UpdateProgress(capWin, (int)effDur, capClockVal, "self", true, capOwner);
        Check(capWin.Total == 145 && Math.Abs(capWin.Elapsed - 72.5f) < 0.1f && !capDone,
            "72.5 real seconds reaches exactly 50% (72.5/145)");

        // Toggle server cap OFF mid-turn: 20x * 30s = 600s total; 50% progress = 300/600!
        ThinkingTime.ServerCapEnabled = false;
        ThinkingTime.UpdateProgress(capWin, (int)effDur, capClockVal, "self", true, capOwner);
        Check(capWin.Total == 600 && Math.Abs(capWin.Elapsed - 300f) < 0.5f && !ThinkingTime.ActiveCappedByServerLimit,
            "toggling server cap OFF mid-turn seamlessly expands bar to 300/600");

        // Toggle server cap ON again and drop to 2x (60s total -> 50% = 30/60 -> 30s real left)
        ThinkingTime.ServerCapEnabled = true;
        ThinkingTime.ScaleMultiplier = 2f;
        ThinkingTime.UpdateProgress(capWin, (int)effDur, capClockVal, "self", true, capOwner);
        Check(capWin.Total == 60 && Math.Abs(capWin.Elapsed - 30f) < 0.5f && !ThinkingTime.ActiveCappedByServerLimit,
            "mid-turn 20x->2x immediately drops bar to 30/60 (uncapped)");

        // Advance remaining 30 real seconds -> must reach 100% cleanly!
        capNow += 30d;
        capClock.Tick(0f);
        ThinkingTime.UpdateProgress(capWin, (int)effDur, capClockVal, "self", true, capOwner);
        Check(capDone && capWin.Total == 60 && Math.Abs(capWin.Elapsed - 60f) < 0.1f,
            "remaining 30 real seconds completes ThinkingClock and fills bar to 60/60 (100%)");
        ThinkingTime.ClearProgress();

        // 7. Uncapped live mid-turn multiplier adjustments (10x -> 20x and 20x -> 1x)
        ThinkingTime.ServerCapEnabled = false;
        var liveWin = new UI.OperateTimeWindow();
        object liveOwner = new object();
        double fakeClock = 100d;
        float liveScale = 10f;
        float lastClockVal = 0f;
        bool clockDone = false;
        var liveClock = new ThinkingClock(0f, 300f, () => clockDone = true, () => {}, v => lastClockVal = v, () => fakeClock, () => liveScale);

        ThinkingTime.ScaleMultiplier = 10f;
        ThinkingTime.ScaleSeconds(30f);
        ThinkingTime.BeginProgress(liveOwner, 300f);
        fakeClock += 10d;
        liveClock.Tick(0f);
        ThinkingTime.UpdateProgress(liveWin, 300, lastClockVal, "self", false, liveOwner);
        Check(Math.Abs(lastClockVal - 10f) < 0.01f && liveWin.Total == 300 && Math.Abs(liveWin.Elapsed - 10f) < 0.01f,
            "10s elapsed at 10x renders 10/300");
        Check(ThinkingTime.HasActiveTurnTimer && Math.Abs(ThinkingTime.ActiveRemainingSeconds - 290f) < 0.2f,
            "telemetry reports 290s remaining at 10x");

        liveScale = 20f;
        ThinkingTime.ScaleMultiplier = 20f;
        Check(Math.Abs(ThinkingTime.ActiveScaledDuration - 600f) < 0.2f && Math.Abs(ThinkingTime.ActiveRemainingSeconds - 580f) < 0.2f,
            "mid-turn 10x->20x immediately doubles live duration to 600s and remaining to 580s");
        fakeClock += 20d;
        liveClock.Tick(0f);
        ThinkingTime.UpdateProgress(liveWin, 300, lastClockVal, "self", false, liveOwner);
        Check(Math.Abs(lastClockVal - 20f) < 0.01f && liveWin.Total == 600 && Math.Abs(liveWin.Elapsed - 40f) < 0.05f,
            "20 real seconds at 20x advances 10 virtual units (20/300) and displays 40/600 (560s left)");

        liveScale = 1f;
        ThinkingTime.ScaleMultiplier = 1f;
        ThinkingTime.UpdateProgress(liveWin, 300, lastClockVal, "self", false, liveOwner);
        Check(liveWin.Total == 30 && Math.Abs(liveWin.Elapsed - 2f) < 0.05f,
            "mid-turn 20x->1x immediately updates bar to 2/30 (28s real left)");
        fakeClock += 28d;
        liveClock.Tick(0f);
        Check(clockDone && Math.Abs(lastClockVal - 300f) < 0.01f,
            "finishing remaining 28 real seconds at 1x completes ThinkingClock cleanly");
        ThinkingTime.ClearProgress();

        // 8. Pure 145s full-bar run (base=30s, 10x, server cap ON) reaches 100% before 150s server limit
        ThinkingTime.ServerCapEnabled = true;
        ThinkingTime.ScaleMultiplier = 10f;
        var fullWin = new UI.OperateTimeWindow();
        object fullOwner = new object();
        double fullNow = 1000d;
        float fullVal = 0f;
        bool fullDone = false;
        float fullEff = ThinkingTime.ScaleSeconds(30f);
        ThinkingTime.BeginProgress(fullOwner, fullEff);
        var fullClock = new ThinkingClock(
            0f, fullEff, () => fullDone = true, () => {}, v => fullVal = v,
            () => fullNow, () => ThinkingTime.ActiveScale,
            ThinkingClock.PendingBaseDurationResolver, ThinkingClock.LiveDurationResolver);
        fullNow += 142d;
        fullClock.Tick(0f);
        ThinkingTime.UpdateProgress(fullWin, (int)fullEff, fullVal, "self", true, fullOwner);
        Check(!fullDone && fullWin.Total == 145 && Math.Abs((fullWin.Total - fullWin.Elapsed) - 3f) < 0.1f,
            "at 142s real time, 3s remain to trigger official warning effect");
        fullNow += 3d;
        fullClock.Tick(0f);
        ThinkingTime.UpdateProgress(fullWin, (int)fullEff, fullVal, "self", true, fullOwner);
        Check(fullDone && fullWin.Total == 145 && Math.Abs(fullWin.Elapsed - 145f) < 0.1f,
            "at 145s real time, progress bar fills to 100% (145/145) before 150s server cutoff");
        ThinkingTime.ClearProgress();
    }
}

namespace UnityEngine { public class GameObject {} }
namespace UI {
    public class OperateTimeWindow {
        public int Calls, Total; public float Elapsed;
        public void UpdateOperationProgress(int total, float elapsed, string head, bool warning) { Calls++; Total = total; Elapsed = elapsed; }
    }
}
namespace Tools { public static class SimpleSingletonProvider<T> where T:new() { public static T inst = new T(); } }
namespace GameLogic {
    public class Watch { public bool Watching; public bool PlayerIsWatcher() => Watching; }
    public class ReplaySession { public bool IsReplay; }
    public class Replay { public ReplaySession Session = new ReplaySession(); }
    public class GameLogicManager { public Watch watch = new Watch(); public Replay replay = new Replay(); }
}
namespace XingShuRuntime.Utilities {
    public sealed class GameSpeedControllerGUI {}
}
namespace XingShuRuntime.Core {
    internal static class LauncherModules {
        public static bool AllowThinkingTime = false;
        public static bool AllowGameSpeed = true;
        public static bool CanLoad(string typeName) {
            if (typeName == "ThinkingTime") return AllowThinkingTime;
            if (typeName == "GameSpeedControllerGUI") return AllowGameSpeed;
            return false;
        }
    }
    internal static class XingShuConfigKeys {
        internal const string ThinkingTimeScale = "XINGSHU_THINKING_TIME_SCALE";
        internal const float ThinkingTimeScaleMin = 1.0f;
        internal const float ThinkingTimeScaleMax = 20.0f;
        internal const float ThinkingTimeScaleDefault = 10.0f;
        internal const string ThinkingTimeServerCapEnabled = "XINGSHU_THINKING_TIME_SERVER_CAP";
        internal const bool ThinkingTimeServerCapEnabledDefault = true;
        internal const float ThinkingTimeServerSafeMaxSeconds = 145.0f;
    }
    public static class XingShuConfigService {
        public static bool Enabled = true, ServerCap = true, Saved;
        public static float Scale = 10f;
        public static bool GetBool(string key, bool fallback) {
            if (key == XingShuConfigKeys.ThinkingTimeServerCapEnabled) return ServerCap;
            return Enabled;
        }
        public static void SetBool(string key, bool value) {
            if (key == XingShuConfigKeys.ThinkingTimeServerCapEnabled) ServerCap = value;
            else Enabled = value;
        }
        public static float GetFloat(string key, float fallback, float min, float max) => Math.Max(min, Math.Min(max, Scale));
        public static void SetFloat(string key, float value, float min, float max) { Scale = Math.Max(min, Math.Min(max, value)); }
        public static void Save() { Saved = true; }
    }
}
