import { GRAND, type Pose } from './coin.ts';

/* 奖章怎么动，拿到奖章时的演出，和一批奖章合成一枚的演出：这里只说每一刻东西在哪里，不管画在哪里。时间都是毫秒。 */

const clamp = (v: number) => Math.max(0, Math.min(1, v));
/** 从 from 到 to 走了几成，0 到 1。 */
export const part = (t: number, from: number, to: number) => clamp((t - from) / (to - from));
/** 先快后慢。 */
export const out = (v: number) => 1 - (1 - clamp(v)) ** 3;
/** 两头慢，中间快。 */
export const both = (v: number) => (clamp(v) < 0.5 ? 4 * clamp(v) ** 3 : 1 - (2 - 2 * clamp(v)) ** 3 / 2);
/** 冲过一点再回来。 */
export const back = (v: number) => (v >= 1 ? 1 : 1 + 2.7 * (clamp(v) - 1) ** 3 + 1.7 * (clamp(v) - 1) ** 2);
export const mix = (a: number, b: number, v: number) => a + (b - a) * v;

const TURN = 2 * Math.PI;
/** 来回晃，越晃越小：a 是晃多大，slow 是停得多慢，fast 是晃一个来回多久。 */
const ring = (t: number, a: number, slow: number, fast: number) => (t <= 0 ? 0 : a * Math.exp(-t / slow) * Math.sin((TURN * t) / fast));
/** 落地以后第 t 毫秒压扁多少，a 是刚落地那一下。 */
const lands = (t: number, a = 0.17) => a * Math.exp(-t / 110) * Math.cos((TURN * t) / 300);

/** 奖章的一个姿势。转身和扫光要重画格子，其余三个只挪动画好的图；没写的是 0。 */
export interface Move extends Pose {
  /** 往右倒多少，弧度。 */
  tilt?: number;
  /** 离地几格。 */
  up?: number;
  /** 压扁多少，负的是拉长。 */
  squash?: number;
}

/**
 * 右边大的一枚，走到第 t 毫秒的样子：蹲一下，跳起来转一圈，落地晃两下，光扫过去，再静到下一轮。
 * side 是它的宽高多少格：大奖章重，跳得低、晃得小。
 */
export function hopPose(t: number, side: number): Move {
  const now = t % 6000;
  if (now < 350 || (now >= 530 && now < 550) || now >= 3400) return {};
  if (now < 530) return { squash: 0.13 * Math.sin(Math.PI * ((now - 350) / 240) ** 0.8) };
  const grand = side === GRAND;
  if (now < 1150) {
    const v = part(now, 550, 1150);
    return { spin: TURN * v * v * (3 - 2 * v), up: (grand ? 8 : 13) * 4 * v * (1 - v), squash: -0.05 * Math.abs(1 - 2 * v) };
  }
  const since = now - 1150;
  return { squash: lands(since), tilt: ring(since, grand ? 0.035 : 0.13, 420, 500), sheen: now < 2700 ? undefined : part(now, 2700, 3400) };
}
/** 刚合成的那枚从这里接着走：先站着，不然刚转完三圈又马上跳。 */
export const HOP_MERGED = 3400;

/** 架子上隔多久轮到下一枚。 */
const ROCK = 2000;
/** 架子上有 count 枚，第 t 毫秒轮到第几枚。 */
export const rockTurn = (t: number, count: number) => (count > 0 ? Math.floor(t / ROCK) % count : -1);
/** 轮到的那一枚，像不倒翁一样晃几下。 */
export function rockPose(t: number, side: number): Move {
  const now = t % ROCK;
  return now < 1800 ? { tilt: ring(now, side === GRAND ? 0.08 : 0.24, 450, 720) } : {};
}

/** 这个姿势的图放到哪里：正中间挪 (x, y) 格，先横着放大 wide 倍、竖着 high 倍，再顺时针转 tilt。 */
export function standAt({ tilt = 0, up = 0, squash = 0 }: Move, side: number) {
  const grand = side === GRAND;
  /** 脚底离正中间几格。 */
  const foot = grand ? 35 : 29;
  const [wide, high] = [1 + 0.7 * squash, 1 - squash];
  // 扭蛋是圆底，绕着圆心转，同时在地上滚过去；大奖章是平底，绕着底边的角倒。
  const [cx, cy, rolls] = grand ? [24 * Math.sign(tilt), foot, 0] : [0, foot - 27, 27 * tilt];
  const [cos, sin] = [Math.cos(tilt), Math.sin(tilt)];
  // 以脚底为准压扁以后，正中间比那个点低多少。
  const low = foot * (1 - high) - cy;
  return { x: cx - cx * cos - low * sin + rolls, y: cy - cx * sin + low * cos - up, wide, high };
}

/** 看着随便、其实每次都一样的数，0 到 1。 */
function chance(i: number, k: number): number {
  let v = (Math.imul(i, 73856093) ^ Math.imul(k + 7, 19349663)) >>> 0;
  v = Math.imul(v ^ (v >>> 13), 1274126177) >>> 0;
  return ((v ^ (v >>> 16)) >>> 0) / 4294967296;
}

/** 飞出去的一小块，x、y 是它的正中间。alpha 是 0 就不用画。 */
export interface Spark {
  x: number;
  y: number;
  w: number;
  h: number;
  alpha: number;
  ink: string;
}

const [WHITE, YELLOW, PINK, VIOLET] = ['#ffffff', '#ffc83d', '#ff4f93', '#a78bfa'];

export const PARADE = {
  /** 到这里，奖章和它的名字都看得清了。在这以前被打断的，不算演过。 */
  named: 1420,
  /** 从这里开始收场。有人点了，就跳到这里。 */
  leaves: 3300,
  ends: 3700,
  /** 横条和名字各斜多少度，右边高。 */
  barTilt: 5.7,
  nameTilt: 3.4,
  /** 奖章落下来以后一格多大，它后面的光的直径。 */
  medal: 5,
  rays: 648,
  /** 名字和它下面那一行的字号。 */
  name: 112,
  line: 40,
} as const;

/**
 * 拿到奖章：斜着的横条扫进来，奖章砸在上面、整颗转一圈，名字落下来。
 * 长度都按窗口高 1080 算，从左上角量起，画的时候乘上窗口高除以 1080；width 是按这样算窗口有多宽，side 是奖章的宽高多少格。
 */
export function paradeAt(t: number, width: number, side: number) {
  const high = 1080;
  const { named, leaves, ends } = PARADE;
  const middle = high * 0.41;
  const stays = 1 - both(part(t, leaves, ends - 50));
  const away = (1 - stays) * width * 0.75;
  const leaving = t > leaves;

  // 横条是斜的，要比窗口长一些，两头才不露出来。
  const length = width * 1.16 * (leaving ? stays : out(part(t, 300, 600)));
  const bar = { x: leaving ? width * 1.08 - length / 2 : length / 2 - width * 0.08, y: high * 0.49, w: length, h: high * 0.7 };

  const hit = t > 950;
  const falls = part(t, 700, 950);
  const shakes = hit ? Math.sin(t / 12) * 18 * (1 - part(t, 950, 1200)) : 0;
  const medal = {
    x: width / 2 + away + shakes,
    y: middle + shakes,
    /** 一格多大，还没出来时是 0。 */
    cell: t <= 700 ? 0 : PARADE.medal * (hit ? 1 : mix(4, 1, falls * falls)),
    spin: !hit ? falls * TURN : t < 1950 ? TURN * out(part(t, 950, 1950)) : 0,
    // 砸下来压一下，转完一圈再晃几下。
    squash: hit ? lands(t - 950) : 0,
    tilt: ring(t - 1950, side === GRAND ? 0.1 : 0.3, 550, 720),
    sheen: t > 2100 && t < 2700 ? part(t, 2100, 2700) : undefined,
  };
  /** size 是直径，turn 是度。 */
  const rays = { x: medal.x, y: middle, size: PARADE.rays * out(part(t, 850, 1050)) * stays, turn: (t * 0.038) % 360 };

  const flies = part(t, 950, 1650);
  const large = flies < 0.5;
  const sparks = Array.from({ length: 28 }, (_, i): Spark => {
    const a = (i * TURN) / 28;
    const far = 32 * PARADE.medal + out(flies) * width * (0.1 + 0.22 * chance(i, 0));
    return {
      x: width / 2 + Math.cos(a) * far * 1.3,
      y: middle + Math.sin(a) * far * 0.8,
      w: large ? 24 : 12,
      h: large ? 12 : 6,
      alpha: hit && flies < 1 && !leaving ? 1 : 0,
      ink: [WHITE, YELLOW, PINK][i % 3],
    };
  });

  const drops = part(t, 1250, named);
  return {
    /** 后面压暗多少。 */
    dim: 0.45 * part(t, 200, 500) * stays,
    /** 整个窗口闪白多少。 */
    flash: t > 930 && t < 1060 ? 0.75 * (1 - part(t, 960, 1060)) : 0,
    bar,
    rays,
    medal,
    sparks,
    /** x、y 是字的正中间，size 是字号，scale 是落下来时放大几倍。 */
    name: { x: width / 2 + away, y: high * 0.63, size: PARADE.name, scale: mix(3, 1, drops * drops), alpha: Math.min(drops, stays) },
    /** 名字下面那一行。 */
    line: { x: width / 2 + away, y: high * 0.715, size: PARADE.line, alpha: Math.min(part(t, 1600, 1720), stays) },
  };
}

export const POP = {
  /** 跳出来，落地。 */
  lands: 520,
  /** 和 PARADE 里的一样：到这里看得清了，从这里开始收场。 */
  named: 900,
  leaves: 2800,
  ends: 3150,
  /** 奖章跳多高，从停下的地方往右多远跳过来。 */
  up: 74,
  from: 34,
} as const;
/** 名字板先收这么久，奖章再回去。 */
const FOLDS = 120;
/** 字的两边各空多少；名字板外面的边多宽。 */
const [BESIDE, RIM] = [20, 3];

/** 名字板多高；名字和它下面那一行的字号，各离板的正中间多远。奖章小的时候（最小的窗口），板也小一些，不然会从奖章后面露出来。 */
export const popSizes = (side: number) => (side < 80 ? { high: 48, name: 21, nameY: -7, line: 12, lineY: 14 } : { high: 60, name: 26, nameY: -9, line: 13, lineY: 18 });

/** 停在哪里。dock 是启动栏，side 是奖章的边长，words 是字有多宽；单位都是像素。 */
export function popPlace(dock: { left: number; right: number; top: number }, side: number, words: number) {
  const stop = dock.right - 250;
  const beside = side / 2 + 2 * BESIDE;
  // 板最多伸到和启动栏左边对齐，再长就把字缩小。
  const room = Math.max(0, Math.min(words, stop - dock.left - beside - RIM));
  return { stop, floor: dock.top + 1, side, words: room, full: room + beside, high: popSizes(side).high };
}

/** 第 t 毫秒要它提前走，最早从什么时候开始收场：还在半空的，先落了地。 */
export const popLeaves = (t: number) => Math.min(POP.leaves, Math.max(t, POP.lands - FOLDS));

/** 拿到普通、稀有的奖章：从启动栏后面跳出来转一圈，落稳，名字板往左展开，再收起来沉回去。leaves 是从什么时候开始收场。 */
export function popAt(t: number, { stop, floor, side, full, high }: ReturnType<typeof popPlace>, leaves: number = POP.leaves) {
  const v = part(t, 0, POP.lands);
  const since = t - POP.lands;
  const gone = both(part(t, leaves + FOLDS, leaves + POP.ends - POP.leaves));
  const x = mix(stop + POP.from, stop, v * (1 - gone));
  // 脚底离正中间 29 格。藏着的时候，比站着低一整枚。
  const y = floor - (side * 29) / 64 - POP.up * 4 * v * (1 - v) + (1 - Math.min(1, v * 2.2) + gone) * side;
  return {
    /** x、y 是正中间。启动栏上沿以下的不画。 */
    medal: {
      x,
      y,
      spin: since < 0 ? TURN * v : 0,
      squash: since < 0 ? -0.04 : lands(since, 0.15),
      tilt: ring(since - 100, 0.2, 420, 620),
      sheen: since > 1000 && since < 1500 ? part(since, 1000, 1500) : undefined,
    },
    /** 右边在奖章正中间，y 是上下的正中间，w 是展开了多宽。left 是字从哪里写起，板没展开也不动。 */
    board: {
      right: x,
      y: Math.min(y + side * 0.04, floor - high / 2 - 6),
      w: full * out(part(Math.min(t, leaves), 640, 900)) * (1 - both(part(t, leaves, leaves + 200))),
      left: x - full + BESIDE,
    },
    /** 字有多清楚。 */
    words: part(t, 760, POP.named),
  };
}

/** 合成：meets 时飞到一起、大奖章出现，ends 时演完。 */
export const MERGE = { meets: 1100, ends: 3000 } as const;

interface Place {
  x: number;
  y: number;
}

/** 合成时，count 枚里的第 index 枚在哪里。from、to 和绕多远的 around 用什么单位，出来就是什么单位；size 是大小，架子上是 1；turn 是滚了多少度，到的时候正好是正的。 */
export function flyAt(t: number, index: number, count: number, from: Place, to: Place, around: number) {
  const v = part(t, 0, MERGE.meets);
  const a = (index * TURN) / count + v * 9;
  const far = Math.sin(v * Math.PI) * around;
  return {
    x: mix(from.x, to.x, both(v)) + Math.cos(a) * far,
    y: mix(from.y, to.y, both(v)) + Math.sin(a) * far,
    size: 1 - 0.5 * v,
    turn: 720 * v,
  };
}

/** 合成时，大奖章和它后面的光。size、rays 都是 1 为正常大小，还没出现时是 0。 */
export function mergeAt(t: number) {
  const { meets, ends } = MERGE;
  if (t < meets) return { size: 0, spin: 0, flash: 0, rays: 0 };
  return {
    size: Math.max(0.05, back(part(t, meets, meets + 320))),
    // 越转越慢，演完时正好是正面，右边那枚从 HOP_MERGED 接着走。
    spin: 3 * TURN * out(part(t, meets, ends)),
    flash: 0.8 * (1 - part(t, meets, meets + 140)),
    rays: out(part(t, meets, meets + 400)) * (1 - part(t, ends - 400, ends)),
  };
}

const [ROCKETS, EACH] = [4, 14];

/** 合成以后的四朵烟花。大奖章在 (0, 0)，wide、high 是烟花离它多远，cell 是一格多大。 */
export function fireworksAt(t: number, wide: number, high: number, cell: number): Spark[] {
  return Array.from({ length: ROCKETS * EACH }, (_, index) => {
    const rocket = Math.floor(index / EACH);
    const k = index % EACH;
    const v = part(t, MERGE.meets + 80 + rocket * 190, MERGE.meets + 1050 + rocket * 190);
    const a = (k * TURN) / EACH + rocket;
    const far = 26 * cell * out(v) * (0.55 + 0.45 * chance(k, rocket));
    const size = v < 0.5 ? 2 * cell : cell;
    return {
      x: (rocket % 2 ? 1 : -1) * (0.72 + 0.2 * chance(rocket, 1)) * wide + Math.cos(a) * far,
      y: (rocket < 2 ? -1 : 1) * (0.5 + 0.3 * chance(rocket, 2)) * high + Math.sin(a) * far + 9 * cell * v * v,
      w: size,
      h: size,
      alpha: v <= 0 || v >= 1 || chance(k, rocket + 3) >= 1.15 - v ? 0 : 1,
      ink: [YELLOW, PINK, VIOLET, WHITE][(k + rocket) % 4],
    };
  });
}
