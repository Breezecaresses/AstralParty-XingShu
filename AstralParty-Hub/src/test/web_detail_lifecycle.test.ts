import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import * as cache from '../xs/web/mod/detailCache.ts';
import type { ModDetail } from '../xs/web/mod/useModDetail.ts';

// 用真正的 hook，仅模拟 React 的挂载、卸载与账号。离开的页面不会替新页面重画。
type Page = { writes: Array<string | undefined>; leave: () => void };
let page: Page;
let session = 1;
let token = 'first';
const accounts = new Set<() => void>();
const hooks = {
  ...cache,
  useCatalogItems: () => [],
  usePlatformAccount: () => ({ token }),
  platformSessionGeneration: () => session,
  getPlatformAccountSnapshot: () => ({ token }),
  subscribePlatformAccount: (f: () => void) => { accounts.add(f); return () => accounts.delete(f); },
  useMemo: (f: () => unknown) => f(),
  useCallback: (f: unknown) => f,
  useEffect: (f: () => () => void) => { page.leave = f(); },
  useState: (initial: unknown) => {
    const owner = page;
    let value = initial;
    return [value, (next: unknown) => {
      const before = value;
      value = typeof next === 'function' ? next(value) : next;
      if (Object.is(value, before)) return;
      owner.writes.push((value as { item?: { status?: string } })?.item?.status);
    }];
  },
};
const source = readFileSync(new URL('../xs/web/mod/useModDetail.ts', import.meta.url), 'utf8');
const body = stripTypeScriptTypes(source.replace(/^import .*$/gm, '').replace('export function useModDetail', 'function useModDetail'));
const render = Function(...Object.keys(hooks), body + ';return useModDetail')(...Object.values(hooks)) as (ref: string) => ModDetail;
const tick = () => new Promise<void>((resolve) => setImmediate(resolve));
const reads: Array<{ signal: AbortSignal; reply: (r: Response) => void }> = [];
const original = globalThis.fetch;
globalThis.fetch = (_, init) => new Promise((reply) => { reads.push({ signal: init!.signal!, reply }); });
function mount(ref: string) {
  page = { writes: [], leave: () => {} };
  return { page, detail: render(ref) };
}

try {
  for (const withItem of [true, false]) {
    const id = withItem ? 'one' : 'two';
    const item = { id, name: id, slug: id + '-page', status: 'pending' };
    const approved = { ...item, status: 'approved' };
    const initial = mount(id);
    reads.at(-1)!.reply(Response.json({ item }));
    await tick();
    assert.deepEqual(initial.page.writes, ['pending']);
    initial.page.leave();

    // 审核先发出。离开后又打开同一模组，上一页的回执此时才到。
    const next = mount(id);
    assert.equal(next.detail.item?.status, 'pending');
    const pending = reads.at(-1)!;
    const count = reads.length;
    if (withItem) initial.detail.remember(approved as Parameters<ModDetail['remember']>[0]);
    else initial.detail.reload();
    assert.equal(pending.signal.aborted, true);
    pending.reply(new Response(null, { status: 410 }));
    if (!withItem) reads.at(-1)!.reply(Response.json({ item: approved }));
    await tick();
    assert.equal(reads.length, count + (withItem ? 0 : 1));
    assert.deepEqual(next.page.writes, ['approved']);
    assert.deepEqual(initial.page.writes, ['pending']);
    assert.equal(cache.keptDetail('1|' + id)?.item.status, 'approved');
    next.page.leave();
  }

  // 旧页面按编号进入，重新打开时用了短名。另一张同时挂载的卡片只共用一份读取。
  const short = mount('one-page');
  const also = mount('one-page');
  const prior = reads.at(-1)!;
  const byNumber = mount('one');
  const numberRequest = reads.at(-1)!;
  byNumber.page.leave();
  const before = reads.length;
  byNumber.detail.reload();
  assert.equal(reads.length, before + 1);
  assert.ok(prior.signal.aborted && numberRequest.signal.aborted);
  prior.reply(new Response(null, { status: 404 }));
  numberRequest.reply(new Response(null, { status: 404 }));
  reads.at(-1)!.reply(Response.json({ item: { id: 'one', name: 'one', slug: 'one-page', status: 'rejected' } }));
  await tick();
  assert.deepEqual(short.page.writes, ['rejected']);
  assert.deepEqual(also.page.writes, ['rejected']);
  short.page.leave();
  also.page.leave();
  const settled = reads.length;
  byNumber.detail.reload();
  assert.equal(reads.length, settled, '离开最后一个页面后不再请求');

  // 旧短名已由别的模组接手。上一件的下载和管理回执不能写入现在的详情。
  const originalItem = { id: 'm1', name: 'first', slug: 'reused', status: 'approved', downloads: 12 };
  const newerItem = { id: 'm2', name: 'second', slug: 'reused', status: 'approved', downloads: 40, ownerUserId: 'owner2' };
  const was = mount('reused');
  reads.at(-1)!.reply(Response.json({ item: originalItem }));
  await tick();
  was.page.leave();
  const writer = mount('reused');
  const same = reads.at(-1)!;
  writer.page.leave();
  const second = mount('reused');
  same.reply(Response.json({ item: newerItem }));
  await tick();
  writer.detail.patch({ downloads: 13 });
  assert.equal(cache.keptDetail('1|reused')?.item.downloads, 40);
  writer.detail.remember({ ...originalItem, slug: 'renamed', status: 'pending' } as Parameters<ModDetail['remember']>[0]);
  assert.equal(cache.keptDetail('1|reused')?.item.id, 'm2');
  assert.equal(cache.keptDetail('1|renamed')?.item.id, 'm1');
  assert.equal(cache.keptDetail('1|renamed')?.item.ownerUserId, undefined);
  assert.deepEqual(second.page.writes, ['approved']);

  // 旧审核也可能按编号提交，回包仍带着原来的短名。当前页面只接收按短名核实后的数据。
  const sourceById = mount('m1');
  const previousRead = reads.at(-1)!;
  sourceById.page.leave();
  const priorCount = reads.length;
  sourceById.detail.remember({ ...originalItem, status: 'pending' } as Parameters<ModDetail['remember']>[0]);
  assert.equal(cache.keptDetail('1|reused')?.item.id, 'm2');
  assert.deepEqual(second.page.writes, ['approved']);
  assert.ok(previousRead.signal.aborted);
  assert.equal(reads.length, priorCount + 1);
  previousRead.reply(new Response(null, { status: 410 }));
  reads.at(-1)!.reply(Response.json({ item: { ...newerItem, downloads: 41 } }));
  await tick();
  assert.equal(cache.keptDetail('1|reused')?.item.downloads, 41);
  assert.deepEqual(second.page.writes, ['approved', 'approved']);
  second.page.leave();

  // 编号页发出审核后离开，旧地址已挤出缓存。回执没有正文时，仍要找到当前的短名页。
  const pendingMod = { id: 'late-review', name: 'mod', slug: 'fresh-page', status: 'pending' };
  cache.saveDetail('1|late-review', { token, item: pendingMod as Parameters<ModDetail['remember']>[0] });
  const originalPage = mount(pendingMod.id);
  originalPage.page.leave();
  reads.at(-1)!.reply(Response.json({ item: pendingMod }));
  await tick();
  for (let i = 0; i < 64; i++) {
    cache.saveDetail('1|fill-' + i, { token, item: { ...pendingMod, id: 'fill-' + i } as Parameters<ModDetail['remember']>[0] });
  }
  assert.equal(cache.keptDetail('1|late-review'), undefined);
  const live = mount(pendingMod.slug);
  const obsolete = reads.at(-1)!;
  const requests = reads.length;
  originalPage.detail.reload();
  assert.equal(obsolete.signal.aborted, true);
  assert.equal(reads.length, requests + 1);
  obsolete.reply(new Response(null, { status: 410 }));
  reads.at(-1)!.reply(Response.json({ item: { ...pendingMod, status: 'approved' } }));
  await tick();
  assert.deepEqual(live.page.writes, ['approved']);
  live.page.leave();

  const other = mount('other');
  const held = reads.at(-1)!;
  const slug = mount('alias');
  const alias = reads.at(-1)!;
  const old = mount('id');
  const byId = reads.at(-1)!;
  old.page.leave();
  old.detail.remember({ id: 'id', name: 'mod', slug: 'alias', status: 'pending' } as Parameters<ModDetail['remember']>[0]);
  assert.equal(held.signal.aborted, false);
  assert.deepEqual(slug.page.writes, ['pending']);
  for (const read of [byId, alias]) {
    assert.equal(read.signal.aborted, true);
    read.reply(new Response(null, { status: 404 }));
  }
  const last = reads.length;
  session++;
  token = 'second';
  accounts.forEach((f) => f());
  assert.equal(held.signal.aborted, true);
  held.reply(Response.json({ item: { id: 'other' } }));
  old.detail.reload();
  slug.detail.remember({ id: 'id', name: 'old', status: 'approved' } as Parameters<ModDetail['remember']>[0]);
  await tick();
  assert.equal(cache.keptDetail('1|alias'), undefined);
  assert.equal(reads.length, last);
  assert.deepEqual(other.page.writes, []);
  assert.deepEqual(slug.page.writes, ['pending']);
  other.page.leave();
  slug.page.leave();
  assert.equal(accounts.size, 0);
} finally {
  cache.clearDetails();
  globalThis.fetch = original;
}
console.log('PASS detail review, remount, aliases, stale deletion, account change and cleanup');
