import { cloudAccessIssue, nativeLoginIssue, NATIVE_LIBRARY, readNativeLibrary, type NativeLibrary } from './profileLibrary.ts';
import { rankCareerHeroes } from './heroUsage.ts';
import { latestCareer, mergeProfileHistory, normalizeHistory, publicHistory, savedHistory, supportsCnLookup, type ProfileBinding, type PlayerHistory } from './playerProfile.ts';
import { readProfilePages, type HistoryPage } from './profileHistoryPages.ts';
import { profileRequests, ProfileRateLimit, PROFILE_CACHE_MS, REFRESH_DELAY } from './profileRequests.ts';
import { fetchPublicPlayer, fetchWebCloudState, getWebCloudSnapshot } from './webCloudClient.ts';
import { qqBotGrant, type QqBinding, type QqBotGrant } from './qqBotProtocol.ts';
import { qqNow, qqLocalDeadline } from './qqBotClock.ts';

type Failure = 'network' | 'limit' | 'identity' | 'global' | 'unverified' | 'empty';
export type ProfileCloudStatus = 'checking' | 'signed-in' | 'signed-out' | 'expired' | 'forbidden'
  | 'network' | 'limit' | 'storage' | 'mismatch';
export type ProfileQqStatus = 'active' | 'empty' | 'unavailable' | 'denied' | 'limit';
export type ProfileResult = {
  history?: PlayerHistory; failure?: Failure; partial: boolean;
  cloudStatus?: ProfileCloudStatus; qqStatus?: ProfileQqStatus; qqSummaryOnly?: boolean;
};
type HistoryBinding = ProfileBinding & QqBinding;
interface NativeReader {
  page: (params: { platform: string; playerId: string; before: HistoryPage['next'] }) => Promise<HistoryPage | null>;
  cloud: () => Promise<NativeLibrary>;
  identify?: (signal: AbortSignal) => Promise<unknown>;
}

const refreshTimes = new Map<string, number>();
export function refreshAfter(key: string, binding: ProfileBinding) {
  const cn = supportsCnLookup(binding.platform);
  return Math.max(refreshTimes.get(key) ?? 0, cn ? profileRequests.retryTime('public') : 0,
    cn && binding.verified ? profileRequests.retryTime('cloud') : 0);
}

export function reserveRefresh(key: string, binding: ProfileBinding) {
  const now = Date.now();
  if (refreshAfter(key, binding) > now) return false;
  for (const [k, until] of refreshTimes) if (until <= now) refreshTimes.delete(k);
  refreshTimes.set(key, now + REFRESH_DELAY);
  return true;
}

// Keep a small number of completed views so remounting needs neither IPC nor
// another pass over thousands of rows. A session change discards all previews.
type Preview = { result: ProfileResult; expires: number; synced?: boolean; standalone?: PlayerHistory; qqScope?: string };
const previews = new Map<string, Preview>();
let ownerRevision = 0;
function withdrawQqPreviews(scope: string) {
  for (const [view, snapshot] of previews) if (snapshot.qqScope === scope) previews.delete(view);
}
profileRequests.subscribeOwner(() => {
  ownerRevision++;
  for (const [id, preview] of previews) {
    const uid = preview.result.history?.cloudUid;
    if (uid && uid !== profileRequests.cloudOwner) {
      // Reconstruct from the original sources. Removing the cloud UID from a
      // merged history would still expose its games, totals and hero counts.
      if (preview.standalone && preview.result.qqSummaryOnly) {
        // The independent Bot summary remains subject to its original lease.
        // Do not turn it into an ordinary, indefinitely reusable preview.
        previews.set(id, {
          expires: Math.min(preview.expires, Date.now() + REFRESH_DELAY), qqScope: preview.qqScope,
          result: { history: preview.standalone, partial: true, qqStatus: 'active', qqSummaryOnly: true },
        });
      } else if (preview.standalone) previews.set(id, { expires: 0, result: { history: preview.standalone, partial: true } });
      else previews.delete(id);
    } else if (preview.result.cloudStatus && !uid) preview.expires = 0;
  }
});
profileRequests.subscribePrivate(change => {
  if (change === 'session' || change === 'qq') previews.clear();
  else for (const preview of previews.values()) {
    preview.expires = 0;
    preview.synced = change === 'sync';
  }
});
function cacheKey(key: string, binding: HistoryBinding) {
  const grant = qqBotGrant(binding);
  return JSON.stringify([key, binding.platform, binding.gameUid, binding.verified === true,
    grant && [binding.id, grant.grantId, grant.expiresAt]]);
}

export function cachedProfileHistory(key: string, binding: HistoryBinding) {
  const now = Date.now();
  for (const [id, preview] of previews) {
    if (preview.result.qqStatus === 'active' && preview.expires <= now) previews.delete(id);
  }
  return previews.get(cacheKey(key, binding));
}

function remember(id: string, result: ProfileResult, deadline: number, standalone?: PlayerHistory, qqScope?: string) {
  previews.delete(id);
  if (previews.size >= 6) previews.delete(previews.keys().next().value!);
  // A transient failure must not hide a successful retry for five minutes.
  const ttl = result.partial || result.qqStatus === 'unavailable' ? REFRESH_DELAY : PROFILE_CACHE_MS;
  previews.set(id, { result, expires: Math.min(deadline, Date.now() + ttl), qqScope,
    standalone: result.history?.cloudUid && !standalone?.cloudUid ? standalone : undefined });
  return result;
}

// A recent local game tells us about freshness, not how far back the local
// installation goes. Retain the same verified binding's older rows in memory.
function withEarlierGames(current: PlayerHistory, previous?: PlayerHistory): PlayerHistory {
  if (!previous) return current;
  const sources = [previous.source, current.source];
  const combined = sources.includes('combined') || (sources.includes('cloud') && sources.includes('local'));
  const source = combined ? 'combined' : current.source === 'public' ? previous.source : current.source;
  return {
    ...current, source, cloudUid: current.cloudUid ?? previous.cloudUid,
    includesPublic: source !== 'public' && (current.includesPublic || previous.includesPublic || sources.includes('public')),
    ...latestCareer(previous, current),
    careerHeroes: rankCareerHeroes(previous.careerHeroes, current.careerHeroes),
    records: normalizeHistory([...previous.records, ...current.records]),
  };
}

// Keep the game list and its provenance intact. The summary has no matches
// and is not proof of a QR login, even when both accounts have the same UID.
function withBotSummary(history: PlayerHistory | undefined, summary: PlayerHistory): PlayerHistory {
  if (!history) return summary;
  const [older, newer] = (history.observedAt ?? 0) > (summary.observedAt ?? 0)
    ? [summary, history] : [history, summary];
  return {
    ...history, observedAt: newer.observedAt, name: newer.name || older.name, level: newer.level ?? older.level,
    ...latestCareer(history, summary),
    careerHeroes: rankCareerHeroes(older.careerHeroes, newer.careerHeroes),
  };
}

export function observedCloudStatus(gameUid: string, native: boolean): ProfileCloudStatus {
  const uid = profileRequests.cloudOwner;
  if (uid) return uid === gameUid ? 'signed-in' : 'mismatch';
  if (native) return nativeLoginIssue() ?? 'signed-out';
  const web = getWebCloudSnapshot();
  return web.authIssue ?? (web.persistenceIssue === 'read' ? 'storage' : 'signed-out');
}

function isRecent(time: number, now = Date.now()) {
  const age = now - time;
  return age >= 0 && age < PROFILE_CACHE_MS;
}

function needsPublicHistory(local: PlayerHistory | null, remote: PlayerHistory, observedAt: string, now = Date.now()) {
  const latest = remote.records[0];
  const device = local?.records[0];
  const behind = device && latest && latest.time < device.time
    && (!latest.replayId || latest.replayId !== device.replayId);
  return !latest || !!behind || !(isRecent(Date.parse(observedAt), now) || isRecent(latest.time, now));
}

// Partial loads do not start a second automatic request. If the owner opens
// the card, allow one cached public supplement for the same bound history.
export async function supplementProfileForShare(binding: HistoryBinding, history: PlayerHistory, signal: AbortSignal) {
  const session = profileRequests.privateSession;
  const revision = ownerRevision;
  const expected = cacheKey('', binding);
  const player = await fetchPublicPlayer(binding.gameUid, signal, false, PROFILE_CACHE_MS);
  signal.throwIfAborted();
  if (session !== profileRequests.privateSession || cacheKey('', binding) !== expected ||
      (history.cloudUid && (history.cloudUid !== profileRequests.cloudOwner || revision !== ownerRevision))) {
    throw new DOMException('Profile access changed', 'AbortError');
  }
  const now = qqBotGrant(binding) ? Math.max(Date.now(), qqNow()) : Date.now();
  return mergeProfileHistory(history, publicHistory(binding, player), now)!;
}

function qqFailure(error: unknown): ProfileQqStatus {
  const detail = error as { status?: number; code?: string } | null;
  if (error instanceof ProfileRateLimit || detail?.status === 429) return 'limit';
  return [401, 403, 404, 409, 410].includes(detail?.status ?? 0)
    || detail?.code === 'PROFILE_ID_MISMATCH' || detail?.code === 'QQ_BOT_ACCESS_CHANGED'
    ? 'denied' : 'unavailable';
}

// A manual recheck can revoke or replace a response while an older read is
// waiting for local, public or QR matches. Track revisions, never the history.
type QqReaders = { readers: number; revision: number; denied: boolean };
type QqRead = { scope: string; grant: QqBotGrant; group: QqReaders; revision: number };
const qqReads = new Map<string, QqReaders>();
type ReadOptions = { includeCareer?: boolean };

export async function loadProfileHistory(
  binding: HistoryBinding, key: string, signal: AbortSignal, refresh: boolean, native?: NativeReader,
  onPreview?: (history: PlayerHistory) => void, options: ReadOptions = {},
): Promise<ProfileResult> {
  signal.throwIfAborted();
  const grant = qqBotGrant(binding);
  if (!grant) return readSources(binding, key, signal, refresh, options, native, onPreview);
  const scope = cacheKey(String(profileRequests.privateSession), binding);
  const group = qqReads.get(scope) ?? { readers: 0, revision: 0, denied: false };
  qqReads.set(scope, group);
  group.readers++;
  if (refresh) {
    group.revision++;
    group.denied = false;
    withdrawQqPreviews(scope);
  }
  try {
    return await readSources(binding, key, signal, refresh, options, native, onPreview,
      { scope, grant, group, revision: group.revision });
  } finally {
    if (--group.readers === 0) qqReads.delete(scope);
  }
}

async function readSources(
  binding: HistoryBinding, key: string, signal: AbortSignal, refresh: boolean, options: ReadOptions, native?: NativeReader,
  onPreview?: (history: PlayerHistory) => void, qq?: QqRead,
): Promise<ProfileResult> {
  const { platform, gameUid, id: bindingId } = binding;
  const cn = supportsCnLookup(platform);
  const verified = binding.verified === true;
  const session = profileRequests.privateSession;
  const checkActive = () => {
    if (signal.aborted || session !== profileRequests.privateSession || binding.id !== bindingId
      || binding.platform !== platform || binding.gameUid !== gameUid || verified !== (binding.verified === true)) {
      throw new DOMException('Request cancelled', 'AbortError');
    }
  };
  checkActive();
  if (!verified && !cn) return { failure: 'unverified', partial: false };
  const grant = qq?.grant;
  const id = cacheKey(key, binding);
  const current = () => !qq || qq.revision === qq.group.revision;
  const allowed = () => !!qq && !qq.group.denied && qqNow() < qq.grant.expiresAt && cacheKey(key, binding) === id;
  const cached = cachedProfileHistory(key, binding);
  if (!refresh && cached && cached.expires > Date.now()) return cached.result;
  // Recheck the owner after every await. Another view may discover an
  // expired login while a local page or a public fallback is in flight.
  const previous = () => {
    if (cached?.result.qqStatus === 'active') return undefined;
    const history = cached?.result.history;
    return !history?.cloudUid || (history.cloudUid === profileRequests.cloudOwner && previews.get(id) === cached)
      ? history : undefined;
  };
  const preview = previous();
  const standalone = preview?.cloudUid ? cached?.standalone : preview;
  if (preview) onPreview?.(preview);
  let deadline = grant ? qqLocalDeadline(grant.expiresAt) : Infinity;
  let cloudStatus: ProfileCloudStatus | undefined;
  let qqStatus: ProfileQqStatus | undefined;
  let summary: PlayerHistory | undefined;
  const replacement = () => {
    const newer = cachedProfileHistory(key, binding);
    if (newer && newer !== cached && newer.expires > Date.now()) return newer.result;
    throw new DOMException('Request superseded', 'AbortError');
  };
  const save = (result: ProfileResult, fallback?: PlayerHistory) => {
    if (!current()) {
      if (!qq?.group.denied) return replacement();
      return { ...result, cloudStatus, qqStatus: 'denied' as const };
    }
    if (summary && allowed()) {
      qqStatus = 'active';
      result = { history: withBotSummary(result.history, summary), partial: result.partial, qqSummaryOnly: true };
      if (result.history?.cloudUid) fallback = withBotSummary(fallback, summary);
    } else if (summary) qqStatus = 'denied';
    const expires = grant ? Math.min(deadline, qqLocalDeadline(grant.expiresAt)) : deadline;
    return remember(id, { ...result, cloudStatus, qqStatus }, expires, fallback, qqStatus === 'active' ? qq?.scope : undefined);
  };

  const errors: unknown[] = [];
  async function attempt<T>(work: () => Promise<T>, cloudRead = false) {
    checkActive();
    try {
      return await work();
    } catch (error) {
      errors.push(error);
      if (cloudRead) {
        const revoked = native && error instanceof DOMException && error.name === 'AbortError'
          ? nativeLoginIssue() : undefined;
        cloudStatus = cloudAccessIssue(error) ?? revoked ?? (error instanceof ProfileRateLimit ? 'limit' : 'network');
      }
    } finally {
      // Never start the next source for a cancelled page or a previous login.
      checkActive();
    }
  }

  // A typed UID does not grant access to either private source.
  const pages = verified && native ? await attempt(() => profileRequests.read('device', id,
    s => readProfilePages(binding, native.page, s), signal, refresh)) : undefined;
  checkActive();
  const accounts = pages?.account ? [pages.account] : [];
  if (verified && cn) cloudStatus = observedCloudStatus(gameUid, !!native);
  if (pages) deadline = Math.min(deadline, profileRequests.deadline('device', id));
  const localHistory = savedHistory(binding, accounts);
  let saved = localHistory;
  // A recent match can skip the public lookup, but even a device without
  // role counters can have a signed-in cloud library with older matches.
  const freshLocal = !refresh && !cached?.synced && !pages?.partial && !!saved?.records.length
    && isRecent(saved.records[0].time);
  // Only the dashboard needs lifetime totals. Its existing public lookup can
  // also supply newer games, corrected results and replay IDs. Use one read
  // with the same refresh policy and ownership checks as the rest of the view.
  const needsCareer = (history: PlayerHistory | null) => options.includeCareer && cn && history
    && !pages?.partial && !errors.length && !history.career && !summary?.career
    && history.source !== 'public' && !history.includesPublic;
  let publicRead: Promise<PlayerHistory | undefined> | undefined;
  const readPublic = () => publicRead ??= attempt(async () => {
    const player = await fetchPublicPlayer(gameUid, signal, refresh, PROFILE_CACHE_MS);
    if (player.partialMatches) errors.push(new Error('PROFILE_INVALID_MATCHES'));
    deadline = Math.min(deadline, profileRequests.deadline('public', gameUid));
    return publicHistory(binding, player);
  });

  if (qq) {
    try {
      const { readQqBotProfile } = await import('./qqBotAccess.ts');
      checkActive();
      if (!current() && !qq.group.denied) return replacement();
      const account = allowed() ? await readQqBotProfile(binding, signal, refresh,
        until => { deadline = Math.min(deadline, until); }) : null;
      checkActive();
      if (!allowed()) qqStatus = 'denied';
      else if (!account) qqStatus = 'empty';
      else {
        // Validate the delegated rows independently of the QR login. Do
        // not expose a cloud UID, grant identifier or token to the dashboard.
        const remoteNow = Math.max(Date.now(), qqNow());
        const remote = savedHistory(binding, [], account, gameUid, remoteNow);
        if (!remote) qqStatus = 'denied';
        else if (!remote.records.length && !remote.career && !remote.careerHeroes?.length) qqStatus = 'empty';
        else if (!remote.records.length) {
          // Continue through the normal QR/device/public path. Publish only
          // after checking this grant again when all those reads have settled.
          const { cloudUid: _cloudUid, ...counters } = remote;
          summary = counters;
        } else {
          const recent = needsCareer(remote) || (!freshLocal && needsPublicHistory(localHistory, remote, account.observedAt, qqNow()))
            ? await readPublic() : undefined;
          checkActive();
          if (allowed()) {
            const joined = accounts.length ? savedHistory(binding, accounts, account, gameUid, remoteNow) : remote;
            const merged = mergeProfileHistory(joined, recent, Math.max(remoteNow, Date.now()))!;
            const { cloudUid: _cloudUid, ...history } = merged;
            qqStatus = 'active';
            cloudStatus = undefined;
            return save({ history, partial: !!pages?.partial || !!account.partialMatches || !!errors.length });
          }
          qqStatus = 'denied';
        }
      }
    } catch (error) {
      checkActive();
      if (!current() && !qq.group.denied) throw error;
      const reason = qqFailure(error);
      qqStatus = reason === 'limit' || allowed() ? reason : 'denied';
    } finally {
      if (qqStatus === 'denied' && current()) {
        qq.group.denied = true;
        withdrawQqPreviews(qq.scope);
      }
    }
    if (qqStatus === 'limit') {
      cloudStatus = 'limit';
      return save(localHistory ? { history: localHistory, partial: true } : { failure: 'limit', partial: true });
    }
  }
  if (verified && cn && freshLocal && native?.identify && (!profileRequests.cloudOwner
    || (preview?.cloudUid && cached?.synced !== false))) {
    // On a cold start the QR login may predate this window. The native
    // identity read is shared and does no HTTP when there is no session.
    const identify = native.identify;
    await attempt(async () => {
      await identify(signal);
      cloudStatus = observedCloudStatus(gameUid, true);
    }, true);
    checkActive();
  }
  const needLibrary = cn && !errors.length && profileRequests.cloudOwner === gameUid && !previous()?.cloudUid;
  let savedOwnerRevision: number | undefined;
  let standaloneHistory = localHistory;
  const skipCloud = freshLocal && !needLibrary;
  if (saved && skipCloud) {
    const earlier = errors.some(cloudAccessIssue) ? standalone : previous() ?? standalone;
    standaloneHistory = earlier?.cloudUid ? withEarlierGames(saved, standalone) : saved;
    saved = withEarlierGames(saved, earlier);
    if (!needsCareer(saved)) return save({ history: saved, partial: !!errors.length }, standaloneHistory);
    savedOwnerRevision = ownerRevision;
  }
  if (cn && !previous() && saved?.records.length) onPreview?.(saved);

  let needPublic = cn && !freshLocal;
  if (!skipCloud && verified && cn && !(native?.identify && !refresh && cloudStatus === 'mismatch' && profileRequests.cloudOwner)) {
    const cloud = await attempt(async () => {
      if (!native) {
        const web = await fetchWebCloudState(signal, gameUid, refresh, until => { deadline = Math.min(deadline, until); });
        cloudStatus = observedCloudStatus(gameUid, false);
        return web.libraryAccount;
      }
      const { account } = await readNativeLibrary(() => native.cloud(), signal, refresh);
      deadline = Math.min(deadline, profileRequests.deadline('cloud', NATIVE_LIBRARY));
      cloudStatus = observedCloudStatus(gameUid, true);
      return account;
    }, true);
    checkActive();
    if (cloud?.partialMatches) errors.push(new Error('PROFILE_INVALID_MATCHES'));
    // Both endpoints share the same service. Don't follow an explicit
    // throttling response with another automatic request.
    if (errors.some(error => error instanceof ProfileRateLimit)) needPublic = false;
    const remote = cloud && profileRequests.cloudOwner === gameUid ? savedHistory(binding, [], cloud, gameUid) : null;
    if (cloud && !remote) cloudStatus = 'mismatch';
    if (remote && cloud) {
      // Check the cloud records themselves, never the merged list. A recent
      // cloud observation is useful even for a player who rarely plays.
      needPublic = !freshLocal && needsPublicHistory(localHistory, remote, cloud.observedAt);
      saved = accounts.length ? savedHistory(binding, accounts, cloud, gameUid) : remote;
      savedOwnerRevision = ownerRevision;
      if ((needPublic || needsCareer(saved)) && !previous() && saved?.records.length) onPreview?.(saved);
    } else if (cloud !== undefined && preview?.cloudUid) {
      // A successful response for another UID/channel or an explicit sign-out
      // must not be treated as an outage, even if public lookup fails next.
      if (previews.get(id) === cached) previews.delete(id);
      if (cloudStatus !== 'signed-in') errors.push(new Error('PROFILE_ID_MISMATCH'));
    }
  }
  const recent = needPublic || needsCareer(saved) ? await readPublic() : undefined;
  checkActive();
  if (saved?.cloudUid && (saved.cloudUid !== profileRequests.cloudOwner || savedOwnerRevision !== ownerRevision)) {
    saved = standaloneHistory;
    cloudStatus = observedCloudStatus(gameUid, !!native);
  }
  const history = mergeProfileHistory(saved, recent);
  const partial = !!pages?.partial || !!errors.length;
  const invalid = errors.some(cloudAccessIssue);
  const earlier = partial ? (invalid ? standalone : previous() ?? standalone) : undefined;
  if (history && (history.records.length || history.career || history.careerHeroes?.length)) {
    const combined = withEarlierGames(history, earlier);
    const safe = combined.cloudUid ? mergeProfileHistory(standaloneHistory, recent) : null;
    const fallback = safe && partial ? withEarlierGames(safe, standalone) : safe ?? standalone;
    return save({ history: combined, partial }, fallback);
  }
  const failure: Failure = invalid ? 'identity'
    : errors.some(e => e instanceof ProfileRateLimit) ? 'limit'
    : partial ? 'network' : !cn ? 'global' : 'empty';
  if (earlier) return save({ history: earlier, partial: true }, standalone);
  return save({ failure, partial });
}
