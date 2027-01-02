import type { CloudAccount } from '../pages/account/cloudLoginStatus';
import type { LibraryAccount, MatchDetail } from './gameLibrary';
import { isTauriRuntime, webApiBaseUrl } from './runtime.ts';
import { checkMatchList, profileRequests, REFRESH_DELAY, retryAt } from './profileRequests.ts';
import { checkedLibraryAccount } from './profileLibrary.ts';
import { replayLookupId } from './matchResults.ts';
import { replayFileError } from './replayDrop.ts';
import { checkReplayReport, checkReplaySummary } from './replayReport.ts';
import { limitReplayRequests, requestReplay } from './replayRequests.ts';
import type { CreditProfileSummary } from './platformAccountClient.ts';
import { WebCloudLoginStore, WEB_CLOUD_MARKER, WEB_CLOUD_TOKEN, type CloudLogin } from './webCloudLoginStore.ts';

const loginStore = new WebCloudLoginStore(() => localStorage, () => sessionStorage);
const DEVICE_KEY = 'xingshu.web.deviceId';
let loginAttempt = 0;
let cloudGeneration = 0;
let permissionRevision = 0;
let deviceRetryAt = 0;
let pendingGrant: { source: CloudLogin; grant: WebCloudGrant } | undefined;

export interface WebCloudGrant {
  attempt: number;
  requestId: string;
  verifier: string;
  loginUrl: string;
  qrPng: string;
  expiresIn: number;
  expiresAt: number;
  rememberLogin: boolean;
}

export interface WebCloudState {
  loaded: boolean;
  account: CloudAccount | null;
  libraryAccount: LibraryAccount | null;
  observedAt: string | null;
  hasToken: boolean;
  rememberLogin: boolean;
  persistenceIssue: CloudLogin['issue'];
  authIssue: 'expired' | 'forbidden' | null;
}

export interface PublicPlayerMatch {
  time: number;
  rank: number;
  heroId: number;
  mapId: number;
  index?: number;
  replayId?: string;
  version?: string;
  mutators?: number[];
  mapDifficultyId?: number;
}

export interface PublicPlayerSnapshot {
  partialMatches?: boolean;
  uid: string;
  nick: string;
  level: number;
  online: boolean;
  busy?: boolean;
  invisible?: boolean;
  inMatch?: boolean;
  cached?: boolean;
  observedAt?: string;
  praise?: number;
  career?: {
    matches?: number;
    wins?: number;
    heroes?: number;
    adorns?: number;
    skins?: number;
  };
  matches?: PublicPlayerMatch[];
}

export interface ReplayChipInfo {
  id: number;
  name: string;
  quality?: string | number;
  qualityName?: string;
  desc?: string;
  description?: string;
  tag?: string;
  image?: string;
}

export interface ReplayTransferEvent {
  index: number;
  round: number;
  fromPid: string;
  fromLabel: string;
  fromName: string;
  toPid: string;
  toLabel: string;
  toName: string;
  amount: number;
  source: string;
  stepIndex: number;
}

/** Optional chronological wallet entries. gold is the balance AFTER the change. */
export interface ReplayEconomyEvent {
  round: number;
  pid: string;
  kind: string;
  delta: number;
  gold: number;
  peerPid?: string;
  peerName?: string;
  stars?: number;
  label?: string;
  cards?: string[];
  monster?: string;
  thief?: string;
  via?: string;
  chipName?: string;
}

export interface ReplayPlayerBattleStats {
  attackCount: number;
  defendCount: number;
  fightBackCount: number;
  dodgeAttempts: number;
  dodgeSuccesses: number;
  atkDiceAvg: number | null;
  defDiceAvg: number | null;
  diceOneCount: number;
  diceSixCount: number;
}

export interface ReplayBattleEvent {
  index: number;
  stepIndex: number;
  round: number;
  battleId?: string;
  attackerPid: string;
  attackerName: string;
  attackerIsPlayer: boolean;
  defenderPid: string;
  defenderName: string;
  defenderIsPlayer: boolean;
  isFightBack: boolean;
  isPursuit?: boolean;
  atkRoll: number;
  atkTotal: number;
  atkCards: string[];
  defRoll: number;
  defTotal: number;
  defCards: string[];
  dodge: boolean;
  dodgeSuccess: boolean;
  damage: number;
  rawDamage?: number;
  killed: boolean;
  dropGold?: number;
}

export interface ReplayStarEvent {
  round: number;
  pid: string;
  stars: number;
}

export interface ReplayDeathEvent {
  round: number;
  pid: string;
  killerName: string;
  isSelf: boolean;
}

export interface ReplayMatchEvent {
  round: number;
  stepIndex: number;
  kind: string;
  actorPid?: string;
  eventId?: number;
  state?: number;
  title: string;
  detail?: string;
}

export interface ReplayTransferOpportunity {
  round: number;
  pid: string;
  playerLabel: string;
  playerName: string;
  gold: number;
  roll: number;
  fromNode: number;
  reachableShops: number[];
  openedShop: boolean;
  transferred: boolean;
  paid: boolean;
  missedShop: boolean;
  isRemote?: boolean;
}

export interface ReplaySupportSynergyItem {
  kind: string;
  label: string;
  count: number;
  equivAtk: number;
  points: number;
  detail?: string;
}

export interface ReplaySupportSynergyTarget {
  pid: string;
  name: string;
  heroName?: string;
  equivAtk: number;
  cureStacks: number;
  cardsGiven: number;
  shieldControl?: number;
  movePoints?: number;
  hasteCount?: number;
  starlightGiven?: number;
  points: number;
  summary: string;
}

export interface ReplaySupportSynergy {
  points: number;
  equivAtk: number;
  cureStacks: number;
  badgeCureStacks?: number;
  aPotionTriggers?: number;
  cardsGiven: number;
  shieldControl: number;
  movePoints: number;
  hasteCount: number;
  teamDebuffHits?: number;
  starlightGiven: number;
  economyBonus?: number;
  items: ReplaySupportSynergyItem[];
  byTarget: ReplaySupportSynergyTarget[];
}

export interface ReplayPlayerRating {
  version: number;
  score: number;
  balanced: number;
  offense: number;
  support: number;
  track: 'offense' | 'support' | 'balanced';
  trackLabel?: string;
  supportWork?: number;
  buffPoints?: number;
  deathPenalty?: number;
  mvp?: boolean;
}

export interface ReplayPlayerReport {
  id: string;
  pid: number;
  slot: number;
  label: string;
  nick: string;
  heroId: number;
  heroName: string;
  level: number;
  initGold: number;
  rank?: number;
  battleDiceSixCount?: number;
  pkDamageMax?: number;
  maxHitStepIndex?: number | null;
  maxHitRound?: number | null;
  maxHitTarget?: string;
  killCount: number;
  totalDamage: number;
  realDamage: number;
  chipDamage?: number;
  damageBreakdown?: {
    combat: number;
    chip: number;
    skill: number;
    card: number;
    other: number;
  };
  chipDamageDetails?: Array<{
    id: number;
    name: string;
    damage: number;
  }>;
  taskMonsterDamage: number;
  bossDamage: number;
  totalDie: number;
  totalInjured: number;
  treatmentScore: number;
  healGiven?: number;
  healReceived?: number;
  movePoint: number;
  totalGold: number;
  transferOut: number;
  transferIn: number;
  stolenGold: number;
  starSpend: number;
  shopSpend?: number;
  chipShopSpend?: number;
  rerollCount?: number;
  chipCount?: number;
  useCard?: number;
  useSkill?: number;
  effectCardCount?: number;
  battleCardCount?: number;
  battleStats?: ReplayPlayerBattleStats;
  killMonsters?: Array<{
    id: number;
    name: string;
    count: number;
  }>;
  actionOverTime?: number;
  goldRelicNum?: number;
  crimeNum?: number;
  pveLevel?: number;
  skinId?: number;
  plantCount?: number;
  plantShopBuyCount?: number;
  useCandyCount?: number;
  stars?: number;
  netEconomy: number;
  conversionRatio: number;
  pre6PayCount: number;
  pre6OppCount: number;
  pre6Willingness: number | null;
  missedShopRounds: number[];
  finalKillBoss: boolean;
  relics: ReplayChipInfo[];
  supportSynergy?: ReplaySupportSynergy | null;
  rating?: ReplayPlayerRating | null;
}

export interface ReplayMissionItem {
  id: number;
  title: string;
  isMonsterMission: boolean;
  progress: number;
  total: number;
  appearedRound: number;
  completedRound: number | null;
  damageByPlayer: Record<string, number | null>;
}

export interface ReplayChipEvent {
  round: number;
  pid: string;
  playerLabel: string;
  playerName: string;
  source: string;
  order: number;
  chosenId: number;
  chosen: ReplayChipInfo;
  rerollCount: number;
  pools: ReplayChipInfo[][];
}

export interface ReplayStepPlayerState {
  pid: string;
  node: number;
  hp: number;
  maxHp: number;
  gold: number;
  stars: number;
  atk: number;
  def: number;
  cards: number[];
  relics: number[];
}

export interface ReplayStepMonsterState {
  id: number;
  heroId: number;
  name: string;
  isBoss: boolean;
  node: number;
  hp: number;
  maxHp: number;
}

export interface ReplayStep {
  index: number;
  round: number;
  kind: string;
  actorPid: string;
  targetPid: string;
  title: string;
  detail: string;
  players: ReplayStepPlayerState[];
  monsters: ReplayStepMonsterState[];
}

export interface ReplayRoundTrendPlayerStats {
  totalDamage: number;
  killCount: number;
  totalGold: number;
  movePoint: number;
  totalInjured: number;
  totalDie: number;
  treatmentScore?: number;
}

export interface ReplayRoundTrendItem {
  round: number;
  players: Record<string, ReplayRoundTrendPlayerStats>;
}

export interface ReplayRoundEconomyPlayerStats {
  monster: number;
  transfer: number;
  chip: number;
  other: number;
  out: number;
  net: number;
}

export interface ReplayRoundEconomyItem {
  round: number;
  label: string;
  players: Record<string, ReplayRoundEconomyPlayerStats>;
}

export interface ReplayBoardNode {
  id: number;
  type: number;
  label: string;
  icon?: string;
  isHome: boolean;
  isShop: boolean;
  x: number;
  y: number;
  gx?: number;
  gy?: number;
  spawn?: number;
  neighbors?: number[];
  jumpTo?: number;
  initDir?: number;
}

export interface ReplayAnalysisReport {
  replayId: string;
  server: string;
  meta: {
    mapId: number;
    mapName: string;
    difficulty: number;
    difficultyName: string;
    modeId: number;
    modeName: string;
    version: string;
    rounds: number;
    durationSec: number;
    win: boolean;
    roomMode: string;
    startTime: number;
    finishTime: number;
    watchCode?: string;
    mutators?: number[];
    mapDifficultyId?: number;
  };
  players: ReplayPlayerReport[];
  transfers: ReplayTransferEvent[];
  transferSummary: {
    count: number;
    totalGold: number;
    missedCount: number;
    opportunityCount: number;
    opportunities: ReplayTransferOpportunity[];
  };
  missions: ReplayMissionItem[];
  roundTrends: ReplayRoundTrendItem[];
  roundEconomy: ReplayRoundEconomyItem[];
  economyEvents?: ReplayEconomyEvent[];
  chipEvents: ReplayChipEvent[];
  starEvents?: ReplayStarEvent[];
  deathEvents?: ReplayDeathEvent[];
  battles?: ReplayBattleEvent[];
  matchEvents?: ReplayMatchEvent[];
  highlights: string[];
  board: {
    layoutMode?: string;
    sceneKey?: string;
    gridWidth?: number;
    gridHeight?: number;
    minSpacing?: number;
    cellSize?: number;
    nodes: ReplayBoardNode[];
    edges: Array<[number, number]>;
    shopNodes: number[];
  };
  steps: ReplayStep[];
}

function getToken(): string | null {
  return loginStore.read().token;
}

function publicLogin(login: CloudLogin) {
  return { hasToken: !!login.token, rememberLogin: login.rememberLogin, persistenceIssue: login.issue };
}

function resetLogin(login: CloudLogin, authIssue: WebCloudState['authIssue'] = null) {
  displayedLogin = login;
  pendingGrant = undefined;
  loginAttempt++;
  cloudGeneration++;
  lastToken = undefined;
  profileRequests.clearPrivate();
  updateWebState({ ...publicLogin(login), authIssue, loaded: !login.token, account: null, libraryAccount: null, observedAt: null });
}

function setToken(token: string | null, rememberLogin = true, authIssue: WebCloudState['authIssue'] = null): void {
  resetLogin(loginStore.save(token, rememberLogin), authIssue);
}

function getOrCreateDeviceId(): string {
  try {
    const existing = typeof localStorage !== 'undefined' ? localStorage.getItem(DEVICE_KEY) : null;
    if (existing && existing.length >= 16) return existing;
    const raw =
      typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID().replace(/-/g, '')
        : `${Date.now().toString(36)}${Math.random().toString(36).slice(2)}`.padEnd(24, '0');
    const id = `web-${raw}`;
    localStorage?.setItem(DEVICE_KEY, id);
    return id;
  } catch {
    return `web-${Date.now().toString(36)}-fallback-device-id`;
  }
}

function randomVerifier(): string {
  const bytes = new Uint8Array(32);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

async function pkceChallenge(verifier: string): Promise<string> {
  const data = new TextEncoder().encode(verifier);
  const digest = await crypto.subtle.digest('SHA-256', data);
  const bytes = new Uint8Array(digest);
  let binary = '';
  for (let i = 0; i < bytes.length; i++) binary += String.fromCharCode(bytes[i]);
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

// A 403 or legacy 400 by itself is insufficient to throw away a credential.
// Match the explicit revocation codes recognized by the Windows cloud client.
async function explicitlyExpired(response: Response) {
  try {
    const data = await response.json();
    return [data?.code, data?.error, data?.error?.code].some(code => typeof code === 'string' &&
      ['ACCOUNT_LOGIN_EXPIRED', 'SESSION_EXPIRED', 'TOKEN_EXPIRED', 'INVALID_TOKEN',
        'SESSION_REVOKED', 'TOKEN_REVOKED', 'LOGIN SESSION EXPIRED', 'LOGIN_SESSION_EXPIRED',
        'GAME_AUTH_EXPIRED', '登录已过期', '登录已过期，请重新登录。'].includes(code.trim().toUpperCase()));
  } catch { return false; }
}

export function readActiveWebCloudTokenForVerify(): string | null {
  if (isTauriRuntime()) return null;
  const active = loginStore.read();
  return active.token || null;
}

export function markWebCloudSessionExpired(): void {
  if (isTauriRuntime()) return;
  if (loginStore.read().token) {
    setToken(null, true, 'expired');
  }
}

async function apiRequest<T>(path: string, init: RequestInit = {}, auth = false, skipBudget = false): Promise<T> {
  const base = webApiBaseUrl();
  const headers = new Headers(init.headers);
  const device = path === '/auth/device' || path === '/auth/device/poll';
  const rateLimited = () => Object.assign(new Error('扫码授权请求过于频繁，请稍后重试。'),
    { code: 'RATE_LIMITED', retryAt: deviceRetryAt });
  if (device && deviceRetryAt > Date.now()) throw rateLimited();
  if (auth || path.startsWith('/auth/')) init = { ...init, redirect: 'error' };
  const login = auth ? loginStore.read() : null;
  const generation = cloudGeneration;
  const permission = permissionRevision;
  const stillCurrent = () => {
    const active = loginStore.read();
    return generation === cloudGeneration && !init.signal?.aborted && login?.token === active.token &&
      (login.marker === active.marker || sameLogin(displayedLogin, active));
  };
  if (login) {
    if (!login.token) throw new Error('尚未登录星枢云端账号');
    headers.set('Authorization', `Bearer ${login.token}`);
  }
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  let res: Response;
  let text: string;
  const profileRequest = ['/api/player/public', '/auth/me', '/account/data', '/account/data/sync'].includes(path);
  if (init.signal?.aborted) throw new DOMException('Request cancelled', 'AbortError');
  if (profileRequest && !skipBudget) profileRequests.reserveHttp();
  try {
    res = await fetch(`${base}${path}`, { ...init, headers });
  } catch {
    init.signal?.throwIfAborted();
    throw new Error('无法连接星枢云端，请检查网络后重试。');
  }
  const limited = res.status === 429 || (res.status === 503 && res.headers.has('Retry-After'));
  if (limited && path.startsWith('/api/replay/')) {
    void res.body?.cancel().catch(() => {});
    throw limitReplayRequests(res.headers.get('Retry-After'));
  }
  if (device && limited) {
    void res.body?.cancel().catch(() => {});
    deviceRetryAt = Math.max(deviceRetryAt, retryAt(res.headers.get('Retry-After')));
    throw rateLimited();
  }
  if (res.status === 429 && profileRequest) {
    void res.body?.cancel().catch(() => {});
    throw profileRequests.throttle(retryAt(res.headers.get('Retry-After')));
  }
  // Auth failures can also be returned as an empty/HTML 401/403 or legacy 400 "Login session expired".
  const authStatusCheck = path === '/auth/me' || path === '/account/data' || path === '/account/data/sync' || path === '/account/data/match';
  if (login && (res.status === 401 || ((res.status === 403 || res.status === 400) && authStatusCheck))) {
    const expired = res.status === 401 || await explicitlyExpired(res.status === 400 ? res.clone() : res);
    if (res.status !== 400 || expired) {
      if (res.status === 401 || res.status === 400) void res.body?.cancel().catch(() => {});
      if (stillCurrent()) {
        if (expired) setToken(null, true, 'expired');
        else {
          // A permission denial must discard older successful reads. It cannot
          // make a subsequent 401 for the same credential any less authoritative.
          permissionRevision++;
          profileRequests.observeOwner(null);
          updateWebState({ ...publicLogin(loginStore.read()), authIssue: 'forbidden', loaded: true,
            account: null, libraryAccount: null, observedAt: null });
        }
      }
      if (!expired) throw Object.assign(new Error('当前云端账号暂无访问这些资料的权限。'), { code: 'ACCOUNT_LOGIN_FORBIDDEN' });
      throw Object.assign(new Error('云端登录状态已过期，请重新扫码登录'), { code: 'ACCOUNT_LOGIN_EXPIRED' });
    }
  }
  try {
    text = await res.text();
  } catch {
    throw new Error('无法读取星枢云端响应，请稍后重试。');
  }
  if (login && (permissionRevision !== permission || !stillCurrent())) throw new Error('云端会话已切换或请求已取消');
  let parsed: Record<string, unknown> = {};
  try {
    parsed = text ? (JSON.parse(text) as Record<string, unknown>) : {};
  } catch {
    if (!res.ok || profileRequest) throw new Error(`请求失败（HTTP ${res.status}）`);
  }
  if (!res.ok) {
    const msg =
      (typeof parsed.error === 'string' && parsed.error) ||
      (typeof parsed.message === 'string' && parsed.message) ||
      `请求失败（HTTP ${res.status}）`;
    throw new Error(msg);
  }
  return parsed as unknown as T;
}

let displayedLogin = loginStore.read();
let state: WebCloudState = {
  ...publicLogin(displayedLogin),
  authIssue: null,
  loaded: false,
  account: null,
  libraryAccount: null,
  observedAt: null,
};
const listeners = new Set<() => void>();

function sameLogin(a: CloudLogin, b: CloudLogin) {
  return a.token === b.token && a.marker === b.marker && a.issue === b.issue;
}

if (typeof window !== 'undefined' && window.addEventListener) {
  window.addEventListener('storage', event => {
    if (event.key !== WEB_CLOUD_TOKEN && event.key !== WEB_CLOUD_MARKER && event.key !== null) return;
    const login = loginStore.externalChange();
    if (!sameLogin(displayedLogin, login)) resetLogin(login);
  });
  window.addEventListener('pageshow', () => {
    const login = loginStore.read();
    if (!sameLogin(displayedLogin, login)) resetLogin(login);
  });
}

function updateWebState(next: Partial<WebCloudState>) {
  state = { ...state, ...next };
  listeners.forEach((fn) => fn());
}

export function subscribeWebCloud(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function getWebCloudSnapshot(): WebCloudState {
  return state;
}

function persistLogin(login: CloudLogin, remember: boolean) {
  if (!sameLogin(login, displayedLogin)) {
    resetLogin(login);
    throw new Error('云端账号已切换，请重新确认。');
  }
  loginAttempt++;
  pendingGrant = undefined;
  displayedLogin = loginStore.save(login.token, remember);
  updateWebState(publicLogin(displayedLogin));
  if (displayedLogin.issue) throw new Error('未能更新云端登录设置，请检查浏览器存储权限。');
}

export async function setWebCloudRememberLogin(remember: boolean): Promise<void> {
  const login = loginStore.read();
  if (!login.token) throw new Error('尚未登录星枢云端账号');
  persistLogin(login, remember);
}

export async function retryWebCloudPersistence(): Promise<void> {
  const login = loginStore.read();
  if (state.persistenceIssue === 'read') {
    resetLogin(login);
    if (login.issue === 'read') throw new Error('无法读取浏览器保存的云端登录。');
    if (login.token) await refreshWebCloudState();
  } else if (!sameLogin(login, displayedLogin)) resetLogin(login);
  else if (login.issue) persistLogin(login, login.rememberLogin);
}

// A storage event can arrive after another tab has already changed the
// token. Partition pending requests without putting credentials in keys.
let lastToken: string | undefined;
let loginRevision = 0;
function webIdentityKey(token: string) {
  if (lastToken !== token) {
    lastToken = token;
    loginRevision++;
  }
  return 'web:identity:' + loginRevision;
}

function currentCloud(token: string, signal?: AbortSignal) {
  if (signal?.aborted || getToken() !== token) throw new Error('云端会话已切换或请求已取消');
}

function rejectCloudIdentity(): never {
  profileRequests.observeOwner(null);
  updateWebState({ loaded: false, account: null, libraryAccount: null, observedAt: null });
  throw Object.assign(new Error('云端资料和当前登录账号不匹配'), { code: 'PROFILE_ID_MISMATCH' });
}

async function readIdentity(token: string, signal?: AbortSignal) {
  const session = profileRequests.privateSession;
  currentCloud(token, signal);
  const me = await apiRequest<{ account: CloudAccount }>('/auth/me', { method: 'GET', signal }, true);
  currentCloud(token, signal);
  if (session !== profileRequests.privateSession) throw new Error('云端会话已切换或请求已取消');
  const uid = String(me.account?.uid ?? '');
  if (!uid) return rejectCloudIdentity();
  // Invalidate the previous account before reading the library, which can
  // independently fail or be rate limited.
  profileRequests.observeOwner(uid);
  displayedLogin = loginStore.read();
  const signedIn = { ...publicLogin(displayedLogin), authIssue: null, account: me.account };
  if (String(state.account?.uid) !== uid) {
    updateWebState({ ...signedIn, loaded: false, libraryAccount: null, observedAt: null });
  } else updateWebState(signedIn);
  return me.account;
}

// The bindings tab needs the login identity only, never a download of the
// account's matches. Profile requests share this check across verified UIDs.
export async function getWebCloudIdentity(signal?: AbortSignal, refresh = false) {
  const token = getToken();
  if (!token) {
    profileRequests.observeOwner(null);
    return null;
  }
  currentCloud(token, signal);
  return profileRequests.read('cloud', webIdentityKey(token), shared => readIdentity(token, shared), signal, refresh);
}

export async function fetchWebCloudState(
  signal?: AbortSignal, profileUid?: string, refresh = profileUid === undefined, capExpiry?: (until: number) => void,
): Promise<WebCloudState> {
  const token = getToken();
  if (!token) {
    profileRequests.observeOwner(null);
    return { ...publicLogin(loginStore.read()), authIssue: state.authIssue,
      loaded: true, account: null, libraryAccount: null, observedAt: null };
  }
  currentCloud(token, signal);
  const session = profileRequests.privateSession;
  const identityKey = webIdentityKey(token);
  const account = await getWebCloudIdentity(signal, refresh);
  currentCloud(token, signal);
  if (!account || profileRequests.privateSession !== session) throw new Error('云端会话已切换或请求已取消');
  const uid = String(account.uid);
  const libraryKey = webLibraryKey(identityKey, uid);
  capExpiry?.(profileRequests.deadline('cloud', identityKey));
  if (profileUid && uid !== profileUid) {
    return { ...publicLogin(loginStore.read()), authIssue: null, loaded: true, account, libraryAccount: null, observedAt: null };
  }
  const readLibrary = async (shared: AbortSignal, cap: (until: number) => void) => {
    currentCloud(token, shared);
    const data = await apiRequest<{ identity?: CloudAccount | null; account?: LibraryAccount | null }>(
      '/account/data', { method: 'GET', signal: shared }, true,
    );
    currentCloud(token, shared);
    if (session !== profileRequests.privateSession || profileRequests.cloudOwner !== uid) {
      throw new Error('云端会话已切换或请求已取消');
    }
    // Older servers omit identity. An explicit null means signed out.
    if ((data.identity !== undefined && String(data.identity?.uid ?? '') !== uid)
        || (data.account && String(data.account.snapshot?.playerId) !== uid)) return rejectCloudIdentity();
    return checkedLibraryAccount(data.account, cap);
  };
  const libraryAccount = await profileRequests.read('cloud', libraryKey, readLibrary, signal, refresh);
  currentCloud(token, signal);
  if (session !== profileRequests.privateSession || profileRequests.cloudOwner !== uid) {
    throw new Error('云端会话已切换或请求已取消');
  }
  const result = { ...publicLogin(loginStore.read()), authIssue: null, loaded: true,
    account, libraryAccount, observedAt: libraryAccount?.observedAt ?? null };
  capExpiry?.(profileRequests.deadline('cloud', libraryKey));
  updateWebState(result);
  return result;
}

export async function refreshWebCloudState(afterSync = false): Promise<WebCloudState> {
  // Invalidate before the new read. All mounted views can join this request,
  // and a late pre-sync response no longer belongs to the current session.
  if (afterSync) profileRequests.clearPrivate('sync');
  const token = getToken();
  const session = profileRequests.privateSession;
  try {
    const result = await fetchWebCloudState(undefined, undefined, false);
    if (!token && !getToken() && session === profileRequests.privateSession) updateWebState(result);
  } catch {
    if (getToken() === token && session === profileRequests.privateSession) {
      updateWebState({ loaded: true });
    }
  }
  return state;
}

const TRUSTED_LOGIN_ORIGINS = [
  'https://124.221.176.134',
  'https://astralparty-xingshu.lanxichaxu.cn',
];

function isLoopbackOrigin(origin: string): boolean {
  try {
    const parsed = new URL(origin);
    return parsed.protocol === 'http:' && (parsed.hostname === '127.0.0.1' || parsed.hostname === 'localhost');
  } catch {
    return false;
  }
}

function isTrustedLoginUrl(loginUrl: string, requestId: string): boolean {
  if (/[\r\n]/.test(loginUrl)) return false;
  let parsed: URL;
  try {
    parsed = new URL(loginUrl);
  } catch {
    return false;
  }
  if (parsed.pathname !== '/login' || parsed.search !== '' || parsed.username !== '' || parsed.password !== '') {
    return false;
  }
  const allowed = new Set(TRUSTED_LOGIN_ORIGINS);
  const apiBase = webApiBaseUrl();
  if (apiBase) {
    try { allowed.add(new URL(apiBase).origin); } catch { /* ignore */ }
  }
  const currentOrigin = typeof window !== 'undefined' && window.location?.origin ? window.location.origin : '';
  if (currentOrigin && (currentOrigin.startsWith('https://') || isLoopbackOrigin(currentOrigin))) {
    allowed.add(currentOrigin);
  }
  const allowLoopback = isLoopbackOrigin(currentOrigin) || (apiBase ? isLoopbackOrigin(apiBase) : false);
  const originOk = allowed.has(parsed.origin) || (allowLoopback && isLoopbackOrigin(parsed.origin));
  if (!originOk) return false;
  const expectedPrefix = '#' + requestId + '.';
  if (!parsed.hash.startsWith(expectedPrefix)) return false;
  return /^[A-Za-z0-9_.=-]{16,256}$/.test(parsed.hash.slice(expectedPrefix.length));
}

function combineSignals(signals: AbortSignal[]): AbortSignal {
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

function loginSignal(signal?: AbortSignal) {
  const timeout = typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function'
    ? AbortSignal.timeout(15_000)
    : (() => {
        const c = new AbortController();
        setTimeout(() => c.abort(new DOMException('Timeout', 'TimeoutError')), 15_000);
        return c.signal;
      })();
  return signal ? combineSignals([signal, timeout]) : timeout;
}

export async function startWebCloudLogin(signal?: AbortSignal, rememberLogin = true): Promise<WebCloudGrant> {
  const attempt = ++loginAttempt;
  pendingGrant = undefined;
  const source = loginStore.read();
  const verifier = randomVerifier();
  const codeChallenge = await pkceChallenge(verifier);
  const res = await apiRequest<{
    request_id: string;
    login_url: string;
    qr_png: string;
    expires_in: number;
  }>('/auth/device', {
    signal: loginSignal(signal),
    method: 'POST',
    body: JSON.stringify({
      device_id: getOrCreateDeviceId(),
      code_challenge: codeChallenge,
    }),
  });
  if (signal?.aborted || attempt !== loginAttempt || !sameLogin(source, loginStore.read())) {
    throw new DOMException('Login cancelled', 'AbortError');
  }
  if (typeof res.request_id !== 'string' || !/^[A-Za-z0-9_=-]{8,128}$/.test(res.request_id)
      || typeof res.login_url !== 'string' || !isTrustedLoginUrl(res.login_url, res.request_id)
      || typeof res.qr_png !== 'string' || res.qr_png.length > 512_000
      || !/^iVBORw0KGgo[A-Za-z0-9+/]+={0,2}$/.test(res.qr_png)) {
    throw new Error('星枢授权地址或二维码不符合预期，请重新获取。');
  }
  const expiresIn = Number.isSafeInteger(res.expires_in) && res.expires_in > 0 ? Math.min(res.expires_in, 600) : 120;
  const grant = {
    attempt,
    requestId: res.request_id,
    verifier,
    loginUrl: res.login_url,
    qrPng: res.qr_png,
    expiresIn,
    expiresAt: Date.now() + expiresIn * 1000,
    rememberLogin,
  };
  pendingGrant = { source, grant };
  signal?.addEventListener('abort', () => {
    if (pendingGrant?.grant === grant) pendingGrant = undefined;
  }, { once: true });
  return grant;
}

export async function pollWebCloudLogin(
  grant: WebCloudGrant, signal?: AbortSignal, readAfterLogin: 'auto' | 'defer' = 'auto',
): Promise<{ status: string; account?: CloudAccount; message?: string }> {
  const current = () => !signal?.aborted && grant.attempt === loginAttempt
    && pendingGrant?.grant === grant && sameLogin(pendingGrant.source, loginStore.read());
  if (!current()) return { status: 'superseded' };
  if (Date.now() >= grant.expiresAt) { pendingGrant = undefined; return { status: 'expired' }; }
  const res = await apiRequest<{
    status: string;
    access_token?: string;
    account?: CloudAccount;
    message?: string;
  }>('/auth/device/poll', {
    signal: loginSignal(signal),
    method: 'POST',
    body: JSON.stringify({
      request_id: grant.requestId,
      code_verifier: grant.verifier,
    }),
  });
  // Fetch can still resolve after the dialog closed or a newer login finished.
  if (!current()) return { status: 'superseded' };
  if (Date.now() >= grant.expiresAt) { pendingGrant = undefined; return { status: 'expired' }; }
  if (['succeeded', 'expired', 'superseded', 'failed'].includes(res.status)) pendingGrant = undefined;
  if (res.status === 'succeeded') {
    if (typeof res.access_token !== 'string' || !/^[!-~]{1,8192}$/.test(res.access_token)) {
      return { status: 'failed', message: '云端登录响应不完整，请重新扫码。' };
    }
    setToken(res.access_token, grant.rememberLogin !== false);
    // Profile and binding panels own the identity check. Let them verify
    // the selected UID before initiating any download of private matches.
    if (readAfterLogin === 'auto') await refreshWebCloudState();
    if (getToken() !== res.access_token) return state.authIssue === 'expired'
      ? { status: 'failed', message: '云端授权已失效，请重新扫码。' }
      : { status: 'superseded' };
  }
  return { status: res.status, account: res.account, message: res.message };
}

export async function logoutWebCloud(): Promise<void> {
  const active = loginStore.read();
  // Another tab can replace the account before its storage event arrives.
  // For a tab-only grant the new marker is visible here but the token is not.
  if ((state.hasToken || active.marker) && !sameLogin(active, displayedLogin)) {
    resetLogin(active);
    return;
  }
  const token = active.token;
  setToken(null);
  // Remote revocation is best effort. A late logout must never consume the
  // next login's credential or clear the next account on a stale 401.
  if (token) await apiRequest('/auth/logout', {
    method: 'POST', body: '{}', headers: { Authorization: 'Bearer ' + token }, signal: loginSignal(),
  }).catch(() => {});
}

type WebCloudSyncStatus = { status: 'idle' | 'running' | 'ready' | 'error'; stage?: string };

type SyncResponse = { sync: WebCloudSyncStatus; identity?: CloudAccount | null; account?: LibraryAccount | null };
const webLibraryKey = (identity: string, uid: string) => identity + ':library:' + uid;
let activeSync: { key: string; promise: Promise<WebCloudSyncStatus> } | undefined;

async function syncLibrary(token: string, identityKey: string): Promise<WebCloudSyncStatus> {
  const current = (signal?: AbortSignal) => {
    currentCloud(token, signal);
    if (identityKey !== webIdentityKey(token)) throw new Error('账号已切换，已停止读取同步进度。');
  };
  const request = (start: boolean) => profileRequests.read('cloud', identityKey + (start ? ':sync' : ':poll'),
    async (signal, cap) => {
      current(signal);
      // A poll is a progress observation. Never reuse it as a later poll.
      cap(0);
      const data = await apiRequest<SyncResponse>(start ? '/account/data/sync' : '/account/data', start
        ? { method: 'POST', signal, body: JSON.stringify({ confirm_session_switch: true }) }
        : { method: 'GET', signal }, true, !start);
      current(signal);
      return data;
    }, undefined, true);
  let data = await request(true);
  const deadline = Date.now() + 195_000;
  let pollCount = 0;
  while (data.sync?.status === 'running' && Date.now() < deadline) {
    const delayMs = pollCount < 4 ? 4000 : pollCount < 10 ? 6000 : 8000;
    pollCount++;
    await new Promise(resolve => window.setTimeout(resolve, delayMs));
    current();
    data = await request(false);
  }
  current();
  if (!data.sync?.status) throw new Error('同步状态响应不完整，请稍后重试。');
  if (data.sync.status !== 'ready') return data.sync;

  // A ready poll often includes the entire library. Validate it against the
  // signed-in account before replacing both cached reads in one operation.
  const owner = state.account ?? data.identity;
  if (data.identity !== undefined && (!data.identity?.uid || String(data.identity.uid) !== String(owner?.uid))) {
    return rejectCloudIdentity();
  }
  if (data.account && owner?.uid) {
    const uid = String(owner.uid);
    if (String(data.account.snapshot?.playerId) !== uid) return rejectCloudIdentity();
    const library = checkedLibraryAccount(data.account, () => {});
    if (!library || library.partialMatches) throw new Error('同步返回的战绩不完整，请稍后刷新。');
    profileRequests.clearPrivate('sync');
    profileRequests.observeOwner(uid);
    profileRequests.primeCloud(identityKey, owner);
    profileRequests.primeCloud(webLibraryKey(identityKey, uid), library);
    updateWebState({ loaded: true, account: owner, libraryAccount: library, observedAt: library.observedAt ?? null });
  } else {
    // Older servers send status only. A failed follow-up must reach the UI,
    // even if an earlier snapshot is still available for offline viewing.
    profileRequests.clearPrivate('sync');
    const fresh = await fetchWebCloudState(undefined, undefined, false);
    current();
    if (!fresh.libraryAccount || fresh.libraryAccount.partialMatches) throw new Error('同步后的战绩暂未完整读取，请稍后刷新。');
  }
  return data.sync;
}

export async function syncWebCloudLibrary(): Promise<WebCloudSyncStatus> {
  const token = getToken();
  if (!token) throw new Error('尚未登录星枢云端账号');
  const key = webIdentityKey(token);
  if (activeSync?.key === key) return activeSync.promise;
  const promise = syncLibrary(token, key);
  activeSync = { key, promise };
  try { return await promise; }
  finally { if (activeSync?.promise === promise) activeSync = undefined; }
}

export async function getWebCloudMatchDetail(params: {
  time: number;
  heroId: number;
  mapId: number;
  read_replay?: boolean;
}): Promise<{ detail: MatchDetail | null }> {
  return apiRequest<{ detail: MatchDetail | null }>(
    '/account/data/match',
    { method: 'POST', body: JSON.stringify(params) },
    true,
  );
}

// Direct UID lookups also show presence. Keep their shorter freshness window
// while the profile can use the same match history for five minutes.
export async function fetchPublicPlayer(
  uid: string, signal?: AbortSignal, refresh = false, maxAge = 30_000,
): Promise<PublicPlayerSnapshot> {
  const clean = uid.trim();
  if (!/^\d{1,18}$/.test(clean)) throw new Error('请输入有效的纯数字游戏 UID');
  const native = isTauriRuntime();
  return profileRequests.read('public', clean, async (sharedSignal, cap) => {
    type PlayerResponse = { player: PublicPlayerSnapshot };
    const res = native
      ? await (await import('@tauri-apps/api/core')).invoke<PlayerResponse>('get_profile_public_player', { uid: clean })
      : await apiRequest<PlayerResponse>('/api/player/public', {
          method: 'POST',
          body: JSON.stringify({ uid: clean }),
          signal: sharedSignal,
        });
    if (String(res.player?.uid) !== clean) throw new Error('PROFILE_ID_MISMATCH');
    const matches = checkMatchList(res.player.matches);
    if (matches) {
      res.player = { ...res.player, matches, partialMatches: true };
      cap(Date.now() + REFRESH_DELAY);
    }
    // Stamp an undated live lookup once, before caching. Reopening the
    // profile must not make an older result appear newly observed.
    return res.player.cached || res.player.observedAt ? res.player
      : { ...res.player, observedAt: new Date(Date.now()).toISOString() };
  }, signal, refresh, { maxAge, native });
}

/** What XingShu itself counts for a player. It has nothing to do with the game's own credit. */
export interface PlayerCredit {
  uid: string;
  score: number;
  tier: string;
  tierLabel: string;
  giveUpCount: number;
  giveUpRate: number;
  likesCount: number;
  breakdown?: NonNullable<CreditProfileSummary['breakdown']>;
}

function checkedCredit(value: unknown, uid: string): PlayerCredit {
  const row = value as PlayerCredit | null | undefined;
  const numbers = (...all: unknown[]) => all.every(Number.isFinite);
  if (String(row?.uid) !== uid) throw new Error('CREDIT_ID_MISMATCH');
  if (!numbers(row!.score, row!.giveUpCount, row!.giveUpRate, row!.likesCount)) throw new Error('CREDIT_INVALID');
  const parts = row!.breakdown;
  const whole = parts && numbers(parts.base, parts.completionBonus, parts.likesBonus, parts.disconnectPenalty, parts.communityRiskPenalty, parts.adminDelta);
  return { ...row!, uid, breakdown: whole ? parts : undefined };
}

// Anybody can read this without signing in, like the overlay in the game does.
export async function fetchPlayerCredit(uid: string, signal?: AbortSignal): Promise<PlayerCredit> {
  const clean = uid.trim();
  if (!/^\d{1,18}$/.test(clean)) throw new Error('请输入有效的纯数字游戏 UID');
  return profileRequests.read('public', `credit:${clean}`, async sharedSignal => {
    const res = await apiRequest<{ profiles?: Record<string, unknown> }>('/api/credit/profiles', {
      method: 'POST',
      body: JSON.stringify({ uids: [clean] }),
      signal: sharedSignal,
    });
    return checkedCredit(res.profiles?.[clean], clean);
  }, signal, false, { maxAge: 60_000 });
}

export type ReplaySummaryReport = Pick<ReplayAnalysisReport, 'replayId' | 'server' | 'meta' | 'players'> & {
  summaryOnly?: boolean;
};

function unwrapReplayReport<T extends ReplaySummaryReport>(
  res: T | { report?: T },
): T {
  if (res && typeof res === 'object' && 'report' in res && res.report) return res.report;
  return res as T;
}

function checkedReplayLookup(replayId: string, server: string) {
  const clean = replayLookupId(replayId);
  if (!clean) throw new Error('请输入有效的回放编号（4～64 位，不能全为零）');
  if (server !== 'cn') throw new Error('暂时只支持国服回放。');
  return clean;
}

export async function analyzeReplayById(
  replayId: string,
  server = 'cn',
  signal?: AbortSignal,
): Promise<ReplayAnalysisReport> {
  const clean = checkedReplayLookup(replayId, server);
  const res = await requestReplay(s => apiRequest<ReplayAnalysisReport | { report?: ReplayAnalysisReport }>(
    '/api/replay/analyze', { method: 'POST', body: JSON.stringify({ replayId: clean, server }), signal: s },
  ), signal);
  return checkReplayReport(unwrapReplayReport(res), clean, server);
}

/** 轻量结算查询：仅拉取 meta 与 players（不传逐轮棋盘快照，节省约 99% 流量并预热服务端完整缓存）。 */
export async function analyzeReplaySummaryById(
  replayId: string,
  server = 'cn',
  signal?: AbortSignal,
): Promise<ReplaySummaryReport> {
  const clean = checkedReplayLookup(replayId, server);
  const res = await requestReplay(s => apiRequest<ReplaySummaryReport | { report?: ReplaySummaryReport }>(
    '/api/replay/analyze',
    {
      method: 'POST',
      body: JSON.stringify({ replayId: clean, server, summaryOnly: true }),
      signal: s,
    },
  ), signal);
  return checkReplaySummary(unwrapReplayReport(res), clean, server);
}

export async function uploadReplayFile(file: File, signal?: AbortSignal): Promise<ReplayAnalysisReport> {
  const fileIssue = replayFileError(file);
  if (fileIssue) throw new Error(fileIssue);
  const form = new FormData();
  form.append('file', file, file.name);
  const res = await requestReplay(s => apiRequest<ReplayAnalysisReport | { report?: ReplayAnalysisReport }>(
    '/api/replay/upload', { method: 'POST', body: form, signal: s },
  ), signal, 90_000);
  return checkReplayReport(unwrapReplayReport(res));
}
