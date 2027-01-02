import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from '../shared/runtime.ts';
import { getPlatformAccountSnapshot, platformSessionGeneration } from '../shared/platformAccountClient.ts';
import { gameAccountService } from './gameAccountService.ts';
import {
  SpectatorAccountStatus,
  type IManagedSpectatorAccountProvider,
  type ManagedAccountInfo,
  type ManagedProviderStatus,
} from '../types/spectatorAccount.ts';

export interface HostedObserverAgreement {
  version: string;
  title: string;
  clauses: string[];
}

export interface HostedObserverItem {
  uid: string;
  nick: string;
  label: string;
  platform: string;
  appId?: string;
  os?: string;
  contributed: boolean;
  paused: boolean;
  yielded: boolean;
  yieldRemaining: number;
  yieldReason?: string;
  state: string;
  watching: boolean;
  servingOwner?: boolean;
  alive: boolean;
  roomId?: string;
  watchCode?: string;
  ownerMainUid?: string;
  agreementVersion?: string;
  agreementAcceptedAt?: string;
}

/** The list can carry the action state as a string, a flag, or both. Buttons and labels must agree. */
export function readHostedObservers(rows: HostedObserverItem[] | null | undefined): HostedObserverItem[] | null {
  if (!Array.isArray(rows)) return null;
  const seen = new Set<string>();
  const result: HostedObserverItem[] = [];
  for (const row of rows) {
    const raw = row?.uid;
    if ((typeof raw !== 'string' && !Number.isSafeInteger(raw)) || !/^\d{1,20}$/.test(String(raw))) return null;
    const uid = String(raw).replace(/^0+/, '');
    if (!uid || seen.has(uid)) return null;
    if ([row.nick, row.platform, row.state, row.yieldReason].some((s) => s != null && typeof s !== 'string')
        || [row.paused, row.yielded, row.watching, row.alive].some((b) => b != null && typeof b !== 'boolean')) return null;
    seen.add(uid);
    const fallback = 'status' in row && typeof row.status === 'string' ? row.status : '';
    const state = (row.state || fallback).trim().toLowerCase();
    result.push({
      ...row, uid, state, nick: row.nick ?? '', platform: row.platform ?? '',
      paused: row.paused === true || state === 'paused',
      yielded: row.yielded === true || state === 'yielded',
      watching: row.watching === true || state === 'watching',
    });
  }
  return result;
}

export interface CloudSpectatorStatusResponse {
  status: ManagedProviderStatus;
  executionMode: 'CLOUD_POOL';
  message: string;
  poolTotal: number;
  poolIdle: number;
  poolWatching: number;
  contributedTotal: number;
  myHostedCount: number;
  myHostedReadyCount: number;
  ownerPriorityAvailable: boolean;
  myHostedObservers: HostedObserverItem[];
  agreement: HostedObserverAgreement;
}

export interface CloudSpectatorWatchPlayer {
  playerId: string;
  nick: string;
  heroId: number;
  cardIds: number[];
}

export interface CloudSpectatorWatchResponse {
  status: string;
  message?: string;
  roomId?: string;
  watchCode?: string;
  modeId?: number;
  round?: number;
  observedAt?: string;
  serverTime?: string;
  observerId?: string;
  observerNick?: string;
  observerPlatform?: string;
  observerIsOwnHosted?: boolean;
  poolTotal?: number;
  poolWatching?: number;
  players?: CloudSpectatorWatchPlayer[];
}

export const DEFAULT_HOSTED_OBSERVER_AGREEMENT: HostedObserverAgreement = {
  version: '2026-12-v1',
  title: '星枢托管云端观战小号条约',
  clauses: [
    '1. 公共观战调度：同意将此小号托管至星枢云端观战池，星枢可按需调度该小号执行只读官方观战（仅读取对局房间与手牌，绝不代打、不消费货币、不改动好友或资料）。',
    '2. 绑定账号绝对优先：当您绑定的客户端主账号发起观战或局内队友手牌同步时，系统优先分配您的专属托管小号；若它正被公共观战占用，将立即安全释放并优先服务您。',
    '3. 本人登录绝不顶号：调度前实时检测在线状态（含隐身/对局中），一旦检测到本人在线、本机启动该小号或触发会话冲突，系统立即断开并自动退让 30 分钟，绝不抢登或顶号。',
    '4. 随时暂停或撤回：您可随时在星枢中一键暂停调度或撤回托管；撤回后服务端立即销毁该小号的加密凭据并移出观战池。',
  ],
};

function currentOwnerMainUid(): string | undefined {
  const main = gameAccountService.getBindingByRole('MAIN');
  return main?.playerId && main.playerId > 0 ? String(main.playerId) : undefined;
}

function currentPlatformToken(): string | undefined {
  try {
    const token = getPlatformAccountSnapshot().token;
    return token && token.trim() ? token.trim() : undefined;
  } catch {
    return undefined;
  }
}

// A mode switch unmounts the poller, but a Tauri request already sent can still be running.
// Share only that request for the same owner. No result or login token is cached.
const outstanding = new Map<string, Promise<unknown>>();
function readForOwner<T>(command: 'cloud_spectator_status' | 'hosted_observers_list', owner?: string): Promise<T> {
  const ownerMainUid = owner || currentOwnerMainUid() || null;
  const key = [command, platformSessionGeneration(), ownerMainUid].join('/');
  const active = outstanding.get(key);
  if (active) return active as Promise<T>;
  const pending = invoke<T>(command, { ownerMainUid, platformToken: currentPlatformToken() || null })
    .finally(() => { if (outstanding.get(key) === pending) outstanding.delete(key); });
  outstanding.set(key, pending);
  return pending;
}

function changeHostedAccount<T>(command: string, args: Record<string, unknown>): Promise<T> {
  // A refresh after changing the pool must never join a read launched before that change.
  return invoke<T>(command, args).finally(() => outstanding.clear());
}

export async function fetchCloudSpectatorStatus(ownerMainUid?: string): Promise<CloudSpectatorStatusResponse> {
  return readForOwner('cloud_spectator_status', ownerMainUid);
}

export async function requestCloudSpectatorWatch(params: {
  playerId?: string;
  roomId?: string;
  watchCode?: string;
  ownerMainUid?: string;
  release?: boolean;
}): Promise<CloudSpectatorWatchResponse> {
  return invoke<CloudSpectatorWatchResponse>('cloud_spectator_watch', {
    playerId: params.playerId || null,
    roomId: params.roomId || null,
    watchCode: params.watchCode || null,
    ownerMainUid: params.ownerMainUid || currentOwnerMainUid() || null,
    release: params.release ?? false,
    platformToken: currentPlatformToken() || null,
  });
}

export async function listMyHostedObservers(ownerMainUid?: string): Promise<{
  agreement: HostedObserverAgreement;
  pool: { total: number; idle: number; watching: number; contributedTotal: number };
  observers: HostedObserverItem[];
}> {
  return readForOwner('hosted_observers_list', ownerMainUid);
}

export async function startHostedObserverQrAuth(params: {
  agreementAccepted: boolean;
  agreementVersion?: string;
  ownerMainUid?: string;
  label?: string;
}): Promise<{ attemptId: string; loginUrl: string; qrPng: string; expiresIn: number }> {
  return invoke('hosted_observer_start_auth', {
    agreementAccepted: params.agreementAccepted,
    agreementVersion: params.agreementVersion || DEFAULT_HOSTED_OBSERVER_AGREEMENT.version,
    ownerMainUid: params.ownerMainUid || currentOwnerMainUid() || null,
    label: params.label || null,
    platformToken: currentPlatformToken() || null,
  });
}

export async function startHostedObserverNativeAuth(params: {
  platform: string;
  appId: string;
  agreementAccepted: boolean;
  agreementVersion?: string;
  ownerMainUid?: string;
  label?: string;
}): Promise<{ attemptId: string; status: string; expiresIn: number }> {
  return invoke('hosted_observer_start_native_auth', {
    platform: params.platform,
    appId: params.appId,
    agreementAccepted: params.agreementAccepted,
    agreementVersion: params.agreementVersion || DEFAULT_HOSTED_OBSERVER_AGREEMENT.version,
    ownerMainUid: params.ownerMainUid || currentOwnerMainUid() || null,
    label: params.label || null,
    platformToken: currentPlatformToken() || null,
  });
}

export interface HostedAuthStatus {
  status: string;
  uid?: string | null;
  nick?: string;
  message?: string;
}
/**
 * What to do with one answer about a sign-in that is still going on. The service names its own
 * in-between stages ("opened" once the sign-in page is open, for one), so only the answers that
 * really end a sign-in stop it. The backend gives up on its own after ten minutes.
 */
export function hostedAuthStep(status: string): 'confirm' | 'wait' | 'stop' {
  if (status === 'confirm') return 'confirm';
  return status === 'expired' || status === 'superseded' || status === 'failed' ? 'stop' : 'wait';
}

export async function pollHostedObserverAuth(attemptId: string): Promise<HostedAuthStatus> {
  return invoke('hosted_observer_poll_auth', { attemptId });
}

export async function confirmHostedObserver(
  attemptId: string,
  confirmedUid: string,
  ownerMainUid: string | undefined,
  unknownUidAcknowledged: boolean,
): Promise<{ status: 'succeeded'; enrolled: true; observer: { uid: string | null; nick: string } }> {
  return changeHostedAccount('hosted_observer_confirm', {
    attemptId, confirmedUid, unknownUidAcknowledged,
    ownerMainUid: ownerMainUid || currentOwnerMainUid() || null,
    platformToken: currentPlatformToken() || null,
  });
}

export async function cancelHostedObserverAuth(attemptId: string): Promise<void> {
  if (!attemptId) return;
  await invoke('hosted_observer_cancel_auth', { attemptId }).catch(() => {});
}

export function needsSeparateAck(owner: string | undefined, uid: string | null): boolean {
  return !owner || !uid;
}

type HostedActionReply = {
  ok?: boolean; uid?: string | number; removed?: boolean; yielded?: boolean;
  observer?: { uid?: string | number; paused?: boolean; yielded?: boolean; state?: string };
};

// HTTP success only confirms delivery. Do not promise that it is safe to log in
// unless the service actually confirmed the requested action for this UID.
export function hostedActionConfirmed(
  action: 'yield' | 'remove' | 'pause' | 'resume',
  reply: HostedActionReply | null | undefined, uid: string,
): boolean {
  const alt = reply?.observer;
  if (!reply || reply.ok === false ||
      [reply.uid, alt?.uid].some(id => id != null && String(id) !== uid)) return false;
  if (action === 'remove') return reply.removed !== false && (reply.removed === true || reply.ok === true);
  if (action === 'yield') {
    return reply.yielded !== false && alt?.yielded !== false
      && (reply.yielded === true || alt?.yielded === true || alt?.state === 'yielded');
  }
  const paused = action === 'pause';
  if (alt?.paused != null && alt.paused !== paused) return false;
  if (alt?.state === 'paused') return paused;
  if (paused && ['idle', 'watching', 'yielded'].includes(alt?.state || '')) return false;
  if (alt?.paused != null) return true;
  return reply.ok === true;
}

export async function setHostedObserverPaused(uid: string, paused: boolean, ownerMainUid?: string): Promise<{
  ok: boolean;
  observer: HostedObserverItem;
}> {
  return changeHostedAccount('hosted_observer_set_paused', {
    uid,
    paused,
    ownerMainUid: ownerMainUid || currentOwnerMainUid() || null,
    platformToken: currentPlatformToken() || null,
  });
}

export async function yieldHostedObserver(uid: string, reason?: string, ownerMainUid?: string): Promise<{
  ok: boolean;
  yielded: boolean;
  observer?: HostedObserverItem;
}> {
  return changeHostedAccount('hosted_observer_yield', {
    uid,
    reason: reason || null,
    ownerMainUid: ownerMainUid || currentOwnerMainUid() || null,
    platformToken: currentPlatformToken() || null,
  });
}

export async function removeHostedObserver(uid: string, ownerMainUid?: string): Promise<{
  ok: boolean;
  removed: boolean;
  uid: string;
}> {
  return changeHostedAccount('hosted_observer_remove', {
    uid,
    ownerMainUid: ownerMainUid || currentOwnerMainUid() || null,
    platformToken: currentPlatformToken() || null,
  });
}

/**
 * Production XingShu Cloud-Hosted Spectator Account Provider.
 * Talks directly to XingShu-Server's live observer pool via native Tauri commands.
 */
export class CloudManagedSpectatorAccountProvider implements IManagedSpectatorAccountProvider {
  public readonly executionMode = 'CLOUD_POOL' as const;
  private activeSessionId: string | null = null;
  private activeRoomId: number | null = null;
  private activeObserverId: number | null = null;
  private activeObserverNick: string | null = null;
  private activeObserverPlatform: string | null = null;
  private activeObserverIsOwn = false;

  public async getStatus(): Promise<ManagedAccountInfo> {
    if (!isTauriRuntime()) {
      return {
        executionMode: 'CLOUD_POOL',
        status: SpectatorAccountStatus.SERVICE_NOT_CONFIGURED,
        serverEndpoint: null,
        sessionId: null,
        allocatedPlayerId: null,
        allocatedAt: null,
        expiresAt: null,
        message: '云端托管观战需在星枢 Hub 桌面端中使用。',
      };
    }
    try {
      const res = await fetchCloudSpectatorStatus();
      if (!res?.status) throw new Error('暂时无法读取云端观战状态。');
      return {
        executionMode: 'CLOUD_POOL',
        // Short-lived watch state is rendered from the current watch, never this 10s snapshot.
        status: res.status,
        serverEndpoint: 'xingshu-cloud-pool',
        sessionId: this.activeSessionId,
        allocatedPlayerId: this.activeObserverId,
        allocatedAt: null,
        expiresAt: null,
        currentRoomId: this.activeRoomId,
        poolTotal: res.poolTotal,
        poolIdle: res.poolIdle,
        poolWatching: res.poolWatching,
        contributedTotal: res.contributedTotal,
        myHostedCount: res.myHostedCount,
        myHostedReadyCount: res.myHostedReadyCount,
        ownerPriorityAvailable: res.ownerPriorityAvailable,
        observerNick: this.activeObserverNick,
        observerPlatform: this.activeObserverPlatform,
        observerIsOwnHosted: this.activeObserverIsOwn,
        message: res.message,
      };
    } catch (err) {
      return {
        executionMode: 'CLOUD_POOL',
        status: cloudAuthRequired(err) ? SpectatorAccountStatus.LOGIN_REQUIRED : SpectatorAccountStatus.ERROR,
        serverEndpoint: 'xingshu-cloud-pool',
        sessionId: this.activeSessionId,
        allocatedPlayerId: this.activeObserverId,
        allocatedAt: null,
        expiresAt: null,
        currentRoomId: this.activeRoomId,
        message: cloudErrorMessage(err),
      };
    }
  }

  public async allocateSession(roomId?: number, watchCode?: string): Promise<ManagedAccountInfo> {
    const res = await requestCloudSpectatorWatch({
      roomId: roomId ? String(roomId) : undefined,
      watchCode: watchCode || undefined,
    });
    const obsId = res.observerId && /^\d+$/.test(res.observerId) ? Number(res.observerId) : null;
    const rid = res.roomId && /^\d+$/.test(res.roomId) ? Number(res.roomId) : (roomId ?? null);
    if (res.status === 'ready' || res.status === 'connecting') {
      this.activeSessionId = `cloud-${rid ?? 'code'}-${obsId ?? 'pool'}`;
      this.activeRoomId = rid;
      this.activeObserverId = obsId;
      this.activeObserverNick = res.observerNick || null;
      this.activeObserverPlatform = res.observerPlatform || null;
      this.activeObserverIsOwn = Boolean(res.observerIsOwnHosted);
      return {
        executionMode: 'CLOUD_POOL',
        status: res.status === 'ready' ? SpectatorAccountStatus.IN_USE : SpectatorAccountStatus.ALLOCATING,
        serverEndpoint: 'xingshu-cloud-pool',
        sessionId: this.activeSessionId,
        allocatedPlayerId: obsId,
        allocatedAt: new Date().toISOString(),
        expiresAt: null,
        currentRoomId: rid,
        observerNick: this.activeObserverNick,
        observerPlatform: this.activeObserverPlatform,
        observerIsOwnHosted: this.activeObserverIsOwn,
        message:
          res.status === 'ready'
            ? this.activeObserverIsOwn
              ? '已优先调用你的专属云端托管小号观战中。'
              : '已分配星枢云端托管小号观战中。'
            : res.message || '正在连接云端托管观战账号…',
      };
    }
    throw new Error(res.message || '当前没有可进入的云端观战房间。');
  }

  public async releaseSession(_sessionId: string): Promise<void> {
    const wasActive = this.activeSessionId !== null;
    this.activeSessionId = null;
    this.activeRoomId = null;
    this.activeObserverId = null;
    this.activeObserverNick = null;
    this.activeObserverPlatform = null;
    this.activeObserverIsOwn = false;
    if (wasActive && isTauriRuntime()) {
      await requestCloudSpectatorWatch({ release: true }).catch(() => {});
    }
  }

  public async releaseCurrent(): Promise<void> {
    await this.releaseSession(this.activeSessionId || '');
  }

  public noteActiveWatch(info: {
    roomId: number | null;
    observerId: number | null;
    observerNick?: string | null;
    observerPlatform?: string | null;
    observerIsOwnHosted?: boolean;
  }): void {
    if (info.roomId && info.roomId > 0) {
      this.activeSessionId = `cloud-${info.roomId}-${info.observerId ?? 'pool'}`;
      this.activeRoomId = info.roomId;
      this.activeObserverId = info.observerId;
      this.activeObserverNick = info.observerNick || null;
      this.activeObserverPlatform = info.observerPlatform || null;
      this.activeObserverIsOwn = Boolean(info.observerIsOwnHosted);
    } else {
      this.activeSessionId = null;
      this.activeRoomId = null;
      this.activeObserverId = null;
      this.activeObserverNick = null;
      this.activeObserverPlatform = null;
      this.activeObserverIsOwn = false;
    }
  }
}

export function cloudAuthRequired(err: unknown): boolean {
  return !!err && typeof err === 'object' && 'code' in err && err.code === 'HOSTED_SPECTATOR_AUTH';
}

export function cloudErrorMessage(err: unknown): string {
  const message = err && typeof err === 'object' && 'message' in err ? err.message : err;
  return typeof message === 'string' && message.trim() ? message : '暂时无法连接星枢云端托管服务。';
}

export const cloudManagedSpectatorAccountProvider = new CloudManagedSpectatorAccountProvider();
