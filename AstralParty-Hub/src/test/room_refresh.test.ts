import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import * as templates from '../pages/room/roomTemplateData.ts';
import { sameSnapshot } from '../shared/serialRefresh.ts';

// 直接跑页面的 hook。手动完成 IPC、触发已有轮询和定时器，不连游戏或官方大厅。
const source = (file: string) => readFileSync(new URL('../xs/launcher/tools/' + file, import.meta.url), 'utf8');
const hook = source('useRoom.ts');
const page = source('RoomPage.tsx');
const code = [
  hook.slice(hook.indexOf('export interface RoomPlayer')).replace(/^export /gm, ''),
  page.slice(page.indexOf('function useSaid'), page.indexOf('type Ask =')),
  page.slice(page.indexOf('type Unreported'), page.indexOf('function Seat')),
].join('\n');
assert.match(page, /useRoom\(installationId, String\(launch\.account\?\.uid/);
assert.match(page, /<ConfirmButton\s+key=\{room\.roomKey\}\s+steady/);
assert.ok(page.includes('key={`${room.roomKey}:${player.playerId}`}'));

type Call = { name: string; args: any; resolve: (value: any) => void; reject: (error: unknown) => void };
const calls: Call[] = [];
function invoke(name: string, args: any) {
  if (name === 'account_room_catalog') return Promise.resolve({});
  return new Promise((resolve, reject) => calls.push({ name, args, resolve, reject }));
}
function take(name: string) {
  const index = calls.findIndex(call => call.name === name);
  assert.notEqual(index, -1, 'Expected ' + name);
  return calls.splice(index, 1)[0];
}
const timers = new Map<number, { run: () => void; delay: number }>();
let timer = 0;
let now = 0;
const window = {
  setTimeout(run: () => void, delay: number) { timers.set(++timer, { run, delay }); return timer; },
  clearTimeout(id: number) { timers.delete(id); },
};
function fire(delay: number) {
  const scheduled = [...timers].filter(([, task]) => task.delay === delay);
  assert.equal(scheduled.length, 1);
  const [id, task] = scheduled[0];
  timers.delete(id);
  task.run();
}
let poll: (current: () => boolean) => Promise<void>;
let polls = 0;
const refreshes: number[] = [];
const slots: any[] = [];
let slot = 0;
const effects: (() => void)[] = [];
const cleanups = new Set<{ current?: () => void }>();
const useRef = (current: any) => slots[slot++] ??= { current };
function useState(initial: any) {
  const index = slot++;
  if (!(index in slots)) slots[index] = typeof initial === 'function' ? initial() : initial;
  return [slots[index], (next: any) => { slots[index] = typeof next === 'function' ? next(slots[index]) : next; }];
}
function useMemo(make: () => any, deps: any[]) {
  const index = slot++;
  const previous = slots[index];
  if (!previous || deps.some((item, i) => !Object.is(item, previous.deps[i]))) slots[index] = { deps, value: make() };
  return slots[index].value;
}
function useEffect(run: () => unknown, deps: any[]) {
  const cleanup = useRef(undefined);
  cleanups.add(cleanup);
  useMemo(() => effects.push(() => { cleanup.current?.(); cleanup.current = run(); }), deps);
}
function unmount() {
  for (const effect of cleanups) effect.current?.();
  cleanups.clear();
  slots.length = 0;
}
let season: number[] = [];
const hooks = runInNewContext(stripTypeScriptTypes(code) + '\n({useRoom, useAsk, useChanges, useSaid})', {
  ...templates, inExtremeSeason: (mapId: number) => season.includes(mapId), window, invoke, sameSnapshot, Date: { now: () => now }, isTauriRuntime: () => true,
  useState, useMemo, useRef, useEffect, useLayoutEffect: useEffect,
  useCallback: (fn: any, deps: any[]) => useMemo(() => fn, deps),
  serialRefresh(load: typeof poll, interval: number) {
    assert.equal(interval, 1200);
    poll = load;
    polls++;
    return { stop() {}, refresh(delay: number) { refreshes.push(delay); } };
  },
});
let uid = 'A', directory = 'game', zh = true;
function render() {
  slot = 0;
  const room = hooks.useRoom(directory, uid, zh);
  const ask = hooks.useAsk(room);
  const said = hooks.useSaid(room);
  const changes = hooks.useChanges(room, room.isHost);
  for (const effect of effects.splice(0)) effect();
  return { ...room, ...changes, ask, said };
}
async function settle() {
  await new Promise(resolve => setImmediate(resolve));
  render();
  render();
  return render();
}
const lobby = 'account_room_lobby', search = 'account_room_search';
const state = 'in_game_room_state';
const idle = { connected: true, matchState: 'LOBBY', inRoom: false };
const draft = templates.createDefaultOfficialDraft();
const host = { ...idle, inRoom: true, snapshot: {
  inRoom: true, isHost: true, roomId: 100, roomPwd: '', mode: draft.modeId, mapId: draft.mapId,
  difficulty: draft.difficulty, upgradePlan: draft.upgradePlan, timePlan: draft.timePlan, players: [],
} };
const received = (requestId: string, ok = true) => ({ requestId, ok, roomId: 100, errId: ok ? 0 : 10015 });
async function read(next: object, current = true) {
  const result = poll(() => current);
  take(state).resolve(next);
  await result;
  return settle();
}

let room = await settle();
const first = take(lobby);
room.setDraft({ ...room.draft, roomName: 'keep' });
void room.reloadLobby();
void room.find('123');
void room.find('123');
const oldFind = take(search);
assert.equal(calls.length, 0, 'same lobby and search requests coalesce');
uid = 'B';
room = await settle();
const second = take(lobby);
assert.equal(room.draft.roomName, 'keep');
assert.equal(room.lobbyReady, false);
assert.equal(room.busy, '');
assert.equal(room.search, null);
void room.find('456');
const mine = take(search);
oldFind.reject('A failed');
first.resolve({ rooms: [{ roomId: 'old' }] });
room = await settle();
assert.equal(room.busy, 'search');
assert.equal(room.search, null);
assert.equal(room.lobbyLoading, true);
assert.equal(room.lobbyReady, false);
second.resolve({ rooms: [{ roomId: 'B' }] });
mine.resolve({ found: true });
room = await settle();
assert.equal(room.search.roomId, '456');
assert.equal(room.lobbyRooms[0].roomId, 'B');
void room.reloadLobby();
room = await settle();
assert.ok(room.lobbyReady && room.lobbyLoading, 'manual refresh keeps the list');
const reload = take(lobby);
room.setLobbyMode(1);
room = await settle();
const otherMode = take(lobby);
assert.equal(room.lobbyReady, false);
room.setLobbyMode(4);
room = await settle();
assert.equal(calls.length, 0);
otherMode.resolve({ rooms: [{ roomId: 'wrong mode' }] });
reload.reject('busy');
room = await settle();
assert.equal(room.lobbyError, 'busy');
assert.equal(room.lobbyReady, false);
void room.find('789');
void room.reloadLobby();
uid = '';
room = await settle();
take(search).resolve({ found: true });
take(lobby).reject('logged out');
room = await settle();
assert.equal(room.search, null);
assert.equal(room.lobbyError, '');
assert.equal(room.busy, '');
assert.ok(!room.lobbyLoading && !room.lobbyReady);

room = await read({ ...host, lastResult: received('previous') });
assert.equal(room.said, null);
room.setDraft({ ...room.draft, speedType: 1 });
room = await settle();
room.ask.ask('modify', () => room.track(room.modify));
const modify = take('in_game_room_modify');
room = await read({ ...host, lastResult: received('ours') });
room = await read({ ...host, lastResult: received('foreign', false) });
assert.equal(room.ask.doing, 'modify');
assert.equal(room.said, null);
modify.resolve('ours');
room = await settle();
assert.equal(room.ask.doing, '');
assert.equal(room.speed, 1, 'early answer confirms the submitted rules even with an unchanged snapshot');
assert.equal(room.said.text, '游戏已执行此操作。');
fire(8000);
room = await settle();
assert.equal(room.said, null);
room.ask.ask('start', room.start);
take('in_game_room_start').resolve('start');
room = await settle();
const sentNotice = room.said;
zh = false;
room = await read({ ...host, lastResult: received('other') });
assert.equal(polls, 1);
assert.equal(room.ask.doing, 'start');
assert.equal(room.said, sentNotice);
room = await read({ ...idle, lastResult: received('start', false) }, false);
assert.equal(room.ask.doing, '');
assert.ok(room.inRoom && room.said.bad && room.said.modeClosed);
assert.match(room.said.text, /refused/);
room.ask.ask('start', room.start);
take('in_game_room_start').resolve('timeout');
room = await settle();
fire(12000);
room = await read({ ...host, lastResult: received('timeout', false) });
assert.equal(room.ask.doing, '');
assert.equal(room.answer, null);
room.ask.ask('exit', room.exit);
take('in_game_room_exit').resolve('exit');
room = await read({ ...idle, lastResult: received('exit') });
assert.equal(room.ask.doing, '');
assert.equal(room.inRoom, false);
assert.deepEqual(refreshes, [350, 350, 350, 350]);
room.ask.ask('create', () => room.track(room.create));
const create = take('in_game_room_create');
directory = 'another';
room = await settle();
create.resolve('late');
room = await read({ ...host, lastResult: received('late') });
assert.equal(room.ask.doing, '');
assert.equal(room.speed, 0);
assert.equal(room.said, null);
assert.equal(polls, 2);
assert.equal(timers.size, 0);
room.ask.ask('start', room.start);
const start = take('in_game_room_start');
room = await read({ ...idle, matchState: 'PLAYING', lastResult: received('running') });
start.resolve('running');
room = await settle();
assert.equal(room.answer.requestId, 'running');
assert.equal(room.ask.doing, '');
room = await read(host);
room.ask.ask('start', room.start);
take('in_game_room_start').resolve('gone');
room = await settle();
assert.equal(room.ask.doing, 'start');
room = await read({ ...idle, connected: false, matchState: 'OFFLINE' });
assert.equal(room.ask.doing, '');
room = await read({ ...host, lastResult: received('gone', false) });
assert.equal(room.answer, null);
assert.equal(room.said, null, 'the old room notice is cleared on disconnect');
assert.equal(timers.size, 0);

async function submitSpeed(speedType: number) {
  room.setDraft({ ...room.draft, speedType });
  room = await settle();
  room.ask.ask('modify', () => room.track(room.modify));
  return take('in_game_room_modify');
}
const secondRoom = { ...host, snapshot: { ...host.snapshot, roomId: 200 } };
const originalKey = room.roomKey;
room.setDraft({ ...room.draft, roomLabel: 1 });
room = await settle();
(await submitSpeed(1)).resolve('speed-one');
room = await read({ ...host, lastResult: received('speed-one') });
assert.equal(room.speed, 1);
assert.equal(room.roomLabelName, '完成任务');
(await submitSpeed(2)).resolve('speed-two');
room = await settle();
unmount();
now += 5_000;
room = await settle();
assert.equal(room.ask.doing, 'modify');
assert.equal([...timers.values()].find(t => t.delay === 7_000)?.delay, 7_000, 'navigation does not renew the deadline');
assert.equal(calls.length, 0, 'returning never resends the command');
room = await read({ ...host, lastResult: received('unrelated') });
assert.equal(room.ask.doing, 'modify');
room = await read({ ...host, lastResult: received('speed-two') });
assert.equal(room.speed, 2, 'a successful reply after navigation updates the invite');
assert.equal(room.draft.speedType, 2);
assert.equal(room.ask.doing, '');

const inFlight = await submitSpeed(1);
room = await read({ ...host, lastResult: received('before-id') });
unmount();
inFlight.resolve('before-id');
room = await settle();
room = await read({ ...host, lastResult: received('different') });
room = await settle(); // 回来第一帧核对房间后，发送的 Promise 才接着完成。
assert.equal(room.speed, 1, 'a reply arriving before its command number survives navigation');
assert.equal(calls.length, 0);

(await submitSpeed(2)).resolve('expired');
room = await settle();
unmount();
now += 12_001;
room = await settle();
room = await read({ ...host, lastResult: received('expired') });
assert.equal(room.answer, null);
assert.equal(room.ask.doing, '');
assert.equal(room.speed, 1, 'expired replies are never consumed after navigation');

(await submitSpeed(2)).resolve('old');
room = await settle();
room = await read({ ...secondRoom, lastResult: { ...received('old'), roomId: 0 } });
assert.notEqual(room.roomKey, originalKey);
assert.equal(room.ask.doing, '');
assert.equal(room.speed, 0, 'a reply without a room number cannot confirm another room');
assert.equal(room.roomLabelName, '', 'the previous room label is not copied into an unverified invite');
assert.equal(room.said, null);
room = await read({ ...secondRoom, snapshot: { ...secondRoom.snapshot, roomLabel: 1 } });
assert.equal(room.roomLabelName, '完成任务', 'a game-reported label is still accepted');
room = await read(host);
const oldSend = await submitSpeed(2);
room = await read(secondRoom);
assert.equal(room.ask.doing, '', 'the new room can act even if the old IPC is still running');
room.ask.ask('start', room.start);
const newSend = take('in_game_room_start');
oldSend.resolve('old-send');
room = await settle();
assert.equal(room.ask.doing, 'start');
newSend.resolve('new-send');
room = await read({ ...secondRoom, lastResult: received('old-send', false) });
assert.equal(room.ask.doing, 'start');
room = await read({ ...secondRoom, lastResult: { ...received('new-send'), roomId: 200 } });
assert.equal(room.answer.requestId, 'new-send');

room = await read({ ...host, playerId: 101, platformId: 'STEAM_CN' });
const firstPlayer = room.roomKey;
(await submitSpeed(2)).resolve('player-101');
room = await settle();
unmount();
room = await settle();
room = await read({ ...host, playerId: 102, platformId: 'STEAM_CN', lastResult: received('player-101') });
assert.notEqual(room.roomKey, firstPlayer);
assert.equal(room.speed, 0);
assert.equal(room.said, null);
assert.equal(room.ask.doing, '');
(await submitSpeed(2)).resolve('other-folder');
room = await settle();
unmount();
directory = 'third';
room = await settle();
room = await read({ ...host, playerId: 102, platformId: 'STEAM_CN', lastResult: received('other-folder') });
assert.equal(room.answer, null);
assert.equal(room.speed, 0);

const refused = await submitSpeed(2);
unmount();
refused.reject('old room error');
room = await settle();
room = await read(secondRoom);
room = await settle();
assert.equal(room.ask.doing, '');
assert.equal(room.said, null, 'a send failure while away cannot appear in the next room');

room = await read(idle);
room.setDraft({ ...room.draft, speedType: 2 });
room = await settle();
room.ask.ask('create', () => room.track(room.create));
take('in_game_room_create').resolve('no-room-yet');
room = await settle();
room = await read({ ...idle, lastResult: { ...received('no-room-yet'), roomId: 0 } });
room = await read(host);
assert.equal(room.speed, 2, 'normal in-page creation still accepts an early reply without a room number');
room = await read(idle);
room.ask.ask('create', () => room.track(room.create));
take('in_game_room_create').resolve('unknown-room');
room = await settle();
unmount();
room = await settle();
room = await read({ ...secondRoom, lastResult: { ...received('unknown-room'), roomId: 0 } });
assert.equal(room.speed, 0, 'unverified room after navigation must not inherit the submitted speed');

room = await read(idle);
room.setDraft({ ...room.draft, roomName: 'mine', password: 'mine' });
room = await settle();
const guest = { ...host.snapshot, isHost: false, name: 'guest', roomPwd: 'guest' };
room = await read({ ...host, snapshot: guest });
room = await read({ ...host, snapshot: { ...guest, name: 'renamed', roomPwd: 'updated' } });
room = await read(idle);
assert.equal(room.draft.roomName, 'mine');
assert.equal(room.draft.password, 'mine');

// The native boundary supplies zero/false for missing fields, even on old plugins.
const signedLobby = { ...idle, playerId: 301, platformId: 'STEAM_CN' };
const nativeRoom = { ...signedLobby, inRoom: true, snapshot: {
  ...host.snapshot, mapId: 82015, roomLabel: 0, speedType: 0, skipStory: false,
} };
room = await read(nativeRoom);
assert.equal(room.speed, 0);
assert.equal(room.roomLabelName, '');
room.setDraft({ ...room.draft, roomLabel: 1, skipStory: true });
room = await settle();
(await submitSpeed(1)).resolve('confirmed');
room = await settle();
room = await read({ ...nativeRoom, lastResult: received('confirmed') });
assert.equal(room.speed, 1);
assert.equal(room.roomLabelName, '完成任务', 'default zero cannot erase the confirmed invite label');
assert.equal(room.draft.skipStory, true);
assert.equal(room.changed, false);
const explicit = { ...nativeRoom, snapshot: { ...nativeRoom.snapshot, speedType: 2, roomLabel: 2 } };
room = await read(explicit);
assert.equal(room.speed, 2);
assert.equal(room.draft.speedType, 2);
assert.equal(room.draft.roomLabel, 2);
assert.equal(room.roomLabelName, '快速通关');
assert.equal(room.changed, false, 'new positive game reports update the unedited form and invite together');
room.setDraft({ ...room.draft, roomLabel: 1 });
room = await settle();
(await submitSpeed(1)).resolve('before-snapshot');
room = await settle();
room = await read({ ...explicit, lastResult: received('before-snapshot') });
assert.equal(room.speed, 1);
assert.equal(room.roomLabelName, '完成任务', 'unchanged old snapshot cannot undo a new acknowledgment');
assert.equal(room.changed, false);

room.ask.ask('start', room.start);
take('in_game_room_start').resolve('refused-on-return');
room = await settle();
unmount();
room = await settle();
room = await read({ ...nativeRoom, lastResult: received('refused-on-return', false) });
assert.ok(room.said?.bad && room.said.modeClosed, 'automatic form initialization must not clear a refusal');
room = await read({ ...nativeRoom, snapshot: { ...nativeRoom.snapshot, difficulty: 1 } });
assert.equal(room.draft.difficulty, 1);
assert.ok(room.said?.bad, 'subsequent automatic sync preserves the failure too');
room.setDraft({ ...room.draft, difficulty: 2 });
room = await settle();
assert.equal(room.said, null, 'a real user edit dismisses the refusal');

// 极限：游戏报了哪张图开着，那张图才能选；换到没有的图按疯狂发；极限房改别的规则仍是极限。
{
  const open = { ...idle, snapshot: { inRoom: false, roomId: 0, mode: 0, mapId: 0, difficulty: 0, players: [], extremeMaps: [82012] } };
  room = await read(open);
  room.setDraft({ ...room.draft, modeId: 4, mapId: 82012, difficulty: 4 });
  room = await settle();
  assert.equal(room.extremeOpen, true);
  assert.equal(room.draft.difficulty, 4);
  room.setDraft((previous: typeof draft) => ({ ...previous, mapId: 82017 }));
  room = await settle();
  assert.equal(room.extremeOpen, false);
  assert.equal(room.draft.difficulty, 3, 'a map without it falls back to the highest it has');
  void room.create();
  const plain = take('in_game_room_create');
  plain.resolve('no-extreme');
  assert.equal(plain.args.request.difficulty, 3);
  room = await settle();
  room = await read({ ...open, lastResult: { ...received('no-extreme', false), roomId: 0 } });
  room.setDraft((previous: typeof draft) => ({ ...previous, mapId: 82012 }));
  room = await settle();
  assert.equal(room.draft.difficulty, 3, 'extreme does not come back by itself');

  const extremeRoom = { ...host, snapshot: { ...host.snapshot, roomId: 104, mapId: 82012, difficulty: 4, extremeMaps: [] } };
  room = await read(extremeRoom);
  room = await settle();
  assert.equal(room.draft.difficulty, 4, 'a room that is one stays one after the event ends');
  assert.equal(room.changed, false);
  assert.equal(room.invite.difficultyName, '极限');
  room.setDraft({ ...room.draft, password: '1' });
  room = await settle();
  void room.modify();
  const change = take('in_game_room_modify');
  change.resolve('keeps-extreme');
  assert.equal(change.args.request.difficulty, 4);
  room = await settle();
  room = await read({ ...extremeRoom, lastResult: { ...received('keeps-extreme'), roomId: 104 } });
  // 换到没有极限的图并应用以后，游戏里再改难度、换回来，单子都跟着房间，不会自己变回极限。
  room.setDraft({ ...room.draft, mapId: 82017 });
  room = await settle();
  assert.equal(room.changed, true);
  void room.track(room.modify);
  const moved = take('in_game_room_modify');
  moved.resolve('leaves-extreme');
  assert.equal(moved.args.request.difficulty, 3);
  room = await settle();
  const at = (mapId: number, difficulty: number) => ({ ...extremeRoom, snapshot: { ...extremeRoom.snapshot, roomPwd: '1', mapId, difficulty, extremeMaps: [82012] } });
  room = await read({ ...at(82017, 3), lastResult: { ...received('leaves-extreme'), roomId: 104 } });
  assert.equal(room.changed, false);
  room = await read(at(82017, 1));
  assert.deepEqual([room.draft.difficulty, room.changed], [1, false]);
  room = await read(at(82012, 1));
  assert.deepEqual([room.draft.difficulty, room.changed], [1, false]);
  room = await read({ ...idle });

  // 没开游戏也能先选极限；登录过程中不丢，进了大厅以后听游戏的。
  season = [82012];
  const offline = { connected: false, matchState: 'OFFLINE', inRoom: false };
  const pick = async (next: object) => { room.setDraft((previous: typeof draft) => ({ ...previous, ...next })); room = await settle(); return [room.extremeOpen, room.draft.difficulty]; };
  room = await read(offline);
  assert.deepEqual(await pick({ mapId: 82012, difficulty: 4 }), [true, 4]);
  assert.equal(room.extremeReported, false);
  assert.deepEqual(await pick({ mapId: 82017 }), [false, 3]);
  assert.deepEqual(await pick({ mapId: 82012 }), [true, 3], 'nor without the game');
  await pick({ difficulty: 4 });
  room = await read({ ...offline, connected: true, matchState: 'MAIN_MENU' });
  assert.equal(room.draft.difficulty, 4);
  room = await read({ ...idle });
  assert.equal(room.draft.difficulty, 4, 'the lobby has not said anything yet');
  room = await read(open);
  assert.deepEqual([room.draft.difficulty, room.extremeReported], [4, true]);
  room = await read({ ...open, snapshot: { ...open.snapshot, extremeMaps: [] } });
  assert.deepEqual([room.extremeOpen, room.draft.difficulty], [false, 3], 'the game knows better');
  // 开放期没写进启动器的图：游戏报过就能选，断线时单子不动。
  season = [];
  room = await read(open);
  await pick({ difficulty: 4 });
  room = await read(offline);
  room = await read(open);
  assert.equal(room.draft.difficulty, 4);
  room = await read({ ...idle });
}

let creations = 0;
async function createThenLeave(delay = 500, start: object = signedLobby, resultId = 100) {
  const id = 'created-' + (++creations);
  room = await read(start);
  room.setDraft({ ...room.draft, mapId: 82015, roomLabel: 1, speedType: 1, skipStory: true });
  room = await settle();
  room.ask.ask('create', () => room.track(room.create));
  take('in_game_room_create').resolve(id);
  room = await settle();
  room = await read({ ...start, lastResult: { ...received(id), roomId: resultId } });
  assert.ok(room.answer?.ok);
  unmount();
  now += delay;
  room = await settle();
  assert.equal(room.ask.doing, '');
  assert.equal(calls.length, 0, 'return to an acknowledged creation never resends it');
}
await createThenLeave();
room = await read(signedLobby);
room = await read(nativeRoom);
assert.equal(room.speed, 1, 'a confirmed creation with a known room number survives navigation');
assert.equal(room.draft.speedType, 1);
assert.equal(room.roomLabelName, '完成任务');
assert.equal(room.draft.skipStory, true);
for (const other of [
  { ...nativeRoom, playerId: 302 }, { ...nativeRoom, playerId: null },
  { ...nativeRoom, platformId: 'TAPTAP' },
  { ...nativeRoom, snapshot: { ...nativeRoom.snapshot, roomId: 200 } },
  { ...nativeRoom, snapshot: { ...nativeRoom.snapshot, isHost: false } },
]) {
  await createThenLeave();
  room = await read(other);
  assert.equal(room.speed, 0, 'unknown or mismatched recipient cannot inherit confirmed rules');
  assert.equal(room.roomLabelName, '');
}
await createThenLeave(12_000);
room = await read(nativeRoom);
assert.equal(room.speed, 0, 'departure never extends the original confirmation deadline');
await createThenLeave(500, idle);
room = await read(nativeRoom);
assert.equal(room.speed, 0, 'no verified original player');
await createThenLeave(500, signedLobby, 0);
room = await read(nativeRoom);
assert.equal(room.speed, 0, 'no verified original room');
room = await read(signedLobby);
room.ask.ask('create', () => room.track(room.create));
take('in_game_room_create').resolve('unverified-player');
room = await settle();
unmount();
room = await settle();
room = await read({ ...nativeRoom, playerId: null, lastResult: received('unverified-player') });
assert.equal(room.answer, null, 'a pending creation also needs a verified player after navigation');
assert.equal(room.speed, 0);
await createThenLeave();
directory = 'fourth';
room = await settle();
room = await read(nativeRoom);
assert.equal(room.speed, 0, 'no carry across different game installations');
directory = '';
room = await settle();
await createThenLeave();
room = await read(nativeRoom);
assert.equal(room.speed, 0, 'missing installation cannot authorize a navigation handoff');
unmount();

// A temporarily empty player field does not prove a switch or authorize an old receipt.
directory = 'identity';
room = await settle();
const unidentified = { ...nativeRoom, playerId: null };
const otherPlayer = { ...nativeRoom, playerId: 302 };
room = await read(nativeRoom);
room.setDraft({ ...room.draft, roomName: 'private', password: 'mine', roomLabel: 1 });
room.setFillBots(true);
room = await settle();
(await submitSpeed(1)).resolve('same-owner');
room = await settle();
room = await read({ ...unidentified, lastResult: received('same-owner') });
assert.equal(room.answer, null);
assert.equal(room.said, null);
assert.equal(room.draft.password, '');
assert.equal(room.ask.doing, 'modify');
room = await read({ ...nativeRoom, lastResult: received('other-window') });
assert.equal(room.answer?.requestId, 'same-owner', 'a matching player can still use the early receipt');
assert.equal(room.speed, 1);
assert.equal(room.draft.password, 'mine');
assert.equal(room.fillBots, true);

(await submitSpeed(1)).resolve('refusal');
room = await settle();
room = await read({ ...nativeRoom, lastResult: received('refusal', false) });
assert.ok(room.said?.modeClosed);
room = await read(unidentified);
assert.equal(room.said, null);
room = await read(otherPlayer);
assert.equal(room.answer, null);
assert.equal(room.said, null, '301 -> unknown -> 302 clears the old refusal');
assert.equal(room.draft.roomName, '');
assert.equal(room.draft.password, '');
assert.equal(room.draft.speedType, draft.speedType);
assert.equal(room.fillBots, false);
assert.equal(room.speed, 0);

for (const recipient of [nativeRoom, otherPlayer]) {
  room = await read(nativeRoom);
  (await submitSpeed(1)).resolve('away-owner');
  room = await settle();
  unmount();
  room = await settle();
  room = await read({ ...unidentified, lastResult: received('away-owner') });
  assert.equal(room.speed, 0);
  assert.equal(room.said, null);
  assert.equal(room.answer, null);
  room = await read({ ...recipient, lastResult: received('foreign') });
  const same = recipient === nativeRoom;
  assert.equal(room.speed, same ? 1 : 0);
  assert.equal(room.answer?.requestId, same ? 'away-owner' : undefined);
  assert.equal(room.ask.doing, '');
}

room = await read(nativeRoom);
const duringGap = await submitSpeed(1);
room = await read({ ...unidentified, lastResult: received('early-owner') });
duringGap.resolve('early-owner');
room = await settle();
assert.equal(room.answer, null, 'the command number alone is not proof of identity');
room = await read(nativeRoom);
room = await settle();
assert.equal(room.answer?.requestId, 'early-owner');
assert.equal(room.speed, 1);

const superseded = await submitSpeed(2);
room = await read({ ...unidentified, lastResult: received('stale-frame') }, false);
superseded.resolve('stale-frame');
room = await settle();
assert.equal(room.answer, null, 'an obsolete anonymous snapshot is not enough to confirm the command');
room = await read(nativeRoom);
room = await settle();
assert.equal(room.answer?.requestId, 'stale-frame', 'an unchanged but verified snapshot resumes the command');
assert.equal(room.speed, 2);

room.setDraft({ ...room.draft, roomName: 'temporary', password: 'mine' });
room = await settle();
(await submitSpeed(1)).resolve('lost-identity');
room = await settle();
now += 9_000;
room = await read({ ...unidentified, lastResult: received('lost-identity') });
assert.equal(room.answer, null);
assert.ok(room.checkingPlayer);
now += 3_001;
fire(12_000);
room = await read(unidentified);
assert.ok(!room.checkingPlayer && room.inRoom, 'a long gap does not permanently block an older host');
assert.equal(room.draft.roomName, '');
assert.equal(room.draft.password, '');
assert.equal(room.answer, null, 'the gap never extends the original command deadline');
assert.equal(room.speed, 0);

// Once an initially anonymous player is identified, later receipts must stay with that player.
for (const stale of [false, true]) {
  room.setDraft({ ...room.draft, roomName: 'previous', password: 'mine' });
  room.setFillBots(true);
  room = await settle();
  (await submitSpeed(1)).resolve('identified-later');
  room = await settle();
  const receipt = received('identified-later');
  room = stale ? await read({ ...nativeRoom, lastResult: receipt }, false) : await read(nativeRoom);
  assert.equal(room.ask.doing, 'modify');
  room = await read({ ...otherPlayer, lastResult: receipt });
  assert.equal(room.answer, null);
  assert.equal(room.speed, 0);
  assert.equal(room.draft.roomName, '');
  assert.equal(room.draft.password, '');
  assert.equal(room.fillBots, false);
  unmount();
  room = await settle();
  room = await read(unidentified);
}

// Before a first directory is found, the user can already fill in their own draft.
unmount();
directory = '';
room = await settle();
room.setDraft({ ...room.draft, roomName: 'first', password: 'new' });
room = await settle();
directory = 'first-folder';
room = await settle();
room = await read(signedLobby);
room.ask.ask('create', () => room.track(room.create));
const initialCreate = take('in_game_room_create');
assert.equal(initialCreate.args.installationId, directory);
assert.equal(initialCreate.args.request.roomName, 'first');
assert.equal(initialCreate.args.request.roomPwd, 'new');
initialCreate.resolve('first');
room = await settle();
room = await read({ ...nativeRoom, lastResult: received('first') });

// Direct switch and a switch via an empty target must both drop the previous game's private data.
for (const isHost of [true, false]) {
  for (const viaEmpty of [false, true]) {
    directory = 'source';
    room = await settle();
    room = await read(signedLobby);
    room.setDraft({ ...room.draft, roomName: 'before', password: 'own' });
    room.setFillBots(true);
    room = await settle();
    const snapshot = { ...host.snapshot, isHost, name: 'previous', roomPwd: 'old', speedType: 2 };
    room = await read({ ...nativeRoom, snapshot });
    assert.equal(room.draft.password, 'old');
    if (viaEmpty) {
      directory = '';
      room = await settle();
      assert.equal(room.draft.password, '');
      // The native fallback can still see the previous game's current room without a specific target.
      room = await read({ ...nativeRoom, snapshot });
      room = await read(signedLobby);
    }
    directory = 'destination';
    room = await settle();
    const destination = { ...idle, playerId: 302, platformId: 'TAPTAP' };
    room = await read(destination);
    assert.equal(room.draft.roomName, '');
    assert.equal(room.draft.password, '');
    assert.equal(room.draft.speedType, 2, 'ordinary rules are preserved');
    assert.equal(room.fillBots, false);
    room.ask.ask('create', () => room.track(room.create));
    const request = take('in_game_room_create');
    assert.equal(request.args.installationId, directory);
    assert.equal(request.args.request.roomName, '');
    assert.equal(request.args.request.roomPwd, '');
    request.resolve('new-room');
    room = await settle();
    room = await read({ ...destination, inRoom: true, snapshot: host.snapshot, lastResult: received('new-room') });
    room.ask.ask('start', room.start);
    const startRequest = take('in_game_room_start');
    assert.equal(startRequest.args.installationId, directory);
    assert.equal(startRequest.args.isAddBot, false);
    startRequest.resolve('new-start');
    room = await settle();
    room = await read({ ...destination, lastResult: received('new-start') });
  }
}

// Older hosts never reported an identity. They still use the original room-based flow.
unmount();
directory = 'legacy';
room = await settle();
room = await read(host);
(await submitSpeed(1)).resolve('legacy');
room = await settle();
unmount();
room = await settle();
room = await read({ ...host, lastResult: received('legacy') });
assert.equal(room.speed, 1);
assert.equal(room.ask.doing, '');
unmount();

// 两条回执在同一次轮询间隔内到达。按发送返回的编号取自己的，不把别人的成功当成自己的。
directory = 'overlap';
room = await settle();
room = await read(nativeRoom);
const pair = [received('mine-first', false), received('second-window')];
async function indexedRead(snapshot: object, results: typeof pair, current = true) {
  const task = poll(() => current);
  const query = take(state);
  assert.equal(query.args.installationId, directory);
  const id = query.args.requestId;
  const lastResult = id == null ? results.at(-1) : results.find((r) => r.requestId === id);
  query.resolve({ ...snapshot, lastResult });
  await task;
  room = await settle();
  return id;
}
assert.equal(await indexedRead(nativeRoom, pair), '', '没有待确认指令时只取房间快照');
(await submitSpeed(1)).resolve('mine-first');
room = await settle();
assert.equal(await indexedRead(nativeRoom, pair), 'mine-first');
assert.equal(room.answer?.requestId, 'mine-first');
assert.equal(room.answer?.ok, false);
assert.ok(room.notice?.bad);
assert.equal(room.ask.doing, '');
assert.equal(room.speed, 0);

// 发送调用慢于两条回执和离开大厅的快照。下一次带编号取回，不重发开始指令。
room.ask.ask('start', room.start);
const lateId = take('in_game_room_start');
const playing = { ...nativeRoom, inRoom: false, snapshot: null, matchState: 'PLAYING' };
const earlyPair = [received('first-start'), received('other-start', false)];
assert.equal(await indexedRead(playing, earlyPair), null);
lateId.resolve('first-start');
room = await settle();
assert.equal(room.ask.doing, 'start');
assert.equal(await indexedRead(playing, earlyPair), 'first-start');
assert.equal(room.answer?.requestId, 'first-start');
assert.equal(room.answer?.ok, true);
assert.equal(room.ask.doing, '');
assert.equal(calls.length, 0);

// 反过来，编号已知，离开大厅的快照却先于回执。即使连续两帧都在对局中也要读到结果。
room = await read(nativeRoom);
room.ask.ask('start', room.start);
take('in_game_room_start').resolve('slow-start');
room = await settle();
assert.equal(await indexedRead(playing, [received('other')]), 'slow-start');
assert.equal(room.ask.doing, 'start');
assert.equal(await indexedRead(playing, [received('slow-start'), received('other')]), 'slow-start');
assert.equal(room.answer?.requestId, 'slow-start');
assert.equal(room.ask.doing, '');
assert.deepEqual([...timers.values()].map((timer) => timer.delay), [8_000], '只剩原来的成功提示');

room = await read(nativeRoom);
room.ask.ask('start', room.start);
take('in_game_room_start').resolve('late-start');
room = await settle();
assert.equal(await indexedRead(playing, []), 'late-start');
fire(12_000);
room = await settle();
assert.equal(room.ask.doing, '');
assert.equal(await indexedRead(playing, [received('late-start')]), '');
assert.equal(room.answer, null, '离开大厅不会延长回执等待期限');

// 同名目录切换游戏玩家，仍然不能凭编号把原玩家的回执交给新人。
room = await read(nativeRoom);
(await submitSpeed(1)).resolve('mine-first');
room = await settle();
assert.equal(await indexedRead(otherPlayer, pair), 'mine-first');
assert.equal(room.answer, null);
assert.equal(room.notice, null);
assert.equal(room.ask.doing, '');
unmount();

// Type into the real name field while the public rooms stay unchanged. Replace only the JSX leaf.
uid = 'lobby';
room = await settle();
const publicRooms = Array.from({ length: 50 }, (_, i) => ({ roomId: String(i), name: 'Room ' + i }));
take(lobby).resolve({ rooms: publicRooms });
room = await read(idle);
const setter = page.slice(page.indexOf('const set = (next:'), page.indexOf('  const named ='));
const onName = page.split('value={draft.roomName}')[1].split('onChange={')[1].split(/}\r?\n/)[0];
const nameInput = runInNewContext(stripTypeScriptTypes('(room) => {' + setter + 'return ' + onName + '}'));
const rowExpression = page.split('const lobbyRows = ')[1]?.split(';')[0];
assert.ok(rowExpression && page.includes('<ul className="xs-rows xs-room-list">{lobbyRows}</ul>'));
const leaf = '<LobbyRoom key={item.roomId} item={item} zh={zh} />';
assert.ok(rowExpression.includes(leaf));
const list = runInNewContext(stripTypeScriptTypes('(lobbyRooms, zh) => ' + rowExpression.replace(leaf, '({ item, zh })')), { useMemo });
const firstRows = list(room.lobbyRooms, zh);
assert.equal(firstRows.length, 50);
for (let length = 1; length <= 12; length++) {
  nameInput(room)({ target: { value: 'x'.repeat(length) } });
  room = render();
  assert.equal(list(room.lobbyRooms, zh), firstRows, 'typing does not re-create all the rooms');
}
assert.equal(room.draft.roomName, 'x'.repeat(12));
zh = !zh;
room = render();
const translated = list(room.lobbyRooms, zh);
assert.equal(translated[0].zh, zh);
assert.notEqual(translated, firstRows);
const reloadRooms = room.reloadLobby();
take(lobby).resolve({ rooms: [{ ...publicRooms[0], name: 'Renamed' }] });
await reloadRooms;
room = await settle();
const latestRows = list(room.lobbyRooms, zh);
assert.equal(latestRows.length, 1);
assert.equal(latestRows[0].item.name, 'Renamed');
unmount();
assert.equal(timers.size, 0);
assert.equal(calls.length, 0);
console.log('room refresh and command receipts passed');
