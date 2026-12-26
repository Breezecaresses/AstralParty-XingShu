import type { CloudSpectatorWatchResponse } from '../../services/cloudManagedAccountProvider.ts';
import type { RuntimeMatchContext } from '../../types/runtimeSession.ts';
import type { SpectatorHandPayload } from '../../shared/types';
import type { ManagedAccountInfo } from '../../types/spectatorAccount.ts';

export function modeFromSearch(search: string) {
  switch (new URLSearchParams(search).get('mode')) {
    case 'entry': return null;
    case 'managed':
    case 'XINGSHU_MANAGED': return 'XINGSHU_MANAGED' as const;
    case 'ready':
    case 'user':
    case 'USER_OWNED': return 'USER_OWNED' as const;
    default: return undefined;
  }
}

export const cloudSelected = (mode: string | null, provider?: string) =>
  mode === 'XINGSHU_MANAGED' && provider === 'CLOUD_POOL';

export interface WatchMatch {
  owner: number | null;
  room: number | null;
  code: string;
}

// null means a verified match exit. Unknown/stale runtime data is deliberately distinct.
export function matchForFollow(
  ctx: Partial<RuntimeMatchContext> | null,
  owner: number | null,
): WatchMatch | null | undefined {
  if (!ctx) return undefined;
  if (['MAIN_MENU', 'LOBBY', 'MATCH_ENDED'].includes(ctx.matchState || '')) return null;
  if (ctx.matchState !== 'MAIN_IN_MATCH') return undefined;
  const room = ctx.internalRoomId || ctx.roomId;
  return {
    owner,
    room: room && Number.isSafeInteger(room) && room > 0 ? room : null,
    code: ctx.spectatorCode?.trim().toUpperCase() || '',
  };
}

interface StoppedWatch extends WatchMatch {
  manualCode: string;
  manualOnly: boolean;
  ended?: boolean;
  platformRevision?: number;
}

// Pause the local match but remember the actual manual destination separately.
// This is in-memory only, including when spectating from the lobby without a bound main.
export function pauseForWatch(match: WatchMatch | null | undefined, owner: number | null, manualCode: string): StoppedWatch {
  return { owner, room: match?.room ?? null, code: match?.code ?? '', manualCode, manualOnly: !match && !!manualCode };
}

export function sameStoppedMatch(
  stop: (WatchMatch & { manualOnly?: boolean }) | null,
  now: WatchMatch | null | undefined,
  owner = now?.owner,
): boolean {
  if (!stop || (stop.owner && owner && stop.owner !== owner)) return false;
  if (stop.manualOnly) return !now;
  if (now === null) return false;
  if (!now) return true;
  if (stop.room && now.room && stop.room !== now.room) return false;
  if (stop.code && now.code) return stop.code === now.code;
  return true;
}

// Keep the runtime and cloud idle indicator on the same clock. A late HTTP reply
// does not refresh the time at which the server actually saw the cards.
// When the HTTP response includes the server clock (`serverTime` / HTTP `Date`),
// compare `observedAt` against the server clock so client PC clock skew does not
// falsely mark live snapshots as stale.
export const STALE_TIMEOUT_MS = 12_000;
type CloudFrame =
  | { state: 'fresh' | 'undated'; room: number; observed: number; observedLocal: number }
  | { state: 'mismatch' | 'invalid' | 'stale'; room?: never; observed?: never; observedLocal?: never };

export function inspectCloudFrame(
  reply: Pick<CloudSpectatorWatchResponse, 'roomId' | 'watchCode' | 'observedAt' | 'serverTime'>,
  code: string, expectedRoom: number | null, lastObserved: number, now: number,
): CloudFrame {
  const room = Number(reply.roomId);
  if (!/^\d+$/.test(String(reply.roomId)) || !Number.isSafeInteger(room) || room <= 0) return { state: 'invalid' };
  const returnedCode = String(reply.watchCode || '').trim().toUpperCase();
  if ((expectedRoom && room !== expectedRoom) || (code && returnedCode && returnedCode !== code)) {
    return { state: 'mismatch' };
  }
  if (!reply.observedAt) {
    // Older servers omit observedAt. Their hands are displayable but not verifiably live.
    return lastObserved ? { state: 'stale' } : { state: 'undated', room, observed: 0, observedLocal: 0 };
  }
  const observed = Date.parse(reply.observedAt);
  const parsedServerNow = reply.serverTime ? Date.parse(reply.serverTime) : NaN;
  const referenceNow = Number.isFinite(parsedServerNow) ? parsedServerNow : now;
  if (!Number.isFinite(observed) || observed < lastObserved || Math.abs(referenceNow - observed) > STALE_TIMEOUT_MS) {
    return { state: 'stale' };
  }
  const ageMs = Math.max(0, referenceNow - observed);
  return { state: 'fresh', room, observed, observedLocal: now - ageMs };
}

// No cardIds field means we don't know the hand. Only a real empty array means zero cards.
// Reject the whole frame on a duplicate seat so a partial reply cannot erase a known hand.
export function readCloudHands(players: unknown): SpectatorHandPayload['roomPlayers'] | null {
  if (!Array.isArray(players) || !players.length) return null;
  const room: NonNullable<SpectatorHandPayload['roomPlayers']> = {};
  for (const p of players) {
    const raw = p?.playerId;
    if ((typeof raw !== 'string' && typeof raw !== 'number') || !/^\d+$/.test(String(raw))) return null;
    const playerId = Number(raw);
    if (!Number.isSafeInteger(playerId) || playerId <= 0 || room[String(playerId)]) return null;
    const cardIds: unknown = p.cardIds;
    if (!Array.isArray(cardIds) || !cardIds.every((c) => Number.isSafeInteger(c) && c > 0)) return null;
    room[String(playerId)] = { playerId, handSize: cardIds.length, cardIds, cards: [] };
  }
  return room;
}

// The period starts after the last result. Manual refresh shares the in-flight call.
export function serialPoll(task: (isCurrent: () => boolean) => Promise<void>, delay: number) {
  let stopped = false;
  let revision = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let active: Promise<void> | null = null;
  function refresh(): Promise<void> {
    if (stopped) return Promise.resolve();
    if (active) return active;
    clearTimeout(timer);
    const request = revision;
    const isCurrent = () => !stopped && revision === request;
    active = Promise.resolve().then(() => isCurrent() ? task(isCurrent) : undefined).finally(() => {
      active = null;
      if (!stopped) timer = setTimeout(() => void refresh(), revision === request ? delay : 0);
    });
    return active;
  }
  void refresh();
  return {
    refresh,
    // A write can make the in-flight response obsolete. Run one fresh read as soon as it settles.
    invalidate() { revision++; void refresh(); },
    stop() { stopped = true; clearTimeout(timer); },
  };
}

interface WatchRequest {
  watchCode?: string;
  playerId?: string;
  roomId?: string;
  ownerMainUid?: string;
  release?: boolean;
}

// The backend releases by session, not by room. Drain an old watch before starting
// a new one, even if the user left the page and immediately came back.
export class CloudWatchLease {
  private send: (params: WatchRequest) => Promise<CloudSpectatorWatchResponse>;
  private generation = 0;
  private sentBy: number | null = null;
  private session: () => number;
  private pending: Promise<CloudSpectatorWatchResponse> | null = null;
  private draining = Promise.resolve();
  stoppedMatch: StoppedWatch | null = null;

  constructor(send: (params: WatchRequest) => Promise<CloudSpectatorWatchResponse>, session: () => number = () => 0) {
    this.send = send;
    this.session = session;
  }

  async watch(params: WatchRequest) {
    const generation = this.generation;
    const session = this.session();
    await this.draining;
    if (generation !== this.generation || this.pending || session !== this.session()) return null;
    this.sentBy = session;
    const pending = this.send(params);
    this.pending = pending;
    try {
      const result = await pending;
      return generation === this.generation && session === this.session() ? result : null;
    } finally {
      if (this.pending === pending) this.pending = null;
    }
  }

  release(): Promise<void> {
    this.generation++;
    const session = this.sentBy;
    if (session === null) return this.draining;
    this.sentBy = null;
    const pending = this.pending;
    const release = async () => {
      // The service reads the current token on every call, including delayed releases.
      if (session === this.session()) await this.send({ release: true }).catch(() => {});
    };
    const immediate = release();
    this.draining = pending
      ? Promise.allSettled([pending, immediate]).then(release)
      : immediate;
    return this.draining;
  }
}

export function cloudHeadline(
  status: string, pool: Pick<ManagedAccountInfo, 'status' | 'ownerPriorityAvailable'> | null,
  hasHands: boolean, live: boolean, roomId: number | null, zh: boolean,
): string {
  if (status === 'stopped') return zh ? '已退出本局观战。' : 'You stopped watching this match.';
  if (status === 'ended') return zh ? '本次观战已结束。' : 'This watch has ended.';
  if (status === 'mismatch') return zh ? '收到的对局与观战目标不符，正在重新查询。' : 'The match does not match your watch request. Checking again.';
  if (status === 'incomplete') return zh ? '本次手牌数据不完整，正在重新查询。' : 'Incomplete hands received. Checking again.';
  if (status === 'undated') return zh ? '已收到手牌，暂时无法确认更新时间。' : 'Hands received. Their update time is unknown.';
  if (status === 'stale' || (hasHands && status === 'ready' && !live)) {
    return zh ? '手牌尚未更新，正在等待新的记录。' : 'Waiting for a fresh hand snapshot.';
  }
  if (hasHands && live) return zh ? `正在观战房间 #${roomId}，手牌实时更新。` : `Watching room #${roomId} live.`;
  if (status === 'auth' || pool?.status === 'LOGIN_REQUIRED' || pool?.status === 'EXPIRED') {
    if (hasHands) return zh ? '请重新登录，下面是上次收到的手牌。' : 'Sign in again. These are the last hands received.';
    return zh ? '请先登录游戏账号或星枢账号。' : 'Sign in with a game or XingShu account first.';
  }
  if (hasHands) return zh ? '观战连接中断，下面是上次收到的手牌。' : 'Connection interrupted. These are the last hands received.';
  if (status === 'error' || ['ERROR', 'OFFLINE'].includes(pool?.status || '')) {
    return zh ? '暂时无法连接云端观战服务。' : 'Cannot reach cloud spectating right now.';
  }
  if (status === 'busy' || pool?.status === 'NO_ACCOUNT_AVAILABLE') {
    return zh ? '云端观战小号都在使用中，请稍后重试。' : 'All cloud spectators are busy. Try again later.';
  }
  if (status === 'connecting' || pool?.status === 'ALLOCATING') return zh ? '正在连接云端观战…' : 'Connecting to the cloud spectator…';
  if (!pool) return zh ? '正在查询云端观战状态…' : 'Checking cloud spectator status…';
  if (pool.status === 'AVAILABLE' || pool.status === 'READY') {
    return pool.ownerPriorityAvailable
      ? zh ? '你的托管小号已就绪，开局后会优先使用。' : 'Your hosted alt is ready and has priority.'
      : zh ? '云端观战已就绪，主账号开局后会自动跟随。' : 'Cloud spectating is ready to follow your next match.';
  }
  return zh ? '云端观战暂不可用。' : 'Cloud spectating is not available right now.';
}
