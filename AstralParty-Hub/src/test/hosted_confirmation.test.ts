import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { errorCode, errorText } from '../xs/launcher/errorText.ts';
import {
  confirmHostedObserver, pollHostedObserverAuth, hostedActionConfirmed, hostedAuthStep, needsSeparateAck,
  fetchCloudSpectatorStatus, listMyHostedObservers, readHostedObservers, removeHostedObserver, type HostedObserverItem,
} from '../services/cloudManagedAccountProvider.ts';

const source = (name: string) => readFileSync(new URL('../' + name, import.meta.url), 'utf8');
const read = (file: string) => source('xs/launcher/' + file + '.tsx');
const view = read('tools/spectator/HostedObserverPanel');
// The panel and the hands guide share one copy of the sign-in and its checks.
const auth = source('xs/launcher/hands/useHostedAuth.ts');
const guide = read('hands/HostAlt');
const rust = source('../src-tauri/src/hosted_spectator.rs');
const commands = source('../src-tauri/src/lib.rs');
const poll = rust.slice(rust.indexOf('pub async fn hosted_observer_poll_auth'), rust.indexOf('pub async fn hosted_observer_confirm'));
assert.ok(poll.length > 10 && !poll.includes('/hosted-observers/enroll'));
assert.ok(commands.includes('hosted_spectator::hosted_observer_confirm'));
assert.ok(commands.includes('hosted_spectator::hosted_observer_has_history'));
assert.ok(auth.includes('confirmHostedObserver(') && view.includes('查看托管的小号'));
for (const screen of [view, guide]) {
  assert.ok(screen.includes('useHostedAuth({') && !/HostedObserver(Auth|NativeAuth|QrAuth)\(|confirmHostedObserver\(/.test(screen), 'no screen signs in or confirms on its own');
  assert.ok(screen.includes('agreement.clauses.map(') && screen.includes('auth.agree('), 'the terms are shown and ticked');
  assert.ok(screen.includes('requireAck') && screen.includes('isMain') && screen.includes('allowConfirm'));
}
// The service answers "opened" as soon as the sign-in page is open, while the player is still typing
// the phone number. Only a real ending may stop the sign-in, also for stages added later.
for (const status of ['pending', 'opened', 'scanned', 'waiting', 'a_later_stage']) assert.equal(hostedAuthStep(status), 'wait', status);
for (const status of ['expired', 'superseded', 'failed']) assert.equal(hostedAuthStep(status), 'stop', status);
assert.equal(hostedAuthStep('confirm'), 'confirm');
assert.ok(auth.includes('hostedAuthStep(result.status)') && !auth.includes("result.status === 'pending'"));
assert.ok(rust.includes('"HOSTED_MAIN_ACCOUNT"') && auth.includes("'HOSTED_MAIN_ACCOUNT'"), 'a main account stops at once');
assert.equal(errorCode({ code: 'HOSTED_MAIN_ACCOUNT' }), 'HOSTED_MAIN_ACCOUNT');
// Consent, the main account and an unknown UID are each checked before anything is hosted.
assert.ok(auth.includes('if (!agreed ||') && auth.includes('agreementAccepted: true'));
assert.match(auth, /allowConfirm = agreed && !confirming && !held && !isMain && !!approvalUid && \(!requireAck \|\| checked\)/);
assert.ok(auth.includes('uid === ownerMainUid || uid === String(boundId)'));
for (const text of [view, auth, guide]) assert.ok(!text.includes('err instanceof Error') && !text.includes('自动将其纳入'));
assert.match(errorText({code:'HOSTED_SPECTATOR_AUTH', message:'请先登录。'}, true), /登录/);
for (const file of ['account/GameAccountsPage', 'data/AccountBar', 'data/LibraryGate']) {
  const page = read(file);
  assert.match(page, /隐身[^。]*(掉线|下线)/, file);
  assert.match(page, /invisible[^.]*disconnect/i, file);
}
assert.match(read('account/GameAccountsPage'), /首次验证[^。]*(掉线|下线)/);
assert.doesNotMatch(read('account/GameAccountsPage'), /记录仅保存在这台电脑上/);

const listed = (data: unknown[]) => readHostedObservers(data as HostedObserverItem[]);
for (const rows of [[null], [{}], [{ uid: '0000' }], [{ uid: 'bad' }],
  [{ uid: '003002' }, { uid: 3002 }], [{ uid: 3002, nick: {} }], [{ uid: 3002, paused: 'false' }]]) {
  assert.equal(listed(rows), null, 'reject malformed or ambiguous hosted lists');
}
assert.deepEqual(listed([]), []);
assert.equal(listed([{ uid: 3002, state: 'paused', paused: false }])?.[0].paused, true);
assert.equal(listed([{ uid: '3002', state: 'yielded' }])?.[0].yielded, true);
assert.equal(listed([{ uid: '3002', state: 'watching' }])?.[0].watching, true);
assert.equal(listed([{ uid: '3002', status: 'idle' }])?.[0].state, 'idle');
for (const screen of [view, guide]) {
  assert.match(screen, /首次验证[^。]*掉线/);
  assert.match(screen, /[Vv]erification may disconnect/);
}
assert.equal(needsSeparateAck('3001', '3002'), false);
assert.equal(needsSeparateAck(undefined, '3002'), true, 'no known main to compare');
assert.equal(needsSeparateAck('3001', null), true);
for (const reply of [{}, {ok: true}, {ok: true, yielded: false}, {ok: false, yielded: true}, {yielded: true, observer:{uid:'99'}}]) {
  assert.equal(hostedActionConfirmed('yield', reply, '3002'), false);
}
assert.equal(hostedActionConfirmed('yield', {ok: true, yielded: true}, '3002'), true);
assert.equal(hostedActionConfirmed('yield', {ok: true, observer:{uid:3002,yielded:true}}, '3002'), true);
assert.equal(hostedActionConfirmed('yield', {ok:true, yielded:true, observer:{uid:3002,yielded:false}}, '3002'), false);
assert.equal(hostedActionConfirmed('pause', {ok:true, observer:{uid:'3002',paused:false}}, '3002'), false);
assert.equal(hostedActionConfirmed('pause', {ok:true, observer:{uid:'3002',state:'idle'}}, '3002'), false);
assert.equal(hostedActionConfirmed('resume', {ok:true, observer:{uid:'3002',state:'paused',paused:false}}, '3002'), false);
assert.equal(hostedActionConfirmed('resume', {ok:true, observer:{uid:'3002',paused:false}}, '3002'), true);
assert.equal(hostedActionConfirmed('remove', {ok:true, removed:false}, '3002'), false);
assert.equal(hostedActionConfirmed('remove', {removed:true, uid:3002}, '3002'), true);
assert.equal(hostedActionConfirmed('remove', {ok:true, uid:'99'}, '3002'), false);
assert.doesNotMatch(view, /现在可安心登录游玩|加密凭据已立即销毁/);
assert.match(view, /setListError/);
// Lazy-connected observers report alive: false while idle/ended; neither usePool nor the panel may flag them unavailable.
const poolHook = source('xs/launcher/hands/usePool.ts');
assert.ok(poolHook.includes('isHostedObserverUsable(one)') && poolHook.includes('one.yielded'), 'usePool handles lazy-idle and yielded observers');
assert.ok(!poolHook.includes('one.alive !== false && !['), 'usePool must not reject idle/ended observers for alive:false');
const idleIdx = view.indexOf("['idle', 'ended', 'ready', 'available'].includes(item.state)");
const deadIdx = view.indexOf('if (item.alive === false)');
assert.ok(idleIdx > 0 && deadIdx > idleIdx, 'HostedObserverPanel classifies idle/ended as standby before checking alive === false');

// Exercise the actual Tauri client boundary without a network or channel login.
const calls: { command: string; args: Record<string, unknown> }[] = [];
Object.assign(globalThis, { window: { __TAURI_INTERNALS__: {
  invoke: async (command: string, args: Record<string, unknown>) => {
    calls.push({ command, args });
    return command === 'hosted_observer_poll_auth'
      ? { status: 'confirm', uid: '3002', nick: '小号' }
      : { status: 'succeeded', enrolled: true };
  },
} } });
const pending = await pollHostedObserverAuth('attempt');
assert.equal(pending.status, 'confirm');
assert.equal(calls.length, 1);
assert.equal(calls[0].command, 'hosted_observer_poll_auth');
await confirmHostedObserver('attempt', '3002', '3001', false);
assert.equal(calls[1].command, 'hosted_observer_confirm');
assert.equal(calls[1].args.attemptId, 'attempt');
assert.equal(calls[1].args.confirmedUid, '3002');
assert.equal(calls[1].args.ownerMainUid, '3001');
assert.ok(!('observerAuthToken' in calls[1].args));
// A quick switch back to cloud mode may occur while the first IPC call is outstanding.
const requests = (name: string) => calls.filter(({ command }) => command === name).length;
await Promise.all([
  fetchCloudSpectatorStatus('3001'), fetchCloudSpectatorStatus('3001'),
  listMyHostedObservers('3001'), listMyHostedObservers('3001'),
  listMyHostedObservers('3002'),
]);
assert.equal(requests('cloud_spectator_status'), 1);
assert.equal(requests('hosted_observers_list'), 2, 'different owners never share a response');
await fetchCloudSpectatorStatus('3001');
assert.equal(requests('cloud_spectator_status'), 2, 'completed reads are never cached');

let finish: () => void = () => {};
const wait = new Promise<void>((done) => { finish = done; });
let reads = 0;
Object.assign(Reflect.get(globalThis.window, '__TAURI_INTERNALS__'), {
  invoke: async (name: string) => {
    if (name === 'hosted_observer_remove') return { ok: true, removed: true };
    if (++reads === 1) await wait;
    return { observers: [] };
  },
});
const beforeRemoval = listMyHostedObservers('3001');
await removeHostedObserver('3002', '3001');
const afterRemoval = listMyHostedObservers('3001');
assert.equal(reads, 2, 'refresh after removal must not reuse the previous list');
finish();
await Promise.all([beforeRemoval, afterRemoval]);
console.log('hosted account confirmation and login disclosures passed');
