using System;
using Core.Net;
using Cysharp.Threading.Tasks;
using party.protocol;
using Tools;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Single-owner RPC coordinator for WatchJoinRoomS2C, WatchRefreshRoomStateS2C, and WatchExitRoomS2C.
    /// Prevents delegate wrap-fighting with SpectatorEventInterceptor and guarantees that silent probe
    /// replies are swallowed BEFORE SpectatorEventInterceptor or official WatchLogic ever sees them.
    /// Zero Harmony patches; 100% compatible with PC and Android/IL2CPP.
    /// </summary>
    internal static class WatchRpcHub
    {
        internal delegate bool WatchRefreshInterceptor(WatchRefreshRoomStateS2C model, int errId, bool isDispatch, out UniTask overrideTask);
        internal delegate bool WatchJoinInterceptor(WatchJoinRoomS2C model, int errId, bool isDispatch);
        internal delegate bool WatchExitInterceptor(WatchExitRoomS2C model, int errId, bool isDispatch);

        private static WatchJoinRoomS2CRPC.OnWatchJoinRoomS2CServerDelegate _prevJoin;
        private static WatchRefreshRoomStateS2CRPC.OnWatchRefreshRoomStateS2CServerDelegate _prevRefresh;
        private static WatchExitRoomS2CRPC.OnWatchExitRoomS2CServerDelegate _prevExit;

        private static WatchJoinRoomS2CRPC.OnWatchJoinRoomS2CServerDelegate _wrapJoin;
        private static WatchRefreshRoomStateS2CRPC.OnWatchRefreshRoomStateS2CServerDelegate _wrapRefresh;
        private static WatchExitRoomS2CRPC.OnWatchExitRoomS2CServerDelegate _wrapExit;

        internal static WatchJoinInterceptor OnJoinPreCheck;
        internal static WatchRefreshInterceptor OnRefreshPreCheck;
        internal static WatchExitInterceptor OnExitPreCheck;
        internal static Action<WatchExitRoomS2C, int, bool> OnExitPostHandled;

        internal static bool IsOwnedWatchJoin(Delegate d) => _wrapJoin != null && ReferenceEquals(d, _wrapJoin);
        internal static bool IsOwnedWatchRefresh(Delegate d) => _wrapRefresh != null && ReferenceEquals(d, _wrapRefresh);
        internal static bool IsOwnedWatchExit(Delegate d) => _wrapExit != null && ReferenceEquals(d, _wrapExit);

        internal static void EnsureInstalled()
        {
            var rpc = MonoSingletonProvider<NetManager>.inst?.RPC;
            if (rpc == null) return;

            if (rpc.WatchJoinRoomS2C != null)
            {
                if (_wrapJoin == null)
                {
                    _wrapJoin = HandleWatchJoin;
                }
                var cur = rpc.WatchJoinRoomS2C.OnWatchJoinRoomS2CServerCallBackAsync;
                if (cur != null && cur != _wrapJoin)
                {
                    _prevJoin = cur;
                    rpc.WatchJoinRoomS2C.OnWatchJoinRoomS2CServerCallBackAsync = _wrapJoin;
                }
            }

            if (rpc.WatchRefreshRoomStateS2C != null)
            {
                if (_wrapRefresh == null)
                {
                    _wrapRefresh = HandleWatchRefresh;
                }
                var cur = rpc.WatchRefreshRoomStateS2C.OnWatchRefreshRoomStateS2CServerCallBackAsync;
                if (cur != null && cur != _wrapRefresh)
                {
                    _prevRefresh = cur;
                    rpc.WatchRefreshRoomStateS2C.OnWatchRefreshRoomStateS2CServerCallBackAsync = _wrapRefresh;
                }
            }

            if (rpc.WatchExitRoomS2C != null)
            {
                if (_wrapExit == null)
                {
                    _wrapExit = HandleWatchExit;
                }
                var cur = rpc.WatchExitRoomS2C.OnWatchExitRoomS2CServerCallBackAsync;
                if (cur != null && cur != _wrapExit)
                {
                    _prevExit = cur;
                    rpc.WatchExitRoomS2C.OnWatchExitRoomS2CServerCallBackAsync = _wrapExit;
                }
            }
        }

        internal static void Uninstall()
        {
            OnJoinPreCheck = null;
            OnRefreshPreCheck = null;
            OnExitPreCheck = null;
            OnExitPostHandled = null;

            try
            {
                var rpc = MonoSingletonProvider<NetManager>.inst?.RPC;
                if (rpc == null) return;
                if (rpc.WatchJoinRoomS2C != null && rpc.WatchJoinRoomS2C.OnWatchJoinRoomS2CServerCallBackAsync == _wrapJoin && _prevJoin != null)
                {
                    rpc.WatchJoinRoomS2C.OnWatchJoinRoomS2CServerCallBackAsync = _prevJoin;
                }
                if (rpc.WatchRefreshRoomStateS2C != null && rpc.WatchRefreshRoomStateS2C.OnWatchRefreshRoomStateS2CServerCallBackAsync == _wrapRefresh && _prevRefresh != null)
                {
                    rpc.WatchRefreshRoomStateS2C.OnWatchRefreshRoomStateS2CServerCallBackAsync = _prevRefresh;
                }
                if (rpc.WatchExitRoomS2C != null && rpc.WatchExitRoomS2C.OnWatchExitRoomS2CServerCallBackAsync == _wrapExit && _prevExit != null)
                {
                    rpc.WatchExitRoomS2C.OnWatchExitRoomS2CServerCallBackAsync = _prevExit;
                }
            }
            catch { }
        }

        private static UniTask HandleWatchJoin(WatchJoinRoomS2C model, int errId, bool isDispatch)
        {
            try
            {
                var hook = OnJoinPreCheck;
                if (hook != null && hook(model, errId, isDispatch))
                {
                    return UniTask.CompletedTask;
                }
            }
            catch { }
            return _prevJoin != null ? _prevJoin(model, errId, isDispatch) : UniTask.CompletedTask;
        }

        private static UniTask HandleWatchRefresh(WatchRefreshRoomStateS2C model, int errId, bool isDispatch)
        {
            try
            {
                var hook = OnRefreshPreCheck;
                if (hook != null && hook(model, errId, isDispatch, out UniTask overrideTask))
                {
                    return overrideTask;
                }
            }
            catch { }
            return _prevRefresh != null ? _prevRefresh(model, errId, isDispatch) : UniTask.CompletedTask;
        }

        private static UniTask HandleWatchExit(WatchExitRoomS2C model, int errId, bool isDispatch)
        {
            try
            {
                var hook = OnExitPreCheck;
                if (hook != null && hook(model, errId, isDispatch))
                {
                    return UniTask.CompletedTask;
                }
            }
            catch { }

            UniTask task = _prevExit != null ? _prevExit(model, errId, isDispatch) : UniTask.CompletedTask;
            if (task.Status == UniTaskStatus.Pending)
            {
                return AwaitExitAndNotifyAsync(task, model, errId, isDispatch);
            }
            NotifyExitPostHandled(model, errId, isDispatch);
            return task;
        }

        private static async UniTask AwaitExitAndNotifyAsync(UniTask inner, WatchExitRoomS2C model, int errId, bool isDispatch)
        {
            try
            {
                await inner;
            }
            finally
            {
                NotifyExitPostHandled(model, errId, isDispatch);
            }
        }

        private static void NotifyExitPostHandled(WatchExitRoomS2C model, int errId, bool isDispatch)
        {
            try
            {
                OnExitPostHandled?.Invoke(model, errId, isDispatch);
            }
            catch { }
        }
    }
}
