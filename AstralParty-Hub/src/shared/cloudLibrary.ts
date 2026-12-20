import { gameCatalog, type LibraryAccount, type MatchDetail, type PlayedMatch } from './gameLibrary.ts';
import { replayTuples, resultEvidence, validReplayId } from './matchResults.ts';

const cnPlatforms=new Set(['STEAM_CN','STEAM','TAPTAP','BILIBILI','WEGAME','ANDROID_CN','IOS_CN','PHONE_CN','XIAOMI','VIVO','OPPO','M4399']);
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

/** Verified same game UID, CN endpoint only. Keep local role bindings and older saved history. */
export function mergeCloudLibrary(local:LibraryAccount[],cloud:LibraryAccount|null|undefined):LibraryAccount[]{
  if(!cloud)return local;
  let linked=false;
  const merged=local.map(account=>{
    if(!cloudMatchesAccount(String(cloud.snapshot.playerId),account))return account;
    linked=true;
    const cloudNewer=Date.parse(cloud.observedAt)>=Date.parse(account.observedAt);
    const recent=cloudNewer?cloud:account,older=cloudNewer?account:cloud;
    const records=new Map<string,PlayedMatch>();
    const device = new Set(account.snapshot.matches ?? []);
    const rows=[...older.snapshot.matches||[],...recent.snapshot.matches||[]];
    const tuples=replayTuples(rows,matchKey);
    for(const record of rows){
      const tuple=matchKey(record);
      const replay=validReplayId(record.replayId)?record.replayId:tuples.get(tuple);
      if(replay===null)continue; // No safe owner for this legacy result or its detail flag.
      const key=replay??tuple,previous=records.get(key);
      const prevEvidence = previous ? resultEvidence(previous, gameCatalog.modes) : -1;
      const recEvidence = resultEvidence(record, gameCatalog.modes);
      const best = previous && (prevEvidence > recEvidence ||
        (prevEvidence === recEvidence && validReplayId(previous.replayId) && !validReplayId(record.replayId)))
        ? previous : record;
      const merged = {...best,replayId:replay ?? best.replayId,detailAvailable:!!record.detailAvailable||!!previous?.detailAvailable};
      const prior = previous && deviceSources.get(previous);
      if (device.has(record) && !prior?.row.detailAvailable) {
        deviceSources.set(merged, { platform: account.platform, playerId: account.snapshot.playerId, row: record });
      } else if (prior) deviceSources.set(merged, prior);
      records.set(key,merged);
    }
    return {...account,observedAt:recent.observedAt,source:'combined_official_account',official:cloud.official,
      snapshot:{...recent.snapshot,matches:[...records.values()].sort((a,b)=>b.time-a.time).slice(0,1000)}};
  });
  return linked?merged:[...merged,cloud];
}
