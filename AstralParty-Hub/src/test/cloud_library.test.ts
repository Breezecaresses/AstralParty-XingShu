import assert from 'node:assert/strict';
import {cloudMatchesAccount,createLibraryMerger,homeCareer,homeLibraryQuery,localDetailArgs,matchingCloudDetail,mergeCloudLibrary} from '../shared/cloudLibrary.ts';
import type {LibraryAccount} from '../shared/gameLibrary.ts';
const local:LibraryAccount={platform:'STEAM_CN',role:'MAIN',observedAt:'2026-11-02T00:00:00Z',snapshot:{playerId:123,name:'旧资料',level:1,exp:0,heroes:[],skins:[],altArts:[],matches:[
  {time:10,heroId:102,mapId:2,rank:1,index:0,replayId:'10',version:'v',detailAvailable:true},
  {time:5,heroId:103,mapId:2,rank:1,index:1,replayId:'5',version:'v',detailAvailable:true}]}};
const cloud:LibraryAccount={...local,platform:'PHONE_CN',role:'CLOUD',source:'official_account',observedAt:'2026-11-03T00:00:00Z',snapshot:{...local.snapshot,name:'新资料',level:34,matches:[
  {time:20,heroId:104,mapId:2,rank:1,index:0,replayId:'20',version:'v',detailAvailable:true},
  {time:10,heroId:102,mapId:2,rank:1,index:1,replayId:'10',version:'v',detailAvailable:false}]}};
const result=mergeCloudLibrary([local],cloud);
assert.equal(result.length,1,'Same UID must not require a second phone-cloud account selection');
assert.equal(result[0].platform,'STEAM_CN');assert.equal(result[0].role,'MAIN','Manual binding stays local');
assert.equal(result[0].snapshot.name,'新资料');assert.equal(result[0].snapshot.level,34);
assert.deepEqual(result[0].snapshot.matches?.map(m=>m.time),[20,10,5]);
assert(result[0].snapshot.matches?.find(m=>m.time===10)?.detailAvailable,'Do not discard previously saved local details');
assert.equal(cloudMatchesAccount('123',local),true);
assert.equal(cloudMatchesAccount('456',local),false);
assert.equal(cloudMatchesAccount('123',{...local,platform:'STEAM_GLOBAL'}),false,'CN and global UID namespaces must remain separate');
assert.equal(mergeCloudLibrary([{...local,snapshot:{...local.snapshot,playerId:456}}],cloud).length,2);
assert.deepEqual(local.snapshot.matches?.map(m=>m.time),[10,5],'Merging does not mutate or delete local history');

const first = { ...local.snapshot.matches![0], replayId: '0123456789012345' };
const second = { ...first, replayId: '0123456789012346', rank: 2, detailAvailable: false };
const anonymous = { ...first, replayId: '', rank: 3 };
function mergedAccount(device: typeof first[], remote: typeof first[]) {
  return mergeCloudLibrary([{ ...local, snapshot: { ...local.snapshot, matches: device } }],
    { ...cloud, snapshot: { ...cloud.snapshot, matches: remote } })[0];
}
const together = (device: typeof first[], remote: typeof first[]) => mergedAccount(device, remote).snapshot.matches!;
const expected = { platform: local.platform, playerId: local.snapshot.playerId, time: first.time,
  heroId: first.heroId, mapId: first.mapId };
for (const replayId of ['', '0000000000000000', 'invalid']) {
  const legacy = { ...anonymous, replayId };
  assert.deepEqual(together([second], [legacy]), [{ ...second, detailAvailable: true }]);
  assert.deepEqual(together([legacy], [second]), [{ ...second, detailAvailable: true }]);
  assert.deepEqual(together([first, second], [legacy]), [first, second]);
  assert.deepEqual(together([legacy], [second, first]), [second, first]);
  assert.deepEqual(together([second], [legacy, first]), [second, first]);
  const account = mergedAccount([legacy], [second]);
  const selected = account.snapshot.matches![0];
  assert.deepEqual(localDetailArgs(account, selected), { ...expected, replayId: null });
  assert.equal(selected.replayId, second.replayId, 'the public replay link still uses the cloud ID');
  assert.equal(localDetailArgs({ ...account, platform: 'STEAM_GLOBAL' }, selected), undefined);
  assert.equal(localDetailArgs({ ...account, snapshot: { ...account.snapshot, playerId: 456 } }, selected), undefined);
  assert.equal(localDetailArgs(account, { ...selected }), undefined, 'stale selection after a snapshot change');
  const ambiguous = mergedAccount([legacy], [first, second]);
  for (const match of ambiguous.snapshot.matches!) {
    assert.deepEqual(localDetailArgs(ambiguous, match), { ...expected, replayId: match.replayId },
      'never route either replay through the ambiguous anonymous row');
  }
}
const moved = { ...first, time: first.time + 1, heroId: 104, mapId: 3, detailAvailable: false };
const oldWin = { ...first, mapId: 1 };
const team = { ...oldWin, mapId: 11, rank: 0, detailAvailable: false };
assert.deepEqual(together([oldWin], [team]), [{ ...team, detailAvailable: true }]);
assert.deepEqual(together([team], [oldWin]), [oldWin]);
assert.deepEqual(together([oldWin], [{ ...oldWin, rank: 0 }]), [oldWin]);
assert.deepEqual(together([team], [{ ...oldWin, mapId: 999 }]), [{ ...team, detailAvailable: true }]);
assert.deepEqual(together([{ ...oldWin, replayId: '' }], [{ ...oldWin, rank: 0 }]), [oldWin]);
assert.deepEqual(together([{ ...oldWin, rank: 0 }], [{ ...oldWin, replayId: '' }]), [oldWin]);
const corrected = mergedAccount([first], [moved]);
const updated = corrected.snapshot.matches![0];
assert.deepEqual(updated, { ...moved, detailAvailable: true });
assert.deepEqual(localDetailArgs(corrected, updated), { ...expected, replayId: first.replayId });
assert.equal(JSON.stringify(updated), JSON.stringify({ ...moved, detailAvailable: true }));
assert.deepEqual(localDetailArgs(local, local.snapshot.matches![0]), { ...expected, replayId: null });
assert.equal(matchingCloudDetail(first, [first], { ...first, playerId: 456 }, 123), null);
assert.equal(matchingCloudDetail(first, [first], { ...first, playerId: 123 }, 123)?.replayId, first.replayId);
assert.deepEqual(together([first], [{ ...first, index: 9, detailAvailable: false }]), [{ ...first, index: 9 }]);
assert.equal(matchingCloudDetail(first, [first, second], second), null);
assert.equal(matchingCloudDetail(first, [first, second], anonymous), null);
assert.equal(matchingCloudDetail(first, [first, second], first), first);
assert.equal(matchingCloudDetail(first, [first], anonymous), anonymous);

// A cloud correction can move the most recent row to an earlier time.
// The home card must consider all rows for the first linked channel only.
const service = { ...cloud, official: { inventory: [], career: { matches: 50, wins: 3, heroes: 0, adorns: 0, skins: 0 } },
  snapshot: { ...cloud.snapshot, matches: [{ ...moved, time: 4 }, second] } };
const primary = { ...local, snapshot: { ...local.snapshot, matches: [{ ...first, time: 50 }, anonymous] } };
const other = { ...local, platform: 'TAPTAP', snapshot: { ...local.snapshot, matches: [{ ...second, time: 99 }] } };
const international = { ...other, platform: 'STEAM_GLOBAL' };
const directory = [international, primary, other];
const card = homeCareer(directory, service, '123');
assert.equal(card?.last?.replayId, second.replayId);
assert.equal(card?.last?.time, 10);
assert.equal(homeCareer(directory, service, '124'), null);
assert.equal(homeCareer(directory, cloud, '123'), null);
for (const accounts of [directory, [other, primary], [international], []]) {
  const query = homeLibraryQuery('123');
  const linked = accounts.filter(row => query.firstOf.includes(row.platform)).slice(0, 1);
  assert.deepEqual(homeCareer(linked, service, query.uid), homeCareer(accounts, service, query.uid));
  const full = mergeCloudLibrary(accounts, service).find(row => row.official?.career)!;
  assert.deepEqual(homeCareer(accounts, service, '123'), { name: full.snapshot.name, matches: 50, wins: 3,
    last: [...full.snapshot.matches!].sort((a,b) => b.time - a.time)[0] });
}
const merge = createLibraryMerger();
const initial = merge(directory, service);
const different = merge([other, { ...primary, role: 'ALT' }], service);
assert.equal(different[0], initial[2]);
assert.equal(different[1].role, 'ALT');
assert.equal(different[1].snapshot.matches, initial[1].snapshot.matches, 'unchanged histories keep their local detail routing');
const correctedLocal = different[1].snapshot.matches!.find(m => m.replayId === first.replayId)!;
assert.equal(localDetailArgs(different[1], correctedLocal)?.time, 50);
const later = { ...primary, observedAt: '2026-11-04T00:00:00Z' };
const reversed = merge([later], service)[0];
assert.notEqual(reversed.snapshot.matches, different[1].snapshot.matches);
assert.equal(reversed.snapshot.matches![0].time, 50, 'freshness reversal recomputes the winner');
const gear = { ...later, snapshot: { ...later.snapshot, level: 71 } };
const synced = merge([gear], service)[0];
assert.equal(synced.snapshot.level, 71);
assert.equal(synced.snapshot.matches, reversed.snapshot.matches);
const detail = { ...gear, snapshot: { ...gear.snapshot, matches: gear.snapshot.matches.map(m => ({ ...m, detailAvailable: false })) } };
const detailMatches = merge([detail], service)[0].snapshot.matches;
assert.notEqual(detailMatches, synced.snapshot.matches);
assert.notEqual(merge([detail], { ...service })[0].snapshot.matches, detailMatches);

// A single downloaded settlement should not replace 999 unrelated rows.
const rows = Array.from({ length: 1000 }, (_, i) => ({
  ...first, detailAvailable: false, replayId: String(1234567890123456n + BigInt(i)), time: 2000 - i, index: i,
}));
const channel = { ...local, snapshot: { ...local.snapshot, matches: rows } };
// Neither sorting nor resolving a collision needs a row's version. Count
// copies of input records independently of the size of their other fields.
let copied = 0;
const instrument = (timeOffset: number) => rows.map(row => ({ ...row, time: row.time + timeOffset,
  get version() { copied++; return row.version; } }));
const manyLocal = { ...channel, snapshot: { ...channel.snapshot, matches: instrument(1) } };
const manyCloud = { ...service, snapshot: { ...service.snapshot, matches: instrument(0) } };
const recent = homeCareer([manyLocal], manyCloud, '123');
assert.equal(recent?.last?.time, 2000, 'resolve all corrections before selecting the newest');
assert.equal(copied, 1, 'home only copies the winning record');
copied = 0;
const all = mergeCloudLibrary([manyLocal], manyCloud)[0];
assert.equal(copied, 1000, 'a matching local and cloud pair produces only one display row');
assert.deepEqual(all.snapshot.matches![0], recent?.last);
assert.equal(localDetailArgs(all, all.snapshot.matches![0])?.time, 2001);
const remote = { ...service, snapshot: { ...service.snapshot, matches: [{ ...rows[12], time: 2100, mapId: 3 }] } };
const track = createLibraryMerger();
const beforeDetails = track([channel], remote)[0];
const original = beforeDetails.snapshot.matches!;
const downloaded = rows.slice();
downloaded[12] = { ...rows[12], detailAvailable: true };
const withDetails = { ...channel, snapshot: { ...channel.snapshot, matches: downloaded } };
const afterDetails = track([withDetails], remote)[0];
const updatedRows = afterDetails.snapshot.matches!;
assert.deepEqual(afterDetails, mergeCloudLibrary([withDetails], remote)[0]);
assert.equal(updatedRows.filter((item, i) => item === original[i]).length, 999);
assert.equal(original[0].detailAvailable, false);
assert.equal(updatedRows[0].time, 2100);
assert.equal(updatedRows[0].detailAvailable, true);
assert.equal(localDetailArgs(afterDetails, updatedRows[0])?.time, rows[12].time);
assert.equal(localDetailArgs(afterDetails, original[0]), undefined);
assert.deepEqual(track([channel], remote)[0], beforeDetails, 'removing a detail rechecks all contributing records');
const edited = downloaded.slice();
edited[12] = { ...downloaded[12], rank: 2, time: 2020, replayId: '9988776655443322' };
const correction = { ...channel, snapshot: { ...channel.snapshot, matches: edited } };
assert.deepEqual(track([correction], remote), mergeCloudLibrary([correction], remote), 'a correction is never a flags-only update');

// Two local rows can converge on one cloud replay. A newly available detail
// can move its local routing from the previous source to the other row.
const pair = [rows[0], { ...rows[0], time: 55 }];
const twins = { ...channel, snapshot: { ...channel.snapshot, matches: pair } };
const twinsBefore = track([twins], remote)[0];
const selectedRow = (a: LibraryAccount) => a.snapshot.matches!.find(item => item.replayId === rows[0].replayId)!;
assert.equal(localDetailArgs(twinsBefore, selectedRow(twinsBefore))?.time, 55);
const twinEdit = { ...channel, snapshot: { ...channel.snapshot, matches: [{ ...pair[0], detailAvailable: true }, pair[1]] } };
const twinsAfter = track([twinEdit], remote)[0];
assert.equal(localDetailArgs(twinsAfter, selectedRow(twinsAfter))?.time, 2000);
assert.deepEqual(twinsAfter, mergeCloudLibrary([twinEdit], remote)[0]);
const old = merge([detail], service)[0];
merge([detail], null);
assert.notEqual(merge([detail], service)[0], old, 'do not reuse a merged account after sign-out');
console.log('PASS: same-UID cloud routing, CN isolation, progress freshness, local-role and older-history preservation');
