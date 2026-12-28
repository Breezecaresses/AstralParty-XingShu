using System;
using System.Collections.Generic;
using System.Text;
using GameLogic;
using Tools;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Bridge;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShu.Runtime
{
    /// <summary>
    /// Voluntary, anonymous end-of-match replayId reporter (dual-platform PC &amp; Android IL2CPP safe).
    /// Sends ONLY the official numeric replayId pointer to XingShu cloud so the server can independently
    /// verify the match directly from official Feimo/Tencent replay CDN (zero client-trusted scores,
    /// zero account credentials, zero blocking of Unity main thread).
    /// </summary>
    internal static class MatchReplayReporter
    {
        private const string PrimaryOrigin = "https://astralparty-xingshu.lanxichaxu.cn";
        private const string FallbackOrigin = "https://124.221.176.134";
        private const string EndpointPath = "/api/stats/report-replay";

        private const double InitialDelaySeconds = 12.0d;
        private const double RequestTimeoutSeconds = 12.0d;
        private const double RetryBackoffSeconds = 20.0d;
        private const int MaxRetries = 2;
        private const int MaxDedupEntries = 128;
        private const int MaxQueueSize = 16;

        private sealed class PendingReport
        {
            public string ReplayId;
            public int MapType;
            public long FinishTime;
            public double DueAt;
            public int Attempt;
        }

        private static readonly List<PendingReport> Queue = new List<PendingReport>(8);
        private static readonly HashSet<string> SeenReplayIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> SeenOrder = new Queue<string>(MaxDedupEntries + 2);

        private static PendingReport _inFlightItem;
        private static UnityWebRequest _inFlightReq;
        private static double _inFlightStartedAt;

        internal static bool IsEnabled =>
            XingShuConfigService.GetBool(
                XingShuConfigKeys.TelemetryReplayUploadEnabled,
                XingShuConfigKeys.TelemetryReplayUploadEnabledDefault);

        internal static bool IsValidReplayId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            int len = raw.Length;
            if (len < 10 || len > 30) return false;
            for (int i = 0; i < len; i++)
            {
                char c = raw[i];
                if (c < '0' || c > '9') return false;
            }
            return true;
        }

        internal static void ObserveSettlement(party.protocol.GameFinishS2C finish)
        {
            try
            {
                if (!IsEnabled || finish == null) return;
                if (finish.FinishTime <= 0 || finish.MapType <= 0) return;

                string replayId = (finish.ReplayId ?? string.Empty).Trim();
                if (!IsValidReplayId(replayId)) return;

                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var logic = SimpleSingletonProvider<GameLogicManager>.inst;
                    if (logic != null && (logic.replay?.Session?.IsReplay == true || logic.watch?.PlayerIsWatcher() == true))
                    {
                        return;
                    }
                }

                if (!SeenReplayIds.Add(replayId)) return;
                SeenOrder.Enqueue(replayId);
                while (SeenOrder.Count > MaxDedupEntries)
                {
                    string oldest = SeenOrder.Dequeue();
                    SeenReplayIds.Remove(oldest);
                }

                if (Queue.Count >= MaxQueueSize)
                {
                    Queue.RemoveAt(0);
                }
                Queue.Add(new PendingReport
                {
                    ReplayId = replayId,
                    MapType = finish.MapType,
                    FinishTime = finish.FinishTime,
                    DueAt = ThinkingClock.RealSeconds() + InitialDelaySeconds,
                    Attempt = 0
                });
                XingShuRuntimeHost.LogLifecycle("[ReplayTelemetry] Queued replayId=" + replayId + " (mapType=" + finish.MapType + ")");
            }
            catch
            {
                // Telemetry must never interfere with match settlement or UI.
            }
        }

        internal static void Tick()
        {
            if (_inFlightReq == null && Queue.Count == 0) return;
            try
            {
                if (!IsEnabled)
                {
                    ClearPending();
                    return;
                }

                double now = ThinkingClock.RealSeconds();
                if (_inFlightReq != null)
                {
                    bool timedOut = !_inFlightReq.isDone && (now - _inFlightStartedAt) >= RequestTimeoutSeconds;
                    if (!_inFlightReq.isDone && !timedOut) return;

                    PendingReport doneItem = _inFlightItem;
                    long code = 0;
                    bool ok = false;
                    if (timedOut)
                    {
                        try { _inFlightReq.Abort(); } catch { }
                    }
                    else
                    {
                        code = _inFlightReq.responseCode;
                        ok = _inFlightReq.result == UnityWebRequest.Result.Success && code >= 200 && code < 300;
                    }
                    try { _inFlightReq.Dispose(); } catch { }
                    _inFlightReq = null;
                    _inFlightItem = null;

                    if (ok)
                    {
                        XingShuRuntimeHost.LogLifecycle("[ReplayTelemetry] Reported replayId=" + (doneItem?.ReplayId ?? "") + " (HTTP " + code + ")");
                    }
                    else if (doneItem != null)
                    {
                        // Drop immediately on 4xx client errors (except 429 rate-limit); retry transient network/5xx up to MaxRetries.
                        bool retryable = timedOut || code <= 0 || code == 429 || code >= 500;
                        if (retryable && doneItem.Attempt < MaxRetries)
                        {
                            doneItem.Attempt++;
                            doneItem.DueAt = now + RetryBackoffSeconds * doneItem.Attempt;
                            if (Queue.Count < MaxQueueSize)
                            {
                                Queue.Add(doneItem);
                            }
                        }
                    }
                    return;
                }

                int readyIdx = -1;
                for (int i = 0; i < Queue.Count; i++)
                {
                    if (Queue[i].DueAt <= now)
                    {
                        readyIdx = i;
                        break;
                    }
                }
                if (readyIdx < 0) return;

                PendingReport next = Queue[readyIdx];
                Queue.RemoveAt(readyIdx);
                StartRequest(next, now);
            }
            catch
            {
                AbortInFlight();
            }
        }

        private static void StartRequest(PendingReport item, double now)
        {
            string origin = item.Attempt == 0 ? PrimaryOrigin : FallbackOrigin;
            string platformTag;
#if XINGSHU_ANDROID_PREVIEW
            platformTag = "android";
#else
            platformTag = Application.platform == RuntimePlatform.Android ? "android" : "pc";
#endif
            var payload = new Dictionary<string, object>
            {
                ["replayId"] = item.ReplayId,
                ["mapType"] = item.MapType,
                ["finishTime"] = item.FinishTime,
                ["clientPlatform"] = platformTag,
                ["runtimeVersion"] = XingShuRuntimeHost.RuntimeVersion
            };
            string json = BridgeJson.Serialize(payload);
            var req = new UnityWebRequest(origin + EndpointPath, "POST");
            try
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 0; // Manual wall-clock timeout via ThinkingClock.RealSeconds() resists game speed-hack
                req.redirectLimit = 0;
                req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                req.SendWebRequest();
                _inFlightReq = req;
                _inFlightItem = item;
                _inFlightStartedAt = now;
            }
            catch
            {
                try { req.Dispose(); } catch { }
            }
        }

        private static void AbortInFlight()
        {
            if (_inFlightReq != null)
            {
                try { _inFlightReq.Abort(); } catch { }
                try { _inFlightReq.Dispose(); } catch { }
                _inFlightReq = null;
            }
            _inFlightItem = null;
        }

        internal static void ClearPending()
        {
            AbortInFlight();
            Queue.Clear();
        }

        internal static void Reset()
        {
            ClearPending();
            SeenReplayIds.Clear();
            SeenOrder.Clear();
        }
    }
}
