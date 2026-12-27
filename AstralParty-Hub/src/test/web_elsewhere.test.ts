import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { soundItems } from '../xs/web/mods/soundItems.ts';
import type { Answer } from '../xs/web/mod/readDetail.ts';

const source = readFileSync(new URL('../xs/web/account/useElsewhere.ts', import.meta.url), 'utf8');
const body = stripTypeScriptTypes(source.replace(/^import .*$/gm, '').replace('export function useElsewhere', 'function useElsewhere'));
type Slot = { value?: any; deps?: unknown[]; cleanup?: () => void };
let session = 1, index = 0;
const slots: Slot[] = [];
const next = () => (slots[index++] ??= {});
function changed(slot: Slot, deps: unknown[]) {
  const before = slot.deps;
  slot.deps = deps;
  return !before || deps.some((v, i) => v !== before[i]);
}
const reads: Array<{ id: string; token: string; signal?: AbortSignal; done: (value: Answer) => void; fail: (reason: Error) => void }> = [];
const hooks = {
  soundItems,
  platformSessionGeneration: () => session,
  usePlatformAccount: () => ({ token: 'user-' + session }),
  useState(initial: () => unknown) {
    const slot = next();
    slot.value ??= initial();
    return [slot.value, (v: any) => { slot.value = typeof v === 'function' ? v(slot.value) : v; }];
  },
  useMemo(f: () => unknown, deps: unknown[]) {
    const slot = next();
    if (changed(slot, deps)) slot.value = f();
    return slot.value;
  },
  useRef(value: unknown) { return next().value ??= { current: value }; },
  useEffect(f: () => (() => void) | void, deps: unknown[]) {
    const slot = next();
    if (changed(slot, deps)) { slot.cleanup?.(); slot.cleanup = f() || undefined; }
  },
  readDetail(id: string, token: string, _wait?: number, signal?: AbortSignal) {
    return new Promise<Answer>((done, fail) => { reads.push({ id, token, signal, done, fail }); });
  },
};
const run = Function(...Object.keys(hooks), body + ';return useElsewhere')(...Object.values(hooks));
function render(ids: string[]) {
  index = 0;
  return run(ids) as { items: { id: string }[]; gone: string[]; failed: number; waiting: boolean };
}
function leave() {
  slots.splice(0).forEach((slot) => slot.cleanup?.());
}
const tick = () => new Promise<void>((done) => setImmediate(done));
const item = (id: string) => ({ item: { id, name: id }, problem: '' }) as Answer;

assert.equal(render(['a', 'b', 'c', 'd']).waiting, true);
assert.deepEqual(reads.map((r) => r.id), ['a', 'b', 'c']);
// 列表重新排序、加入收藏时，共用已经发出的三份请求。取消一项只撤回它自己。
render(['e', 'b', 'c', 'd', 'a', 'f']);
assert.equal(reads.length, 3);
const keep = ['e', 'b', 'd', 'a', 'f'];
render(keep);
assert.equal(reads[2].signal?.aborted, true);
assert.deepEqual(reads.map((r) => r.id), ['a', 'b', 'c', 'e']);
assert.equal(reads.filter((r) => !r.signal?.aborted).length, 3);
reads[2].done(item('c'));
reads[0].done(item('a'));
reads[1].done({ item: null, problem: 'missing' });
reads[3].done({ item: null, problem: 'failed' });
await tick();
const partial = render(keep);
assert.deepEqual(partial.items.map((row) => row.id), ['a']);
assert.deepEqual(partial.gone, ['b']);
assert.equal(partial.failed, 1);
assert.ok(partial.waiting);
assert.deepEqual(reads.map((r) => r.id), ['a', 'b', 'c', 'e', 'd', 'f']);
assert.equal(render(keep).gone, partial.gone);
leave();
assert.ok(reads[4].signal?.aborted && reads[5].signal?.aborted);
reads[4].done(item('d'));
reads[5].done(item('f'));
await tick();

// 回来重试没读完和网络失败的项。已知缺失、已经读到的仍沿用。
render(keep);
assert.deepEqual(reads.slice(6).map((r) => r.id), ['e', 'd', 'f']);
for (const read of reads.slice(6)) read.done(item(read.id));
await tick();
const full = render(keep);
assert.equal(full.waiting, false);
assert.deepEqual(full.items.map((row) => row.id), ['a', 'e', 'd', 'f']);
assert.deepEqual(full.gone, ['b']);
assert.equal(full.failed, 0);
leave();
session++;
assert.deepEqual(render(['a']).items, []);
assert.equal(reads.at(-1)?.token, 'user-2');
leave();
assert.equal(reads.at(-1)?.signal?.aborted, true);
const offset = reads.length;
const mixed = ['x', 'y', 'z', 'good'];
render(mixed);
for (const read of reads.slice(offset)) read.fail(new TypeError('unexpected null response'));
await tick();
assert.equal(reads.at(-1)?.id, 'good', '三个异常返回都要释放位置');
reads.at(-1)!.done(item('good'));
await tick();
const settled = render(mixed);
assert.equal(settled.waiting, false);
assert.equal(settled.failed, 3);
assert.deepEqual(settled.items.map((row) => row.id), ['good']);
leave();
console.log('PASS saved detail queue, cancellation, retry and account isolation');
