import assert from 'node:assert/strict';
import {
  HISTORY_KEY, MAX_RECENT, ReplayHistoryWatch, ReplayNoteConflict, ReplaySession, clearsSavedReplay,
  historyKeyFor, loadReplayHistory, readReplayHistory, removeReplayHistory, sameReplayRecord,
  toggleReplayFavorite, updateReplayNote, upsertReplayHistory,
} from '../pages/player/replay/replayHistory.ts';
import { readReplayRoute, requestForReplayRoute } from '../pages/player/replay/replayLink.ts';
import { isReplayDrop, replayFileError } from '../shared/replayDrop.ts';
import type { ReplayAnalysisReport } from '../shared/webCloudClient.ts';

const mid = '0123456789012345';
const route = (query: string) => readReplayRoute(new URLSearchParams(query));
assert.deepEqual(route(''), { mid: '', privateLink: false, invalid: false });
assert.deepEqual(route('mid=' + mid), { mid, privateLink: false, invalid: false });
for (const suffix of ['history=off', 'history=on&history=off', 'step=0', 'at=bad', 'step=1&step=2']) {
  assert.deepEqual(route('mid=' + mid + '&server=cn&' + suffix), { mid, privateLink: true, invalid: false });
}
for (const query of ['step=1', 'mid=', 'mid=abc', 'mid=a%20b%20c', 'mid=' + mid + '&mid=' + mid,
  'mid=' + mid + '&server=int', 'mid=' + mid + '&server=cn&server=cn']) {
  assert.equal(route(query).invalid, true);
  assert.equal(route(query).mid, '', 'do not keep a stale ID or fetch an ambiguous route');
}

// A manual lookup or upload cannot win a race against browser back/forward.
// Changing just the target on a private link can reuse the same network read.
for (const privateLink of [true, false]) {
  const pending = (autoMid: string | null) => ({
    controller: new AbortController(), autoMid, watch: privateLink ? null : new ReplayHistoryWatch([]),
  });
  const same = pending(mid);
  assert.equal(requestForReplayRoute(same, mid, privateLink), same);
  assert.ok(!same.controller.signal.aborted);
  same.controller.abort();
  assert.equal(requestForReplayRoute(same, mid, privateLink), null);
  for (const [incoming, nextMid, nextPrivate] of [
    [pending(null), mid, privateLink], [pending(mid), '', privateLink],
    [pending(mid), '0123456789012346', privateLink], [pending(mid), mid, !privateLink],
  ] as const) {
    assert.equal(requestForReplayRoute(incoming, nextMid, nextPrivate), null);
    assert.ok(incoming.controller.signal.aborted);
  }
}

assert.ok(isReplayDrop('/player/replay', ['D:/demo.REP']));
assert.ok(isReplayDrop('/player/replay/', ['D:/other.zip', 'D:/demo.rep']));
assert.ok(!isReplayDrop('/player/replay', ['D:/demo.rep.zip']));
assert.ok(!isReplayDrop('/extensions/launcher', ['D:/other.zip']));
assert.ok(!isReplayDrop('/player/replay', []));
assert.match(replayFileError({ name: 'empty.rep', size: 0 }), /为空/);
assert.match(replayFileError({ name: 'huge.rep', size: 16 * 1024 * 1024 + 1 }), /16 MB/);
assert.match(replayFileError({ name: 'fake.rep.txt', size: 123 }), /扩展名/);
assert.equal(replayFileError({ name: 'TEST.REP', size: 123 }), '');

const store = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
  getItem: (key: string) => store.get(key) ?? null,
  setItem: (key: string, value: string) => store.set(key, value),
} });
const sample = (id: string) => ({
  replayId: id, server: 'cn', players: [],
  meta: { mapName: '测试', mapId: 1, rounds: 2, win: true, difficultyName: '' },
  steps: [{ title: 'do not persist this frame' }],
} as unknown as ReplayAnalysisReport);
const key = (id: string) => historyKeyFor(id, 'cn', 'id');
const uploadKey = historyKeyFor(mid, 'cn', 'upload');
assert.notEqual(uploadKey, key(mid));
store.set(HISTORY_KEY, JSON.stringify([{ replayId: mid, server: 'cn', source: 'id', mapName: {} }]));
assert.deepEqual(loadReplayHistory(), []);
const original = JSON.stringify([{ key: key(mid), source: 'upload', server: 'cn', replayId: mid, note: '本机备注' }]);
store.set(HISTORY_KEY, original);
assert.equal(loadReplayHistory()[0].key, uploadKey);
assert.equal(store.get(HISTORY_KEY), original, 'reading a private link cannot rewrite legacy history');
const session = new ReplaySession();
const uploaded = sample(mid);
const online = sample(mid);
const history = upsertReplayHistory(online, 'id');
session.remember(uploaded, history[1]);
session.remember(online, history[0]);
assert.equal(history.length, 2);
assert.equal(history[0].note, '');
assert.equal(history[1].note, '本机备注');
assert.equal(session.get(uploadKey), uploaded);
assert.equal(session.get(key(mid)), online);
assert.ok(!store.get(HISTORY_KEY)?.includes('do not persist'));
// A second window can replace the same key before its storage event arrives.
// Only note and favorite edits may keep the full cached report attached.
for (const entry of history) {
  const isolated = new ReplaySession();
  const report = entry.source === 'upload' ? uploaded : online;
  const edited = { ...entry, favorite: true, note: '另一窗口编辑' };
  assert.ok(sameReplayRecord(entry, edited));
  isolated.remember(report, entry);
  isolated.retain([edited]);
  assert.equal(isolated.get(entry.key), report);
  for (const change of [{ savedAt: entry.savedAt + 1 }, { mapName: '新地图' }, { rounds: 120 },
    { playersSummary: '另一组玩家' }]) {
    const replaced = { ...edited, ...change };
    assert.ok(!sameReplayRecord(entry, replaced));
    isolated.remember(report, entry);
    isolated.retain([replaced]);
    assert.equal(isolated.get(entry.key), undefined);
  }
}
session.retain(removeReplayHistory(uploadKey));
assert.ok(!session.has(uploadKey));
assert.ok(session.has(key(mid)));

// Three full reports, most recently read first for retention.
const cache = (report: ReplayAnalysisReport) => session.remember(report, upsertReplayHistory(report, 'id')[0]);
cache(sample('other1'));
cache(sample('other2'));
assert.equal(session.get(key(mid)), online);
cache(sample('other3'));
assert.equal(session.has(key('other1')), false);
assert.equal(session.has(key('other2')), true);
assert.equal(session.has(key(mid)), true);
removeReplayHistory(key('other2'));
session.retain(updateReplayNote(key(mid), 'online'));
assert.equal(session.has(key('other2')), false);
const ordinary = sample('ordinary');
cache(ordinary);
upsertReplayHistory(uploaded, 'upload');
toggleReplayFavorite(uploadKey);
for (let i = 0; i < 30; i++) session.retain(upsertReplayHistory(sample('next' + i), 'id'));
assert.equal(session.has(key('ordinary')), false, 'history eviction releases cached frames');
assert.equal(session.has(key(mid)), true, 'saved notes survive recent list eviction');
const retained = loadReplayHistory();
assert.equal(MAX_RECENT, 30);
assert.equal(retained.length, MAX_RECENT + 2);
assert.ok(retained.slice(0, MAX_RECENT).every(entry => entry.replayId.startsWith('next')));
assert.ok(retained.find(entry => entry.key === uploadKey)?.favorite);
assert.equal(retained.find(entry => entry.key === key(mid))?.note, 'online');
const archived = retained.find(entry => entry.key === key(mid))!;
assert.equal(clearsSavedReplay(archived, false, '   '), true);
assert.equal(clearsSavedReplay(archived, true, ''), false);
assert.equal(clearsSavedReplay({ ...archived, favorite: true }, false, ''), false);
assert.equal(clearsSavedReplay(archived, false, 'updated'), false);
assert.equal(updateReplayNote(archived.key, 'updated', archived.note).length, MAX_RECENT + 2);
assert.throws(() => updateReplayNote(archived.key, '', archived.note), ReplayNoteConflict);
assert.equal(loadReplayHistory().find(item => item.key === archived.key)?.note, 'updated');
assert.equal(toggleReplayFavorite(uploadKey).length, MAX_RECENT + 1);
assert.equal(updateReplayNote(key(mid), '').length, MAX_RECENT);

// A response can arrive after deletion here or in a second window. The
// stale request must not insert the record or erase a newer edit.
for (const source of ['id', 'upload'] as const) {
  const activeKey = historyKeyFor(mid, 'cn', source);
  const before = upsertReplayHistory(online, source);
  removeReplayHistory(activeKey);
  const afterDelete = store.get(HISTORY_KEY);
  const late = upsertReplayHistory(online, source, new ReplayHistoryWatch(before));
  assert.ok(!late.some(item => item.key === activeKey));
  assert.equal(store.get(HISTORY_KEY), afterDelete, 'late completion is read only');
  const fresh = upsertReplayHistory(online, source, new ReplayHistoryWatch(late));
  assert.equal(fresh[0].key, activeKey, 'a new deliberate lookup can save it again');
  updateReplayNote(activeKey, '另一窗口修改');
  const edited = new ReplayHistoryWatch(fresh);
  const afterEdit = upsertReplayHistory(online, source, edited);
  assert.equal(afterEdit[0].note, '另一窗口修改');
  assert.equal(edited.saved, afterEdit[0]);
  const slow = new ReplayHistoryWatch(afterEdit);
  const replacement = sample(mid);
  replacement.meta.rounds = 9;
  const newer = upsertReplayHistory(replacement, source);
  for (const pending of [slow, new ReplayHistoryWatch(late)]) {
    assert.deepEqual(upsertReplayHistory(online, source, pending), newer,
      'late response must not overwrite an ID replaced or newly saved in another window');
    assert.equal(pending.saved, undefined, 'late response cannot attach to the latest history entry');
  }
}

// Both remote writes can be delivered before the listener reads localStorage.
// The watch must read event payloads, even if only the deletion was observed.
const firstLookup = sample('first-query');
const initialItems = loadReplayHistory();
const watch = new ReplayHistoryWatch(initialItems);
const otherWindow = upsertReplayHistory(firstLookup, 'id');
const deleted = removeReplayHistory(key('first-query'));
watch.observe({ key: HISTORY_KEY, oldValue: JSON.stringify(otherWindow), newValue: JSON.stringify(deleted) });
assert.deepEqual(upsertReplayHistory(firstLookup, 'id', watch), deleted);
assert.equal(upsertReplayHistory(firstLookup, 'upload', watch)[0].source, 'upload');
const cleared = new ReplayHistoryWatch([]);
cleared.observe({ key: null, oldValue: null, newValue: null });
assert.ok(!upsertReplayHistory(firstLookup, 'id', cleared).some(row => row.key === key('first-query')));
assert.equal(upsertReplayHistory(firstLookup, 'id', new ReplayHistoryWatch(deleted))[0].key, key('first-query'));

const originalStorage = globalThis.localStorage;
const saved = store.get(HISTORY_KEY);
for (const blocked of [
  { getItem: originalStorage.getItem, setItem() { throw new Error('quota'); } },
  { getItem: originalStorage.getItem, setItem() {} },
  { getItem() { throw new Error('denied'); }, setItem: originalStorage.setItem },
]) {
  Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: blocked });
  assert.throws(() => toggleReplayFavorite(uploadKey));
  assert.throws(() => updateReplayNote(uploadKey, '无法保存'));
  assert.throws(() => removeReplayHistory(uploadKey));
  assert.throws(() => upsertReplayHistory(sample('cannot-save'), 'id'));
  assert.equal(store.get(HISTORY_KEY), saved, 'failed writes must not discard other entries');
}
assert.match(readReplayHistory().issue, /读取/);
Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: originalStorage });
store.set(HISTORY_KEY, '{');
assert.match(readReplayHistory().issue, /读取/);
assert.throws(() => upsertReplayHistory(online, 'id'));
assert.equal(store.get(HISTORY_KEY), '{');
store.set(HISTORY_KEY, JSON.stringify([
  { replayId: '   ', server: 'cn', source: 'id' },
  { replayId: mid, server: 'cn', source: 'id', note: 'x'.repeat(260), extraEvil: 'drop-me', win: 'yes' },
]));
const sanitized = loadReplayHistory();
assert.equal(sanitized.length, 1);
assert.equal(sanitized[0].note.length, 200);
assert.equal(sanitized[0].win, false);
assert.equal('extraEvil' in sanitized[0], false);
const wsNote = updateReplayNote(sanitized[0].key, ' '.repeat(210) + 'late');
assert.equal(wsNote[0].note, '');
console.log('PASS replay routes, source isolation, frame eviction, deletion, favorites, notes and storage failures');
