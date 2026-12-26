/** 首页的棋盘：各种窗口里格子放得下、字看得清、点哪儿算哪格都对得上。 */
import assert from 'node:assert/strict';
import { cornersOf, mod, nearest, onPath } from '../xs/web/home/board/path.ts';
import { planBoard, planStage, type Room } from '../xs/web/home/board/plan.ts';

const isSmall = (width: number, height: number) => width <= 700 || (width <= 1000 && height <= 499);
const room = (width: number, height: number, dpr = 1): Room => {
  const small = isSmall(width, height);
  return { width: width - (small ? 0 : 15), height, dpr, small, pad: small ? 16 : width <= 1000 ? 24 : 56, top: small ? 56 : 72, bottom: small ? 64 : 0 };
};

const WINDOWS: ReadonlyArray<readonly [number, number]> = [
  [1536, 730], [1536, 816], [1440, 900], [1920, 950], [2560, 1300], [1366, 650], [1280, 600], [1280, 720], [1180, 820], [1024, 768],
  [820, 1180], [768, 1024], [768, 730], [960, 540], [701, 900], [701, 1200],
  [390, 664], [390, 844], [360, 640], [412, 785], [430, 932], [320, 568], [600, 960], [700, 900], [844, 390], [932, 430], [667, 375],
];

for (const [width, height] of WINDOWS) {
  for (const dpr of [1, 1.25, 2]) {
    const at = `${width}×${height}（${dpr} 倍）`;
    const now = room(width, height, dpr);
    const G = planBoard(now);
    const stage = planStage(G);
    assert.equal(G.small, now.small, `${at} 用哪种摆法`);
    assert.ok(G.t >= 60, `${at} 格子太小：${G.t}`);
    assert.ok(G.sx >= G.t + 7 && G.sy >= G.t + 7, `${at} 格子之间没有缝`);
    if (!G.small) {
      assert.ok(G.W <= now.width - 2 * now.pad + 0.5, `${at} 棋盘比页面宽`);
      assert.ok(Math.abs(G.t * dpr - Math.round(G.t * dpr)) < 1e-6, `${at} 边长不是整数个屏幕像素`);
      assert.equal(G.P, 2 * (G.C + G.R) - 4, `${at} 一圈几格`);
    } else {
      const xs = Array.from({ length: G.C }, (_, s) => onPath(G, s)[0]);
      assert.ok(xs[0] <= 0 && xs[xs.length - 1] >= G.W - G.t, `${at} 上排没有铺满屏幕`);
      assert.ok(Math.abs(xs[(G.C - 1) / 2] + G.t / 2 - G.W / 2) <= 1, `${at} 正中那一格没有对准中线`);
    }
    // 大字、按钮、骰子都要放得下
    const least = G.small ? 30 : 26;
    assert.ok(stage.h >= least, `${at} 大字只有 ${stage.h}`);
    assert.ok(stage.h * 8.05 <= stage.left + 9, `${at} 八个字排不下一行`);
    assert.ok(stage.big >= 80, `${at} 骰子只有 ${stage.big}`);
    const inside = G.ih - 2 * stage.py;
    const used = G.small && !stage.low
      ? stage.h * 1.95 + stage.big * 1.05 + 2 * stage.row + 3 * stage.gy
      : stage.h * 1.95 + 2 * stage.row + 2 * stage.gy;
    assert.ok(used <= inside + 1, `${at} 中间放不下：要 ${Math.round(used)}，只有 ${Math.round(inside)}`);
    assert.ok(Number.isInteger(stage.pointer) && !cornersOf(G).includes(stage.pointer), `${at} 停在了角上`);
  }
}

// 走一整圈：每一步都只挪一格的距离，不会跳
const G = planBoard(room(1536, 730));
for (let s = 0; s < G.P; s += 0.25) {
  const [x1, y1] = onPath(G, s);
  const [x2, y2] = onPath(G, mod(s + 0.25, G.P));
  assert.ok(Math.abs(Math.hypot(x2 - x1, y2 - y1) - G.sx / 4) < 0.01, `第 ${s} 格往前跳了`);
}
// 圈上放不下的，停在左上角底下
assert.deepEqual(onPath(G, G.P + 3), onPath(G, 0));

// 指着哪一格的正中，就算哪一格；离开圈要报出多远
for (const shape of [G, planBoard(room(390, 844))]) {
  for (let s = 0; s < shape.P; s++) {
    const [x, y] = onPath(shape, s);
    if (shape.small && (x < 0 || x + shape.t > shape.W)) continue; // 手机上左右两边在屏幕外面，点不到
    const near = nearest(shape, x + shape.t / 2, y + shape.t / 2);
    const away = Math.min(mod(near.s - s, shape.P), mod(s - near.s, shape.P));
    assert.ok(away < 1e-6 && near.off === 0, `指着第 ${s} 格，算成了 ${near.s}`);
  }
}
assert.ok(nearest(G, G.W / 2, G.H / 2).off > 100, '棋盘正中不该算在圈上');
assert.equal(nearest(G, G.W / 2, 4).side, 0);
assert.equal(nearest(G, G.W - 4, G.H / 2).side, 1);
assert.equal(nearest(G, G.W / 2, G.H - 4).side, 2);
assert.equal(nearest(G, 4, G.H / 2).side, 3);

console.log('web_board ok');
