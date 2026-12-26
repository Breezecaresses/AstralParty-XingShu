import type { RingShape } from './plan.ts';

/**
 * 外圈的路线：四条边首尾相接，s 从左上角（0）起顺时针数。四个角是固定的牌子，格子从它们底下穿过去，
 * 所以拐弯时不会叠在一起。圈上放不下的格子停在左上角底下（s ≥ P）等着，轮到了再出来。
 */

export const mod = (a: number, n: number) => ((a % n) + n) % n;
export const clamp = (n: number, low: number, high: number) => Math.min(high, Math.max(low, n));

export type Point = readonly [x: number, y: number];

/** 走到 s 时，格子的左上角在哪。 */
export function onPath(G: RingShape, s: number): Point {
  const { C, R, P } = G;
  let c = 0;
  let r = 0;
  if (s < P) {
    if (s <= C - 1) c = s;
    else if (s <= C + R - 2) {
      c = C - 1;
      r = s - (C - 1);
    } else if (s <= 2 * C + R - 3) {
      c = 2 * C + R - 3 - s;
      r = R - 1;
    } else r = P - s;
  }
  return [G.x + c * G.sx, G.y + r * G.sy];
}

/** 四个角在第几格：左上、右上、右下、左下。 */
export const cornersOf = ({ C, R }: RingShape): readonly number[] => [0, C - 1, C + R - 2, 2 * C + R - 3];

/** 上、右、下、左。 */
export type Side = 0 | 1 | 2 | 3;

export interface Near {
  /** 离指针最近的位置。 */
  s: number;
  /** 指针离这一圈有多远，在圈上是 0。 */
  off: number;
  side: Side;
}

/** 指针在哪一格上，或者离哪一格最近。x、y 从棋盘左上角量。 */
export function nearest(G: RingShape, x: number, y: number): Near {
  const { C, R, P, t, g, sx, sy } = G;
  const cx = x - G.x - t / 2;
  const cy = y - G.y - t / 2;
  const w = (C - 1) * sx;
  const h = (R - 1) * sy;
  const px = clamp(cx, 0, w) / sx;
  const py = clamp(cy, 0, h) / sy;
  const sides: ReadonlyArray<readonly [away: number, s: number]> = [
    [Math.abs(cy), px],
    [Math.abs(cx - w), C - 1 + py],
    [Math.abs(cy - h), 2 * C + R - 3 - px],
    [Math.abs(cx), mod(P - py, P)],
  ];
  let side: Side = 0;
  for (const i of [1, 2, 3] as const) if (sides[i][0] < sides[side][0]) side = i;
  const [away, s] = sides[side];
  const beyond = Math.max(0, -cx - t / 2, cx - w - t / 2, -cy - t / 2, cy - h - t / 2);
  return { s, off: Math.max(0, away - t / 2 - g / 2, beyond), side };
}
