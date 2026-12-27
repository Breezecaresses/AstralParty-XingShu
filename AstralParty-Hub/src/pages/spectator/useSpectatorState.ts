import { useState, useEffect, useCallback, useRef } from 'react';
import { useLocation } from 'react-router-dom';
import { listen } from '@tauri-apps/api/event';
import { api } from '../../shared/api/tauri';
import { platformSessionGeneration } from '../../shared/platformAccountClient';
import type { SpectatorHandPayload, BridgeConnectionState, GameProcessStatus } from '../../shared/types';
import {
  userOwnedSpectatorAccountService,
  type UserOwnedAccountInfo,
} from '../../services/spectatorAccountService';
import {
  defaultManagedSpectatorAccountProvider,
  type IManagedSpectatorAccountProvider,
  type ManagedAccountInfo,
} from '../../services/managedAccountProvider';
import {
  cloudAuthRequired,
  cloudErrorMessage,
  cloudManagedSpectatorAccountProvider,
  requestCloudSpectatorWatch,
} from '../../services/cloudManagedAccountProvider';
import {
  gameAccountService,
  type CurrentRuntimeIdentity,
} from '../../services/gameAccountService';
import {
  runtimeSessionResolver,
} from '../../services/runtimeSessionResolver';
import { liveMatchContext, livePlayerId } from '../../services/runtimeTruth';
import { localManagedSpectatorAccountProvider } from '../../services/localManagedAccountProvider';
import type {
  RuntimeSession,
  RuntimeResolutionResult,
} from '../../types/runtimeSession';
import { isTauriRuntime } from '../../shared/runtime';
import {
  CloudWatchLease, cloudSelected, modeFromSearch, matchForFollow, pauseForWatch, sameStoppedMatch,
  serialPoll, inspectCloudFrame, readCloudHands, STALE_TIMEOUT_MS,
} from './cloudWatch';

export {
  type SpectatorLifecycleState,
  type SpectatorRoomState,
  INITIAL_ROOM_STATE,
  type TransitionResult,
  processSpectatorTransition,
  formatSpectatorPlayerId,
} from './spectatorTransition';

import {
  type SpectatorLifecycleState,
  type SpectatorRoomState,
  INITIAL_ROOM_STATE,
  processSpectatorTransition,
} from './spectatorTransition';

export type { UserOwnedAccountInfo, ManagedAccountInfo, IManagedSpectatorAccountProvider };
export type SpectatorAccountMode = 'USER_OWNED' | 'XINGSHU_MANAGED' | null;

export {
  autoFollowService,
  type AutoFollowState,
  type AutoFollowContext,
  AUTO_FOLLOW_STATE_CONFIG_ZH,
} from '../../services/autoFollowService';
import {
  autoFollowService,
  type AutoFollowContext,
} from '../../services/autoFollowService';

const cloudLease = new CloudWatchLease(requestCloudSpectatorWatch, platformSessionGeneration);
const EMPTY_WATCH = { status: 'idle', message: '', observerId: null as number | null,
  observerNick: null as string | null, observerPlatform: null as string | null,
  observerIsOwnHosted: false, watchCode: '' };

function initialManagedProvider(): IManagedSpectatorAccountProvider {
  try {
    if (localStorage.getItem('xingshu.spectator.managedHost') === 'local-validation') return localManagedSpectatorAccountProvider;
  } catch { /* Storage can be disabled. */ }
  return isTauriRuntime() ? cloudManagedSpectatorAccountProvider : defaultManagedSpectatorAccountProvider;
}

export function useSpectatorState({ diagnostics = true }: { diagnostics?: boolean } = {}) {
  const location = useLocation();
  const [lifecycleState, setLifecycleState] = useState<SpectatorLifecycleState>('NOT_CONNECTED');
  const [roomState, setRoomState] = useState<SpectatorRoomState>(INITIAL_ROOM_STATE);
  const [bridgeStatus, setBridgeStatus] = useState<BridgeConnectionState | null>(null);
  const [gameProcess, setGameProcess] = useState<GameProcessStatus | null>(null);
  const [runtimeSessions, setRuntimeSessions] = useState<RuntimeSession[]>([]);
  const [spectatorLaunchError, setSpectatorLaunchError] = useState<string | null>(null);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [cloudManualCode, setCloudManualCode] = useState('');
  const [cloudWatchState, setCloudWatchState] = useState(EMPTY_WATCH);
  const [stoppedMatch, setStoppedMatch] = useState(() => {
    const existing = cloudLease.stoppedMatch;
    return existing?.platformRevision === platformSessionGeneration() ? existing : null;
  });
  const [poolRead, setPoolRead] = useState(false);
  const cloudSeqRef = useRef(0);
  const cloudEpochRef = useRef(1);
  const cloudLastRoomRef = useRef<number | null>(null);

  // Auto-Follow Spectator State Machine context
  const [autoFollowContext, setAutoFollowContext] = useState<AutoFollowContext>(() =>
    autoFollowService.getContext()
  );

  useEffect(() => {
    autoFollowService.initListeners().catch(() => {});
    return autoFollowService.subscribe((ctx) => {
      setAutoFollowContext({ ...ctx });
    });
  }, []);

  // Managed Account Provider state and active provider reference
  const [managedProvider, setManagedProviderState] = useState<IManagedSpectatorAccountProvider>(
    initialManagedProvider
  );
  const managedProviderRef = useRef<IManagedSpectatorAccountProvider>(managedProvider);

  // Managed Account Info state
  const [managedAccountInfo, setManagedAccountInfo] = useState<ManagedAccountInfo>(() => ({
    status: 'SERVICE_NOT_CONFIGURED',
    serverEndpoint: null,
    sessionId: null,
    allocatedPlayerId: null,
    allocatedAt: null,
    expiresAt: null,
    message: 'Official watcher pool service is unconfigured.',
  }));
  const managedInfoRef = useRef(managedAccountInfo);

  // User-Owned Spectator Account info snapshot
  const [userAccountInfo, setUserAccountInfo] = useState<UserOwnedAccountInfo>(() =>
    userOwnedSpectatorAccountService.getAccountInfo()
  );

  // Setter allowing injection of custom managed account providers (for tests or remote clusters)
  const setManagedProvider = useCallback((provider: IManagedSpectatorAccountProvider) => {
    managedProviderRef.current = provider;
    setManagedProviderState(provider);
  }, []);

  // Account Mode state: 'USER_OWNED' | 'XINGSHU_MANAGED' | null
  // Persisted at application level across route navigation (/spectator -> /runtime -> /spectator)
  const [accountMode, setAccountModeState] = useState<SpectatorAccountMode>(() => {
    if (typeof window !== 'undefined') {
      const selected = modeFromSearch(location.search || window.location.search);
      if (selected !== undefined) return selected;

      // Restore UI workflow selection from sessionStorage (or localStorage fallback)
      try {
        const sessionMode = sessionStorage.getItem('xingshu_spectator_selected_mode');
        if (sessionMode === 'USER_OWNED' || sessionMode === 'XINGSHU_MANAGED') {
          return sessionMode as SpectatorAccountMode;
        }
        const localMode = localStorage.getItem('xingshu.spectator.accountMode');
        if (localMode === 'USER_OWNED' || localMode === 'XINGSHU_MANAGED') {
          return localMode as SpectatorAccountMode;
        }
      } catch {
        // Fallback in restricted storage contexts
      }
    }
    return null;
  });
  const accountModeRef = useRef(accountMode);
  accountModeRef.current = accountMode;
  const cloudPoolMode = cloudSelected(accountMode, managedProvider.executionMode) && isTauriRuntime();

  const setAccountMode = useCallback((mode: SpectatorAccountMode) => {
    accountModeRef.current = mode;
    setAccountModeState(mode);
    if (typeof window !== 'undefined') {
      try {
        if (mode) {
          sessionStorage.setItem('xingshu_spectator_selected_mode', mode);
          localStorage.setItem('xingshu.spectator.accountMode', mode);
        } else {
          sessionStorage.removeItem('xingshu_spectator_selected_mode');
          localStorage.removeItem('xingshu.spectator.accountMode');
        }
      } catch {
        // Fallback in restricted environments
      }
    }
  }, []);

  useEffect(() => {
    const selected = modeFromSearch(location.search || (typeof window !== 'undefined' ? window.location.search : ''));
    if (selected !== undefined) setAccountMode(selected);
  }, [location.search, setAccountMode]);

  useEffect(() => {
    if (accountMode === 'USER_OWNED') {
      autoFollowService.setExecutionMode('USER_OWNED');
      localManagedSpectatorAccountProvider.releaseCurrent().catch(console.warn);
      setCloudManualCode('');
    } else if (accountMode !== 'XINGSHU_MANAGED') {
      autoFollowService.setExecutionMode('PAUSED');
      localManagedSpectatorAccountProvider.releaseCurrent().catch(console.warn);
      setCloudManualCode('');
    } else if (managedProvider.executionMode === 'LOCAL_VALIDATION') {
      autoFollowService.setExecutionMode('LOCAL_MANAGED', async target => {
        const info = await managedProvider.allocateSession(target.internalRoomId ?? target.roomId,
          target.watchCode || target.spectatorCode || undefined);
        if (!info.requestId) throw new Error('托管 Worker 未返回真实观战请求编号');
        if (managedProviderRef.current === managedProvider && accountModeRef.current === 'XINGSHU_MANAGED') {
          managedInfoRef.current = info;
          setManagedAccountInfo(info);
        }
        return info.requestId;
      });
    } else if (managedProvider.executionMode === 'CLOUD_POOL') {
      localManagedSpectatorAccountProvider.releaseCurrent().catch(console.warn);
      autoFollowService.setExecutionMode('PAUSED');
    } else {
      // Remote allocation alone cannot impersonate a verified local Runtime/data stream.
      autoFollowService.setExecutionMode('PAUSED');
    }
  }, [accountMode, managedProvider]);

  const startLocalManagedValidation = useCallback(() => {
    try { localStorage.setItem('xingshu.spectator.managedHost', 'local-validation'); } catch { /* optional */ }
    setManagedProvider(localManagedSpectatorAccountProvider);
    setAccountMode('XINGSHU_MANAGED');
    autoFollowService.resetToIdle();
  }, [setManagedProvider, setAccountMode]);

  const useCloudManagedPool = useCallback(() => {
    try { localStorage.removeItem('xingshu.spectator.managedHost'); } catch { /* optional */ }
    localManagedSpectatorAccountProvider.releaseCurrent().catch(console.warn);
    setManagedProvider(cloudManagedSpectatorAccountProvider);
    setAccountMode('XINGSHU_MANAGED');
  }, [setManagedProvider, setAccountMode]);

  // Mutable refs for synchronous freshness and monotonicity checks
  const roomStateRef = useRef<SpectatorRoomState>(INITIAL_ROOM_STATE);
  const lastEventTimeRef = useRef<number>(Date.now());
  const lifecycleRef = useRef<SpectatorLifecycleState>('NOT_CONNECTED');
  const spectatorSessionRef = useRef<RuntimeSession | null>(null);
  const retiredEpochRef = useRef(0);

  const updateLifecycle = useCallback((newState: SpectatorLifecycleState) => {
    lifecycleRef.current = newState;
    setLifecycleState(newState);
  }, []);

  const retryManagedFollow = useCallback(async () => {
    if (accountModeRef.current === 'XINGSHU_MANAGED') await localManagedSpectatorAccountProvider.releaseCurrent();
    await autoFollowService.retry();
  }, []);

  // Changing the source starts a fresh display; old hands cannot stand in for a new lease.
  useEffect(() => {
    roomStateRef.current = INITIAL_ROOM_STATE;
    setRoomState(INITIAL_ROOM_STATE);
    updateLifecycle('NOT_CONNECTED');
  }, [accountMode, managedProvider, updateLifecycle]);

  /**
   * Evaluates incoming SpectatorHandPayload with strict Epoch & Sequence freshness gating.
   */
  const handleIncomingPayload = useCallback((payload: SpectatorHandPayload) => {
    if (autoFollowService.getState() === 'MAIN_MATCH_ENDED') return;
    if (payload.spectatorSessionEpoch <= retiredEpochRef.current) return;
    if (accountModeRef.current === 'XINGSHU_MANAGED') {
      const lease = managedInfoRef.current;
      if (managedProviderRef.current.executionMode !== 'LOCAL_VALIDATION' || lease.status !== 'IN_USE'
          || !lease.sessionId || lease.currentRoomId !== payload.roomId
          || lease.connectionId !== payload.connectionId) return;
    }
    const session = spectatorSessionRef.current;
    const targetRoomId = autoFollowService.getContext().activeTarget?.internalRoomId;
    if (!session || livePlayerId(session) === null ||
        payload.connectionId !== session.connectionId || payload.platformId !== session.platformId ||
        payload.spectatorAccountPlayerId !== livePlayerId(session) ||
        (targetRoomId && payload.roomId !== targetRoomId)) return;
    const current = roomStateRef.current;
    // 实时事件与定时读取可能拿到同一帧。它不能刷新最后一次有效数据的时间。
    if (payload.spectatorSessionEpoch === current.epoch && payload.roomId === current.roomId &&
        payload.sequenceNumber === current.sequenceNumber) return;
    const now = Date.now();

    const result = processSpectatorTransition(current, payload, now);
    if (!result.accepted) {
      console.warn(`[SpectatorUX] ${result.reason}`);
      return;
    }

    if (result.isNewEpochOrRoom) {
      console.info(
        `[SpectatorUX] Session Epoch or Room changed: room ${current.roomId} -> ${payload.roomId}, epoch ${current.epoch} -> ${payload.spectatorSessionEpoch}`
      );
    }

    lastEventTimeRef.current = now;
    roomStateRef.current = result.nextState;
    setRoomState(result.nextState);
    updateLifecycle(result.nextLifecycle);

    // Auto-advance account mode to USER_OWNED when live room data is active
    if (result.nextState.roomId !== null && accountModeRef.current === null) {
      accountModeRef.current = 'USER_OWNED';
      setAccountModeState('USER_OWNED');
    }

    // Synchronize user account service with live payload
    const updatedUser = userOwnedSpectatorAccountService.syncAccountInfo({
      platformId: session.platformId,
      gameRunning: true,
      runtimeConnected: true,
      spectatorAccountPlayerId: payload.spectatorAccountPlayerId,
      roomId: payload.roomId,
    });
    setUserAccountInfo(updatedUser);

    // Notify auto-follow state machine of confirmed live spectator snapshot
    autoFollowService.handleHandSnapshot(
      payload.roomId,
      payload.spectatorSessionEpoch,
      payload.sequenceNumber
    );
    return true;
  }, [updateLifecycle]);

  /**
   * Local bridge polling only. Cloud calls have their own cancellation and timing.
   */
  const pollStatus = useCallback(async (isCurrent: () => boolean) => {
    try {
      // 运行会话已包含观战客户端的进程和身份。只有需要诊断的入口才扫描进程、复制网桥日志。
      const fromPool = cloudSelected(accountModeRef.current, managedProviderRef.current.executionMode);
      const [payload, bStatus, procStatus, sessions] = await Promise.all([
        fromPool ? null : api.getSpectatorHandPayload().catch(() => null),
        diagnostics ? api.getBridgeStatus().catch(() => null) : null,
        diagnostics ? api.checkGameProcessStatus('STEAM_CN').catch(() => null) : null,
        api.getRuntimeSessions().catch(() => null),
      ]);
      if (!isCurrent()) return;

      let spectator = spectatorSessionRef.current;
      if (sessions !== null) {
        const activeSessions = sessions.filter((s: RuntimeSession) => s.status !== 'DISCONNECTED');
        setRuntimeSessions(activeSessions);
        runtimeSessionResolver.setBindings(gameAccountService.getBindings());
        const resolved = runtimeSessionResolver.resolve(activeSessions, null);
        spectator = resolved.spectatorSession;
        spectatorSessionRef.current = spectator;
        autoFollowService.updateRuntimeSessions(activeSessions);
      }

      if (diagnostics) {
        if (procStatus) setGameProcess(procStatus);
        setBridgeStatus(bStatus);
      }

      const isConnected = !!spectator && livePlayerId(spectator) !== null;
      const isGameRunning = !!spectator?.processId;
      const local = !fromPool && !cloudSelected(accountModeRef.current, managedProviderRef.current.executionMode);
      // 通过身份核对的新帧已经同步了本轮账号。无帧、拒绝旧帧或云端模式仍须同步会话。
      if (local && isConnected && payload && handleIncomingPayload(payload)) return;
      const curRoomId = roomStateRef.current.roomId;
      const curSpectatorPlayerId = livePlayerId(spectator);

      // Synchronize User-Owned Spectator Account Service
      const updatedUser = userOwnedSpectatorAccountService.syncAccountInfo({
        platformId: spectator?.platformId ?? gameAccountService.getBindings().find(b => b.role === 'USER_SPECTATOR')?.platformId,
        gameRunning: isGameRunning,
        runtimeConnected: !!spectator,
        spectatorAccountPlayerId: curSpectatorPlayerId,
        roomId: local ? curRoomId : null,
      });
      setUserAccountInfo(updatedUser);

      if (!local) return;
      if (!isConnected) {
        if (lifecycleRef.current !== 'NOT_CONNECTED' && lifecycleRef.current !== 'DISCONNECTED') {
          updateLifecycle('DISCONNECTED');
        }
        return;
      }

      if (!payload && (lifecycleRef.current === 'NOT_CONNECTED' || lifecycleRef.current === 'DISCONNECTED')) {
        updateLifecycle('CONNECTED_NOT_SPECTATING');
      }
    } catch (err) {
      if (!isCurrent()) return;
      console.error('[SpectatorUX] Poll error', err);
      if (!cloudSelected(accountModeRef.current, managedProviderRef.current.executionMode)) updateLifecycle('DISCONNECTED');
    }
  }, [diagnostics, handleIncomingPayload, updateLifecycle]);

  const refreshLocal = useRef<() => Promise<void>>(async () => {});
  const refreshPool = useRef<() => Promise<void>>(async () => {});
  const invalidatePool = useRef<() => void>(() => {});
  const manualRefresh = useCallback(async () => {
    setIsRefreshing(true);
    try {
      await Promise.all([refreshLocal.current(), refreshPool.current()]);
    } finally {
      setIsRefreshing(false);
    }
  }, []);

  useEffect(() => {
    const local = serialPoll(pollStatus, 1500);
    refreshLocal.current = local.refresh;
    return () => local.stop();
  }, [pollStatus, cloudPoolMode]);

  // A slow cloud endpoint must never block local bridge updates or pile up on its own timer.
  useEffect(() => {
    setPoolRead(false);
    const mode = managedProvider.executionMode;
    const initial: ManagedAccountInfo = { executionMode: mode, status: 'UNCONFIGURED', message: '' };
    managedInfoRef.current = initial;
    setManagedAccountInfo(initial);
    if (accountMode !== 'XINGSHU_MANAGED' || (mode === 'CLOUD_POOL' && !cloudPoolMode)) return;
    const pool = serialPoll(async (isCurrent) => {
      const current = await managedProvider.getStatus().catch((err): ManagedAccountInfo => ({
        executionMode: mode, status: 'ERROR', message: cloudErrorMessage(err),
      }));
      if (!isCurrent() || managedProviderRef.current !== managedProvider || accountModeRef.current !== 'XINGSHU_MANAGED') return;
      managedInfoRef.current = current;
      setManagedAccountInfo(current);
      setPoolRead(true);
      if (mode !== 'CLOUD_POOL' && current.status !== 'IN_USE' && roomStateRef.current.roomId !== null) {
        roomStateRef.current = INITIAL_ROOM_STATE;
        setRoomState(INITIAL_ROOM_STATE);
        updateLifecycle('CONNECTED_NOT_SPECTATING');
      }
    }, mode === 'CLOUD_POOL' ? 10000 : 1500);
    refreshPool.current = pool.refresh;
    invalidatePool.current = () => {
      if (mode !== 'CLOUD_POOL') return;
      setPoolRead(false);
      pool.invalidate();
    };
    return () => {
      pool.stop();
      invalidatePool.current = () => {};
      refreshPool.current = async () => {};
    };
  }, [accountMode, managedProvider, cloudPoolMode, updateLifecycle]);

  // Real-time Event Listener for spectator://hand-snapshot
  useEffect(() => {
    let disposed = false;
    let unlisten: (() => void) | undefined;
    listen<{ roomId: number }>('spectator://session-ended', ({ payload }) => {
      if (cloudSelected(accountModeRef.current, managedProviderRef.current.executionMode)) return;
      if (roomStateRef.current.roomId !== payload.roomId) return;
      retiredEpochRef.current = Math.max(retiredEpochRef.current, roomStateRef.current.epoch);
      roomStateRef.current = INITIAL_ROOM_STATE;
      setRoomState(INITIAL_ROOM_STATE);
      updateLifecycle('CONNECTED_NOT_SPECTATING');
    }).then(fn => { if (disposed) fn(); else unlisten = fn; }).catch(() => { /* Polling remains active. */ });
    return () => { disposed = true; unlisten?.(); };
  }, [updateLifecycle]);

  useEffect(() => {
    if (cloudSelected(accountModeRef.current, managedProviderRef.current.executionMode)) return;
    const room = autoFollowContext.activeTarget?.internalRoomId ?? autoFollowContext.activeTarget?.roomId;
    if (roomStateRef.current.roomId !== null &&
        ((room && room !== roomStateRef.current.roomId) || autoFollowContext.currentState === 'MAIN_MATCH_ENDED')) {
      retiredEpochRef.current = Math.max(retiredEpochRef.current, roomStateRef.current.epoch);
      roomStateRef.current = INITIAL_ROOM_STATE;
      setRoomState(INITIAL_ROOM_STATE);
      updateLifecycle('CONNECTED_NOT_SPECTATING');
    }
  }, [autoFollowContext, updateLifecycle]);

  useEffect(() => {
    let disposed = false;
    let unlisten: (() => void) | undefined;
    listen<SpectatorHandPayload>('spectator://hand-snapshot', (event) => {
      if (!disposed && event.payload) {
        handleIncomingPayload(event.payload);
      }
    })
      .then((fn) => {
        if (disposed) fn(); else unlisten = fn;
      })
      .catch((err) => {
        console.warn('[SpectatorUX] Failed to register listener', err);
      });

    return () => {
      disposed = true;
      if (unlisten) unlisten();
    };
  }, [handleIncomingPayload]);

  // Real-time Event Listener for runtime://session-changed and runtime://session-disconnected
  useEffect(() => {
    let disposed = false;
    let unlistenChanged: (() => void) | undefined;
    let unlistenDisconnected: (() => void) | undefined;

    const handleSessionUpdate = () => { if (!disposed) void refreshLocal.current(); };

    listen('runtime://session-changed', () => {
      handleSessionUpdate();
    })
      .then((fn) => {
        if (disposed) fn(); else unlistenChanged = fn;
      })
      .catch((err) => {
        console.warn('[SpectatorUX] Failed to listen to runtime://session-changed', err);
      });

    listen('runtime://session-disconnected', () => {
      handleSessionUpdate();
    })
      .then((fn) => {
        if (disposed) fn(); else unlistenDisconnected = fn;
      })
      .catch((err) => {
        console.warn('[SpectatorUX] Failed to listen to runtime://session-disconnected', err);
      });

    return () => {
      disposed = true;
      if (unlistenChanged) unlistenChanged();
      if (unlistenDisconnected) unlistenDisconnected();
    };
  }, []);

  // Stale Idle Heartbeat Monitor
  useEffect(() => {
    const idleCheck = setInterval(() => {
      if (lifecycleRef.current === 'STREAMING') {
        const elapsed = Date.now() - lastEventTimeRef.current;
        if (elapsed > STALE_TIMEOUT_MS) {
          updateLifecycle('SNAPSHOT_STALE_IDLE');
        }
      }
    }, 2000);

    return () => clearInterval(idleCheck);
  }, [updateLifecycle]);

  runtimeSessionResolver.setBindings(gameAccountService.getBindings());
  const resolutionResult: RuntimeResolutionResult = runtimeSessionResolver.resolve(runtimeSessions, accountMode);
  const effectiveMainSession = resolutionResult.mainSession;
  const effectiveSpectatorSession = resolutionResult.spectatorSession;
  const mainPid = livePlayerId(effectiveMainSession?.session) ?? gameAccountService.getBindingByRole('MAIN')?.playerId ?? null;
  const match = matchForFollow(liveMatchContext(effectiveMainSession?.session), mainPid);
  const paused = sameStoppedMatch(stoppedMatch, match, mainPid);
  const pauseState = paused ? stoppedMatch?.ended ? 'ended' : 'stopped' : 'idle';
  const targetCode = cloudManualCode || match?.code || '';
  const autoRoom = cloudManualCode ? null : match?.room ?? null;
  const watch = cloudPoolMode && !paused && Boolean(targetCode || (match && mainPid));

  useEffect(() => {
    if (stoppedMatch && !paused) {
      cloudLease.stoppedMatch = null;
      setStoppedMatch(null);
    }
  }, [paused, stoppedMatch]);

  const resumeCloudWatch = useCallback(() => {
    setCloudManualCode(stoppedMatch?.manualCode || '');
    cloudLease.stoppedMatch = null;
    setStoppedMatch(null);
  }, [stoppedMatch]);

  const startCloudWatchByCode = useCallback((rawCode: string) => {
    const clean = rawCode.trim().toUpperCase();
    if (!/^[A-Z0-9]{4,16}$/.test(clean)) return;
    resumeCloudWatch();
    setCloudManualCode(clean);
  }, [resumeCloudWatch]);

  function stopCloudWatch(ended = false) {
    const stop = { ...pauseForWatch(match, mainPid, cloudManualCode), ended, platformRevision: platformSessionGeneration() };
    cloudLease.stoppedMatch = stop;
    setStoppedMatch(stop);
    setCloudManualCode('');
    setCloudWatchState({ ...EMPTY_WATCH, status: ended ? 'ended' : 'stopped' });
    roomStateRef.current = INITIAL_ROOM_STATE;
    setRoomState(INITIAL_ROOM_STATE);
    updateLifecycle('NOT_CONNECTED');
    void cloudLease.release();
  }

  useEffect(() => {
    if (!cloudPoolMode) {
      setCloudWatchState(EMPTY_WATCH);
      return;
    }
    let disposed = false;
    roomStateRef.current = INITIAL_ROOM_STATE;
    setRoomState(INITIAL_ROOM_STATE);
    updateLifecycle('NOT_CONNECTED');
    if (!watch) {
      setCloudWatchState({ ...EMPTY_WATCH, status: pauseState });
      return;
    }
    setCloudWatchState({ ...EMPTY_WATCH, status: 'connecting', watchCode: targetCode });
    let deniedAt: ManagedAccountInfo | null = null;
    let lastObserved = 0;
    const cycle = serialPoll(async () => {
      // After a sign-in error, retry only after a new pool check (or manual refresh).
      const pool = managedInfoRef.current;
      if (deniedAt && (pool === deniedAt || pool.status === 'LOGIN_REQUIRED' || pool.status === 'EXPIRED')) return;
      deniedAt = null;
      try {
        const watchRes = await cloudLease.watch({
          watchCode: targetCode || undefined,
          playerId: !targetCode && mainPid ? String(mainPid) : undefined,
          roomId: !targetCode && autoRoom ? String(autoRoom) : undefined,
          ownerMainUid: mainPid ? String(mainPid) : undefined,
        });
        if (disposed || !watchRes) return;
        const obsIdNum = watchRes.observerId && /^\d+$/.test(watchRes.observerId) ? Number(watchRes.observerId) : null;
        if (watchRes.status === 'ended' || watchRes.status === 'idle') {
          // A manual code must not keep polling a finished room and mask the next automatic match.
          stopCloudWatch(true);
          return;
        }
        if (watchRes.status === 'ready') {
          const frame = inspectCloudFrame(watchRes, targetCode, autoRoom ?? cloudLastRoomRef.current, lastObserved, Date.now());
          const roomPlayers = readCloudHands(watchRes.players);
          if (frame.room === undefined || !roomPlayers) {
            cloudManagedSpectatorAccountProvider.noteActiveWatch({ roomId: null, observerId: null });
            updateLifecycle('DISCONNECTED');
            const status = frame.room !== undefined ? 'incomplete' : frame.state === 'invalid' ? 'error' : frame.state;
            setCloudWatchState({ ...EMPTY_WATCH, status, watchCode: targetCode });
            return;
          }
          const roomNum = frame.room;
          if (cloudLastRoomRef.current !== roomNum) {
            cloudEpochRef.current += 1;
            cloudSeqRef.current = 0;
            cloudLastRoomRef.current = roomNum;
          }
          cloudSeqRef.current += 1;
          const subjectPid = mainPid && roomPlayers[String(mainPid)] ? mainPid : Number(Object.keys(roomPlayers)[0]);
          const synthPayload: SpectatorHandPayload = {
            schemaVersion: '1.1.0',
            roomId: roomNum,
            spectatorSessionEpoch: cloudEpochRef.current,
            spectatorAccountPlayerId: obsIdNum ?? 0,
            sequenceNumber: cloudSeqRef.current,
            snapshotTimestamp: watchRes.observedAt || '',
            playerId: subjectPid,
            cardIds: roomPlayers[String(subjectPid)]?.cardIds ?? [],
            cards: [],
            handSize: roomPlayers[String(subjectPid)]?.handSize ?? 0,
            drawCountTotal: roomPlayers[String(subjectPid)]?.handSize ?? 0,
            playCountTotal: 0,
            roomPlayers,
            platformId: 'CLOUD_OFFICIAL',
          };
          const transition = processSpectatorTransition(roomStateRef.current, synthPayload, Date.now());
          if (!transition.accepted) return;
          lastObserved = frame.observed;
          lastEventTimeRef.current = frame.observedLocal;
          roomStateRef.current = transition.nextState;
          setRoomState(transition.nextState);
          updateLifecycle(frame.state === 'fresh' ? 'STREAMING' : 'SNAPSHOT_STALE_IDLE');
          cloudManagedSpectatorAccountProvider.noteActiveWatch({
            roomId: roomNum,
            observerId: obsIdNum,
            observerNick: watchRes.observerNick || null,
            observerPlatform: watchRes.observerPlatform || null,
            observerIsOwnHosted: Boolean(watchRes.observerIsOwnHosted),
          });
          setCloudWatchState({
            status: frame.state === 'fresh' ? 'ready' : 'undated',
            message: '',
            observerId: obsIdNum,
            observerNick: watchRes.observerNick || null,
            observerPlatform: watchRes.observerPlatform || null,
            observerIsOwnHosted: Boolean(watchRes.observerIsOwnHosted),
            watchCode: watchRes.watchCode || targetCode,
          });
        } else {
          cloudManagedSpectatorAccountProvider.noteActiveWatch({ roomId: null, observerId: null });
          updateLifecycle('DISCONNECTED');
          setCloudWatchState({
            ...EMPTY_WATCH,
            status: watchRes.status === 'busy' ? 'busy' : watchRes.status === 'connecting' ? 'connecting' : 'error',
            message: watchRes.message || '',
            watchCode: targetCode,
          });
        }
      } catch (issue) {
        if (disposed) return;
        cloudManagedSpectatorAccountProvider.noteActiveWatch({ roomId: null, observerId: null });
        updateLifecycle('DISCONNECTED');
        if (cloudAuthRequired(issue)) deniedAt = managedInfoRef.current;
        setCloudWatchState({ ...EMPTY_WATCH, status: deniedAt ? 'auth' : 'error',
          message: cloudErrorMessage(issue), watchCode: targetCode });
      }
    }, 1500);
    return () => {
      disposed = true;
      cycle.stop();
      cloudLastRoomRef.current = null;
      cloudManagedSpectatorAccountProvider.noteActiveWatch({ roomId: null, observerId: null });
      void cloudLease.release();
    };
  }, [cloudPoolMode, pauseState, watch, targetCode, autoRoom, cloudManualCode, mainPid, updateLifecycle]);

  const cloudPoolLive = cloudPoolMode && cloudWatchState.status === 'ready'
    && lifecycleState === 'STREAMING' && roomState.roomId !== null;
  const isConnected = cloudPoolMode ? cloudPoolLive : !!effectiveSpectatorSession && livePlayerId(effectiveSpectatorSession) !== null;

  const isGameRunning = !!effectiveSpectatorSession?.processId;
  const gamePid = effectiveSpectatorSession?.processId;
  const rawSpectatorPlayerId = livePlayerId(effectiveSpectatorSession);

  // Subscribe to GameAccountService updates
  const [, setIdentityVersion] = useState(0);
  useEffect(() => {
    return gameAccountService.subscribe(() => {
      setIdentityVersion((v) => v + 1);
    });
  }, []);

  const launchGame = useCallback(async () => {
    const refresh = refreshLocal.current;
    try {
      const res = await userOwnedSpectatorAccountService.launchGame();
      // 和手动刷新共用本轮队列。离开后旧队列已停止，不能向新页面写入旧身份。
      setTimeout(() => void refresh(), 500);
      return res;
    } catch (e) {
      console.warn('Launch game requested:', e);
      return { uri: userOwnedSpectatorAccountService.getLaunchUri(), launched: false };
    }
  }, []);

  // Derive authoritative runtime identity from live session
  const effectiveLivePid = isConnected ? rawSpectatorPlayerId : null;

  const currentIdentity: CurrentRuntimeIdentity = gameAccountService.resolveSession(
    effectiveLivePid,
    effectiveSpectatorSession?.platformId || 'UNKNOWN'
  );

  // ---------------------------------------------------------------------------
  // Project XingShu HS4-P1.5: Multi-Client Runtime Session Resolution
  // ---------------------------------------------------------------------------
  const activeRuntimeSessions = runtimeSessions;


  const launchSpectatorClient = useCallback(async () => {
    setSpectatorLaunchError(null);
    try {
      const binding = gameAccountService.getBindings().find(b => b.role === 'USER_SPECTATOR');
      if (!binding) throw new Error('请先在账号中心绑定观战客户端平台');
      const res = await api.launchGameUri(undefined, binding.platformId, true);
      if (!res.success && !res.alreadyRunning && res.message) {
        setSpectatorLaunchError(res.message);
      }
      return res;
    } catch (e) {
      const msg = e instanceof Error ? e.message : String(e);
      setSpectatorLaunchError(msg);
      console.warn('Launch spectator client failed:', e);
    }
  }, []);

  // In HS4-P1.5 dual-routing architecture:
  // Steam CN is the legitimate MAIN client and does NOT cause a mismatch when running parallel to spectator!
  // Prompt directs user to launch TapTap if spectator is missing, strictly prohibiting logout instructions.
  const isRoleMismatch =
    accountMode === 'USER_OWNED' &&
    currentIdentity.resolvedRole === 'MAIN' &&
    activeRuntimeSessions.length === 1 &&
    false; // Suppressed: dual-client architecture does not require logout

  const roleMismatchWarning = spectatorLaunchError || resolutionResult.spectatorPrompt;

  const liveStreaming = !!isConnected && (lifecycleState === 'STREAMING' || lifecycleState === 'SNAPSHOT_STALE_IDLE');
  const isSnapshotStale = !isConnected && roomState.roomId !== null;

  return {
    lifecycleState,
    liveStreaming,
    isSnapshotStale,
    roomState,
    bridgeStatus,
    gameProcessStatus: gameProcess,
    isConnected: !!isConnected,
    isGameRunning,
    gamePid,
    spectatorPlayerId: effectiveLivePid,
    accountMode,
    setAccountMode,
    userAccountInfo,
    managedAccountInfo,
    cloudPoolMode,
    poolRead,
    resumeCloudWatch,
    startLocalManagedValidation,
    useCloudManagedPool,
    cloudWatchState,
    cloudManualCode,
    startCloudWatchByCode,
    stopCloudWatch,
    setManagedProvider,
    launchGame,

    // Project XingShu HS4-P1.4 & HS4-P1.5 Identity & Routing Truth
    currentIdentity,
    isRoleMismatch,
    roleMismatchWarning,

    activeRuntimeSessions,
    resolvedSessions: resolutionResult.allSessions,
    selectedSpectatorSession: resolutionResult.selectedSpectatorSession,
    selectedSpectatorConnectionId: resolutionResult.selectedSpectatorConnectionId,
    mainSession: effectiveMainSession,
    spectatorSession: effectiveSpectatorSession,
    spectatorPrompt: spectatorLaunchError || resolutionResult.spectatorPrompt,
    launchSpectatorClient,

    // Auto-Follow Spectator State Machine (HS4-P1.6)
    autoFollowState: autoFollowContext.currentState,
    autoFollowContext,
    retryAutoFollow: retryManagedFollow,
    manualJoinAutoFollow: (code: string, roomId?: number) => autoFollowService.manualJoin(code, roomId),
    resetAutoFollow: () => autoFollowService.resetToIdle(),
    triggerAutoFollowWatch: (target: any) => autoFollowService.onMainMatchDetected(target),

    isRefreshing,
    manualRefresh,
    onPoolChanged: () => invalidatePool.current(),
  };
}
