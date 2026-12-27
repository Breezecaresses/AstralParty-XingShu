import { gameCatalog, type LibraryAccount, type MatchDetail, type PlayedMatch } from './gameLibrary.ts';
import { replayTuples, resultEvidence, validReplayId } from './matchResults.ts';
import { sameSnapshot } from './serialRefresh.ts';
import { matchMillis } from './matchTime.ts';
import { careerTotals } from './personalStats.ts';

const cnPlatforms=new Set(['STEAM_CN','STEAM','TAPTAP','BILIBILI','WEGAME','ANDROID_CN','IOS_CN','PHONE_CN','XIAOMI','VIVO','OPPO','M4399']);
// homeCareer uses the first linked account in directory order. Let the host
// skip all other histories, using the exact same channel list as the merge.
export function homeLibraryQuery(uid: string) {
  return { view: 'home' as const, uid, firstOf: [...cnPlatforms] };
}
export function cloudMatchesAccount(uid:string|undefined,account:Pick<LibraryAccount,'platform'|'snapshot'>|undefined){
  return !!uid&&!!account&&cnPlatforms.has(account.platform)&&String(account.snapshot.playerId)===uid;
}
const matchKey=(record:PlayedMatch)=>`${record.time}:${record.heroId}:${record.mapId}`;

// A cloud correction can supply a replay ID or move a match to another time.
// The device still stores the settlement under its original key. Keep this
// lookup local to the merged object, outside serialized matches and cards.
const deviceSources = new WeakMap<PlayedMatch, { platform: string; playerId: number; row: PlayedMatch }>();
export function localDetailArgs(account: LibraryAccount, selected: PlayedMatch) {
  const { platform, snapshot: { playerId, matches } } = account;
  if (!matches?.includes(selected)) return;
  const source = deviceSources.get(selected);
  if (source && (source.platform !== platform || source.playerId !== playerId)) return;
  const { time, heroId, mapId, replayId } = source?.row ?? selected;
  return { platform, playerId, time, heroId, mapId, replayId: validReplayId(replayId) ? replayId : null };
}

// Cloud detail requests still use only the legacy tuple. Check the returned
// replay before letting it replace a device's saved settlement.
export function matchingCloudDetail<T extends Pick<MatchDetail,'replayId'> & Partial<Pick<MatchDetail,'playerId'>>>(
  selected: PlayedMatch, rows: PlayedMatch[] | null, detail: T | null, playerId?: number,
) {
  if (playerId != null && detail?.playerId != null && detail.playerId !== playerId) return null;
  if (!detail || !validReplayId(selected.replayId)) return detail;
  if (validReplayId(detail.replayId)) return detail.replayId === selected.replayId ? detail : null;
  return rows?.some(row => matchKey(row) === matchKey(selected) && validReplayId(row.replayId)
    && row.replayId !== selected.replayId) ? null : detail;
}

function combinedHistory(account: LibraryAccount, cloud: LibraryAccount, cloudNewer: boolean, latestOnly = false) {
  const localRows = account.snapshot.matches ?? [];
  const remoteRows = cloud.snapshot.matches ?? [];
  const rows = cloudNewer ? localRows.concat(remoteRows) : remoteRows.concat(localRows);
  type Candidate = { best: PlayedMatch; replay: string | undefined; detail: boolean; device: PlayedMatch | undefined };
  const records = new Map<string, Candidate>();
  // Only legacy rows need the tuple lookup. The home card has no detail
  // actions and navigates to a fresh library view when a player opens it.
  const tuples = rows.some(row => !validReplayId(row.replayId)) ? replayTuples(rows, matchKey) : undefined;
  // Keep the winning source row untouched until the homepage or the history
  // limit has selected the rows to display. Details may come from a loser.
  const firstLocal = cloudNewer ? 0 : remoteRows.length;
  for (let i = 0; i < rows.length; i++) {
    const record = rows[i];
    let key = record.replayId;
    let replay: string | undefined = key;
    const known = !tuples || validReplayId(key);
    if (!known) {
      const tuple = matchKey(record);
      const owner = tuples.get(tuple);
      if (owner === null) continue; // An anonymous record with several possible owners.
      replay = owner;
      key = owner ?? tuple;
    }
    const local = !latestOnly && i >= firstLocal && i < firstLocal + localRows.length;
    const prior = records.get(key);
    if (!prior) {
      records.set(key, { best: record, replay, detail: !!record.detailAvailable, device: local ? record : undefined });
      continue;
    }
    if (record.detailAvailable) prior.detail = true;
    if (local && !prior.device?.detailAvailable) prior.device = record;
    const prevEvidence = resultEvidence(prior.best, gameCatalog.modes);
    const recEvidence = resultEvidence(record, gameCatalog.modes);
    // A legacy winner inherits its unique replay ID from the group.
    if (recEvidence > prevEvidence || (recEvidence === prevEvidence && (known || !prior.replay))) prior.best = record;
  }
  const display = ({ best, replay, detail, device }: Candidate) => {
    const merged = { ...best, replayId: replay ?? best.replayId, detailAvailable: detail };
    if (device) deviceSources.set(merged, { platform: account.platform, playerId: account.snapshot.playerId, row: device });
    return merged;
  };
  if (latestOnly) {
    let latest: Candidate | undefined;
    for (const item of records.values()) if (!latest || matchMillis(item.best.time) > matchMillis(latest.best.time)) latest = item;
    return latest ? [display(latest)] : [];
  }
  return [...records.values()].sort((a, b) => matchMillis(b.best.time) - matchMillis(a.best.time)).slice(0, 1000).map(display);
}

function newestMatch(rows: Iterable<PlayedMatch>) {
  let latest: PlayedMatch | undefined;
  for (const row of rows) if (!latest || matchMillis(row.time) > matchMillis(latest.time)) latest = row;
  return latest;
}

// Only the authenticated cloud response carries official career totals.
// The full library picks the first linked channel in local directory order.
// Compare times after reconciling corrections, keeping the first tie.
export function homeCareer(local: LibraryAccount[], cloud: LibraryAccount | null | undefined, uid: string) {
  const career = careerTotals(cloud?.official?.career);
  if (!cloud || !career || String(cloud.snapshot.playerId) !== uid) return null;
  const account = local.find(row => cloudMatchesAccount(uid, row));
  const cloudNewer = !account || Date.parse(cloud.observedAt) >= Date.parse(account.observedAt);
  const last = account ? combinedHistory(account, cloud, cloudNewer, true)[0] : newestMatch(cloud.snapshot.matches ?? []);
  return { name: (cloudNewer ? cloud : account).snapshot.name, matches: career.matches, wins: career.wins, last };
}

type Combined = { account: LibraryAccount; cloudNewer: boolean; value: LibraryAccount };

// A downloaded settlement only sets a flag. It cannot change the winning
// record, its ordering or its device key if that exact source is already
// selected. Any other edit (including loss of a detail) needs a full merge.
function reuseHistory(saved: Combined, incoming: PlayedMatch[] | null) {
  const previous = saved.account.snapshot.matches;
  const displayed = saved.value.snapshot.matches;
  if (previous === incoming) return displayed;
  if (!previous || !incoming || !displayed || previous.length !== incoming.length) return;
  let changed = -1;
  for (let i = 0; i < previous.length; i++) {
    if (previous[i] === incoming[i]) continue;
    if (changed !== -1) return;
    changed = i;
  }
  if (changed === -1) return;
  const before = previous[changed], after = incoming[changed];
  if (before.detailAvailable || !sameSnapshot({ ...before, detailAvailable: true }, after)) return;
  for (let i = 0; i < displayed.length; i++) {
    const source = deviceSources.get(displayed[i]);
    if (source?.row !== before) continue;
    const result = displayed.slice();
    result[i] = { ...displayed[i], detailAvailable: true };
    deviceSources.set(result[i], { ...source, row: after });
    return result;
  }
}

// Mounted views receive immutable snapshots. Keep only the channels present
// in the latest read and never carry a merged record to another cloud response.
export function createLibraryMerger() {
  let remote: LibraryAccount | null | undefined;
  let previous = new Map<string, Combined>();
  return (local: LibraryAccount[], cloud: LibraryAccount | null | undefined): LibraryAccount[] => {
    if (!cloud) {
      previous.clear();
      remote = undefined;
      return local;
    }
    const next = new Map<string, Combined>();
    const uid = String(cloud.snapshot.playerId);
    const merged = local.map(account => {
      if (!cloudMatchesAccount(uid, account)) return account;
      const saved = remote === cloud ? previous.get(account.platform) : undefined;
      if (saved?.account === account) {
        next.set(account.platform, saved);
        return saved.value;
      }
      const cloudNewer = Date.parse(cloud.observedAt) >= Date.parse(account.observedAt);
      const recent = cloudNewer ? cloud : account;
      // Inventory and role updates can change the snapshot without changing
      // either history. Crossing the cloud timestamp changes tie precedence.
      const reused = saved && saved.cloudNewer === cloudNewer ? reuseHistory(saved, account.snapshot.matches) : undefined;
      const matches = reused ?? combinedHistory(account, cloud, cloudNewer);
      const value = { ...account, observedAt: recent.observedAt, source: 'combined_official_account',
        official: cloud.official, snapshot: { ...recent.snapshot, matches } };
      next.set(account.platform, { account, cloudNewer, value });
      return value;
    });
    previous = next;
    remote = cloud;
    return next.size ? merged : [...merged, cloud];
  };
}

/** Verified same game UID, CN endpoint only. Keep local role bindings and older saved history. */
export function mergeCloudLibrary(local: LibraryAccount[], cloud: LibraryAccount | null | undefined): LibraryAccount[] {
  return createLibraryMerger()(local, cloud);
}
