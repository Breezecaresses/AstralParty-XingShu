import { Cells, inksOf, type Inks } from './cells.ts';
import type { BallFigure } from './figures.ts';

export type LookId = 'duck' | 'ufo' | 'carton' | 'mug' | 'sign' | 'patch' | 'tile' | 'handheld';

/** 球这一刻的姿势。数字都是动作走到第几步，0 是没有在做。 */
export interface BallPose {
  /** 打开走到哪一步，opening 的最后一步是开着时停住的样子。 */
  open: number;
  /** 1 是按着。 */
  press: number;
  /** 鼠标碰上来打的招呼，和平时偶尔自己动一下。 */
  hop: number;
  idle: number;
  /** 拎着走：1 和 2 轮流。上半身落后一格，1 往右歪，-1 往左歪。 */
  carry: number;
  lean: number;
  /** 放下：1 压扁，2 弹起。 */
  land: number;
  /** 换小人：1 到 3 越缩越低，3 时看不见。 */
  hide: number;
  /** 1 是倍率的数字亮一下。 */
  tick: number;
  speed: string;
  mirror: boolean;
}
export const REST: BallPose = { open: 0, press: 0, hop: 0, idle: 0, carry: 0, lean: 0, land: 0, hide: 0, tick: 0, speed: '', mirror: false };

type Steps = readonly number[];

/** 小人坐在什么里面。 */
export interface BallLook {
  id: LookId;
  name: { zh: string; en: string };
  /** 一边有几格，四周另外留几格。 */
  side: number;
  margin: number;
  /** 每个动作依次是哪几步。 */
  opening: Steps;
  closing: Steps;
  hopping: Steps;
  idling: Steps;
  /** 每一步停多少毫秒。 */
  ms: { open: number; close: number; hop: number; idle: number };
  draw(cells: Cells, figure: BallFigure, pose: BallPose): void;
}

export const openedOf = ({ opening }: BallLook) => opening[opening.length - 1];

/** 球的大小按 21 份算。有的样式格子更大或更细，但看着一样大。 */
export const PARTS = 21;
export const sheetOf = ({ side, margin }: BallLook) => new Cells(side, margin);

export function paint(look: BallLook, cells: Cells, figure: BallFigure, pose: BallPose) {
  cells.clear();
  cells.mirror = pose.mirror;
  // 往哪边歪是看屏幕的，不跟着翻。
  look.draw(cells, figure, pose.mirror ? { ...pose, lean: -pose.lean } : pose);
}

/** 好几种样式都用的颜色。 */
export const COMMON = inksOf('K0E0B15 WFFFFFF wD9D4E8 YFFC83D yE09A1C HFFE9A0 PF0307F pB01858 D2C273B d454059');
/** 1 到 4 是从小人身上取的颜色，从亮到暗。 */
export const wornBy = ({ light, mid, dark, darkest }: BallFigure): Inks => ({ 1: light, 2: mid, 3: dark, 4: darkest });
/** 黄色、橙色的小人，金色在他们身上看不出来。 */
export const isGolden = ({ hue }: BallFigure) => hue > 14 && hue < 68;
/** 换小人时往下缩几格，照 hide 数。 */
export const DOWN: Steps = [0, 4, 8, 13];

// —— 换样式时盖在上面的一团烟 ——

export const PUFFS = 5;
/** 每一团依次是横、竖、半径。 */
const BALLS: readonly (readonly (readonly [number, number, number])[])[] = [
  [[10, 12, 3], [5, 15, 2], [15, 15, 2]],
  [[10, 9, 5], [4, 14, 4], [16, 14, 4], [10, 15, 4]],
  [[10, 5, 7], [4, 4, 6], [16, 4, 6], [4, 15, 6], [16, 15, 6], [10, 17, 5]],
  [[2, 5, 2], [18, 5, 2], [1, 16, 2], [19, 16, 2]],
  [[0, 3, 1], [20, 3, 1], [-1, 17, 1], [21, 17, 1]],
];

export function paintPuff(cells: Cells, step: number) {
  cells.clear();
  for (const [x, y, r] of BALLS[step - 1]) {
    for (let j = -r - 1; j <= r + 1; j += 1) {
      for (let i = -r - 1; i <= r + 1; i += 1) {
        const far = i * i + j * j;
        if (far <= r * r + r) cells.put(x + i, y + j, (i + j) * 5 > r * 4 ? COMMON.w : COMMON.W);
        else if (far <= (r + 1) * (r + 1) + r + 1 && cells.at(x + i, y + j) < 0) cells.put(x + i, y + j, COMMON.K);
      }
    }
  }
}
