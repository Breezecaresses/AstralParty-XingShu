/**
 * Project XingShu — Auto-Follow Spectator Integration Service
 * Phase: HS4-P1.6
 *
 * Coordinates between:
 * - RuntimeSessionResolver (canonical dual-routing)
 * - GameAccountService (expected main and spectator account bindings)
 * - AutoFollowStateMachine (11 lifecycle states & transitions)
 * - Tauri IPC bridge (api.sendWatchTarget, api.launchGameUri)
 */

import {
  AutoFollowStateMachine,
  type AutoFollowState,
  type AutoFollowContext,
  type WatchTargetPrimitive,
  type WatchTargetResponse,
  verifyWatchTargetSecurity,
} from './autoFollowStateMachine.ts';

export {
  type AutoFollowState,
  type AutoFollowContext,
  type WatchTargetPrimitive,
  type WatchTargetResponse,
  AUTO_FOLLOW_STATE_CONFIG_ZH,
} from './autoFollowStateMachine.ts';

import { api } from '../shared/api/tauri.ts';
import { gameAccountService } from './gameAccountService.ts';
import { runtimeSessionResolver } from './runtimeSessionResolver.ts';
import type { RuntimeSession } from '../types/runtimeSession.ts';
import { liveMatchContext, livePlayerId } from './runtimeTruth.ts';

/** The alt was not usable at the time. Its game coming back is all that was missing. */
const ALT_WAS_AWAY = ['CLIENT_LAUNCH_FAILED', 'RUNTIME_CONNECT_TIMEOUT', 'LOGIN_TIMEOUT', 'WRONG_ACCOUNT_LOGGED_IN',
  'DISCONNECTED_DURING_JOIN', 'SPECTATOR_DISCONNECTED'];

export class AutoFollowService {
  private machine: AutoFollowStateMachine;
  private isListening = false;
  private unlistenFns: Array<() => void> = [];
  private sendingWatchTarget = false;
  private lastWatchTargetKey: string | null = null;
  private lastMainContext: { connectionId: string; sequence: number } | null = null;
  private executionMode: 'USER_OWNED' | 'LOCAL_MANAGED' | 'PAUSED' = 'USER_OWNED';
  private managedDispatch: ((target: WatchTargetPrimitive) => Promise<string>) | null = null;
  private unattended = false;
  /** A launch was due while unattended. The spectator page makes up for it when it opens. */
  private launchHeld = false;
  /** The alt sat in another room during this match. Leaving it is worth one more try. */
  private altElsewhere = false;

  public setExecutionMode(mode: 'USER_OWNED' | 'LOCAL_MANAGED' | 'PAUSED', dispatch?: (target: WatchTargetPrimitive) => Promise<string>): void {
    if (this.executionMode === mode) {
      // Route remounts must use the current hook's dispatcher and refs.
      if (dispatch) this.managedDispatch = dispatch;
      return;
    }
    this.executionMode = mode;
    this.managedDispatch = dispatch ?? null;
    this.lastMainContext = null;
    this.resetToIdle();
  }

  /**
   * Following in the background, with no spectator page open. It never starts a game, only follows
   * co-op matches, and rejoins by itself when the alt comes back. Switching keeps the follow in progress.
   */
  public setUnattended(on: boolean): void {
    this.unattended = on;
  }

  constructor(customContext?: Partial<AutoFollowContext>) {
    this.machine = new AutoFollowStateMachine(customContext);
    this.syncBindings();
  }

  /**
   * Syncs bound player IDs from GameAccountService.
   */
  public syncBindings(): void {
    try {
      const bindings = gameAccountService.getBindings();
      const main = bindings.find((b) => b.role === 'MAIN');
      const spectator = bindings.find((b) => b.role === 'USER_SPECTATOR');

      this.machine.configureBindings(main?.playerId, spectator?.playerId, spectator?.platformId);
    } catch {
      // Fallback
    }
  }

  public getContext(): AutoFollowContext {
    return this.machine.getContext();
  }

  public getState(): AutoFollowState {
    return this.machine.getState();
  }

  public subscribe(
    listener: (ctx: AutoFollowContext) => void
  ): () => void {
    return this.machine.subscribe((ctx) => listener(ctx));
  }

  /**
   * Initializes Tauri event listeners for real-time auto-follow coordination.
   */
  public async initListeners(): Promise<void> {
    if (this.isListening) return;
    if (typeof window !== 'undefined' && !(globalThis as Record<string, unknown>).__TAURI_INTERNALS__ && !(globalThis as Record<string, unknown>).isTauri) return;
    this.isListening = true;

    try {
      const { listen } = await import('@tauri-apps/api/event');

      const unlistenEnd = await listen<{ roomId: number }>('spectator://session-ended', ({ payload }) => {
        // Preserve the end transition even when polling skips a brief lobby between
        // two games in the same room. The next active context must trigger a new join.
        if (this.machine.getContext().activeTarget?.roomId === payload.roomId)
          this.onMainMatchEnded('Previous match session ended');
      });
      this.unlistenFns.push(unlistenEnd);

      const unlistenResponse = await listen<WatchTargetResponse>(
        'spectator://watch-target-response',
        (event) => {
          if (event.payload) {
            this.machine.dispatch({
              type: 'WATCH_RESPONSE_RECEIVED',
              response: event.payload,
            });
          }
        }
      );
      this.unlistenFns.push(unlistenResponse);

      const unlistenSnap = await listen<any>('spectator://hand-snapshot', (event) => {
        if (event.payload && event.payload.roomId) {
          this.machine.dispatch({
            type: 'HAND_SNAPSHOT_RECEIVED',
            roomId: event.payload.roomId,
            epoch: event.payload.spectatorSessionEpoch,
            sequence: event.payload.sequenceNumber,
          });
        }
      });
      this.unlistenFns.push(unlistenSnap);

      const unlistenDisconn = await listen<{ connectionId: string }>(
        'runtime://session-disconnected',
        (event) => {
          const connId = event.payload?.connectionId;
          this.machine.dispatch({
            type: 'SPECTATOR_DISCONNECTED',
            connectionId: connId,
          });
        }
      );
      this.unlistenFns.push(unlistenDisconn);
    } catch {
      // Running in mock/test environment without Tauri
    }
  }

  private launchTimeoutHandle: ReturnType<typeof setTimeout> | null = null;
  private manualOverrideCode: string | null = null;
  private manualOverrideMainRoomId: number | null = null;

  private clearLaunchTimeout(): void {
    if (this.launchTimeoutHandle !== null) {
      clearTimeout(this.launchTimeoutHandle);
      this.launchTimeoutHandle = null;
    }
  }

  /**
   * Evaluates active runtime sessions and synchronizes state machine inputs.
   */
  public updateRuntimeSessions(sessions: RuntimeSession[]): void {
    if (this.executionMode === 'PAUSED') return;
    this.syncBindings();
    runtimeSessionResolver.setBindings(gameAccountService.getBindings());
    const resolution = runtimeSessionResolver.resolve(sessions, 'USER_SPECTATOR');
    const specSession = resolution.spectatorSession;
    const mainSession = resolution.mainSession;
    const targetPlatform = this.machine.getContext().targetPlatform;

    // 1. Process and Connection Status
    if (specSession && specSession.status === 'CONNECTED') {
      this.clearLaunchTimeout();
      this.launchHeld = false;
      const livePid = specSession.processId;
      const observedPlayerId = livePlayerId(specSession.session);
      this.machine.configureBindings(mainSession?.session.expectedBoundPlayerId, specSession.session.expectedBoundPlayerId);

      this.machine.dispatch({
        type: 'PROCESS_STATUS',
        isRunning: true,
        pid: livePid,
      });

      const connected = this.machine.dispatch({
        type: 'RUNTIME_CONNECTED',
        connectionId: specSession.connectionId,
        platformId: specSession.platformId,
        playerId: observedPlayerId,
      });
      if (connected.actionRequired === 'SEND_WATCH_TARGET') void this.sendWatchTargetCommand();

      if (observedPlayerId !== null) {
        const identified = this.machine.dispatch({
          type: 'IDENTITY_RESOLVED',
          playerId: observedPlayerId,
        });
        if (identified.actionRequired === 'SEND_WATCH_TARGET') void this.sendWatchTargetCommand();
      }
    } else {
      const samePlatformConnected = sessions.find(
        (s) => s.platformId === targetPlatform && s.status === 'CONNECTED',
      );
      if (samePlatformConnected) {
        this.clearLaunchTimeout();
        this.launchHeld = false;
        const observedPlayerId = livePlayerId(samePlatformConnected);
        this.machine.dispatch({
          type: 'PROCESS_STATUS',
          isRunning: true,
          pid: samePlatformConnected.pid,
        });
        const connected = this.machine.dispatch({
          type: 'RUNTIME_CONNECTED',
          connectionId: samePlatformConnected.connectionId,
          platformId: samePlatformConnected.platformId,
          playerId: observedPlayerId,
        });
        if (connected.actionRequired === 'SEND_WATCH_TARGET') void this.sendWatchTargetCommand();
        if (observedPlayerId !== null) {
          const identified = this.machine.dispatch({
            type: 'IDENTITY_RESOLVED',
            playerId: observedPlayerId,
          });
          if (identified.actionRequired === 'SEND_WATCH_TARGET') void this.sendWatchTargetCommand();
        }
      } else {
        this.machine.dispatch({ type: 'SPECTATOR_DISCONNECTED', connectionId: this.machine.getContext().spectatorConnectionId ?? undefined });
        const gone = this.machine.dispatch({
          type: 'PROCESS_STATUS',
          isRunning: false,
        });
        if (this.unattended && gone.actionRequired === 'LAUNCH_CLIENT') this.launchHeld = true;
      }
    }

    const rawSession = mainSession?.role === 'MAIN' ? mainSession.session : null;
    const matchCtx = liveMatchContext(rawSession);
    if (rawSession && matchCtx) {
      if (this.lastMainContext?.connectionId === rawSession.connectionId && matchCtx.sequence < this.lastMainContext.sequence) return;
      this.lastMainContext = { connectionId: rawSession.connectionId, sequence: matchCtx.sequence };
    }
    if (matchCtx?.matchState === 'MAIN_IN_MATCH') {
      const internalRoomId = matchCtx.internalRoomId ?? null;
      const code = typeof matchCtx.spectatorCode === 'string' ? matchCtx.spectatorCode : null;
      if (this.manualOverrideCode) {
        // Keep manual spectator code pinned for the duration of the same main match.
        if (this.manualOverrideMainRoomId === null || this.manualOverrideMainRoomId === (internalRoomId ?? 0)) {
          return;
        }
        this.manualOverrideCode = null;
        this.manualOverrideMainRoomId = null;
      }
      const previous = this.machine.getContext().activeTarget;
      if (previous && (previous.roomId !== (internalRoomId ?? 0) || (previous.watchCode && code && previous.watchCode !== code))) {
        this.onMainMatchEnded('Main runtime moved to another match');
      }
      // Hands are only shown in co-op. A match the page already follows is left alone.
      if (this.unattended && matchCtx.matchKind !== 'PVE' && !this.machine.getContext().activeTarget) return;
      void this.onMainMatchDetected({
        roomId: internalRoomId ?? 0,
        internalRoomId,
        spectatorCode: code,
        watchCode: code,
        matchKind: matchCtx.matchKind,
        playerCount: matchCtx.playerCount,
        rosterPlayerIds: matchCtx.rosterPlayerIds,
      });
      const alt = specSession?.session ?? null;
      this.resumeFollow(liveMatchContext(alt)?.internalRoomId || alt?.internalRoomId || alt?.roomId || null);
    } else if (this.machine.getContext().activeTarget) {
      if (this.manualOverrideCode) {
        return;
      }
      this.onMainMatchEnded('Main runtime is no longer in an active match');
    }
  }

  /** Picks up what the other way of following left waiting. */
  private resumeFollow(altRoom: number | null): void {
    const ctx = this.machine.getContext();
    if (this.unattended) {
      const elsewhere = altRoom !== null && altRoom !== (ctx.activeTarget?.internalRoomId ?? ctx.activeTarget?.roomId);
      if (elsewhere) this.altElsewhere = true;
      else if (this.altElsewhere && ctx.currentState === 'AUTO_JOIN_FAILED' && ctx.failureReason === 'WATCH_JOIN_REJECTED') {
        this.altElsewhere = false;
        void this.retry();
        return;
      }
      if (ctx.currentState === 'AUTO_JOIN_FAILED' && ctx.failureReason && ALT_WAS_AWAY.includes(ctx.failureReason) &&
          ctx.spectatorConnectionId && ctx.spectatorPlayerId === ctx.expectedSpectatorPlayerId) void this.retry();
    } else if (this.launchHeld && ctx.currentState === 'SPECTATOR_CLIENT_OFFLINE' &&
               (ctx.activeTarget?.spectatorCode || ctx.activeTarget?.watchCode)) {
      void this.launchSpectatorClient();
    }
  }

  /**
   * Invoked when Main Player enters a match.
   */
  public async onMainMatchDetected(target: WatchTargetPrimitive): Promise<void> {
    if (this.executionMode === 'PAUSED') return;
    const res = this.machine.dispatch({
      type: 'MAIN_MATCH_DETECTED',
      target,
    });

    if (res.actionRequired === 'LAUNCH_CLIENT') {
      await this.launchSpectatorClient();
    } else if (res.actionRequired === 'SEND_WATCH_TARGET') {
      await this.sendWatchTargetCommand();
    }
  }

  /**
   * Invoked when Main Player leaves or ends match.
   */
  public onMainMatchEnded(reason?: string): void {
    this.clearLaunchTimeout();
    this.manualOverrideCode = null;
    this.manualOverrideMainRoomId = null;
    this.lastWatchTargetKey = null;
    this.launchHeld = false;
    this.altElsewhere = false;
    this.machine.dispatch({
      type: 'MAIN_MATCH_ENDED',
      reason,
    });
  }

  /**
   * Launches Spectator Client via Tauri launcher.
   */
  public async launchSpectatorClient(): Promise<boolean> {
    if (this.executionMode === 'PAUSED') return false;
    this.launchHeld = this.unattended;
    if (this.unattended) {
      this.machine.dispatch({ type: 'CLIENT_LAUNCH_HELD' });
      return false;
    }
    const binding = gameAccountService.getBindings().find(b => b.role === 'USER_SPECTATOR');
    if (!binding) return false;
    this.syncBindings();
    this.clearLaunchTimeout();
    this.machine.dispatch({ type: 'CLIENT_LAUNCH_INITIATED' });
    try {
      const result = await api.launchGameUri(undefined, this.machine.getContext().targetPlatform, true);
      if (!result.success && !result.alreadyRunning) {
        console.warn('Failed to launch spectator client:', result.message);
        this.machine.dispatch({
          type: 'CLIENT_LAUNCH_TIMEOUT',
          reason: result.message || '观战端启动失败，请检查该渠道是否已安装星枢插件并配置正确路径',
        });
        return false;
      }
      this.launchTimeoutHandle = setTimeout(() => {
        this.launchTimeoutHandle = null;
        const st = this.machine.getState();
        if (st === 'LAUNCHING_SPECTATOR_CLIENT' || st === 'WAITING_SPECTATOR_RUNTIME') {
          this.machine.dispatch({
            type: 'CLIENT_LAUNCH_TIMEOUT',
            reason: '观战端已启动，但超过 35 秒未连上星枢插件。请确认该渠道游戏已安装星枢插件并正常进入游戏。',
          });
        }
      }, 35_000);
      return true;
    } catch (err) {
      console.warn('Failed to launch spectator client:', err);
      this.machine.dispatch({
        type: 'CLIENT_LAUNCH_TIMEOUT',
        reason: err instanceof Error ? err.message : String(err),
      });
      return false;
    }
  }

  /**
   * Dispatches WATCH_TARGET local control command to TapTap spectator runtime.
   * STRICT SECURITY ENFORCEMENT:
   * - Destination MUST be verified TAPTAP session.
   * - Never route to Steam MAIN!
   */
  public async sendWatchTargetCommand(): Promise<string | null> {
    if (this.executionMode === 'PAUSED') return null;
    if (this.sendingWatchTarget) return null;
    const ctx = this.machine.getContext();
    const connId = ctx.spectatorConnectionId;
    const target = ctx.activeTarget;

    if (!connId || !target || !(target.watchCode || target.spectatorCode)) {
      console.warn('Cannot send WATCH_TARGET: Missing connectionId or activeTarget');
      return null;
    }
    const targetKey = JSON.stringify([connId, target.internalRoomId ?? target.roomId, target.spectatorCode || target.watchCode]);
    if (targetKey === this.lastWatchTargetKey) return null;

    // Security Gate Verification
    const securityCheck = verifyWatchTargetSecurity(
      {
        connectionId: connId,
        platformId: ctx.targetPlatform,
        playerId: ctx.spectatorPlayerId,
      },
      ctx.expectedSpectatorPlayerId, ctx.targetPlatform
    );

    if (!securityCheck.allowed) {
      console.error('WATCH_TARGET blocked by Security Guard:', securityCheck.violationReason);
      this.lastWatchTargetKey = null;
      this.machine.dispatch({
        type: 'WATCH_RESPONSE_RECEIVED',
        response: {
          status: 'WATCH_TARGET_INVALID',
          requestId: 'security-rejected',
          reason: securityCheck.violationReason,
        },
      });
      return null;
    }

    this.sendingWatchTarget = true;
    this.lastWatchTargetKey = targetKey;
    try {
      const requestId = this.executionMode === 'LOCAL_MANAGED'
        ? await this.managedDispatch!(target)
        : await api.sendWatchTarget(
        connId,
        target,
        ctx.expectedSpectatorPlayerId
      );

      // A concurrent session refresh may have ended or replaced this match.
      if (this.lastWatchTargetKey === targetKey && this.machine.getContext().spectatorConnectionId === connId) {
        this.machine.dispatch({
          type: 'WATCH_TARGET_DISPATCHED',
          requestId,
          connectionId: connId,
        });
      }

      return requestId;
    } catch (err: any) {
      console.error('Failed to send WATCH_TARGET IPC:', err);
      if (this.lastWatchTargetKey !== targetKey || this.machine.getContext().spectatorConnectionId !== connId) return null;
      this.lastWatchTargetKey = null;
      this.machine.dispatch({
        type: 'WATCH_RESPONSE_RECEIVED',
        response: {
          status: 'WATCH_JOIN_REJECTED',
          requestId: 'ipc-error',
          reason: err?.message || String(err),
        },
      });
      return null;
    } finally {
      this.sendingWatchTarget = false;
    }
  }

  /**
   * Retries auto-follow progression from failure state.
   */
  public async retry(): Promise<void> {
    this.lastWatchTargetKey = null;
    const res = this.machine.dispatch({ type: 'RETRY_AUTO_JOIN' });
    if (res.actionRequired === 'LAUNCH_CLIENT') {
      await this.launchSpectatorClient();
    } else if (res.actionRequired === 'SEND_WATCH_TARGET') {
      await this.sendWatchTargetCommand();
    }
  }

  /**
   * Handles user manual spectator code entry fallback.
   */
  public async manualJoin(watchCode: string, roomId?: number): Promise<void> {
    this.lastWatchTargetKey = null;
    const trimmed = watchCode.trim().toUpperCase();
    this.manualOverrideCode = trimmed || null;
    this.manualOverrideMainRoomId = this.machine.getContext().activeTarget?.roomId ?? null;
    const res = this.machine.dispatch({
      type: 'MANUAL_FALLBACK_CODE_ENTERED',
      watchCode: trimmed,
      roomId,
    });

    if (res.actionRequired === 'SEND_WATCH_TARGET') {
      await this.sendWatchTargetCommand();
    }
  }

  /**
   * Resets auto-follow state machine back to IDLE.
   */
  public resetToIdle(): void {
    this.clearLaunchTimeout();
    this.manualOverrideCode = null;
    this.manualOverrideMainRoomId = null;
    this.lastWatchTargetKey = null;
    this.launchHeld = false;
    this.machine.dispatch({ type: 'RESET_TO_IDLE' });
  }

  /**
   * Ingests a raw WatchTargetResponse (used by tests or direct push).
   */
  public handleWatchResponse(response: WatchTargetResponse): void {
    this.machine.dispatch({
      type: 'WATCH_RESPONSE_RECEIVED',
      response,
    });
  }

  /**
   * Ingests hand snapshot confirmation.
   */
  public handleHandSnapshot(roomId: number, epoch?: number, sequence?: number): void {
    this.machine.dispatch({
      type: 'HAND_SNAPSHOT_RECEIVED',
      roomId,
      epoch,
      sequence,
    });
  }

  public destroy(): void {
    for (const fn of this.unlistenFns) {
      try {
        fn();
      } catch {}
    }
    this.unlistenFns = [];
    this.isListening = false;
  }
}

/**
 * Singleton instance of AutoFollowService.
 */
export const autoFollowService = new AutoFollowService();
