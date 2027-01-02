import { useSyncExternalStore } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime, webApiBaseUrl } from './runtime.ts';
import { markWebCloudSessionExpired, readActiveWebCloudTokenForVerify } from './webCloudClient.ts';
import { profileRequests, ProfileRateLimit, PROFILE_CACHE_MS, REFRESH_DELAY, retryAt } from './profileRequests.ts';
import { qqBotAccess, sameQqAccess, validQqId, type QqBotAccess, type QqBinding } from './qqBotProtocol.ts';
import { observeQqClock, qqNow } from './qqBotClock.ts';
import { sameSnapshot } from './serialRefresh.ts';
import {
  PlatformLoginStore, savedLogin, validPlatformToken, writeLocal, SAVED_ACCOUNTS_KEY, TEMPORARY_LOGIN_KEY, TOKEN_STORAGE_KEY,
  type LoginState, type PersistenceIssue,
} from './platformLoginStore.ts';
import type {
  WorkshopCategory,
  WorkshopChangelogEntry,
  WorkshopModItem,
  WorkshopReactionCount,
} from './workshopClient.ts';

const loginStore = new PlatformLoginStore();
const BINDINGS_CHANGED_KEY = 'xingshu.platform.bindingsChanged';

function notifyBindingChange(retryAfter = 0) {
  // No grant, binding or login identifiers leave this tab.
  if (!isTauriRuntime()) writeLocal(BINDINGS_CHANGED_KEY, retryAfter + ':' + Math.random());
}

export interface PlatformUser {
  id: string;
  uid: number;
  username: string;
  displayName: string;
  email: string;
  bio: string;
  avatarColor: string;
  avatarUrl?: string | null;
  role: string;
  createdAt: number;
  updatedAt: number;
}

export interface PublicAuthorProfile {
  id?: string | null;
  uid?: number | null;
  username?: string | null;
  displayName: string;
  bio: string;
  avatarColor: string;
  avatarUrl?: string | null;
  role: string;
  isOfficial: boolean;
  createdAt?: number | null;
  modCount: number;
  totalDownloads: number;
  totalReactions: number;
}

export interface PlatformGameBinding {
  id: string;
  gameUid: string;
  gameNick: string;
  platform: string;
  platformLabel: string;
  isPrimary: boolean;
  verified: boolean;
  verifiedSource: string;
  boundAt: number;
  qqBotAccess?: QqBotAccess | null;
  /** Local only, until /me reconciles a lost response to an unlink. */
  qqUnlinkPending?: boolean;
}

function platformBindings(bindings: PlatformGameBinding[]) {
  return bindings.map(binding => {
    if (binding.qqBotAccess == null && !binding.qqUnlinkPending) return binding;
    return { ...binding, qqUnlinkPending: undefined, qqBotAccess: qqBotAccess(binding) };
  });
}

export interface PlatformCollection {
  id: string;
  userId: string;
  name: string;
  description: string;
  visibility: string;
  modIds: string[];
  createdAt: number;
  updatedAt: number;
}

export interface PlatformSavedAccount {
  user: Pick<PlatformUser, 'id' | 'username' | 'displayName' | 'avatarColor' | 'avatarUrl'>;
  token: string;
}

export interface PlatformAccountSnapshot {
  loaded: boolean;
  recoveryPending: boolean;
  rememberLogin: boolean;
  persistenceIssue: PersistenceIssue;
  token: string;
  user: PlatformUser | null;
  gameBindings: PlatformGameBinding[];
  follows: string[];
  bookmarks: string[];
  reactions: Record<string, string>;
  reactionsMulti: Record<string, string[]>;
  collections: PlatformCollection[];
  savedAccounts: PlatformSavedAccount[];
  authModalMode: 'login' | 'register' | null;
  createProjectModalOpen: boolean;
}

export const GAME_BIND_PLATFORMS = [
  { id: 'STEAM_CN', labelZh: 'Steam 国服', labelEn: 'Steam CN' },
  { id: 'STEAM_GLOBAL', labelZh: 'Steam 国际服', labelEn: 'Steam Global' },
  { id: 'TAPTAP', labelZh: 'TapTap', labelEn: 'TapTap' },
  { id: 'BILIBILI', labelZh: '哔哩哔哩', labelEn: 'Bilibili' },
  { id: 'WEGAME', labelZh: 'WeGame', labelEn: 'WeGame' },
  { id: 'ANDROID_CN', labelZh: '手机端 (安卓 / PE)', labelEn: 'Mobile (Android / PE)' },
] as const;

// PHONE_CN describes a cloud snapshot, not the channel used to sign in.
// Unsupported or missing channels require an explicit choice.
export function bindingChannel(value?: string) {
  const channel = value === 'STEAM' ? 'STEAM_CN' : value;
  return GAME_BIND_PLATFORMS.find(item => item.id === channel);
}

export const PLATFORM_AVATAR_SWATCHES = [
  '#f02878',
  '#2f7cf6',
  '#8b5cf6',
  '#ffc832',
  '#ec4899',
  '#06b6d4',
  '#ef4444',
  '#10b981',
] as const;

const GUEST_REACTION_ID_KEY = 'xingshu.guest.reaction.id.v1';
const GUEST_REACTIONS_KEY = 'xingshu.guest.reactions.v1';

function getOrCreateGuestReactionId(): string {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return 'guest-default-01';
    const existing = (window.localStorage.getItem(GUEST_REACTION_ID_KEY) || '').trim();
    if (/^[A-Za-z0-9_-]{8,64}$/.test(existing)) return existing;
    const rand =
      typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID().replace(/-/g, '')
        : `${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 12)}`;
    const next = `g_${rand}`.slice(0, 40);
    window.localStorage.setItem(GUEST_REACTION_ID_KEY, next);
    return next;
  } catch {
    return 'guest-default-01';
  }
}

// Both callers own an unshared JSON response from apiJson. Reuse its
// dictionary and valid arrays; never mutate a row from the previous snapshot.
function normalizeReactionsMulti(
  multi?: Record<string, string[]> | null,
  legacy?: Record<string, string> | null,
  previous?: Record<string, string[]>,
): Record<string, string[]> {
  const out = multi && typeof multi === 'object' && !Array.isArray(multi) ? multi : {};
  const valid = (v: unknown): boolean => typeof v === 'string' && v.trim().length > 0;
  for (const k of Object.keys(out)) {
    const arr = out[k];
    if (Array.isArray(arr) && arr.length) {
      const saved = previous?.[k];
      if (saved && sameSnapshot(saved, arr)) {
        out[k] = saved;
        continue;
      }
      if (arr.every(valid)) continue;
      const clean = arr.filter(valid);
      if (clean.length) {
        out[k] = clean;
        continue;
      }
    }
    delete out[k];
  }
  if (legacy && typeof legacy === 'object') {
    for (const k of Object.keys(legacy)) {
      const v = legacy[k];
      if (!out[k]?.length && valid(v)) {
        const saved = previous?.[k];
        out[k] = saved?.length === 1 && saved[0] === v.trim() ? saved : [v.trim()];
      }
    }
  }
  return out;
}

function loadGuestReactionsMulti(): Record<string, string[]> {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return {};
    const raw = window.localStorage.getItem(GUEST_REACTIONS_KEY);
    if (!raw) return {};
    const parsed = JSON.parse(raw);
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) return {};
    const out: Record<string, string[]> = {};
    for (const [k, v] of Object.entries(parsed as Record<string, unknown>)) {
      if (Array.isArray(v)) {
        const clean = v.filter((x): x is string => typeof x === 'string' && x.trim().length > 0);
        if (clean.length) out[k] = clean;
      } else if (typeof v === 'string' && v.trim()) {
        out[k] = [v.trim()];
      }
    }
    return out;
  } catch {
    return {};
  }
}

// A server-supplied legacy table can differ from the first emotes. Only
// patch a single key when we know these exact two tables were derived here.
const derivedLegacy = new WeakMap<Record<string, string[]>, Record<string, string>>();
function multiToLegacyReactions(
  multi: Record<string, string[]>, previous?: PlatformAccountSnapshot, editedId?: string,
): Record<string, string> {
  if (previous && editedId && derivedLegacy.get(previous.reactionsMulti) === previous.reactions) {
    const first = multi[editedId]?.[0];
    let legacy = previous.reactions;
    if (legacy[editedId] !== first) {
      legacy = { ...legacy };
      if (first === undefined) delete legacy[editedId];
      else legacy[editedId] = first;
    }
    derivedLegacy.set(multi, legacy);
    return legacy;
  }
  const keys = Object.keys(multi);
  // Adding a second emote can change the full table without changing
  // any first emotes. Also check for removals and edits on other cards.
  if (previous && keys.length === Object.keys(previous.reactions).length &&
      keys.every(k => multi[k].length && multi[k][0] === previous.reactions[k])) {
    derivedLegacy.set(multi, previous.reactions);
    return previous.reactions;
  }
  const out: Record<string, string> = {};
  for (const k of keys) {
    if (multi[k].length) out[k] = multi[k][0];
  }
  derivedLegacy.set(multi, out);
  return out;
}

let guestSaveFailed = false;
function saveGuestReactionsMulti(map: Record<string, string[]>): void {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return;
    window.localStorage.setItem(GUEST_REACTIONS_KEY, JSON.stringify(map));
    guestSaveFailed = false;
  } catch {
    guestSaveFailed = true;
  }
}

const initialGuestMulti = loginStore.token ? {} : loadGuestReactionsMulti();

let snapshot: PlatformAccountSnapshot = {
  loaded: false,
  recoveryPending: false,
  rememberLogin: loginStore.rememberLogin,
  persistenceIssue: null,
  token: loginStore.token,
  user: null,
  gameBindings: [],
  follows: [],
  bookmarks: [],
  reactions: multiToLegacyReactions(initialGuestMulti),
  reactionsMulti: initialGuestMulti,
  collections: [],
  savedAccounts: loginStore.savedAccounts,
  authModalMode: null,
  createProjectModalOpen: false,
};

const listeners = new Set<() => void>();
// Generation changes even on A -> B -> A. Never use a token as a cache key.
let sessionGeneration = 0;
let loginIntent = 0;
let bindingRevision = 0;
let bindingChecks = 0;
let bindingsCheckedAt = -Infinity;
let retryBindingsAt = 0;
let forcedCheck = -1;
// Keep the platform budget independent of game-library traffic. A long
// Retry-After applies to this endpoint even across switches of saved login.
let platformBlockedUntil = 0;
let platformStarts: number[] = [];

// Reading profiles cannot consume the budget for cancelling a code or
// withdrawing access. Each mutation has its own budget across account switches.
type BotMutation = 'start' | 'cancel' | 'unlink';
const mutations: Record<BotMutation, { starts: number[]; blockedUntil: number }> = {
  start: { starts: [], blockedUntil: 0 },
  cancel: { starts: [], blockedUntil: 0 },
  unlink: { starts: [], blockedUntil: 0 },
};

function mutationLimit(action: BotMutation, until: number, status: number) {
  const budget = mutations[action];
  budget.blockedUntil = Math.max(budget.blockedUntil, until);
  return Object.assign(new ProfileRateLimit(budget.blockedUntil), { status, retryAt: budget.blockedUntil });
}

function reserveMutation(action: BotMutation) {
  const now = Date.now();
  const budget = mutations[action];
  budget.starts = budget.starts.filter(at => at > now - 60_000);
  if (budget.starts.length >= 6) throw mutationLimit(action, budget.starts[0] + 60_000, 429);
  if (budget.blockedUntil > now) throw mutationLimit(action, budget.blockedUntil, 429);
  budget.starts.push(now);
}
export function profileBindingRetryAt(): number {
  const until = Math.max(platformBlockedUntil, retryBindingsAt);
  return until > Date.now() ? until : 0;
}
export function platformRateLimited() { return platformBlockedUntil > Date.now(); }
export function platformSessionGeneration() { return sessionGeneration; }

function assertCurrentSession(generation: number) {
  if (generation !== sessionGeneration || loginStore.token !== snapshot.token) {
    throw new Error('账号已切换，已忽略过期请求。');
  }
}

function emitSnapshot(next: Partial<PlatformAccountSnapshot>, reuse = false): void {
  // Keep the external store stable on an identical background confirmation.
  // Direct subscribers still get the event, even when React has nothing to repaint.
  if (reuse) {
    next = { ...next };
    for (const key of Object.keys(next) as (keyof PlatformAccountSnapshot)[]) {
      if (sameSnapshot(snapshot[key], next[key])) delete next[key];
    }
  }
  if (!reuse || Object.keys(next).length) snapshot = { ...snapshot, ...next };
  for (const listener of listeners) {
    listener();
  }
}

export function subscribePlatformAccount(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function getPlatformAccountSnapshot(): PlatformAccountSnapshot {
  return snapshot;
}

export function usePlatformAccount(): PlatformAccountSnapshot {
  return useSyncExternalStore(
    subscribePlatformAccount,
    getPlatformAccountSnapshot,
    getPlatformAccountSnapshot,
  );
}

export function openPlatformAuthModal(mode: 'login' | 'register' = 'login'): void {
  emitSnapshot({ authModalMode: mode });
}

export function closePlatformAuthModal(): void {
  loginIntent++;
  emitSnapshot({ authModalMode: null });
}

export function openCreateProjectModal(): void {
  if (!snapshot.user) {
    emitSnapshot({ authModalMode: 'login' });
    return;
  }
  emitSnapshot({ createProjectModalOpen: true });
}

export function closeCreateProjectModal(): void {
  emitSnapshot({ createProjectModalOpen: false });
}

export function combineAbortSignals(signals: AbortSignal[]): AbortSignal {
  if (signals.length === 1) return signals[0];
  if (typeof AbortSignal !== 'undefined' && typeof (AbortSignal as { any?: (s: AbortSignal[]) => AbortSignal }).any === 'function') {
    return AbortSignal.any(signals);
  }
  const controller = new AbortController();
  const onAbort = (ev: Event) => {
    const target = ev.target as AbortSignal | null;
    controller.abort(target?.reason);
  };
  for (const s of signals) {
    if (s.aborted) {
      controller.abort(s.reason);
      return controller.signal;
    }
    s.addEventListener('abort', onAbort, { once: true });
  }
  return controller.signal;
}

export function timeoutSignal(ms: number): AbortSignal {
  if (typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function') {
    return AbortSignal.timeout(ms);
  }
  const controller = new AbortController();
  setTimeout(() => controller.abort(new DOMException('Timeout', 'TimeoutError')), ms);
  return controller.signal;
}

async function apiJson<T = Record<string, unknown>>(
  path: string,
  options: {
    method?: string;
    body?: unknown;
    token?: string;
    headers?: Record<string, string>;
    signal?: AbortSignal;
    /** 最多等多少毫秒。只给没有别的时限的接口用。 */
    within?: number;
  } = {},
): Promise<T> {
  const base = webApiBaseUrl();
  const bot = path.startsWith('/api/platform/game-accounts/') && path.includes('/qq-bot/');
  const mutation = !bot ? undefined : options.method === 'POST' ? 'start'
    : options.method === 'DELETE' ? (path.endsWith('/grant') ? 'unlink' : 'cancel') : undefined;
  const clockSource = path.startsWith('/api/platform/game-accounts')
    || /^\/api\/platform\/(me|login|register)$/.test(path);
  const headers: Record<string, string> = { ...(options.headers || {}) };
  const generation = sessionGeneration;
  const tok = options.token ?? snapshot.token;
  if (tok) headers.Authorization = `Bearer ${tok}`;

  let reqBody: BodyInit | undefined;
  if (options.body instanceof FormData) {
    reqBody = options.body;
  } else if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
    reqBody = JSON.stringify(options.body);
  }

  let res: Response;
  let text: string;
  if (mutation) reserveMutation(mutation);
  const startedAt = Date.now();
  try {
    res = await fetch(`${base}${path}`, {
      method: options.method || (options.body !== undefined ? 'POST' : 'GET'),
      signal: bot ? combineAbortSignals([timeoutSignal(15_000), ...(options.signal ? [options.signal] : [])])
        : /^\/api\/platform\/(me|login|register|logout|reactions\/set|favorites\/toggle|collections(?:\/[^/]+(?:\/mods)?)?)$/.test(path)
          ? timeoutSignal(15_000) : options.within ? timeoutSignal(options.within) : undefined,
      ...(clockSource ? { cache: 'no-store' as const } : {}),
      headers,
      body: reqBody,
      redirect: 'error',
    });
  } catch {
    options.signal?.throwIfAborted();
    throw new Error('暂时无法连接星枢平台服务，请检查网络后重试。');
  }
  const receivedAt = Date.now();
  options.signal?.throwIfAborted();
  if (mutation && (res.status === 429 || res.status === 503)) {
    void res.body?.cancel().catch(() => {});
    // A gateway 503 is not a definitive rejection. Keep its original status
    // so an ambiguous unlink can suspend the local grant before rechecking.
    throw mutationLimit(mutation, retryAt(res.headers.get('Retry-After')), res.status);
  }
  if (bot && (res.status === 429 || (res.status === 503 && res.headers.has('Retry-After')))) {
    void res.body?.cancel().catch(() => {});
    const limited = profileRequests.throttle(retryAt(res.headers.get('Retry-After')));
    throw Object.assign(limited, { status: 429, retryAt: limited.until });
  }
  // Authenticate the response before trying to decode a proxy's HTML error.
  // A forbidden action alone is not evidence that the whole session expired.
  const me = path === '/api/platform/me';
  if (me && (res.status === 429 || (res.status === 503 && res.headers.has('Retry-After')))) {
    void res.body?.cancel().catch(() => {});
    platformBlockedUntil = Math.max(platformBlockedUntil, retryAt(res.headers.get('Retry-After')));
    throw new Error('平台账号查询过于频繁，请稍后重试。');
  }
  if (tok && (me || options.token === undefined) && (res.status === 401 || (me && res.status === 403))) {
    void res.body?.cancel().catch(() => {});
    assertCurrentSession(generation);
    if (tok === snapshot.token && tok === loginStore.token) await revokeLocalLogin(tok);
    throw Object.assign(new Error('平台登录已过期，请重新登录。'), { status: res.status });
  }
  if (bot && !res.ok) {
    void res.body?.cancel().catch(() => {});
    assertCurrentSession(generation);
    throw Object.assign(new Error('QQ Bot 授权请求未完成。'), { status: res.status });
  }
  try {
    text = await res.text();
  } catch {
    throw new Error('暂时无法连接星枢平台服务，请检查网络后重试。');
  }

  // Session-specific writes (bindings, profile, projects, etc.) must not
  // publish their results into the next signed-in account.
  options.signal?.throwIfAborted();
  if (options.token === undefined) assertCurrentSession(generation);
  const invalidCancel = () => Object.assign(new Error('无法确认关联请求是否已取消。'), { code: 'QQ_BOT_CANCEL_UNKNOWN' });
  if (mutation === 'cancel' && res.status !== 204 && (res.status !== 200 || !text.trim())) throw invalidCancel();
  let parsed: Record<string, unknown> = {};
  try {
    parsed = text ? (JSON.parse(text) as Record<string, unknown>) : {};
  } catch {
    if (mutation === 'cancel') throw invalidCancel();
    if (res.status === 413) {
      throw new Error('上传文件体积过大，请选择较小的图片重试（HTTP 413）');
    }
    // 提交反馈时要分清是服务器拒绝了，还是中间断了。
    throw Object.assign(new Error(`平台服务返回无效数据（HTTP ${res.status}）`), { answered: res.status });
  }

  if (!res.ok) {
    const errMsg = typeof parsed.error === 'string' && parsed.error.trim()
      ? parsed.error
      : `请求未完成（HTTP ${res.status}）`;
    const err = new Error(errMsg) as Error & { status?: number };
    err.status = res.status;
    throw err;
  }

  if (mutation === 'cancel' && (!parsed || typeof parsed !== 'object' || Array.isArray(parsed) || Object.keys(parsed).length)) {
    throw invalidCancel();
  }
  if (clockSource && !res.redirected && Number(res.headers.get('Age') ?? '0') === 0 &&
      parsed && typeof parsed === 'object' && !Array.isArray(parsed) &&
      (bot || Array.isArray(parsed.bindings) || (parsed.user as PlatformUser | undefined)?.id)) {
    observeQqClock(res.headers.get('Date'), startedAt, receivedAt);
  }
  return parsed as T;
}

function accountList(user: PlatformUser, token: string, remember: boolean): PlatformSavedAccount[] {
  const saved = loginStore.savedAccounts;
  const filtered = saved.filter(item => item.user.id !== user.id && item.token !== token);
  return remember ? [savedLogin(user, token), ...filtered].slice(0, 6) : filtered;
}

// Persist only explicit account operations. A routine /me check never writes
// credentials back, especially after another tab has removed an account.
async function persist(state: LoginState, failure: 'write' | 'clear') {
  await loginStore.save(state, failure);
  if (snapshot.persistenceIssue !== loginStore.issue) emitSnapshot({ persistenceIssue: loginStore.issue });
}

function revokeLocalLogin(token: string) {
  const savedAccounts = loginStore.savedAccounts.filter(item => item.token !== token && item.user.id !== snapshot.user?.id);
  const saving = persist({ token: '', rememberLogin: true, savedAccounts }, 'clear');
  resetPlatformSession();
  return saving;
}

function upsertSavedAccount(user: PlatformUser, token: string): PlatformSavedAccount[] {
  const saved = loginStore.savedAccounts;
  if (!token || token !== loginStore.token || !loginStore.rememberLogin || !saved.some(item => item.token === token)) return saved;
  const savedAccounts = accountList(user, token, true);
  void persist({ token, rememberLogin: true, savedAccounts }, 'write');
  return savedAccounts;
}

interface AuthSessionPayload {
  token?: string;
  user: PlatformUser;
  gameBindings?: PlatformGameBinding[];
  follows?: string[];
  bookmarks?: string[];
  reactions?: Record<string, string>;
  reactionsMulti?: Record<string, string[]>;
  collections?: PlatformCollection[];
}

type FavoriteField = 'follows' | 'bookmarks';

// Most background checks repeat both reaction tables. Compare before
// normalizing thousands of rows or constructing the legacy dictionary.
function sameReactions(payload: Pick<AuthSessionPayload, 'reactions' | 'reactionsMulti'>) {
  const { reactions: legacy, reactionsMulti: multi } = payload;
  if (!multi && !legacy) return false;
  if (multi && !sameSnapshot(snapshot.reactionsMulti, multi)) return false;
  if (legacy && !sameSnapshot(snapshot.reactions, legacy)) return false;
  if (multi && legacy) return true;
  if (multi && derivedLegacy.get(snapshot.reactionsMulti) === snapshot.reactions) return true;
  // When the server omits one table, also check the implied one. A legacy
  // response with the same first emote still removes any additional emotes.
  const keys = Object.keys(snapshot.reactions);
  return keys.length === Object.keys(snapshot.reactionsMulti).length && keys.every(id => {
    const saved = snapshot.reactionsMulti[id];
    const first = snapshot.reactions[id];
    return typeof first === 'string' && saved?.[0] === first &&
      (!!multi || (saved.length === 1 && first.trim() === first));
  });
}

// Keep the server's order for untouched entries. A successful toggle during
// this particular /me wins for its own card, including a confirmed removal.
function reconcileFavorites(field: FavoriteField, server: string[], edits?: Set<string>) {
  if (!edits?.size) return server;
  const active = snapshot[field].filter(id => edits.has(id));
  const received = new Set(server);
  const keep = new Set(active);
  return active.filter(id => !received.has(id)).concat(server.filter(id => !edits.has(id) || keep.has(id)));
}

// Overlay just the folders confirmed during an older read. Missing edited
// IDs represent deletions. Retain the server's order for every other folder.
function withCollectionEdits(base: PlatformCollection[], confirmed: PlatformCollection[], ids?: Set<string>) {
  if (!ids?.size) return base;
  const edits = new Map(confirmed.filter(row => ids.has(row.id)).map(row => [row.id, row]));
  const rows: PlatformCollection[] = [];
  for (const row of base) {
    if (!ids.has(row.id)) rows.push(row);
    else {
      const current = edits.get(row.id);
      if (current) rows.push(current);
      edits.delete(row.id);
    }
  }
  return [...edits.values(), ...rows];
}

function applySessionPayload(payload: AuthSessionPayload, overrideToken?: string, rememberLogin = loginStore.rememberLogin) {
  if (!payload.user?.id || (payload.gameBindings != null && !Array.isArray(payload.gameBindings))) {
    throw new Error('账号信息不完整，请稍后重试。');
  }
  const bindings = platformBindings(payload.gameBindings ?? []);
  const removed = snapshot.user && (snapshot.user.id !== payload.user.id || snapshot.gameBindings.some(old =>
    old.verified && !bindings.some(next => sameBinding(old, next))));
  const accessChanged = snapshot.gameBindings.some(old => old.verified && bindings.some(next =>
    sameBinding(old, next) && !sameQqAccess(old, next)));
  // A concurrent mutation can have an older full list than this /me. Fence
  // its result on real changes only, not on identical background rechecks.
  if (overrideToken && snapshot.user && (removed || accessChanged || snapshot.gameBindings.length !== bindings.length
      || snapshot.gameBindings.some(old => !bindings.some(next => sameBinding(old, next) && old.isPrimary === next.isPrimary)))) {
    bindingRevision++;
  }
  if (removed) profileRequests.clearPrivate();
  else if (accessChanged) profileRequests.clearPrivate('qq');
  // Notify as part of committing the confirmed state. The UI can unmount or
  // abort its own check synchronously when the new snapshot is published.
  if (overrideToken && !bindingsInvalid && (removed || accessChanged)) notifyBindingChange();
  bindingsCheckedAt = Date.now();
  retryBindingsAt = 0;
  clearRecovery();
  bindingChecks++;
  const token = overrideToken || payload.token || snapshot.token;
  const saved = overrideToken ? loginStore.savedAccounts : accountList(payload.user, token, rememberLogin);
  const saving = overrideToken ? undefined :
    persist({ token, rememberLogin, savedAccounts: saved }, rememberLogin ? 'write' : 'clear');
  const sameUser = !!overrideToken && snapshot.user?.id === payload.user.id;
  const favorites = sameUser ? inflightRefresh?.favorites : undefined;
  const reuseReactions = sameUser && sameReactions(payload);
  const multi = reuseReactions ? snapshot.reactionsMulti
    : normalizeReactionsMulti(payload.reactionsMulti, payload.reactions, sameUser ? snapshot.reactionsMulti : undefined);
  // This /me can predate acknowledged edits. Only protect the affected cards
  // during this read. The next check is authoritative again.
  const edits = overrideToken && (!snapshot.user || sameUser) ? inflightRefresh?.reacted : undefined;
  if (!reuseReactions && edits?.size) {
    for (const id of edits) {
      const current = snapshot.reactionsMulti[id];
      if (current?.length) multi[id] = current;
      else delete multi[id];
    }
  }
  emitSnapshot({
    loaded: true,
    recoveryPending: false,
    rememberLogin,
    persistenceIssue: loginStore.issue,
    token,
    user: payload.user,
    gameBindings: bindings,
    follows: reconcileFavorites('follows', payload.follows || [], favorites?.follows),
    bookmarks: reconcileFavorites('bookmarks', payload.bookmarks || [], favorites?.bookmarks),
    reactions: reuseReactions ? snapshot.reactions : (!edits?.size && payload.reactions) ||
      multiToLegacyReactions(multi, sameUser ? snapshot : undefined),
    reactionsMulti: multi,
    collections: withCollectionEdits(payload.collections || [], snapshot.collections, sameUser ? inflightRefresh?.folders : undefined),
    savedAccounts: saved,
  }, sameUser && !bindingsInvalid);
  return saving;
}

let inflightRefresh: {
  generation: number; revision: number; promise: Promise<PlatformAccountSnapshot>; reacted: Set<string>;
  favorites: Partial<Record<FavoriteField, Set<string>>>;
  folders?: Set<string>;
} | undefined;
let bindingsInvalid = false;
let recoveryTimer: number | undefined;
let recoveryAttempts = 0;

function clearRecovery() {
  clearTimeout(recoveryTimer);
  recoveryTimer = undefined;
  recoveryAttempts = 0;
}

function needsRecovery() {
  return !!snapshot.token && (bindingsInvalid || snapshot.recoveryPending || snapshot.gameBindings.some(b => b.qqUnlinkPending));
}

function scheduleRecheck() {
  if (typeof window === 'undefined' || !needsRecovery()) return;
  clearTimeout(recoveryTimer);
  // Debounce storage, online and focus bursts together. Check the deadline
  // again on wake in case a still-running request extended the backoff.
  const delay = Math.min(2_147_483_647, Math.max(120, profileBindingRetryAt() - Date.now()));
  recoveryTimer = window.setTimeout(() => {
    recoveryTimer = undefined;
    if (!needsRecovery() || (typeof document !== 'undefined' && document.hidden)
        || (typeof navigator !== 'undefined' && navigator.onLine === false)) return;
    if (profileBindingRetryAt()) scheduleRecheck();
    else void refreshPlatformAccount();
  }, delay);
}

function deferRecovery() {
  emitSnapshot({ loaded: true, recoveryPending: !snapshot.user && !!snapshot.token });
  if (needsRecovery() && recoveryAttempts < 2) {
    recoveryAttempts++;
    scheduleRecheck();
  }
}

function resetPlatformSession() {
  const { token, savedAccounts, rememberLogin } = loginStore;
  sessionGeneration++;
  clearRecovery();
  bindingsCheckedAt = -Infinity;
  retryBindingsAt = 0;
  bindingsInvalid = false;
  profileRequests.clearPrivate();
  loginIntent++;
  inflightRefresh = undefined;
  const guestMulti = token ? {} : loadGuestReactionsMulti();
  emitSnapshot({
    loaded: !token, recoveryPending: false, token, rememberLogin, persistenceIssue: loginStore.issue,
    user: null, gameBindings: [], follows: [], bookmarks: [],
    reactions: multiToLegacyReactions(guestMulti), reactionsMulti: guestMulti,
    collections: [], savedAccounts, authModalMode: null, createProjectModalOpen: false,
  });
}

export async function refreshPlatformAccount(): Promise<PlatformAccountSnapshot> {
  if (!loginStore.ready) {
    const generation = sessionGeneration;
    await loginStore.restore();
    if (generation !== sessionGeneration) {
      // Another startup reader may already be verifying the restored account.
      return inflightRefresh?.generation === sessionGeneration ? inflightRefresh.promise : snapshot;
    }
    // Nothing from disk grants profile access. Wait for /me to publish
    // the authenticated user and their current bindings.
    if (!snapshot.loaded && !snapshot.token) {
      const { token, savedAccounts, rememberLogin, issue } = loginStore;
      // Pending and queued guest writes must not be sent or applied as the
      // remembered user. Leave an explicit login intent made during startup alone.
      if (token) sessionGeneration++;
      emitSnapshot({ token, savedAccounts, rememberLogin, persistenceIssue: issue,
        ...(token ? { reactions: {}, reactionsMulti: {} } : {}) });
    }
  }
  const token = loginStore.token;
  if (token !== snapshot.token) resetPlatformSession();
  if (!token) {
    if (!snapshot.loaded) emitSnapshot({ loaded: true });
    return snapshot;
  }
  const generation = sessionGeneration;
  if (inflightRefresh?.generation === generation && inflightRefresh.revision === bindingRevision) return inflightRefresh.promise;
  const now = Date.now();
  platformStarts = platformStarts.filter(start => start > now - 60_000);
  if (platformStarts.length >= 20) platformBlockedUntil = Math.max(platformBlockedUntil, platformStarts[0] + 60_000);
  if (profileBindingRetryAt()) {
    if (!snapshot.user || needsRecovery()) deferRecovery();
    return snapshot;
  }
  platformStarts.push(now);
  const current = () => generation === sessionGeneration && loginStore.token === token;
  const revision = bindingRevision;
  const promise = (async () => {
    try {
      const data = await apiJson<AuthSessionPayload>('/api/platform/me', { token });
      if (current() && revision === bindingRevision) {
        applySessionPayload(data, token);
        bindingsInvalid = false;
      }
    } catch {
      if (current() && revision === bindingRevision) {
        retryBindingsAt = Date.now() + REFRESH_DELAY;
        deferRecovery();
      }
    } finally {
      if (inflightRefresh?.generation === generation && inflightRefresh.revision === revision) inflightRefresh = undefined;
    }
    return snapshot;
  })();
  inflightRefresh = { generation, revision, promise, reacted: new Set(), favorites: {} };
  return promise;
}

type BindingIdentity = Pick<PlatformGameBinding, 'id' | 'gameUid' | 'platform' | 'verified'>;
function sameBinding(a: BindingIdentity, b: BindingIdentity) {
  return a.id === b.id && a.gameUid === b.gameUid && a.platform === b.platform && a.verified === b.verified;
}

export function profileBindingDue(maxAge = PROFILE_CACHE_MS) {
  const age = Date.now() - bindingsCheckedAt;
  return bindingsInvalid || age < 0 || age >= maxAge;
}

// Private refreshes and copies require a current server confirmation. Ordinary
// navigation reuses a short lease and simultaneous checks share one /me.
export async function confirmProfileBinding(binding: BindingIdentity, force = false) {
  const generation = sessionGeneration;
  const owner = snapshot.user?.id;
  const current = () => generation === sessionGeneration && !!owner && snapshot.user?.id === owner
    && !!snapshot.token && loginStore.token === snapshot.token
    && snapshot.gameBindings.some(item => sameBinding(binding, item));
  if (!current()) return false;
  if (!force && !profileBindingDue()) return true;
  if (profileBindingRetryAt()) return false;
  // Only an explicit confirmation may satisfy another force request.
  // An ordinary /me on startup must not skip the first clipboard check.
  if (force && forcedCheck === bindingChecks && !profileBindingDue(5_000) && !inflightRefresh) return true;
  const previous = bindingChecks;
  await refreshPlatformAccount();
  const confirmed = previous !== bindingChecks && current() && !bindingsInvalid;
  if (confirmed && force) forcedCheck = bindingChecks;
  return confirmed;
}

if (typeof window !== 'undefined') {
  if (!isTauriRuntime()) window.addEventListener('storage', event => {
    if (event.key === TOKEN_STORAGE_KEY || event.key === TEMPORARY_LOGIN_KEY || event.key === SAVED_ACCOUNTS_KEY || event.key === null) {
      loginStore.externalChange();
      if (loginStore.token !== snapshot.token) void refreshPlatformAccount();
      else emitSnapshot({ savedAccounts: loginStore.savedAccounts, rememberLogin: loginStore.rememberLogin, persistenceIssue: null });
    } else if (event.key === BINDINGS_CHANGED_KEY && snapshot.token) {
      // Withdraw access immediately, even when revalidation fails offline.
      bindingRevision++;
      bindingsInvalid = true;
      const after = Number(event.newValue?.split(':', 1)[0]);
      if (Number.isSafeInteger(after) && after > Date.now()) retryBindingsAt = Math.max(retryBindingsAt, after);
      profileRequests.clearPrivate();
      emitSnapshot({ gameBindings: [] });
      scheduleRecheck();
    }
  });
  window.addEventListener('online', scheduleRecheck);
  window.addEventListener('focus', scheduleRecheck);
  window.addEventListener('pageshow', scheduleRecheck);
  if (typeof document !== 'undefined') document.addEventListener('visibilitychange', scheduleRecheck);
}

async function acceptLogin(data: AuthSessionPayload, intent: number, rememberLogin: boolean) {
  if (!loginStore.ready) await loginStore.restore();
  if (intent !== loginIntent) throw new Error('登录请求已被新的账号操作取代。');
  if (!validPlatformToken(data.token) || !data.user?.id || (data.gameBindings != null && !Array.isArray(data.gameBindings))) {
    throw new Error('登录响应缺少账号信息。');
  }
  sessionGeneration++;
  bindingsInvalid = false;
  inflightRefresh = undefined;
  profileRequests.clearPrivate();
  await applySessionPayload(data, undefined, rememberLogin);
  if (intent !== loginIntent) throw new Error('登录请求已被新的账号操作取代。');
  return data.user;
}

export async function registerPlatformAccount(input: {
  username: string;
  password: string;
  displayName?: string;
  email?: string;
  bio?: string;
  rememberLogin?: boolean;
}): Promise<PlatformUser> {
  const intent = ++loginIntent;
  const { rememberLogin = true, ...credentials } = input;
  const data = await apiJson<AuthSessionPayload>('/api/platform/register', {
    method: 'POST',
    token: '',
    body: {
      ...credentials,
      clientType: isTauriRuntime() ? 'desktop' : 'web',
    },
  });
  return acceptLogin(data, intent, rememberLogin);
}

export async function loginPlatformAccount(input: {
  username: string;
  password: string;
  rememberLogin?: boolean;
}): Promise<PlatformUser> {
  const intent = ++loginIntent;
  const { rememberLogin = true, ...credentials } = input;
  const data = await apiJson<AuthSessionPayload>('/api/platform/login', {
    method: 'POST',
    token: '',
    body: {
      ...credentials,
      clientType: isTauriRuntime() ? 'desktop' : 'web',
    },
  });
  return acceptLogin(data, intent, rememberLogin);
}

export async function logoutPlatformAccount(): Promise<void> {
  const { token } = snapshot;
  if (loginStore.token !== token) {
    await refreshPlatformAccount();
    return;
  }
  const saving = revokeLocalLogin(token);
  if (token) {
    // Drop private state immediately. A late logout must never clear a new login.
    await apiJson('/api/platform/logout', { method: 'POST', body: {}, token }).catch(() => {});
  }
  await saving;
}

export async function switchSavedPlatformAccount(userId: string): Promise<boolean> {
  const savedAccounts = loginStore.savedAccounts;
  const entry = savedAccounts.find(item => item.user.id === userId);
  if (!entry) return false;
  const saving = persist({ token: entry.token, rememberLogin: true, savedAccounts }, 'write');
  resetPlatformSession();
  const generation = sessionGeneration;
  await Promise.all([refreshPlatformAccount(), saving]);
  return generation === sessionGeneration && snapshot.user?.id === userId;
}

export async function setRememberLogin(rememberLogin: boolean): Promise<void> {
  const { token, user } = snapshot;
  if (!user || !token) throw new Error('请先登录星枢平台账号。');
  assertCurrentSession(sessionGeneration);
  const savedAccounts = accountList(user, token, rememberLogin);
  const saving = persist({ token, rememberLogin, savedAccounts }, rememberLogin ? 'write' : 'clear');
  emitSnapshot({ rememberLogin, savedAccounts });
  await saving;
  if (loginStore.issue) throw new Error('登录偏好保存失败。');
}

export async function retryPlatformLoginPersistence(): Promise<void> {
  const { issue, token, rememberLogin, savedAccounts } = loginStore;
  if (issue !== 'clear' && issue !== 'write') return;
  await persist({ token, rememberLogin, savedAccounts }, issue);
  if (loginStore.issue) throw new Error('登录偏好保存失败。');
}

export async function removeSavedPlatformAccount(userId: string): Promise<boolean | void> {
  const { token } = loginStore;
  const saved = loginStore.savedAccounts;
  const entry = saved.find(item => item.user.id === userId);
  if (!entry) return;
  if (entry.token === token) {
    if (token === snapshot.token && snapshot.user?.id === userId) return setRememberLogin(false);
    // Another tab selected this account before we got its storage event.
    await refreshPlatformAccount();
    return false;
  }
  const savedAccounts = saved.filter(item => item.user.id !== userId);
  const saving = loginStore.savePicker(savedAccounts);
  emitSnapshot({ savedAccounts });
  await saving;
  if (snapshot.persistenceIssue !== loginStore.issue) emitSnapshot({ persistenceIssue: loginStore.issue });
  return !loginStore.issue;
}

export function platformAvatarUrl(pathOrUrl?: string | null): string {
  if (!pathOrUrl) return '';
  if (/^https?:\/\//i.test(pathOrUrl)) return pathOrUrl;
  const base = webApiBaseUrl();
  const clean = pathOrUrl.startsWith('/') ? pathOrUrl : `/${pathOrUrl}`;
  return `${base}${clean}`;
}

async function prepareAvatarUploadFile(file: File): Promise<File> {
  if (
    file.size <= 400_000 ||
    typeof document === 'undefined' ||
    typeof createImageBitmap !== 'function'
  ) {
    return file;
  }
  let bitmap: ImageBitmap | null = null;
  try {
    bitmap = await createImageBitmap(file);
    const maxDim = 512;
    const w = bitmap.width;
    const h = bitmap.height;
    if (w <= maxDim && h <= maxDim && file.size <= 1_800_000) {
      return file;
    }
    const scale = Math.min(1, maxDim / Math.max(w, h));
    const tw = Math.max(1, Math.round(w * scale));
    const th = Math.max(1, Math.round(h * scale));
    const canvas = document.createElement('canvas');
    canvas.width = tw;
    canvas.height = th;
    const ctx = canvas.getContext('2d');
    if (!ctx) return file;
    ctx.drawImage(bitmap, 0, 0, tw, th);
    const tryEncode = (mime: string, quality?: number) =>
      new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, mime, quality));
    const encoded = (await tryEncode('image/webp', 0.9)) || (await tryEncode('image/png'));
    if (!encoded || encoded.size === 0 || encoded.size >= file.size) {
      return file;
    }
    const ext = encoded.type === 'image/webp' ? 'webp' : 'png';
    return new File([encoded], `avatar.${ext}`, { type: encoded.type });
  } catch {
    return file;
  } finally {
    bitmap?.close();
  }
}

export async function uploadPlatformAvatar(file: File): Promise<PlatformUser> {
  const generation = sessionGeneration;
  const ready = await prepareAvatarUploadFile(file);
  assertCurrentSession(generation);
  const form = new FormData();
  form.set('file', ready);
  const data = await apiJson<{ user: PlatformUser }>('/api/platform/avatar', {
    method: 'POST',
    body: form,
  });
  const nextSaved = snapshot.token ? upsertSavedAccount(data.user, snapshot.token) : snapshot.savedAccounts;
  emitSnapshot({ user: data.user, savedAccounts: nextSaved });
  return data.user;
}

export async function deletePlatformAvatar(): Promise<PlatformUser> {
  const data = await apiJson<{ user: PlatformUser }>('/api/platform/avatar', {
    method: 'DELETE',
  });
  const nextSaved = snapshot.token ? upsertSavedAccount(data.user, snapshot.token) : snapshot.savedAccounts;
  emitSnapshot({ user: data.user, savedAccounts: nextSaved });
  return data.user;
}

export async function fetchPublicAuthorProfile(
  authorKey: string,
): Promise<{ author: PublicAuthorProfile; items: WorkshopModItem[] }> {
  return apiJson<{ author: PublicAuthorProfile; items: WorkshopModItem[] }>(
    `/api/platform/authors/${encodeURIComponent(authorKey.trim())}`,
    { token: '' },
  );
}

export async function updatePlatformProfile(patch: {
  displayName?: string;
  bio?: string;
  email?: string;
  avatarColor?: string;
}): Promise<PlatformUser> {
  const data = await apiJson<{ user: PlatformUser }>('/api/platform/profile', {
    method: 'PATCH',
    body: patch,
  });
  const nextSaved = snapshot.token ? upsertSavedAccount(data.user, snapshot.token) : snapshot.savedAccounts;
  emitSnapshot({ user: data.user, savedAccounts: nextSaved });
  return data.user;
}

export async function changePlatformPassword(currentPassword: string, newPassword: string): Promise<void> {
  await apiJson('/api/platform/password', {
    method: 'POST',
    body: { currentPassword, newPassword },
  });
}

let pendingBindingChange: number | undefined;
async function changeGameBindings(
  path: string,
  method: string,
  body?: unknown,
  headers?: Record<string, string>,
) {
  const generation = sessionGeneration;
  if (!snapshot.user) throw new Error('请先登录星枢平台账号');
  if (pendingBindingChange === generation) throw new Error('正在更新游戏绑定，请稍后再试');
  pendingBindingChange = generation;
  const revision = bindingRevision;
  try {
    const data = await apiJson<{ bindings: PlatformGameBinding[] }>(path, { method, body, headers });
    assertCurrentSession(generation);
    if (!Array.isArray(data?.bindings)) throw new Error('平台未返回游戏账号列表，请刷新后重试。');
    // Another tab may have unbound a player after this mutation was applied
    // but before its response arrived. Only a fresh read can settle the order.
    const concurrent = revision !== bindingRevision;
    bindingRevision++;
    bindingsInvalid = concurrent;
    forcedCheck = -1;
    if (!concurrent) {
      bindingsCheckedAt = Date.now();
      retryBindingsAt = 0;
    }
    profileRequests.clearPrivate(!concurrent && path.endsWith('/qq-bot/grant') ? 'qq' : 'session');
    emitSnapshot({ gameBindings: concurrent ? [] : platformBindings(data.bindings) });
    // Send only a change signal. Each tab obtains its own verified bindings.
    notifyBindingChange();
    if (concurrent) {
      await refreshPlatformAccount();
      assertCurrentSession(generation);
    }
    return snapshot.gameBindings;
  } finally {
    if (pendingBindingChange === generation) pendingBindingChange = undefined;
  }
}

export async function bindPlatformGameAccount(input: {
  gameUid?: string;
  gameNick?: string;
  platform: string;
  gameAuthToken?: string;
  setPrimary?: boolean;
}): Promise<PlatformGameBinding[]> {
  return changeGameBindings('/api/platform/game-accounts', 'POST', input);
}

/**
 * Bind or upgrade an existing game binding with server-side game OAuth verification.
 * On Desktop Tauri, the native Rust command attaches the DPAPI game cloud token directly
 * so it never enters the WebView. On Web, the active web cloud token is attached via header.
 */
export async function bindVerifiedPlatformGameAccount(input: {
  gameUid?: string;
  gameNick?: string;
  platform: string;
  setPrimary?: boolean;
}): Promise<PlatformGameBinding[]> {
  if (!isTauriRuntime()) {
    const gameToken = readActiveWebCloudTokenForVerify();
    if (!gameToken) {
      throw new Error('请先在下方登录游戏云端后再进行核验绑定。');
    }
    try {
      return await changeGameBindings(
        '/api/platform/game-accounts',
        'POST',
        {
          gameUid: input.gameUid,
          gameNick: input.gameNick,
          platform: input.platform,
          setPrimary: input.setPrimary,
        },
        { 'X-Game-Auth-Token': gameToken },
      );
    } catch (err) {
      const msg = err instanceof Error ? err.message : String(err);
      if (/login session expired|游戏云端授权已过期|GAME_AUTH_EXPIRED/i.test(msg)) {
        markWebCloudSessionExpired();
        throw new Error('游戏云端授权已过期，请重新扫码登录后再核验绑定。');
      }
      throw err;
    }
  }

  const generation = sessionGeneration;
  const tok = snapshot.token;
  if (!tok) throw new Error('请先登录星枢平台账号');
  if (pendingBindingChange === generation) throw new Error('正在更新游戏绑定，请稍后再试');
  pendingBindingChange = generation;
  const revision = bindingRevision;
  try {
    const data = await invoke<{ bindings?: PlatformGameBinding[] }>('bind_verified_platform_game_account', {
      platformToken: tok,
      platform: input.platform,
      gameNick: input.gameNick || null,
      setPrimary: input.setPrimary ?? false,
    });
    assertCurrentSession(generation);
    if (!Array.isArray(data?.bindings)) throw new Error('平台未返回游戏账号列表，请刷新后重试。');
    const concurrent = revision !== bindingRevision;
    bindingRevision++;
    bindingsInvalid = concurrent;
    forcedCheck = -1;
    if (!concurrent) {
      bindingsCheckedAt = Date.now();
      retryBindingsAt = 0;
    }
    profileRequests.clearPrivate('session');
    emitSnapshot({ gameBindings: concurrent ? [] : platformBindings(data.bindings) });
    notifyBindingChange();
    if (concurrent) {
      await refreshPlatformAccount();
      assertCurrentSession(generation);
    }
    return snapshot.gameBindings;
  } catch (err) {
    const detail = err as { code?: string; message?: string } | null;
    if (detail?.code === 'PLATFORM_AUTH_EXPIRED') {
      assertCurrentSession(generation);
      if (tok === snapshot.token && tok === loginStore.token) await revokeLocalLogin(tok);
      throw new Error('平台登录已过期，请重新登录。');
    }
    if (detail?.message) throw new Error(detail.message);
    throw err;
  } finally {
    if (pendingBindingChange === generation) pendingBindingChange = undefined;
  }
}

export async function setPrimaryPlatformGameBinding(bindingId: string): Promise<PlatformGameBinding[]> {
  return changeGameBindings(`/api/platform/game-accounts/${encodeURIComponent(bindingId)}/primary`, 'PATCH', {});
}

export async function unbindPlatformGameAccount(bindingId: string): Promise<PlatformGameBinding[]> {
  return changeGameBindings(`/api/platform/game-accounts/${encodeURIComponent(bindingId)}`, 'DELETE');
}

function qqChanged() {
  return Object.assign(new Error('QQ Bot 关联状态已变更，请刷新后重试。'), { code: 'QQ_BOT_ACCESS_CHANGED' });
}

// Check the selected binding against the current authenticated snapshot.
// Neither a game UID entered by hand nor a flag on a cloud session suffices.
export function currentQqBinding(binding: QqBinding): PlatformGameBinding {
  if (!snapshot.user || !snapshot.token || loginStore.token !== snapshot.token || bindingsInvalid) throw qqChanged();
  const found = snapshot.gameBindings.find(item => item.id === binding.id && item.verified === true
    && item.platform === binding.platform && item.gameUid === binding.gameUid);
  if (!found || !qqBotAccess(found) || !sameQqAccess(binding, found)) throw qqChanged();
  return found;
}

type QqOperation = { action: 'start' } | { action: 'profile' } | { action: 'unlink' } | { action: 'cancel'; requestId: string };
export async function platformQqRequest(binding: QqBinding, op: QqOperation, signal?: AbortSignal): Promise<unknown> {
  signal?.throwIfAborted();
  const generation = sessionGeneration;
  const current = currentQqBinding(binding);
  const access = qqBotAccess(current)!;
  const root = '/api/platform/game-accounts/' + encodeURIComponent(current.id) + '/qq-bot/';
  if (op.action === 'unlink') {
    if (!access.grantId) throw qqChanged();
    // Once dispatched let the account store reconcile the mutation even
    // when the user has left the settings page.
    try {
      const updated = await changeGameBindings(root + 'grant', 'DELETE', { grantId: access.grantId });
      assertCurrentSession(generation);
      if (updated.some(item => item.id === current.id && qqBotAccess(item)?.grantId)) throw qqChanged();
    } catch (error) {
      // The server might have committed the deletion before the connection
      // failed. Withdraw the old grant while obtaining an authoritative /me.
      const old = snapshot.gameBindings.find(item => sameBinding(current, item) && sameQqAccess(current, item));
      const failure = error as { status?: number; retryAt?: number } | null;
      if (generation === sessionGeneration && !bindingsInvalid && old
          && failure?.status !== 429 && pendingBindingChange !== generation) {
        bindingRevision++;
        const after = failure?.status === 503 ? failure.retryAt ?? Date.now() + REFRESH_DELAY : 0;
        if (after) retryBindingsAt = Math.max(retryBindingsAt, after);
        profileRequests.clearPrivate('qq');
        emitSnapshot({ gameBindings: snapshot.gameBindings.map(b => b === old
          ? { ...b, qqBotAccess: undefined, qqUnlinkPending: true } : b) });
        notifyBindingChange(after);
        if (profileBindingRetryAt()) scheduleRecheck();
        else await refreshPlatformAccount();
      }
      throw error;
    }
    return;
  }
  let data: unknown;
  if (op.action === 'profile') {
    if (access.status !== 'linked' || access.expiresAt <= qqNow()) throw qqChanged();
    if (platformRateLimited()) throw Object.assign(new Error('平台请求过于频繁。'), { status: 429, retryAt: platformBlockedUntil });
    profileRequests.reserveHttp();
    data = await apiJson(root + 'profile', { signal });
  } else if (op.action === 'start') {
    if (access.status === 'linked' && access.expiresAt > qqNow()) throw qqChanged();
    data = await apiJson(root + 'requests', { method: 'POST', signal,
      body: { scope: 'profile.read', gameUid: current.gameUid, platform: current.platform } });
  } else {
    if (!validQqId(op.requestId) || op.requestId.length < 16) throw qqChanged();
    data = await apiJson(root + 'requests/' + encodeURIComponent(op.requestId), { method: 'DELETE', signal });
  }
  assertCurrentSession(generation);
  currentQqBinding(binding);
  return data;
}

// Checking a QQ confirmation is a deliberate /me refresh, not a second
// background poller. Reuse its concurrent check and server retry budget.
export async function recheckPlatformQq(binding: QqBinding, signal?: AbortSignal) {
  signal?.throwIfAborted();
  const generation = sessionGeneration;
  const current = currentQqBinding(binding);
  const previous = bindingChecks;
  await refreshPlatformAccount();
  signal?.throwIfAborted();
  assertCurrentSession(generation);
  if (previous === bindingChecks) {
    if (platformRateLimited()) throw Object.assign(new Error('平台请求过于频繁。'), { status: 429, retryAt: platformBlockedUntil });
    throw new Error('暂时无法确认关联，请稍后重试。');
  }
  const next = snapshot.gameBindings.find(item => sameBinding(current, item));
  if (!next || bindingsInvalid) throw qqChanged();
  return next;
}

// Sequence each mod action or collection independently across views. A
// rejected request or previous login never blocks a retry.
const writes = new Map<string, { generation: number; done: Promise<void> }>();
function orderedWrite<T>(key: string, send: (generation: number) => Promise<T>) {
  const generation = sessionGeneration;
  const previous = writes.get(key);
  const post = () => send(generation);
  const result = previous?.generation === generation ? previous.done.then(post) : post();
  const finish = () => {
    if (writes.get(key)?.done === done) writes.delete(key);
  };
  const done = result.then(finish, finish);
  writes.set(key, { generation, done });
  return result;
}

export async function togglePlatformModFavorite(
  modId: string,
  kind: 'follow' | 'bookmark',
): Promise<{
  active: boolean;
  follows: string[];
  bookmarks: string[];
  counts: { follows: number; bookmarks: number };
}> {
  if (!snapshot.user) {
    openPlatformAuthModal('login');
    throw new Error('请先登录星枢平台账号');
  }
  return orderedWrite(kind + ':' + modId, generation => postFavorite(modId, kind, generation));
}

let favoriteReceipts = 0;
async function postFavorite(modId: string, kind: 'follow' | 'bookmark', generation: number) {
  assertCurrentSession(generation);
  const before = favoriteReceipts;
  const check = bindingChecks;
  const data = await apiJson<{
    active: boolean;
    follows: string[];
    bookmarks: string[];
    counts: { follows: number; bookmarks: number };
  }>('/api/platform/favorites/toggle', {
    method: 'POST',
    body: { modId, kind },
  });
  assertCurrentSession(generation);
  const field = kind === 'follow' ? 'follows' : 'bookmarks';
  const next = { follows: data.follows || [], bookmarks: data.bookmarks || [] };
  if (check !== bindingChecks || before !== favoriteReceipts) {
    next.follows = snapshot.follows;
    next.bookmarks = snapshot.bookmarks;
    const current = next[field];
    if (data.active !== current.includes(modId)) {
      next[field] = data.active ? [modId, ...current] : current.filter(id => id !== modId);
    }
  }
  favoriteReceipts++;
  if (inflightRefresh?.generation === generation) {
    (inflightRefresh.favorites[field] ??= new Set()).add(modId);
  }
  emitSnapshot(next, true);
  return { ...data, ...next };
}

let collectionReceipts = 0;
// Only DELETE can confirm a removal. Some responses carry the edited
// folder solely in the list. Never guess which folder a create assigned.
function confirmedFolder(data: { collection?: PlatformCollection; collections?: PlatformCollection[] }, id = data.collection?.id) {
  const row = data.collection?.id === id && Array.isArray(data.collection?.modIds) ? data.collection
    : data.collections?.find(item => item.id === id);
  if (!id || !row || !Array.isArray(row.modIds)) throw new Error('收藏夹信息不完整，请刷新后查看。');
  return row;
}

function beginCollectionWrite(generation: number) {
  assertCurrentSession(generation);
  const before = collectionReceipts;
  const check = bindingChecks;
  return (id: string, server: PlatformCollection[] | undefined, row?: PlatformCollection) => {
    assertCurrentSession(generation);
    const base = server && before === collectionReceipts && check === bindingChecks ? server : snapshot.collections;
    const collections = withCollectionEdits(base, row ? [row] : [], new Set([id]));
    collectionReceipts++;
    if (inflightRefresh?.generation === generation) (inflightRefresh.folders ??= new Set()).add(id);
    emitSnapshot({ collections }, true);
  };
}

export async function createPlatformCollection(input: {
  name: string;
  description?: string;
  visibility?: 'public' | 'unlisted' | 'private';
}): Promise<PlatformCollection> {
  const commit = beginCollectionWrite(sessionGeneration);
  const data = await apiJson<{ collection: PlatformCollection; collections: PlatformCollection[] }>(
    '/api/platform/collections',
    { method: 'POST', body: input },
  );
  const row = confirmedFolder(data);
  commit(row.id, data.collections, row);
  return row;
}

export async function updatePlatformCollectionMod(
  collectionId: string,
  modId: string,
  action: 'add' | 'remove' = 'add',
): Promise<PlatformCollection> {
  return orderedWrite('folder:' + collectionId, async generation => {
    const commit = beginCollectionWrite(generation);
    const data = await apiJson<{ collection: PlatformCollection; collections: PlatformCollection[] }>(
      `/api/platform/collections/${encodeURIComponent(collectionId)}/mods`,
      { method: 'POST', body: { modId, action } },
    );
    const row = confirmedFolder(data, collectionId);
    commit(collectionId, data.collections, row);
    return row;
  });
}

export async function deletePlatformCollection(collectionId: string): Promise<void> {
  return orderedWrite('folder:' + collectionId, async generation => {
    const commit = beginCollectionWrite(generation);
    const data = await apiJson<{ collections: PlatformCollection[] }>(
      `/api/platform/collections/${encodeURIComponent(collectionId)}`,
      { method: 'DELETE' },
    );
    commit(collectionId, data.collections);
  });
}

export async function fetchMyWorkshopProjects(): Promise<WorkshopModItem[]> {
  const data = await apiJson<{ items: WorkshopModItem[] }>('/api/workshop/my-projects');
  return data.items || [];
}

export interface CreateWorkshopProjectInput {
  category: Exclude<WorkshopCategory, 'all'>;
  name: string;
  slug: string;
  visibility: 'public' | 'unlisted' | 'private';
  description: string;
  longDescription?: string;
  tags?: string;
  targetInfo?: string;
  gameVersion?: string;
  version?: string;
  platforms?: string;
  externalUrl?: string;
  archiveFile?: File | null;
  previewFile?: File | null;
}

export async function createWorkshopProject(input: CreateWorkshopProjectInput): Promise<WorkshopModItem> {
  const hasFile = Boolean(input.archiveFile || input.previewFile);
  if (hasFile) {
    const form = new FormData();
    form.set('category', input.category);
    form.set('name', input.name.trim());
    form.set('slug', input.slug.trim().toLowerCase());
    form.set('visibility', input.visibility);
    form.set('description', input.description.trim());
    if (input.longDescription?.trim()) form.set('longDescription', input.longDescription.trim());
    if (input.tags?.trim()) form.set('tags', input.tags.trim());
    if (input.targetInfo?.trim()) form.set('targetInfo', input.targetInfo.trim());
    if (input.gameVersion?.trim()) form.set('gameVersion', input.gameVersion.trim());
    if (input.version?.trim()) form.set('version', input.version.trim());
    if (input.platforms?.trim()) form.set('platforms', input.platforms.trim());
    if (input.externalUrl?.trim()) form.set('externalUrl', input.externalUrl.trim());
    if (input.archiveFile) form.set('archive', input.archiveFile);
    if (input.previewFile) form.set('preview', input.previewFile);
    const data = await apiJson<{ item: WorkshopModItem }>('/api/workshop/projects', {
      method: 'POST',
      body: form,
    });
    return data.item;
  }

  const data = await apiJson<{ item: WorkshopModItem }>('/api/workshop/projects', {
    method: 'POST',
    body: {
      category: input.category,
      name: input.name.trim(),
      slug: input.slug.trim().toLowerCase(),
      visibility: input.visibility,
      description: input.description.trim(),
      longDescription: input.longDescription?.trim() || '',
      tags: input.tags?.trim() || '',
      targetInfo: input.targetInfo?.trim() || '',
      gameVersion: input.gameVersion?.trim() || '3.3.0',
      version: input.version?.trim() || '1.0.0',
      ...(input.platforms?.trim() ? { platforms: input.platforms.trim() } : {}),
      externalUrl: input.externalUrl?.trim() || '',
    },
  });
  return data.item;
}

export async function uploadWorkshopProjectVersion(
  modIdOrSlug: string,
  input: {
    version: string;
    notes: string;
    gameVersion?: string;
    title?: string;
    channel?: 'release' | 'beta' | 'optional' | string;
    platforms?: string;
    archiveFile: File;
    previewFile?: File | null;
  },
): Promise<WorkshopModItem> {
  const form = new FormData();
  form.set('version', input.version.trim());
  form.set('notes', input.notes.trim());
  if (input.gameVersion?.trim()) form.set('gameVersion', input.gameVersion.trim());
  if (input.title?.trim()) form.set('title', input.title.trim());
  if (input.channel?.trim()) form.set('channel', input.channel.trim());
  if (input.platforms?.trim()) form.set('platforms', input.platforms.trim());
  form.set('archive', input.archiveFile);
  if (input.previewFile) form.set('preview', input.previewFile);
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}/versions`,
    { method: 'POST', body: form },
  );
  return data.item;
}

export async function deleteWorkshopProject(modIdOrSlug: string): Promise<void> {
  await apiJson(`/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}`, {
    method: 'DELETE',
  });
}

export async function setPlatformModReaction(
  modId: string,
  emoteId: string,
  action: 'toggle' | 'set' | 'remove' | 'clear' = 'toggle',
): Promise<{
  modId: string;
  viewerEmoteId: string | null;
  viewerEmoteIds: string[];
  reactions: WorkshopReactionCount[];
  reactionTotal: number;
}> {
  return orderedWrite('reaction:' + modId, generation => postModReaction(modId, emoteId, action, generation));
}

// An identical receipt is still newer than an outstanding write on another card.
let reactionReceipts = 0;
async function postModReaction(modId: string, emoteId: string, action: string, generation: number) {
  assertCurrentSession(generation);
  const before = reactionReceipts;
  const check = bindingChecks;
  const isGuest = !snapshot.token;
  const payload: Record<string, unknown> = { modId, emoteId, action };
  if (isGuest) {
    payload.guestId = getOrCreateGuestReactionId();
  }
  const data = await apiJson<{
    modId: string;
    viewerEmoteId: string | null;
    viewerEmoteIds?: string[];
    reactions: WorkshopReactionCount[];
    reactionTotal: number;
    userReactions?: Record<string, string>;
    userReactionsMulti?: Record<string, string[]>;
  }>('/api/platform/reactions/set', {
    method: 'POST',
    token: isGuest ? '' : undefined,
    body: payload,
  });
  // Guest requests supply an explicit token, so apiJson cannot check the
  // current session for them. Guard both the guest store and the live snapshot.
  assertCurrentSession(generation);
  const viewerIds = Array.isArray(data.viewerEmoteIds)
    ? data.viewerEmoteIds
    : data.viewerEmoteId
      ? [data.viewerEmoteId]
      : [];
  // Another card may already have a newer receipt. In that case the server's
  // full table can be older, but this mod's own receipt still applies.
  const current = check === bindingChecks && before === reactionReceipts;
  const full = current ? data.userReactionsMulti : undefined;
  const legacy = current && data.userReactions
    ? sameSnapshot(snapshot.reactions, data.userReactions) ? snapshot.reactions : data.userReactions
    : undefined;
  let { reactionsMulti, reactions } = snapshot;
  if (full) {
    if (!sameReactions({ reactionsMulti: full, reactions: legacy })) {
      reactionsMulti = normalizeReactionsMulti(full, legacy, reactionsMulti);
      reactions = legacy || multiToLegacyReactions(reactionsMulti, snapshot);
    }
  } else {
    if (!sameSnapshot(reactionsMulti[data.modId] ?? [], viewerIds)) {
      reactionsMulti = { ...reactionsMulti };
      if (viewerIds.length) reactionsMulti[data.modId] = viewerIds;
      else delete reactionsMulti[data.modId];
    }
    reactions = legacy || multiToLegacyReactions(reactionsMulti, snapshot, data.modId);
  }
  reactionReceipts++;
  if (isGuest) {
    if (guestSaveFailed || reactionsMulti !== snapshot.reactionsMulti) saveGuestReactionsMulti(reactionsMulti);
  } else if (inflightRefresh?.generation === generation) inflightRefresh.reacted.add(data.modId);
  emitSnapshot({ reactions, reactionsMulti }, reactionsMulti === snapshot.reactionsMulti);
  return {
    modId: data.modId,
    viewerEmoteId: viewerIds[0] ?? data.viewerEmoteId ?? null,
    viewerEmoteIds: viewerIds,
    reactions: data.reactions || [],
    reactionTotal: Number(data.reactionTotal || 0),
  };
}

export async function uploadWorkshopProjectIcon(modIdOrSlug: string, file: File): Promise<WorkshopModItem> {
  const form = new FormData();
  form.set('file', file);
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}/icon`,
    { method: 'POST', body: form },
  );
  return data.item;
}

export async function deleteWorkshopProjectIcon(modIdOrSlug: string): Promise<WorkshopModItem> {
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}/icon`,
    { method: 'DELETE' },
  );
  return data.item;
}

export interface UpdateWorkshopProjectPayload {
  name?: string;
  slug?: string;
  category?: Exclude<WorkshopCategory, 'all'> | string;
  visibility?: 'public' | 'unlisted' | 'private' | string;
  gameVersion?: string;
  platforms?: string[];
  license?: string;
  targetInfo?: string;
  externalUrl?: string;
  tags?: string[] | string;
  description?: string;
  longDescription?: string;
  promoHeadline?: string;
  promoVideoUrl?: string;
  changelog?: WorkshopChangelogEntry[];
}

export async function updateWorkshopProject(
  modIdOrSlug: string,
  payload: UpdateWorkshopProjectPayload,
): Promise<WorkshopModItem> {
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}`,
    { method: 'PATCH', body: payload },
  );
  return data.item;
}

export async function uploadWorkshopGalleryImage(
  modIdOrSlug: string,
  input: { file: File; caption?: string; featured?: boolean },
): Promise<WorkshopModItem> {
  const form = new FormData();
  form.set('file', input.file);
  if (input.caption !== undefined) form.set('caption', input.caption.trim());
  if (input.featured !== undefined) form.set('featured', input.featured ? 'true' : 'false');
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}/gallery`,
    { method: 'POST', body: form },
  );
  return data.item;
}

export async function updateWorkshopGalleryImage(
  modIdOrSlug: string,
  imageId: string,
  input: { caption?: string; featured?: boolean },
): Promise<WorkshopModItem> {
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}/gallery/${encodeURIComponent(imageId)}`,
    { method: 'PATCH', body: input },
  );
  return data.item;
}

export async function deleteWorkshopGalleryImage(modIdOrSlug: string, imageId: string): Promise<WorkshopModItem> {
  const data = await apiJson<{ item: WorkshopModItem }>(
    `/api/workshop/projects/${encodeURIComponent(modIdOrSlug)}/gallery/${encodeURIComponent(imageId)}`,
    { method: 'DELETE' },
  );
  return data.item;
}

export function isPlatformAdmin(user?: PlatformUser | null): boolean {
  const role = String(user?.role || '').trim().toLowerCase();
  return role === 'official' || role === 'admin';
}

export interface AdminAuditEntry {
  id: string;
  actorId?: string | null;
  actorUid?: number | null;
  actorName: string;
  actorRole: string;
  action: string;
  targetId: string;
  targetName: string;
  detail: string;
  at: string;
}

export interface AdminOverviewResponse {
  platform: {
    totalUsers: number;
    todayUsers: number;
    activeSessions: number;
    totalGameBindings: number;
    totalFavorites: number;
    totalReactions: number;
    roleCounts: Record<string, number>;
  };
  workshop: {
    totalSeed: number;
    totalSubmissions: number;
    pendingCount: number;
    pendingVersionUpdates: number;
    pendingQueueTotal: number;
    approvedCount: number;
    rejectedCount: number;
    unpublishedCount: number;
    totalDownloads: number;
  };
  gameAuth: {
    authorizedAccounts: number;
    channelBindings: number;
    activeAuthGrants: number;
    publicPlayers: number;
    archivedMatches: number;
  };
  credit?: {
    pendingReports: number;
    totalReports: number;
    approvedReports: number;
    rejectedReports: number;
    activeSanctions: number;
    fleetBannedCount: number;
    totalLikes: number;
    totalBlacklists: number;
    activeFleetRooms: number;
    activeSquads: number;
  };
  auditLog: AdminAuditEntry[];
}

export interface AdminUserEntry {
  id: string;
  uid: number;
  username: string;
  displayName: string;
  email: string;
  role: string;
  bio: string;
  avatarColor: string;
  avatarUrl?: string | null;
  gameBindingsCount: number;
  submissionCount: number;
  activeSessionCount: number;
  lastActiveAt?: number | null;
  createdAt: number;
  updatedAt: number;
}

export async function fetchAdminOverview(): Promise<AdminOverviewResponse> {
  return await apiJson<AdminOverviewResponse>('/api/admin/overview');
}

export type AdminUserSort = 'uid_asc' | 'uid_desc' | 'active_desc';

export interface AdminUsersRoleCounts {
  member: number;
  creator: number;
  official: number;
  admin: number;
  banned: number;
  [key: string]: number;
}

export interface AdminUsersListResponse {
  items: AdminUserEntry[];
  total: number;
  totalAll: number;
  roleCounts: AdminUsersRoleCounts;
  page: number;
  pageSize: number;
  totalPages: number;
  sort: AdminUserSort;
}

export async function fetchAdminUsers(options: {
  query?: string;
  role?: string;
  page?: number;
  pageSize?: number;
  sort?: AdminUserSort;
} = {}): Promise<AdminUsersListResponse> {
  const params = new URLSearchParams();
  if (options.query?.trim()) params.set('q', options.query.trim());
  if (options.role?.trim() && options.role !== 'all') params.set('role', options.role.trim());
  if (options.page && options.page > 0) params.set('page', String(options.page));
  if (options.pageSize && options.pageSize > 0) params.set('pageSize', String(options.pageSize));
  if (options.sort) params.set('sort', options.sort);
  const qs = params.toString();
  return await apiJson<AdminUsersListResponse>(`/api/admin/users${qs ? `?${qs}` : ''}`);
}

export async function updateAdminUserRole(
  userId: string,
  role: 'member' | 'creator' | 'official' | 'admin' | 'banned',
  note = '',
): Promise<{ ok: boolean; user: PlatformUser }> {
  return await apiJson<{ ok: boolean; user: PlatformUser }>(
    `/api/admin/users/${encodeURIComponent(userId)}/role`,
    { method: 'PATCH', body: { role, note } },
  );
}

export async function resetAdminUserPassword(
  userId: string,
  newPassword: string,
  note = '',
): Promise<{ ok: boolean; user: PlatformUser; revokedSessions: number }> {
  return await apiJson<{ ok: boolean; user: PlatformUser; revokedSessions: number }>(
    `/api/admin/users/${encodeURIComponent(userId)}/reset-password`,
    { method: 'POST', body: { newPassword, note } },
  );
}

export async function fetchAdminSubmissions(
  status = 'all',
  query = '',
): Promise<{ items: WorkshopModItem[]; stats?: AdminOverviewResponse['workshop'] }> {
  const params = new URLSearchParams();
  if (status && status !== 'all') params.set('status', status);
  if (query.trim()) params.set('q', query.trim());
  const qs = params.toString();
  return await apiJson<{ items: WorkshopModItem[]; stats?: AdminOverviewResponse['workshop'] }>(
    `/api/admin/submissions${qs ? `?${qs}` : ''}`,
  );
}

export async function submitAdminReview(input: {
  id: string;
  action: 'approve' | 'reject' | 'unpublish' | 'restore' | 'delete';
  note?: string;
  versionId?: string;
  expectedSha256?: string;
}): Promise<{ ok: boolean; status?: string; deleted?: boolean; item?: WorkshopModItem }> {
  return await apiJson<{ ok: boolean; status?: string; deleted?: boolean; item?: WorkshopModItem }>(
    '/api/admin/review',
    { method: 'POST', body: input },
  );
}

export async function fetchAdminMods(query = ''): Promise<{ items: WorkshopModItem[] }> {
  const qs = query.trim() ? `?q=${encodeURIComponent(query.trim())}` : '';
  return await apiJson<{ items: WorkshopModItem[] }>(`/api/admin/mods${qs}`);
}

export async function fetchAdminAuditLog(limit = 80): Promise<{ items: AdminAuditEntry[] }> {
  return await apiJson<{ items: AdminAuditEntry[] }>(`/api/admin/audit-log?limit=${limit}`);
}

export interface CreditProfileSummary {
  uid: string;
  nick: string;
  score: number;
  tier: 'excellent' | 'good' | 'fair' | 'warning' | 'danger' | string;
  tierLabel: string;
  observing: boolean;
  recordedMatches: number;
  giveUpCount: number;
  giveUpRate: number;
  recent10Matches: number;
  recent10GiveUps: number;
  likesCount: number;
  blacklistCount: number;
  fleetBanned: boolean;
  tags: string[];
  breakdown?: {
    base: number;
    disconnectPenalty: number;
    completionBonus: number;
    likesBonus: number;
    communityRiskPenalty: number;
    adminDelta: number;
  };
}

export interface AdminCreditReportItem {
  id: string;
  reporterUid: string;
  reporterNick: string;
  targetUid: string;
  targetNick: string;
  reason: string;
  reasonLabel: string;
  detail: string;
  replayId: string;
  roomId: string;
  matchTime: number;
  status: 'pending' | 'approved' | 'rejected' | string;
  reviewNote: string;
  reviewer: string;
  scoreDelta: number;
  badge: string;
  fleetBan: boolean;
  adjustmentId: string;
  created: number;
  reviewedAt: number;
  targetProfile?: CreditProfileSummary;
}

export interface AdminCreditAdjustment {
  id: string;
  targetUid: string;
  scoreDelta: number;
  badge: string;
  fleetBan: boolean;
  reason: string;
  actor: string;
  reportId: string;
  active: boolean;
  created: number;
  revokedAt: number;
  revokedBy: string;
}

export interface AdminCreditPlayerDetail {
  profile: CreditProfileSummary;
  adjustments: AdminCreditAdjustment[];
  recentReports: AdminCreditReportItem[];
}

export async function fetchAdminCreditReports(
  status = 'pending',
  query = '',
): Promise<{ items: AdminCreditReportItem[]; total: number; stats?: AdminOverviewResponse['credit'] }> {
  const params = new URLSearchParams();
  if (status) params.set('status', status);
  if (query.trim()) params.set('q', query.trim());
  const qs = params.toString();
  return await apiJson<{ items: AdminCreditReportItem[]; total: number; stats?: AdminOverviewResponse['credit'] }>(
    `/api/admin/credit/reports${qs ? `?${qs}` : ''}`,
  );
}

export async function reviewAdminCreditReport(
  reportId: string,
  payload: {
    action: 'approve' | 'reject';
    reviewNote?: string;
    scoreDelta?: number;
    badge?: string;
    fleetBan?: boolean;
  },
): Promise<{ ok: boolean; report: AdminCreditReportItem }> {
  return await apiJson<{ ok: boolean; report: AdminCreditReportItem }>(
    `/api/admin/credit/reports/${encodeURIComponent(reportId)}/review`,
    { method: 'POST', body: payload },
  );
}

export async function fetchAdminCreditPlayer(uid: string): Promise<AdminCreditPlayerDetail> {
  return await apiJson<AdminCreditPlayerDetail>(
    `/api/admin/credit/player/${encodeURIComponent(uid.trim())}`,
  );
}

export async function createAdminCreditAdjustment(payload: {
  targetUid: string;
  scoreDelta?: number;
  badge?: string;
  fleetBan?: boolean;
  reason?: string;
}): Promise<{ ok: boolean } & AdminCreditPlayerDetail> {
  return await apiJson<{ ok: boolean } & AdminCreditPlayerDetail>(
    '/api/admin/credit/adjust',
    { method: 'POST', body: payload },
  );
}

export async function revokeAdminCreditAdjustment(
  adjId: string,
): Promise<{ ok: boolean } & AdminCreditPlayerDetail> {
  return await apiJson<{ ok: boolean } & AdminCreditPlayerDetail>(
    `/api/admin/credit/adjust/${encodeURIComponent(adjId)}/revoke`,
    { method: 'POST', body: {} },
  );
}

export async function downloadWorkshopArchiveAuthenticated(
  urlOrPath: string,
  fallbackFilename = 'mod-package.zip',
): Promise<void> {
  const trimmed = String(urlOrPath || '').trim();
  if (!trimmed) throw new Error('下载地址为空');
  const fullUrl = /^https?:\/\//i.test(trimmed) ? trimmed : `${webApiBaseUrl()}${trimmed.startsWith('/') ? '' : '/'}${trimmed}`;
  const headers: Record<string, string> = {};
  if (snapshot.token) {
    headers.Authorization = `Bearer ${snapshot.token}`;
  }
  const res = await fetch(fullUrl, { headers });
  if (!res.ok) {
    let msg = `下载失败 (${res.status})`;
    try {
      const errJson = (await res.json()) as { error?: string };
      if (errJson?.error) msg = errJson.error;
    } catch {
      // ignore non-json error body
    }
    throw new Error(msg);
  }
  const blob = await res.blob();
  const objUrl = URL.createObjectURL(blob);
  try {
    const a = document.createElement('a');
    a.href = objUrl;
    a.download = fallbackFilename;
    a.style.display = 'none';
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  } finally {
    setTimeout(() => URL.revokeObjectURL(objUrl), 1500);
  }
}

/* ==========================================================================
   Steam Workshop-style Mod Comments API
   ========================================================================== */

export interface ModCommentReplyTo {
  id: string;
  authorName: string;
  excerpt: string;
}

export interface ModCommentItem {
  id: string;
  modId: string;
  parentId: string | null;
  replyTo: ModCommentReplyTo | null;
  authorName: string;
  authorUid: number | null;
  authorRole: string;
  authorIsOfficial: boolean;
  authorIsOwner: boolean;
  authorAvatarColor: string;
  authorAvatarUrl: string | null;
  isPinned: boolean;
  content: string;
  createdAt: number;
  canDelete: boolean;
  canPin: boolean;
}

export interface ModCommentListResponse {
  modId: string;
  items: ModCommentItem[];
  total: number;
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export async function fetchModComments(
  modId: string,
  page = 1,
  limit = 10,
): Promise<ModCommentListResponse> {
  const params = new URLSearchParams({ page: String(page), limit: String(limit) });
  if (!snapshot.token) {
    params.set('guestId', getOrCreateGuestReactionId());
  }
  return await apiJson<ModCommentListResponse>(
    `/api/workshop/mods/${encodeURIComponent(modId)}/comments?${params.toString()}`,
    { token: snapshot.token ? undefined : '' },
  );
}

export async function createModComment(
  modId: string,
  payload: { content: string; parentId?: string | null; guestName?: string },
): Promise<{ ok: boolean; total: number; comment: ModCommentItem }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {
    content: payload.content,
    parentId: payload.parentId || '',
  };
  if (isGuest) {
    body.guestId = getOrCreateGuestReactionId();
    if (payload.guestName?.trim()) body.guestName = payload.guestName.trim();
  }
  return await apiJson<{ ok: boolean; total: number; comment: ModCommentItem }>(
    `/api/workshop/mods/${encodeURIComponent(modId)}/comments`,
    {
      method: 'POST',
      token: isGuest ? '' : undefined,
      body,
    },
  );
}

export async function deleteModComment(
  modId: string,
  commentId: string,
): Promise<{ ok: boolean; id: string; total: number }> {
  const isGuest = !snapshot.token;
  const qs = isGuest ? `?guestId=${encodeURIComponent(getOrCreateGuestReactionId())}` : '';
  return await apiJson<{ ok: boolean; id: string; total: number }>(
    `/api/workshop/mods/${encodeURIComponent(modId)}/comments/${encodeURIComponent(commentId)}${qs}`,
    {
      method: 'DELETE',
      token: isGuest ? '' : undefined,
    },
  );
}

export async function togglePinModComment(
  modId: string,
  commentId: string,
): Promise<{ ok: boolean; id: string; isPinned: boolean }> {
  return await apiJson<{ ok: boolean; id: string; isPinned: boolean }>(
    `/api/workshop/mods/${encodeURIComponent(modId)}/comments/${encodeURIComponent(commentId)}/pin`,
    { method: 'POST', body: {} },
  );
}

/* ==========================================================================
   XingShu Bot Issue Feedback API
   ========================================================================== */

export type BotFeedbackKind = 'bug' | 'command' | 'suggestion' | 'other';
export type BotFeedbackStatus = 'open' | 'investigating' | 'resolved' | 'closed';

export interface BotFeedbackItem {
  id: string;
  kind: BotFeedbackKind;
  title: string;
  commandRef: string;
  detail: string;
  contact: string;
  hasContact: boolean;
  authorName: string;
  authorUid: number | null;
  authorRole: string;
  authorIsOfficial: boolean;
  authorAvatarColor: string;
  authorAvatarUrl: string | null;
  status: BotFeedbackStatus;
  adminReply: string;
  repliedBy: string;
  repliedAt: number;
  upvotes: number;
  viewerVoted: boolean;
  createdAt: number;
  canDelete: boolean;
  canManage: boolean;
}

export interface BotFeedbackListResponse {
  items: BotFeedbackItem[];
  total: number;
  counts: Record<string, number>;
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export async function fetchBotFeedback(options: {
  status?: string;
  kind?: string;
  page?: number;
  limit?: number;
} = {}): Promise<BotFeedbackListResponse> {
  const params = new URLSearchParams();
  if (options.status && options.status !== 'all') params.set('status', options.status);
  if (options.kind && options.kind !== 'all') params.set('kind', options.kind);
  params.set('page', String(options.page || 1));
  params.set('limit', String(options.limit || 12));
  if (!snapshot.token) {
    params.set('guestId', getOrCreateGuestReactionId());
  }
  return await apiJson<BotFeedbackListResponse>(
    `/api/bot/feedback?${params.toString()}`,
    { token: snapshot.token ? undefined : '' },
  );
}

export async function createBotFeedback(payload: {
  kind: BotFeedbackKind;
  title: string;
  detail: string;
  commandRef?: string;
  contact?: string;
  guestName?: string;
}): Promise<{ ok: boolean; item: BotFeedbackItem }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {
    kind: payload.kind,
    title: payload.title,
    detail: payload.detail,
    commandRef: payload.commandRef || '',
    contact: payload.contact || '',
  };
  if (isGuest) {
    body.guestId = getOrCreateGuestReactionId();
    if (payload.guestName?.trim()) body.guestName = payload.guestName.trim();
  }
  return await apiJson<{ ok: boolean; item: BotFeedbackItem }>('/api/bot/feedback', {
    method: 'POST',
    token: isGuest ? '' : undefined,
    body,
  });
}

export async function toggleBotFeedbackVote(
  feedbackId: string,
): Promise<{ ok: boolean; id: string; upvotes: number; viewerVoted: boolean }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {};
  if (isGuest) body.guestId = getOrCreateGuestReactionId();
  return await apiJson<{ ok: boolean; id: string; upvotes: number; viewerVoted: boolean }>(
    `/api/bot/feedback/${encodeURIComponent(feedbackId)}/vote`,
    {
      method: 'POST',
      token: isGuest ? '' : undefined,
      body,
    },
  );
}

export async function updateBotFeedbackAdmin(
  feedbackId: string,
  payload: { status?: BotFeedbackStatus; adminReply?: string },
): Promise<{ ok: boolean; id: string; status: BotFeedbackStatus; adminReply: string; repliedBy: string; repliedAt: number }> {
  return await apiJson<{
    ok: boolean;
    id: string;
    status: BotFeedbackStatus;
    adminReply: string;
    repliedBy: string;
    repliedAt: number;
  }>(`/api/bot/feedback/${encodeURIComponent(feedbackId)}`, {
    method: 'PATCH',
    body: payload,
  });
}

export async function deleteBotFeedback(feedbackId: string): Promise<{ ok: boolean; id: string }> {
  const isGuest = !snapshot.token;
  const qs = isGuest ? `?guestId=${encodeURIComponent(getOrCreateGuestReactionId())}` : '';
  return await apiJson<{ ok: boolean; id: string }>(
    `/api/bot/feedback/${encodeURIComponent(feedbackId)}${qs}`,
    {
      method: 'DELETE',
      token: isGuest ? '' : undefined,
    },
  );
}

/* ==========================================================================
   Mod 许愿台 (Workshop Mod Wishlist) & 插件问题总反馈 (Plugin Issue Feedback)
   ========================================================================== */

export type ModWishCategory = 'tool' | 'skin' | 'card' | 'voice';
export type ModWishPlatform = 'both' | 'pc' | 'android';
export type ModWishStatus = 'open' | 'planned' | 'building' | 'shipped' | 'declined';
export type ModWishSort = 'hot' | 'latest' | 'shipped';

export interface ModWishItem {
  id: string;
  category: ModWishCategory;
  platform: ModWishPlatform;
  title: string;
  detail: string;
  referenceNote: string;
  authorName: string;
  authorUid: number | null;
  authorRole: string;
  authorIsOfficial: boolean;
  authorAvatarColor: string;
  authorAvatarUrl: string | null;
  status: ModWishStatus;
  adminReply: string;
  repliedBy: string;
  repliedAt: number;
  implementedModId: string;
  upvotes: number;
  viewerVoted: boolean;
  createdAt: number;
  canDelete: boolean;
  canManage: boolean;
}

export interface ModWishListResponse {
  items: ModWishItem[];
  topWishes: ModWishItem[];
  total: number;
  counts: Record<string, number>;
  categoryCounts: Record<string, number>;
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export async function fetchModWishes(options: {
  status?: string;
  category?: string;
  sort?: ModWishSort;
  q?: string;
  page?: number;
  limit?: number;
} = {}): Promise<ModWishListResponse> {
  const params = new URLSearchParams();
  if (options.status && options.status !== 'all') params.set('status', options.status);
  if (options.category && options.category !== 'all') params.set('category', options.category);
  if (options.sort) params.set('sort', options.sort);
  if (options.q?.trim()) params.set('q', options.q.trim());
  params.set('page', String(options.page || 1));
  params.set('limit', String(options.limit || 15));
  if (!snapshot.token) {
    params.set('guestId', getOrCreateGuestReactionId());
  }
  return await apiJson<ModWishListResponse>(
    `/api/workshop/wishes?${params.toString()}`,
    { token: snapshot.token ? undefined : '' },
  );
}

/** 提交许愿最多等这么久：一直没有答复时，不能让人一直等着。 */
const WISH_SEND_LIMIT = 20_000;

export async function createModWish(payload: {
  category: ModWishCategory;
  platform: ModWishPlatform;
  title: string;
  detail: string;
  referenceNote?: string;
  guestName?: string;
}): Promise<{ ok: boolean; item: ModWishItem }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {
    category: payload.category,
    platform: payload.platform,
    title: payload.title,
    detail: payload.detail,
    referenceNote: payload.referenceNote || '',
  };
  if (isGuest) {
    body.guestId = getOrCreateGuestReactionId();
    if (payload.guestName?.trim()) body.guestName = payload.guestName.trim();
  }
  return await apiJson<{ ok: boolean; item: ModWishItem }>('/api/workshop/wishes', {
    method: 'POST',
    token: isGuest ? '' : undefined,
    body,
    within: WISH_SEND_LIMIT,
  });
}

export async function toggleModWishVote(
  wishId: string,
): Promise<{ ok: boolean; id: string; upvotes: number; viewerVoted: boolean }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {};
  if (isGuest) body.guestId = getOrCreateGuestReactionId();
  return await apiJson<{ ok: boolean; id: string; upvotes: number; viewerVoted: boolean }>(
    `/api/workshop/wishes/${encodeURIComponent(wishId)}/vote`,
    {
      method: 'POST',
      token: isGuest ? '' : undefined,
      body,
    },
  );
}

export async function updateModWishAdmin(
  wishId: string,
  payload: { status?: ModWishStatus; adminReply?: string; implementedModId?: string },
): Promise<{
  ok: boolean;
  id: string;
  status: ModWishStatus;
  adminReply: string;
  repliedBy: string;
  repliedAt: number;
  implementedModId: string;
}> {
  return await apiJson<{
    ok: boolean;
    id: string;
    status: ModWishStatus;
    adminReply: string;
    repliedBy: string;
    repliedAt: number;
    implementedModId: string;
  }>(`/api/workshop/wishes/${encodeURIComponent(wishId)}`, {
    method: 'PATCH',
    body: payload,
  });
}

export async function deleteModWish(wishId: string): Promise<{ ok: boolean; id: string }> {
  const isGuest = !snapshot.token;
  const qs = isGuest ? `?guestId=${encodeURIComponent(getOrCreateGuestReactionId())}` : '';
  return await apiJson<{ ok: boolean; id: string }>(
    `/api/workshop/wishes/${encodeURIComponent(wishId)}${qs}`,
    {
      method: 'DELETE',
      token: isGuest ? '' : undefined,
    },
  );
}

export type PluginFeedbackKind = 'bug' | 'crash' | 'compat' | 'ux' | 'other';
export type PluginFeedbackPlatform = 'pc' | 'android' | 'web' | 'both';
export type PluginFeedbackStatus = 'open' | 'investigating' | 'resolved' | 'closed';

export interface PluginFeedbackItem {
  id: string;
  kind: PluginFeedbackKind;
  platform: PluginFeedbackPlatform;
  targetModId: string;
  targetModName: string;
  appVersion: string;
  title: string;
  detail: string;
  contact: string;
  hasContact: boolean;
  authorName: string;
  authorUid: number | null;
  authorRole: string;
  authorIsOfficial: boolean;
  authorAvatarColor: string;
  authorAvatarUrl: string | null;
  status: PluginFeedbackStatus;
  adminReply: string;
  repliedBy: string;
  repliedAt: number;
  upvotes: number;
  viewerVoted: boolean;
  createdAt: number;
  canDelete: boolean;
  canManage: boolean;
}

export interface PluginFeedbackListResponse {
  items: PluginFeedbackItem[];
  total: number;
  counts: Record<string, number>;
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export async function fetchPluginFeedback(options: {
  status?: string;
  kind?: string;
  platform?: string;
  mod?: string;
  q?: string;
  sort?: 'default' | 'latest';
  page?: number;
  limit?: number;
  /** 最多等多少毫秒，不写就不限。 */
  within?: number;
} = {}): Promise<PluginFeedbackListResponse> {
  const params = new URLSearchParams();
  if (options.status && options.status !== 'all') params.set('status', options.status);
  if (options.kind && options.kind !== 'all') params.set('kind', options.kind);
  if (options.platform && options.platform !== 'all') params.set('platform', options.platform);
  if (options.mod?.trim()) params.set('mod', options.mod.trim());
  if (options.q?.trim()) params.set('q', options.q.trim());
  if (options.sort && options.sort !== 'default') params.set('sort', options.sort);
  params.set('page', String(options.page || 1));
  params.set('limit', String(options.limit || 15));
  if (!snapshot.token) {
    params.set('guestId', getOrCreateGuestReactionId());
  }
  return await apiJson<PluginFeedbackListResponse>(
    `/api/workshop/feedback?${params.toString()}`,
    { token: snapshot.token ? undefined : '', within: options.within },
  );
}

/** 提交反馈最多等这么久：一直没有答复时，不能让人一直等着。 */
const FEEDBACK_SEND_LIMIT = 20_000;

export async function createPluginFeedback(payload: {
  kind: PluginFeedbackKind;
  platform: PluginFeedbackPlatform;
  targetModId?: string;
  targetModName?: string;
  appVersion?: string;
  title: string;
  detail: string;
  contact?: string;
  guestName?: string;
}): Promise<{ ok: boolean; item: PluginFeedbackItem }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {
    kind: payload.kind,
    platform: payload.platform,
    targetModId: payload.targetModId || '',
    targetModName: payload.targetModName || '',
    appVersion: payload.appVersion || '',
    title: payload.title,
    detail: payload.detail,
    contact: payload.contact || '',
  };
  if (isGuest) {
    body.guestId = getOrCreateGuestReactionId();
    if (payload.guestName?.trim()) body.guestName = payload.guestName.trim();
  }
  return await apiJson<{ ok: boolean; item: PluginFeedbackItem }>('/api/workshop/feedback', {
    method: 'POST',
    token: isGuest ? '' : undefined,
    body,
    within: FEEDBACK_SEND_LIMIT,
  });
}

export async function togglePluginFeedbackVote(
  feedbackId: string,
): Promise<{ ok: boolean; id: string; upvotes: number; viewerVoted: boolean }> {
  const isGuest = !snapshot.token;
  const body: Record<string, unknown> = {};
  if (isGuest) body.guestId = getOrCreateGuestReactionId();
  return await apiJson<{ ok: boolean; id: string; upvotes: number; viewerVoted: boolean }>(
    `/api/workshop/feedback/${encodeURIComponent(feedbackId)}/vote`,
    {
      method: 'POST',
      token: isGuest ? '' : undefined,
      body,
    },
  );
}

export async function updatePluginFeedbackAdmin(
  feedbackId: string,
  payload: { status?: PluginFeedbackStatus; adminReply?: string },
): Promise<{ ok: boolean; id: string; status: PluginFeedbackStatus; adminReply: string; repliedBy: string; repliedAt: number }> {
  return await apiJson<{
    ok: boolean;
    id: string;
    status: PluginFeedbackStatus;
    adminReply: string;
    repliedBy: string;
    repliedAt: number;
  }>(`/api/workshop/feedback/${encodeURIComponent(feedbackId)}`, {
    method: 'PATCH',
    body: payload,
  });
}

export async function deletePluginFeedback(feedbackId: string): Promise<{ ok: boolean; id: string }> {
  const isGuest = !snapshot.token;
  const qs = isGuest ? `?guestId=${encodeURIComponent(getOrCreateGuestReactionId())}` : '';
  return await apiJson<{ ok: boolean; id: string }>(
    `/api/workshop/feedback/${encodeURIComponent(feedbackId)}${qs}`,
    {
      method: 'DELETE',
      token: isGuest ? '' : undefined,
    },
  );
}
