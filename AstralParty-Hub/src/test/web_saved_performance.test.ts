import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';

// 只执行页面数据处理，避免把 JSX、字体或浏览器绘制混进工作量对照。
const src = readFileSync(new URL('../xs/web/account/Saved.tsx', import.meta.url), 'utf8');
const read = (a: string, b: string) => src.slice(src.indexOf(a), src.indexOf(b, src.indexOf(a)));
const gate = read('  if (mods.length', ' return <Told mods=');
const show = Function('mods', 'status', gate + ' return true; return false;');
const body = read('const byId =', 'function Waiting') + read('function Told(', '  const title = total') +
  'return {shown, state, total, on, countOf, only: typeof only === "number" ? only : (folder ? onlyIn(folder) : 0)}; }';
let reads = 0, index = 0, at = '';
const slots: Array<{ deps?: unknown[]; value?: any }> = [];
function useMemo(f: () => unknown, deps: unknown[]) {
  const slot = slots[index++] ??= {};
  if (!slot.deps || slot.deps.some((old, i) => old !== deps[i])) slot.value = f();
  slot.deps = deps;
  return slot.value;
}
const counted = (ids: string[]) => new Proxy(ids, {
  get(target, key, receiver) {
    if (typeof key === 'string' && /^\d+$/.test(key)) reads++;
    return Reflect.get(target, key, receiver);
  },
});
const mod = (id: string) => ({ id, ids: [id, 'alt-' + id], item: { id } });
const mods = Array.from({ length: 180 }, (_, i) => mod(String(i)));
const secret = mod('secret');
const hidden = { items: [secret], failed: 1, waiting: false, gone: ['gone'] };
const all = [...mods.map((row) => row.id), 'alt-1', 'secret', 'gone', 'unknown'];
const first = { id: 'one', modIds: counted(all) };
const second = { id: 'two', modIds: counted(['alt-0', '1', 'alt-1']) };
const account = { follows: ['2'], bookmarks: ['alt-3'], collections: [first, second], user: null };
let group = first.id;
const hooks = {
  useMemo, useZh: () => true, usePlatformAccount: () => account,
  useLocation: () => ({ key: 'saved' }), useSearchParams: () => [new URLSearchParams({ folder: group })],
  useRef: () => ({}), usePointed: () => ({ at }), useCallback: (f: unknown) => f, useEffect: () => {},
  useState(initial: unknown) {
    const slot = slots[index++] ??= {};
    slot.value ??= typeof initial === 'function' ? initial() : initial;
    return [slot.value, (next: unknown) => { slot.value = next; }];
  },
  everySaved: ({ bookmarks, follows, collections }: typeof account) =>
    counted([...new Set([...bookmarks, ...follows, ...collections.flatMap((f) => f.modIds)])]),
  useElsewhere: () => hidden, toWebMod: (item: unknown) => item, markOf: () => ({ text: 'hidden' }),
  useBrowse: (shown: typeof mods, { split }: any) => ({ shown, groups: split(shown, false) }),
};
const render = Function(...Object.keys(hooks), 'const went={};' + stripTypeScriptTypes(body) + ';return Told')(...Object.values(hooks));
function page() {
  index = 0;
  const result = render({ mods });
  for (const row of result.shown) result.state(row);
  return result;
}
const initial = page();
assert.equal(initial.total, 181);
assert.equal(initial.countOf(first.modIds), 181);
assert.equal(initial.countOf(second.modIds), 2);
assert.equal(initial.only, 178, '仅在本夹的另算未知一项，忽略已下架和其他夹或收藏中的别名');
assert.equal(initial.state(secret).text, 'hidden');
reads = 0;
for (let i = 0; i < 20; i++) {
  at = String((i * 13) % mods.length);
  const next = page();
  assert.equal(next.on.id, at);
  assert.equal(next.shown, initial.shown);
  assert.equal(next.countOf(first.modIds), 181);
  assert.equal(next.countOf(second.modIds), 2);
}
console.log('saved folder array index reads over 20 focus changes:', reads);
assert.equal(reads, 0, '切换右侧预览不再重复遍历收藏和收藏夹');
account.collections = [{ id: 'one', modIds: counted(['0', 'alt-1']) }, second];
const removed = page();
assert.equal(removed.shown.length, 181);
assert.equal(removed.state(mods[1]), null);
assert.equal(removed.state(mods[2]).mild, true);
group = second.id;
page();
assert.deepEqual(page().shown.map((row: typeof secret) => row.id), ['0', '1']);
assert.ok(show([], 'ready'), '完全公开的清单为空也能查看凭链接访问的收藏');
assert.ok(show(mods, 'stale'));
assert.ok(!show([], 'failed') && !show([], 'loading'));
console.log('PASS saved folder counts, aliases, removal, navigation and empty catalog');
