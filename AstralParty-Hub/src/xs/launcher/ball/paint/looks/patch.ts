import { Cells, mix, textWidth } from '../cells.ts';
import { COMMON, isGolden, type BallLook, type BallPose } from '../look.ts';
import type { BallFigure } from '../figures.ts';

/**
 * 锁边布贴：小人一针一针绣在一块布上，外面一圈锁边。它的格子只有别的样式三分之一大。
 * 布的轮廓跟着小人走，一个小人只算一次。每个姿势先拼好整块布，再变窄、压扁或者飘起来，搬到格子纸上。
 */
const N = 63;
const FIGURE_AT = 8;
const INK = COMMON.K;
const WHITE = COMMON.W;
const BRIGHT = COMMON.Y;
const AMBER = 0xc98f1e;
const THREAD = 0xfff3cc;
const GOLD: Pair = [0xffd766, 0xc97b10];
const PALE: Pair = [WHITE, 0xff9eb0];
/** 布的背面，锁边亮的和暗的。 */
const BACK: Pair = [0xfff6e0, 0xd9c49a];
type Pair = readonly [light: number, dark: number];

/** 打开的每一步：角掀起多少，金线走了多少，都是十六分之几；布比平时大几格。 */
const STEPS = [[0, 0, 0], [0, 0, 4], [8, 3, 2], [14, 8, 0], [19, 13, 0], [15, 17, 0], [16, 17, 0], [0, 0, -2]];
/** 换小人时翻过去，翻到一半剩多宽。 */
const TURNING = [N, 47, 25, 7];
/** 拎着时下半截垂着：停在手里时左右晃，走起来落在后面。从第 27 行起，四行一段。 */
const STILL = [0, 0, 0, 1, 1, 2, 2, 1, 1];
const TRAIL = [[0, 1, 2, 3, 4, 5, 5, 4, 4], [0, 0, 1, 2, 3, 4, 5, 6, 7]];

// —— 一个小人的布 ——

const OUTLINE = 1;
const STITCH_LIGHT = 2;
const STITCH_DARK = 3;
const INSIDE = 4;

interface Cloth {
  kind: Uint8Array;
  /** 锁边的第几针，顺着一圈数。 */
  seam: Int32Array;
  /** 绣着小人的地方是什么颜色，没有绣的是 -1。 */
  sewn: Int32Array;
  /** 一共几针；右下角是第几针、离左上角多远；头一行和最后一行。 */
  count: number;
  corner: number;
  far: number;
  top: number;
  low: number;
}

/** m×m 格里每一格离最近的 0 有多远：直走算 3，斜走算 4。最外面一圈不算。 */
function spread(of: Int32Array, m: number) {
  for (let y = 1; y < m - 1; y += 1) {
    for (let i = y * m + 1; i < y * m + m - 1; i += 1) of[i] = Math.min(of[i], of[i - 1] + 3, of[i - m] + 3, of[i - m - 1] + 4, of[i - m + 1] + 4);
  }
  for (let y = m - 2; y > 0; y -= 1) {
    for (let i = y * m + m - 2; i > y * m; i -= 1) of[i] = Math.min(of[i], of[i + 1] + 3, of[i + m] + 3, of[i + m + 1] + 4, of[i + m - 1] + 4);
  }
}

/** 往右、下、左、上走一步，和走完以后前面偏左、偏右的两格。 */
const GO = [[1, 0], [0, 1], [-1, 0], [0, -1]];
const LEFT = [[0, -1], [0, 0], [-1, 0], [-1, -1]];
const RIGHT = [[0, 0], [-1, 0], [-1, -1], [0, -1]];

/** 匀十二遍就圆了，再隔一个点取一个。 */
function smooth(points: number[]): number[] {
  const count = points.length;
  let now = points;
  for (let times = 0; times < 12; times += 1) now = now.map((at, i) => (now[(i + count - 1) % count] + 2 * at + now[(i + 1) % count] + 2) >> 2);
  return now.filter((_, i) => i % 2 === 0);
}

/** 锁边走的那条线：小人往外一格，填平凹进去的地方，磨圆。坐标是十六分之一格，顺时针一圈。 */
function lineAround({ ink }: BallFigure): [xs: number[], ys: number[]] {
  const m = 34;
  const near = new Int32Array(m * m).fill(99);
  const empty = ink.every((colour) => colour < 0);
  ink.forEach((colour, cell) => {
    if (!empty && colour < 0) return;
    const i = ((cell >> 4) + 9) * m + (cell & 15) + 9;
    for (const one of [i, i - 1, i + 1, i - m, i + m]) near[one] = 0;
  });
  spread(near, m);
  const shape = near.map((far) => (far <= 18 ? 99 : 0));
  spread(shape, m);

  const start = shape.findIndex((far) => far > 18);
  const startX = start % m;
  const startY = Math.floor(start / m);
  const xs: number[] = [];
  const ys: number[] = [];
  let [x, y, way] = [startX, startY, 0];
  const has = ([dx, dy]: number[]) => shape[(y + dy) * m + x + dx] > 18;
  do {
    xs.push((x - 9) * 48 + FIGURE_AT * 16);
    ys.push((y - 9) * 48 + FIGURE_AT * 16);
    x += GO[way][0];
    y += GO[way][1];
    if (has(LEFT[way])) way = (way + 3) & 3;
    else if (!has(RIGHT[way])) way = (way + 1) & 3;
  } while ((x !== startX || y !== startY) && xs.length < m * m);
  return [smooth(xs), smooth(ys)];
}

/** 一行或一列里，四格以内的小凸起削平，小缺口补平。 */
function tidy(of: Int32Array, first: number, step: number, count: number) {
  let last = 0;
  let from = 0;
  for (let i = 1; i < count; i += 1) {
    const now = of[first + i * step];
    if (now === of[first + (i - 1) * step]) continue;
    if (from > 0 && i - from <= 4) {
      for (let j = from; j < i; j += 1) of[first + j * step] = now;
      from = last;
    } else {
      last = from;
      from = i;
    }
  }
}

function cut(figure: BallFigure): Cloth {
  const [xs, ys] = lineAround(figure);
  const points = xs.length;
  const until = [0];
  for (let i = 0; i < points; i += 1) {
    const j = (i + 1) % points;
    const w = Math.abs(xs[j] - xs[i]);
    const h = Math.abs(ys[j] - ys[i]);
    until.push(until[i] + Math.max(w, h) + ((Math.min(w, h) * 3) >> 3));
  }
  const length = until[points];
  // 一针大约两格，正好走满一圈。
  const count = 2 * Math.floor((length + 32) / 64);

  // 每一小段线管周围四格以内：离线多远，在哪一边，对着第几针。
  const nowhere = 1 << 30;
  const near = new Int32Array(N * N).fill(nowhere);
  const side = new Uint8Array(N * N);
  const seam = new Int32Array(N * N);
  const within = (at: number) => Math.max(0, Math.min(N - 1, at));
  for (let i = 0; i < points; i += 1) {
    const j = (i + 1) % points;
    const [ax, ay] = [xs[i], ys[i]];
    const [sx, sy] = [xs[j] - ax, ys[j] - ay];
    const square = Math.max(1, sx * sx + sy * sy);
    const [x0, x1] = [within((Math.min(ax, xs[j]) >> 4) - 4), within((Math.max(ax, xs[j]) >> 4) + 4)];
    const [y0, y1] = [within((Math.min(ay, ys[j]) >> 4) - 4), within((Math.max(ay, ys[j]) >> 4) + 4)];
    for (let y = y0; y <= y1; y += 1) {
      for (let x = x0; x <= x1; x += 1) {
        const vx = x * 16 + 8 - ax;
        const vy = y * 16 + 8 - ay;
        const along = Math.max(0, Math.min(square, vx * sx + vy * sy));
        const qx = vx - Math.floor((sx * along) / square);
        const qy = vy - Math.floor((sy * along) / square);
        const far = qx * qx + qy * qy;
        const k = y * N + x;
        if (far >= near[k]) continue;
        near[k] = far;
        side[k] = sx * vy - sy * vx > 0 ? 1 : 0;
        seam[k] = Math.floor(((until[i] + Math.floor(((until[i + 1] - until[i]) * along) / square)) * count) / length) % count;
      }
    }
  }

  // 线里面，加上线外面四格，就是整块布；最外面两格是黑边，再往里五格是锁边。
  const all = N + 2;
  const body = new Int32Array(all * all);
  for (let y = 0; y < N; y += 1) {
    let inside = 0;
    for (let x = 0; x < N; x += 1) {
      const k = y * N + x;
      if (near[k] < nowhere) inside = side[k];
      if (inside || near[k] <= 4096) body[(y + 1) * all + x + 1] = 99;
    }
  }
  for (let i = 1; i <= N; i += 1) {
    tidy(body, i * all, 1, all);
    tidy(body, i, all, all);
  }
  spread(body, all);
  const cloth: Cloth = { kind: new Uint8Array(N * N), seam, sewn: new Int32Array(N * N).fill(-1), count, corner: 0, far: 0, top: N, low: 0 };
  for (let k = 0; k < N * N; k += 1) {
    const x = k % N;
    const y = (k - x) / N;
    const deep = body[(y + 1) * all + x + 1];
    if (!deep) continue;
    const stitch = seam[k] & 1 ? STITCH_DARK : STITCH_LIGHT;
    cloth.kind[k] = deep <= 7 ? OUTLINE : deep > 21 || near[k] === nowhere ? INSIDE : stitch;
    cloth.top = Math.min(cloth.top, y);
    cloth.low = y;
    if (x + y > cloth.far) {
      cloth.far = x + y;
      cloth.corner = seam[k];
    }
  }

  // 小人一格是一个十字：四角和中间是本色，其余的暗一点；快要全黑的反过来亮一点。
  figure.ink.forEach((colour, cell) => {
    if (colour < 0) return;
    const black = Math.max(colour >> 16, (colour >> 8) & 255, colour & 255) < 60;
    const between = black ? mix(colour, WHITE, 0.08) : mix(colour, 0x120a2a, 0.1);
    const at = (FIGURE_AT + (cell >> 4) * 3) * N + FIGURE_AT + (cell & 15) * 3;
    for (let i = 0; i < 9; i += 1) cloth.sewn[at + Math.floor(i / 3) * N + (i % 3)] = i % 2 ? between : colour;
  });
  return cloth;
}

const cloths = new WeakMap<BallFigure, Cloth>();
function clothOf(figure: BallFigure): Cloth {
  const known = cloths.get(figure) ?? cut(figure);
  cloths.set(figure, known);
  return known;
}

// —— 拼起来 ——

const face = new Cells(N, 0);

/** 锁边的颜色，平时的和走到金线的。 */
const plainOf = (f: BallFigure): Pair => [f.light, f.dark];
const goldOf = (f: BallFigure): Pair => (isGolden(f) ? PALE : GOLD);

/** 把整块布拼在 face 上。glint 是平时那一小段金线走到第几针，0 是没有。 */
function sew(cloth: Cloth, f: BallFigure, lift: number, gold: number, glint: number) {
  const { kind, seam, sewn, count, corner, far } = cloth;
  const { ink } = face;
  const reach = (gold * count) >> 5;
  const plain = plainOf(f);
  const golden = goldOf(f);
  face.clear();
  for (let k = 0; k < ink.length; k += 1) {
    const part = kind[k];
    if (sewn[k] >= 0) ink[k] = sewn[k];
    else if (part === OUTLINE) ink[k] = INK;
    else if (part === INSIDE) ink[k] = f.mid;
    else if (part) {
      // 金线从掀起来的角往两头走。
      const from = (seam[k] - corner + count) % count;
      const on = Math.min(from, count - from) < reach || (glint > 0 && from >= glint && from < glint + 4);
      ink[k] = (on ? golden : plain)[part === STITCH_LIGHT ? 0 : 1];
    }
  }
  if (!lift) return;

  // 沿着 x + y = fold 折过来：先投影子，再画背面，最后描折痕。
  const fold = far - ((Math.max(10, (far - 80) >> 1) * lift) >> 4);
  const shadow = lift < 11 ? 1 : lift < 17 ? 2 : 3;
  const beyond = (over: number, draw: (x: number, y: number, part: number) => void) => {
    for (let y = Math.max(0, fold + over - N + 1); y < N; y += 1) {
      for (let x = Math.max(0, fold + over - y); x < N; x += 1) draw(x, y, kind[y * N + x]);
    }
  };
  const on = (x: number, y: number) => x >= 0 && x < N && y >= 0 && y < N;
  beyond(1, (x, y, part) => {
    const [tx, ty] = [fold - y - shadow, fold - x - 1];
    const k = ty * N + tx;
    if (part && on(tx, ty) && ink[k] >= 0) ink[k] = mix(ink[k], INK, 0.3);
  });
  beyond(1, (x, y, part) => {
    const [tx, ty] = [fold - y, fold - x];
    if (part && on(tx, ty)) ink[ty * N + tx] = part === OUTLINE ? INK : BACK[part === STITCH_DARK ? 1 : 0];
  });
  beyond(-1, (x, y, part) => {
    if (x + y > fold + 1) ink[y * N + x] = -1;
    else if (part) ink[y * N + x] = INK;
  });
}

/** 缝着倍率的布标。等会儿整块要翻过来时，数字先反着写。 */
function label(c: Cells, speed: string, x: number, y: number, blinks: boolean, turned: boolean) {
  const wide = 49;
  for (let j = 0; j < 21; j += 1) {
    for (let i = 0; i < wide; i += 1) {
      const u = Math.min(i, wide - 1 - i);
      const v = Math.min(j, 20 - j);
      if (u + v < 2) continue;
      const cloth = blinks || j > 16 ? AMBER : BRIGHT;
      c.put(x + i, y + j, u < 2 || v < 2 ? INK : v === 2 && u > 2 && (i + 1) % 5 < 3 ? THREAD : cloth);
    }
  }
  c.largeText(speed, blinks ? WHITE : INK, x + ((wide - 3 * textWidth(speed)) >> 1), y + 3, 3, turned);
}

/** 翻到只剩一条边。有布标的地方厚一点。 */
function rim(c: Cells, { top, low }: Cloth, colours: Pair, fast: boolean) {
  const x = 31;
  for (let y = top; y <= low; y += 1) {
    c.fill(x - 3, y, 7, 1, INK);
    if (y >= top + 2 && y <= low - 2) c.fill(x - 1, y, 3, 1, colours[y & 2 ? 0 : 1]);
  }
  if (!fast) return;
  c.fill(x - 4, 42, 9, 21, INK);
  c.fill(x - 2, 44, 5, 15, BRIGHT);
  c.fill(x - 2, 59, 5, 2, AMBER);
}

/** 整块布多宽、多高，往下挪几格。 */
function sizeIn(p: BallPose, larger: number): [wide: number, high: number, down: number] {
  const wide = p.hide ? TURNING[p.hide] : 0;
  const size = N + larger;
  if (p.carry) return [wide || size, size, -3];
  if (p.press) return [wide || N - 4, N - 4, 1];
  if (p.land) return p.land === 1 ? [wide || N + 2, N - 4, 2] : [wide || N - 2, N + 2, -1];
  if (p.hop) return p.hop === 1 ? [wide || N - 2, N - 2, 0] : [wide || N + 4, N + 4, 0];
  return [wide || size, size, 0];
}

export const PATCH: BallLook = {
  id: 'patch',
  name: { zh: '锁边布贴', en: 'Patch' },
  side: N,
  margin: 9,
  opening: [1, 2, 3, 4, 5, 6],
  closing: [3, 2, 7, 0],
  hopping: [1, 2],
  idling: [1, 2, 3, 4, 5, 6, 7, 8, 9, 0, 0, 0, 10, 11, 10],
  ms: { open: 65, close: 55, hop: 75, idle: 90 },
  draw(c, f, p) {
    const cloth = clothOf(f);
    const fast = p.speed !== '';
    const [turned, gold, larger] = STEPS[p.open];
    // 平时只翘一下角；拎着走时掀开的角跟着扇。
    let lift = turned;
    if (!p.open && p.idle > 9) lift = p.idle === 10 ? 8 : 10;
    else if (lift && p.carry === 2) lift += 3;
    sew(cloth, f, lift, gold, !p.open && p.idle > 0 && p.idle < 10 ? (cloth.count >> 2) + p.idle * 4 : 0);

    const [wide, high, down] = sizeIn(p, larger);
    const left = 31 - (wide >> 1);
    const top = 31 - (high >> 1) + down;
    // 缝着布标的那一截是硬的，一起动。
    const sway = (y: number) => {
      if (!p.carry || y < 27) return 0;
      const at = ((fast && y > 41 ? 50 : y) - 27) >> 2;
      return p.lean ? p.lean * TRAIL[p.carry - 1][at] : p.carry === 1 ? STILL[at] : -STILL[at];
    };
    // 布标跟着布一起翻。
    if (p.hide && fast) label(face, p.speed, 7, 42, p.tick !== 0, c.mirror);
    if (p.hide === 3) {
      rim(c, cloth, p.open ? goldOf(f) : plainOf(f), fast);
      return;
    }
    const halfway = (at: number, from: number, to: number) => Math.floor(((2 * at + 1) * to) / (2 * from));
    for (let j = 0; j < high; j += 1) {
      const y = halfway(j, high, N);
      const x = left + sway(y);
      let first = -1;
      let last = 0;
      for (let i = 0; i < wide; i += 1) {
        const colour = face.ink[y * N + halfway(i, wide, N)];
        if (colour < 0) continue;
        if (first < 0) first = i;
        last = i;
        c.put(x + i, top + j, colour);
      }
      // 变窄以后左右的黑边会细掉，补成两格。
      if (!p.hide || first < 0) continue;
      c.fill(x + first, top + j, 2, 1, INK);
      c.fill(x + last - 1, top + j, 2, 1, INK);
    }
    if (!p.hide && fast) label(c, p.speed, 7 + left + halfway(31, N, wide) - 31 + sway(48), 42 + top + halfway(52, N, high) - 52, p.tick !== 0, c.mirror);
  },
};
