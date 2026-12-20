import assert from 'node:assert/strict';
import {cloudMatchesAccount,localDetailArgs,matchingCloudDetail,mergeCloudLibrary} from '../shared/cloudLibrary.ts';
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
console.log('PASS: same-UID cloud routing, CN isolation, progress freshness, local-role and older-history preservation');
