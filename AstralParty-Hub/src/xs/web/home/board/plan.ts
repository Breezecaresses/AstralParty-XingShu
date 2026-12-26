import { clamp } from './path.ts';

/**
 * 棋盘多大、每格多大、中间怎么排。只算数，不碰页面，所以能单独测试。
 *
 * 电脑和平板上是完整的一圈；手机上只看得见上下两排，左右两边在屏幕外面接上。
 */

/** 外圈的形状。位置用“格”来算：从左上角（0）起顺时针数，一圈一共 P 格。 */
export interface RingShape {
  /** 横着几格、竖着几格（都算上角）。 */
  C: number;
  R: number;
  /** 一圈一共几格。 */
  P: number;
  /** 一格的边长、格和格之间的缝。 */
  t: number;
  g: number;
  /** 往右、往下挪一格是多少像素。 */
  sx: number;
  sy: number;
  /** 左上角那一格在棋盘里的位置。 */
  x: number;
  y: number;
}

export interface BoardPlan extends RingShape {
  small: boolean;
  /** 整个棋盘多大。 */
  W: number;
  H: number;
  /** 中间那一块在哪、多大。 */
  ix: number;
  iy: number;
  iw: number;
  ih: number;
  pad: number;
}

export interface Room {
  /** 窗口的宽（不算滚动条）和高。 */
  width: number;
  height: number;
  /** 页面两边的留白。 */
  pad: number;
  /** 顶栏、手机底栏的高度。 */
  top: number;
  bottom: number;
  /** 一个样式像素等于几个屏幕像素。 */
  dpr: number;
  small: boolean;
}

export const GAP = 8;

/** 最宽多少，和别的页面的正文一样。 */
const WIDEST = 1584;

/** 手机上第一屏底下留出这么多，露出清单的头，看得出下面还有。 */
const PEEK = 36;

function planSmall({ width, height, top, bottom, pad }: Room): BoardPlan {
  const H = clamp(height - top - bottom - PEEK, 500, 860);
  const t = Math.round(clamp(Math.min(width, height) * 0.216, 76, 100));
  const sx = t + GAP;
  const half = Math.ceil((width + t) / 2 / sx); // 每边多出一格在屏幕外面
  return {
    small: true, C: half * 2 + 1, R: 2, P: half * 4 + 2, t, g: GAP, sx, sy: H - t - 20,
    x: Math.round(width / 2 - half * sx - t / 2), y: 8,
    W: width, H, ix: 0, iy: 8 + t, iw: width, ih: H - 2 * t - 28, pad,
  };
}

function planWhole({ width, height, top, pad, dpr }: Room): BoardPlan {
  const W = Math.min(WIDEST, width - 2 * pad);
  // 窗口窄而高时（平板竖着拿、电脑开半屏），棋盘不比宽更高，免得中间空一大块。
  const H = Math.max(540, Math.min(980, W * 0.92, height - top - 20));
  const like = clamp(94 * Math.sqrt(H / 638), 80, 112);
  let best: { bad: number; plan: BoardPlan } | null = null;
  for (let C = 6; C <= 24; C++) {
    const s = (W + GAP) / C;
    const t = Math.floor((s - GAP) * dpr) / dpr; // 边长正好是整数个屏幕像素，边沿才清楚
    const R = Math.floor((H + GAP) / s);
    if (R < 5 || t < 60) continue;
    const ih = (R - 2) * s - GAP;
    const bad = Math.abs(t - like) + (H + GAP - R * s) / 6 + Math.max(0, 392 - ih) * 0.5;
    if (best && bad >= best.bad) continue;
    best = {
      bad,
      plan: {
        small: false, C, R, P: 2 * (C + R) - 4, t, g: GAP, sx: s, sy: s, x: 0, y: 0,
        W: (C - 1) * s + t, H: (R - 1) * s + t, ix: s, iy: s, iw: (C - 2) * s - GAP, ih, pad,
      },
    };
  }
  // 按上面的范围一定有合适的；真没有（窗口窄得出奇）就退回手机的摆法。
  return best?.plan ?? planSmall({ width, height, pad, dpr, top, bottom: 0, small: true });
}

export const planBoard = (room: Room): BoardPlan => (room.small ? planSmall(room) : planWhole(room));

/** 中间怎么排：大字多大、骰子多大、一行按钮多高。 */
export interface StagePlan {
  /** 中间窄：大字横跨两栏，骰子在说明右边。 */
  narrow: boolean;
  /** 手机上高度不够：骰子挪到说明右边，不单占一行。 */
  low: boolean;
  /** 里面的留白、上下两行之间的距离。 */
  px: number;
  py: number;
  gy: number;
  /** 字和按钮跟着放大多少。 */
  k: number;
  row: number;
  /** 大字的字号，和它最多能占多宽。 */
  h: number;
  left: number;
  /** 骰子（和选中后的图）的边长。 */
  big: number;
  /** 掷骰子、用键盘选、手机上滑着选时，停在第几格。 */
  pointer: number;
}

/** 两行大字一共多高（以第二行的字号算）：第一行是引子，小一些。 */
const LINES = 1.95;
/** 写好的说法最长八个字，要能排在一行里。 */
const LONGEST = 8.05;

export function planStage(plan: BoardPlan): StagePlan {
  const { small, iw, ih, C, R, sy, iy, t } = plan;
  const k = small ? 1 : clamp(ih / 430, 1, 1.2);
  // 窗口高的时候字也放大，要的宽度跟着多。
  const narrow = !small && iw < 700 * k;
  const px = small ? plan.pad : Math.round(iw * 0.03);
  const py = small ? 12 : Math.round(Math.min(44, ih * 0.062));
  const gy = small ? 10 : Math.round(clamp(ih * 0.034, 12, 20));
  const row = small || narrow ? 48 : Math.round(56 * k);
  const w = iw - 2 * px;
  const tall = ih - 2 * py;
  let h: number;
  let big: number;
  let left = w;
  let low = false;
  if (small) {
    const note = w > 560 ? 60 : 84;
    const under = 2 * row + 3 * gy;
    h = Math.max(30, Math.min(46, w / LONGEST, (tall - note - under) / LINES));
    big = Math.min(w * 0.56, tall - h * LINES - note - under - 12);
    low = big < 120;
    if (low) big = Math.min(w * 0.36, 128, Math.max(84, tall - h * LINES - under + 6));
  } else if (narrow) {
    h = Math.min(w / LONGEST, tall * 0.165);
    big = Math.min(w * 0.37, (tall - h * LINES - 14 - row - gy) / 1.05);
  } else {
    big = Math.min((tall - row - gy - 2) / 1.05, w * 0.3, 460);
    left = w - big - w * 0.042;
    h = Math.min(132, left / LONGEST, (tall - 2 * row - 2 * gy - 84 * k) / LINES);
  }
  big = Math.round(big);
  // 停在骰子旁边那一格；手机上停在上排正中。
  const beside = iy + (narrow ? ih - py - row - gy - big / 2 : py + big / 2) - t / 2;
  const pointer = small ? (C - 1) / 2 : C - 1 + clamp(Math.round(beside / sy), 1, R - 2);
  return { narrow, low, px, py, gy, k, row, h: Math.floor(h), left: Math.floor(left), big, pointer };
}
