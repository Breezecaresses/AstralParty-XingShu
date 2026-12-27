import assert from 'node:assert/strict';
import { clearDetails, keptDetail, loadDetail, saveDetail, supersede, updateDetail } from '../xs/web/mod/detailCache.ts';
import { readDetail } from '../xs/web/mod/readDetail.ts';

const originalFetch = globalThis.fetch;
const requests: Array<(r: Response) => void> = [];
const signals: AbortSignal[] = [];
const ok = (id: string, name: string) => new Response(JSON.stringify({ item: { id, name } }));
const missing = (code: number) => new Response(null, { status: code });

try {
  globalThis.fetch = (_url, init) => new Promise<Response>((resolve) => {
    signals.push(init!.signal!);
    requests.push(resolve);
  });
  const first = loadDetail('1|a', 'a', '');
  const other = loadDetail('1|b', 'b', '');
  const back = loadDetail('1|a', 'a', '');
  assert.equal(first, back);
  assert.equal(requests.length, 2, 'A → B → A 复用未完成的 A');
  requests[1](ok('b', '乙'));
  requests[0](ok('a', '甲'));
  await Promise.all([first, other, back]);
  assert.equal(keptDetail('1|a')?.item.name, '甲');
  assert.equal(keptDetail('1|b')?.item.name, '乙');

  // 手动重试得到删除回执，先发的成功回复晚到。
  const earlier = loadDetail('1|a', 'a', '');
  supersede('1|a');
  const retry = loadDetail('1|a', 'a', '');
  assert.equal(signals[2].aborted, true);
  requests[3](missing(404));
  assert.equal((await retry)?.problem, 'missing');
  requests[2](ok('a', '已删除'));
  assert.equal(await earlier, null);
  assert.equal(keptDetail('1|a'), undefined);

  const oldName = loadDetail('1|b', 'b', '');
  const renamed = loadDetail('1|b', 'new', '');
  assert.equal(signals[4].aborted, true);
  requests[5](ok('b', '改名'));
  await renamed;
  requests[4](missing(410));
  assert.equal(await oldName, null);
  assert.equal(keptDetail('1|b')?.item.name, '改名');

  const pending = loadDetail('1|b', 'new', '');
  const kept = keptDetail('1|b')!;
  saveDetail('1|b', { ...kept, item: { ...kept.item, name: '保存' } });
  assert.equal(signals[6].aborted, true);
  requests[6](missing(404));
  assert.equal(await pending, null);
  assert.equal(keptDetail('1|b')?.item.name, '保存');

  const visitor = loadDetail('1|b', 'new', '');
  const afterLogin = loadDetail('2|b', 'new', 'test-1');
  const changed = loadDetail('2|b', 'new', 'test-2');
  assert.equal(signals[8].aborted, true);
  requests[9](ok('b', '新状态'));
  requests[8](ok('b', '旧状态'));
  requests[7](missing(503));
  assert.equal((await changed)?.item?.name, '新状态');
  assert.equal(await afterLogin, null);
  assert.equal((await visitor)?.problem, 'failed');
  assert.equal(keptDetail('1|b')?.item.name, '保存');
  assert.equal(keptDetail('2|b')?.item.name, '新状态');
  const gone = loadDetail('2|b', 'new', 'test-2');
  requests[10](missing(410));
  await gone;
  assert.equal(keptDetail('2|b'), undefined);

  // 旧详情晚于下载、贴表情的成功回执到达。保留新版本与本人身份，也保留已确认的改动。
  const item = {
    id: 'm', name: '甲', downloads: 5, reactionTotal: 9, versions: [{ id: 'old', downloads: 2 }],
    viewerState: { isOwner: false, following: false, bookmarked: false, viewerEmoteIds: [] },
  };
  const key = '3|m';
  const load = () => loadDetail(key, 'm', 'test-3');
  const firstView = load();
  requests.at(-1)!(Response.json({ item }));
  await firstView;
  const late = load();
  updateDetail(key, ({ versions }) => ({
    downloads: 6, versions: versions?.map((row) => row.id === 'old' ? { ...row, downloads: 3 } : row),
  }));
  updateDetail(key, ({ viewerState }) => ({
    reactionTotal: 10, viewerState: viewerState && { ...viewerState, viewerEmoteIds: ['yes'] },
  }));
  requests.at(-1)!(Response.json({ item: {
    ...item, name: '乙', versions: [{ id: 'new', downloads: 0 }, ...item.versions],
    viewerState: { ...item.viewerState, isOwner: true, following: true },
  } }));
  const merged = (await late)?.item;
  assert.equal(keptDetail(key)?.item, merged);
  assert.equal(merged?.name, '乙');
  assert.deepEqual(merged?.versions?.map((row) => row.downloads), [0, 3]);
  assert.equal(merged?.downloads, 6);
  assert.equal(merged?.reactionTotal, 10);
  assert.deepEqual(merged?.viewerState, { isOwner: true, following: true, bookmarked: false, viewerEmoteIds: ['yes'] });
  const reassigned = load();
  updateDetail(key, { downloads: 7 });
  requests.at(-1)!(Response.json({ item: { id: 'other', downloads: 23 } }));
  assert.equal((await reassigned)?.item?.downloads, 23, '同名但不同编号的条目不能沿用旧回执');
  const removed = load();
  updateDetail(key, { downloads: 24 });
  requests.at(-1)!(missing(404));
  assert.equal((await removed)?.problem, 'missing');
  assert.equal(keptDetail(key), undefined);

  // 切号清理时取消所有旧请求。即使底层忽略取消仍不能回写。
  const a = load();
  const b = loadDetail('3|other', 'other', 'test-3');
  clearDetails();
  assert.equal(keptDetail('1|b'), undefined);
  assert.ok(signals.slice(-2).every((signal) => signal.aborted));
  requests.at(-2)!(ok('m', '旧账号'));
  requests.at(-1)!(ok('other', '旧账号'));
  assert.deepEqual(await Promise.all([a, b]), [null, null]);
  assert.equal(keptDetail(key), undefined);
  for (let i = 0; i < 80; i++) saveDetail('4|' + i, kept);
  assert.equal(keptDetail('4|0'), undefined);
  assert.equal(keptDetail('4|79'), kept);

  const cancelled = new AbortController();
  cancelled.abort();
  const count = requests.length;
  assert.equal((await readDetail('m', '', 20, cancelled.signal)).problem, 'failed');
  assert.equal(requests.length, count);
  const stop = new AbortController();
  const complete = readDetail('m', '', 1000, stop.signal);
  requests.at(-1)!(ok('m', '完成'));
  await complete;
  stop.abort();
  assert.equal(signals.at(-1)?.aborted, false, '已完成请求撤掉了外部取消监听');
} finally {
  globalThis.fetch = originalFetch;
}
console.log('PASS detail reuse, explicit retry, stale 404/410, save, rename and session separation');
