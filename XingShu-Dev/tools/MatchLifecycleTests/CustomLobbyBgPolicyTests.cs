using System;
using XingShuRuntime.Utilities;

internal static class CustomLobbyBgPolicyTests
{
    private static int _passed;

    private static void Assert(bool cond, string message)
    {
        if (!cond)
        {
            throw new Exception("FAIL: " + message);
        }
        _passed++;
    }

    public static int Main()
    {
        // 1. Healthy advancing video -> no watchdog action
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: true, isPaused: false, isPrepared: true, rtCreated: true,
                currentTime: 12.4, videoLength: 109.0,
                secondsSinceProgress: 0.05, secondsSinceStarted: 12.0, consecutiveSoftRestarts: 0)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.None,
            "Healthy advancing video should take no action");

        // 2. Post-battle Windows Media Foundation stall: isPlaying=true but frozen for >=2.5s -> FullRecreateRecovery
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: true, isPaused: false, isPrepared: true, rtCreated: true,
                currentTime: 12.4, videoLength: 109.0,
                secondsSinceProgress: 2.6, secondsSinceStarted: 3.0, consecutiveSoftRestarts: 0)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.FullRecreateRecovery,
            "Frozen isPlaying=true video must escalate to FullRecreateRecovery");

        // 3. Lost RenderTexture GPU surface -> immediate FullRecreateRecovery
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: true, isPaused: false, isPrepared: true, rtCreated: false,
                currentTime: 12.4, videoLength: 109.0,
                secondsSinceProgress: 0.0, secondsSinceStarted: 0.1, consecutiveSoftRestarts: 0)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.FullRecreateRecovery,
            "Uncreated RenderTexture must trigger FullRecreateRecovery");

        // 4. Legacy 0.35s bug regression: !playing && !paused at 0.4s mid-video MUST NOT reset!
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: false, isPaused: false, isPrepared: true, rtCreated: true,
                currentTime: 0.0, videoLength: 109.0,
                secondsSinceProgress: 0.4, secondsSinceStarted: 0.4, consecutiveSoftRestarts: 0)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.None,
            "0.4s startup grace must not trigger reset loop");

        // 5. Mid-video stop after 1.3s: single SoftLoopRestart, then escalates to FullRecreateRecovery (no infinite loop!)
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: false, isPaused: false, isPrepared: true, rtCreated: true,
                currentTime: 5.0, videoLength: 109.0,
                secondsSinceProgress: 1.3, secondsSinceStarted: 1.3, consecutiveSoftRestarts: 0)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.SoftLoopRestart,
            "First unexpected mid-video stop tries one soft restart");
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: false, isPaused: false, isPrepared: true, rtCreated: true,
                currentTime: 0.0, videoLength: 109.0,
                secondsSinceProgress: 1.5, secondsSinceStarted: 1.5, consecutiveSoftRestarts: 1)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.FullRecreateRecovery,
            "Repeated unexpected stop must escalate to FullRecreateRecovery instead of looping");

        // 6. Genuine EOF wrap -> SoftLoopRestart
        Assert(
            CustomLobbyBgPolicy.EvaluateVideoWatchdog(
                isPlaying: false, isPaused: false, isPrepared: true, rtCreated: true,
                currentTime: 108.9, videoLength: 109.0,
                secondsSinceProgress: 0.1, secondsSinceStarted: 108.9, consecutiveSoftRestarts: 0)
            == CustomLobbyBgPolicy.LobbyVideoWatchdogAction.SoftLoopRestart,
            "Genuine EOF should perform soft loop wrap");

        // 7. Frozen video clock MUST NOT yank companion audio backward every 3s
        Assert(
            !CustomLobbyBgPolicy.ShouldSyncCompanionAudioDrift(
                videoAdvancing: false, videoTime: 12.0, audioTime: 15.1, videoLength: 109.0, thresholdSeconds: 1.25),
            "Frozen video must never trigger companion audio seek-back");

        // 8. Advancing video with real drift syncs audio
        Assert(
            CustomLobbyBgPolicy.ShouldSyncCompanionAudioDrift(
                videoAdvancing: true, videoTime: 20.0, audioTime: 22.0, videoLength: 109.0, thresholdSeconds: 1.25),
            "Advancing video with 2.0s drift should sync audio");

        // 9. Loop seam wrap (108.9s vs 0.1s on 109.0s video) is 0.2s apart -> must NOT spuriously seek
        Assert(
            !CustomLobbyBgPolicy.ShouldSyncCompanionAudioDrift(
                videoAdvancing: true, videoTime: 108.9, audioTime: 0.1, videoLength: 109.0, thresholdSeconds: 1.25),
            "Loop seam wrap distance is 0.2s and must not trigger seek");

        Console.WriteLine("PASS: CustomLobbyBgPolicyTests (" + _passed + "/" + _passed + ")");
        return 0;
    }
}
