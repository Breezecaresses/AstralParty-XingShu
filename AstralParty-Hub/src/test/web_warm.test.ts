import assert from 'node:assert/strict';
import { warmBoard, warmCovers, warmLetters } from '../xs/web/mods/warm.ts';

const jobs = new Map<number, () => void>();
let serial = 0;
const clock = Object.assign(new EventTarget(), {
  setTimeout(run: () => void) {
    jobs.set(++serial, run);
    return serial;
  },
  clearTimeout(id: number) { jobs.delete(id); },
});
function tick() {
  const [id, run] = [...jobs][0];
  jobs.delete(id);
  run();
}

const words: string[] = [];
const page = Object.assign(new EventTarget(), {
  hidden: false,
  fonts: { load: async (_name: string, text: string) => { words.push(text); } },
});
const hide = (hidden: boolean) => {
  page.hidden = hidden;
  page.dispatchEvent(new Event('visibilitychange'));
};
const requests: string[] = [];
const active = new Map<string, Picture>();
class Picture {
  fetchPriority = '';
  onload: (() => void) | null = null;
  onerror: (() => void) | null = null;
  set src(src: string) {
    assert.equal(this.fetchPriority, 'low');
    assert.ok(!active.has(src) && active.size < 2);
    requests.push(src);
    active.set(src, this);
  }
}
function finish(src: string, ok = true) {
  const image = active.get(src)!;
  active.delete(src);
  if (ok) image.onload!();
  else image.onerror!();
}
const drain = () => {
  while (active.size) finish([...active.keys()][0]);
};
const connection = Object.assign(new EventTarget(), { saveData: false, effectiveType: '4g' });
const browser = { connection, onLine: true };
for (const [name, value] of Object.entries({ navigator: browser, window: clock, document: page, Image: Picture })) {
  Object.defineProperty(globalThis, name, { value, configurable: true });
}

const mod = (cover: string) => ({ cover, head: cover, sub: '风', say: 'Hello' });
const list = (name: string) => Array.from({ length: 60 }, (_, i) => mod(name + i));
let pages = 0;
const preload = () => { pages++; };

// 省流量、离线或 2G 时连介绍页的预取也跳过。
for (const mode of ['save', 'offline', 'slow-2g', '2g']) {
  browser.onLine = mode !== 'offline';
  connection.saveData = mode === 'save';
  connection.effectiveType = mode;
  const stop = warmBoard(() => list(mode), preload);
  tick();
  stop();
}
assert.deepEqual([requests.length, words.length, pages], [0, 0, 0]);

// 3G 只取第一小批，一次一张。
connection.effectiveType = '3g';
const slow = warmBoard(() => list('slow'), preload);
tick();
assert.equal(active.size, 1);
finish('slow0');
assert.equal(active.size, 1);
drain();
assert.deepEqual([requests.length, pages, jobs.size], [4, 0, 0]);
slow();

// 间隔期间转到了别的格子。先取八个，后面只补当前能看到的新项。
connection.effectiveType = '4g';
const mods = list('fast');
let current = mods;
let reads = 0;
const leave = warmBoard(() => { reads++; return current; }, preload);
hide(true);
tick();
assert.equal(reads, 0);
hide(false);
assert.deepEqual([pages, reads, active.size], [1, 1, 2]);
assert.ok(words.at(-1)?.includes('fast7风Hello') && !words.at(-1)?.includes('fast8风Hello'));
hide(true);
drain();
assert.equal(requests.length, 6);
current = [...mods.slice(4, 8), ...mods.slice(10)];
tick();
assert.equal(reads, 1);
hide(false);
drain();
assert.deepEqual(requests.slice(4), [...mods.slice(0, 8), ...mods.slice(10, 26)].map((m) => m.cover));
assert.equal(words.at(-1)?.includes('fast4风Hello'), false);
assert.equal(words.at(-1)?.includes('fast10风Hello'), true);
leave();

// 两处等同一个封面，撤掉一处仍然有效。同批重复、已取过和在途都不再发；失败可重试。
const a = warmCovers(['a', 'a', 'b', 'c', 'd', 'fast25', ''].map(mod));
const b = warmCovers(['a', 'c', 'e'].map(mod));
a();
finish('a', false);
assert.deepEqual([...active.keys()], ['b', 'c']);
warmCovers([mod('a')]);
drain();
assert.deepEqual(requests.slice(28), ['a', 'b', 'c', 'e', 'a']);
b();
warmCovers([mod('fast0'), mod('fast25')]);
assert.deepEqual([...active.keys()], ['fast0'], '最老的图片已被挤出缓存');
drain();

// 切出后取消，回前台也不能再发。已有图片请求可完成，但不带出后面的队列。
const before = [requests.length, words.length, pages];
hide(true);
const cancel = warmBoard(() => list('left'), preload);
tick();
cancel();
const unopened = warmCovers(list('hidden'));
warmLetters(list('hidden'));
unopened();
hide(false);
assert.deepEqual([requests.length, words.length, pages], before);
const gone = warmBoard(() => list('gone'), preload);
tick();
gone();
drain();
assert.equal(requests.length, before[0] + 2);
assert.equal(jobs.size, 0);

// 取到一半断线、再连上时不需要切一次标签页才能继续。
const onAgain = warmCovers(['left1', 'left2', 'left3', 'left4', 'left5'].map(mod));
assert.equal(active.size, 2);
browser.onLine = false;
drain();
browser.onLine = true;
connection.effectiveType = '3g';
clock.dispatchEvent(new Event('online'));
assert.equal(active.size, 1, '恢复后按当前网络接着取');
connection.effectiveType = '4g';
connection.dispatchEvent(new Event('change'));
assert.equal(active.size, 2);
onAgain();
drain();
assert.ok(!requests.includes('left5'), '撤销后不再派发');
console.log('PASS web warm: visible batches, weak networks, shared covers, eviction, retry and cancellation');
