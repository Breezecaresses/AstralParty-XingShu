import assert from 'node:assert/strict';
import { cornersOf, mod, onPath } from '../xs/web/home/board/path.ts';
import { planBoard } from '../xs/web/home/board/plan.ts';
import { Ring } from '../xs/web/home/board/ring.ts';

let now = 1000;
let frame = 0;
const jobs = new Map<number, FrameRequestCallback>();
Object.defineProperty(performance, 'now', { value: () => now, configurable: true });
Object.assign(globalThis, {
  window: globalThis,
  document: { timeline: { get currentTime() { return now; } } },
  requestAnimationFrame: (run: FrameRequestCallback) => { jobs.set(++frame, run); return frame; },
  cancelAnimationFrame: (id: number) => jobs.delete(id),
});
function tick() {
  now += 1000 / 60;
  const batch = [...jobs.values()];
  jobs.clear();
  batch.forEach((run) => run(now));
}

const shape = (small: boolean, dpr: number) => planBoard({
  width: small ? 390 : 1440, height: small ? 844 : 900, dpr, small,
  pad: small ? 16 : 56, top: small ? 56 : 72, bottom: small ? 64 : 0,
});
const tiles = Array.from({ length: 1000 }, () => ({
  style: {}, animate: () => ({ cancel() {}, startTime: 0 }),
} as unknown as HTMLElement));
const all = tiles.map((_, i) => i);
const ring = new Ring({ tiles });

// 沿用逐格计算的规则对照整份清单。没在筛选结果里的格子也不能残留在上一帧的位置。
function check(born = Infinity, still = ring.still) {
  const G = ring.G!;
  const scale = still ? window.devicePixelRatio || 1 : 100;
  const shown = new Set<number>();
  const corners = [...cornersOf(G), G.P];
  ring.list.forEach((k, i) => {
    const s = ring.laid ? ring.laid[i] : mod(ring.o + i, ring.L);
    const distance = Math.min(...corners.map((corner) => Math.abs(s - corner)));
    assert.equal(ring.seen(i), s < G.P && distance >= 0.55);
    if (s >= G.P || s - Math.max(...corners.filter((c) => c <= s)) > born) return;
    // 靠近左上角的两个方向都要渐隐，完全显出后还给 CSS 控制透明度。
    const alpha = distance >= 0.92 ? 1 : distance <= 0.36 ? 0 : Math.round(((distance - 0.36) / (0.92 - 0.36)) * 100) / 100;
    assert.equal(tiles[k].style.opacity, alpha === 1 ? '' : String(alpha));
    const [x, y] = onPath(G, s);
    const q = (n: number) => Math.round(n * scale) / scale;
    assert.equal(tiles[k].style.transform, `translate3d(${q(x)}px,${q(y)}px,0)`);
    shown.add(k);
  });
  tiles.forEach((tile, k) => assert.equal(tile.style.visibility, shown.has(k) ? 'visible' : 'hidden'));
}

for (const small of [true, false]) {
  const dpr = small ? 2.625 : 1.25;
  Object.assign(globalThis, { devicePixelRatio: dpr });
  const G = shape(small, dpr);
  ring.measure(G);
  ring.load([17]);
  for (const corner of [...cornersOf(G), G.P]) {
    for (const gap of [0, 0.35, 0.36, 0.54, 0.55, 0.72, 0.91, 0.92, 0.93]) {
      for (const direction of [-1, 1]) {
        ring.o = corner + direction * gap;
        ring.draw();
        check();
      }
    }
  }
  const sparse = all.filter((k) => k % 3 === 1).reverse();
  for (const size of [0, 1, G.P - 1, G.P, G.P + 1, G.P + 2, G.P + 3, sparse.length]) {
    ring.load(sparse.slice(0, size));
    for (const o of [0, -1e-14, -0.5, 1 - 1e-14, G.P, -G.P - 0.8, 1e4, 1e17, -1e17, 0.25]) {
      ring.o = o;
      ring.draw();
      check();
    }
  }
  ring.lay([190, 999, 201], [1, 2, 3]);
  check();
  ring.measure(shape(!small, dpr));
  check();
}

Object.assign(globalThis, { devicePixelRatio: 1 });
const desk = shape(false, 1);
ring.measure(desk);
let reads = 0;
const counted = new Proxy(all, {
  get(list, key) {
    if (typeof key === 'string' && /^\d+$/.test(key)) reads++;
    return Reflect.get(list, key);
  },
});
ring.load(counted, all.length - 1.25);
ring.go(true);
const at = ring.o;
reads = 0;
void ring.enter();
let work = reads;
check(0);
for (let i = 0; i < 120; i++) {
  reads = 0;
  tick();
  work += reads;
  check(ring.o - at);
}
assert.ok(work <= 121 * (desk.P + 2) * 2, '每帧只看圈上的格子和刚刚走出去的格子');

// 浏览器匀速动画会把所有元素设为可见。收回手动绘制时，哪怕位置没变也要重新隐藏圈外的格子。
for (let i = 0; i < 120; i++) tick();
assert.equal(jobs.size, 0);
assert.ok(tiles.every((tile) => tile.style.visibility === 'visible'));
ring.go(false);
check(Infinity, true); // 交接时先按停住的像素位置画，再排下一帧减速。
tick();
check();
ring.go(true);
for (let i = 0; i < 120; i++) tick();
assert.ok(tiles.every((tile) => tile.style.visibility === 'visible'));
ring.draw(); // 直接要求重画时，也要处理匀速开始时放出来的格子。
check();
ring.dispose();
assert.equal(jobs.size, 0);
console.log('PASS ring: placement, wrap, filters, entry, resize, animation handoff;', work, 'index reads in 121 draws');
