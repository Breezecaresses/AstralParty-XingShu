/** 桌面上的悬浮球怎么画。样子、动作和游戏里的是同一套，由 src/test/ball_paint.test.ts 逐张核对。 */
import { CARTON } from './looks/carton.ts';
import { DUCK } from './looks/duck.ts';
import { HANDHELD } from './looks/handheld.ts';
import { MUG } from './looks/mug.ts';
import { PATCH } from './looks/patch.ts';
import { SIGN } from './looks/sign.ts';
import { TILE } from './looks/tile.ts';
import { UFO } from './looks/ufo.ts';
import type { BallFigure } from './figures.ts';
import { PARTS, paint, paintPuff, REST, sheetOf, type BallLook, type BallPose, type LookId } from './look.ts';
import { BallMotion } from './motion.ts';
import { blit, fitOf, pixelsPerCss, sizeOf } from './screen.ts';
import { Cells } from './cells.ts';

export { FIGURES, figureOf, type BallFigure } from './figures.ts';
export type { LookId } from './look.ts';

const ALL: BallLook[] = [DUCK, UFO, CARTON, MUG, SIGN, PATCH, TILE, HANDHELD];
/** 全部样式，按给玩家看的顺序。 */
export const LOOKS: { id: LookId; name: { zh: string; en: string } }[] = ALL.map(({ id, name }) => ({ id, name }));
/** 认不出的样式画成头一种。 */
export const lookOf = (id: LookId): BallLook => ALL.find((look) => look.id === id) ?? ALL[0];

/** 球现在的情况。 */
export interface BallWant {
  look: LookId;
  figure: BallFigure;
  /** 小窗开着。 */
  open: boolean;
  press: boolean;
  drag: boolean;
  /** 横着走得多快，逻辑像素每秒，往右是正的。 */
  vx: number;
  hover: boolean;
  /** “1.5x”，没加速时是空的。 */
  speed: string;
  /** 球在屏幕左半边时翻过来，总是朝着中间。 */
  mirror: boolean;
}

/** 会动的那一个。姿势变了才重画，其余时候每一步只算时间。 */
export class BallLive {
  private readonly motion = new BallMotion();
  private readonly ball = document.createElement('canvas');
  private readonly puff = document.createElement('canvas');
  private readonly smoke = new Cells(PARTS, 3);
  private sheet = sheetOf(ALL[0]);
  private drawn?: { look: BallLook; figure: BallFigure; pose: BallPose; part: number };
  private drawnPuff = '';

  constructor(host: HTMLElement) {
    for (const canvas of [this.ball, this.puff]) {
      canvas.style.cssText = 'position:absolute;display:block;pointer-events:none';
      host.append(canvas);
    }
    this.puff.style.display = 'none';
  }

  /** x、y 是球 21 格方块的左上角，按 CSS 像素；part 是一格几个实际像素。 */
  step(now: number, want: BallWant, part: number, x: number, y: number) {
    const ratio = pixelsPerCss();
    const unit = sizeOf(part);
    const { motion } = this;
    motion.step(now, { ...want, look: lookOf(want.look), across: (want.vx * ratio) / unit });
    const { look, figure, puff } = motion;
    const pose = { ...motion.pose, mirror: want.mirror };

    const { drawn } = this;
    if (!drawn || drawn.look !== look || drawn.figure !== figure || drawn.part !== unit || !samePose(drawn.pose, pose)) {
      if (drawn?.look !== look) this.sheet = sheetOf(look);
      paint(look, this.sheet, figure, pose);
      blit(this.ball, this.sheet, unit);
      this.drawn = { look, figure, pose, part: unit };
    }
    const smoke = puff ? `${puff} ${unit}` : '';
    if (this.drawnPuff !== smoke) {
      this.drawnPuff = smoke;
      this.puff.style.display = puff ? 'block' : 'none';
      if (puff) {
        paintPuff(this.smoke, puff);
        blit(this.puff, this.smoke, unit);
      }
    }
    place(this.ball, this.sheet, unit, x, y, ratio);
    if (puff) place(this.puff, this.smoke, unit, x, y, ratio);
  }

  /** 跳一下：正在启动、轮到自己时用。 */
  hop(now: number) {
    this.motion.hop(now);
  }

  /** 还要过多少毫秒才会自己动。0 是正在动；在这之前情况没有变的话，不用再叫 step。 */
  quietFor(now: number): number {
    return this.motion.quietFor(now);
  }

  destroy() {
    this.ball.remove();
    this.puff.remove();
  }
}

const samePose = (a: BallPose, b: BallPose) => (Object.keys(a) as (keyof BallPose)[]).every((key) => a[key] === b[key]);

/** 画布的边都落在实际像素上，换算回 CSS 像素也不会糊。 */
function place(canvas: HTMLCanvasElement, cells: Cells, part: number, x: number, y: number, ratio: number) {
  const { left, top, wide } = fitOf(cells, part);
  const set = (name: 'left' | 'top' | 'width' | 'height', pixels: number) => {
    const value = `${pixels / ratio}px`;
    if (canvas.style[name] !== value) canvas.style[name] = value;
  };
  set('left', Math.round(x * ratio) + left);
  set('top', Math.round(y * ratio) + top);
  set('width', wide);
  set('height', wide);
}

/** 不动的小图，排版时占球那 21 格见方，伸出去一点的部分靠负的外边距。画布的大小也由这里定。 */
export function drawStill(canvas: HTMLCanvasElement, look: LookId, figure: BallFigure, part: number) {
  const unit = sizeOf(part);
  const one = lookOf(look);
  const sheet = sheetOf(one);
  paint(one, sheet, figure, REST);
  blit(canvas, sheet, unit);
  const { left, top, wide } = fitOf(sheet, unit);
  const over = unit * PARTS - wide;
  const css = (pixels: number) => `${pixels / pixelsPerCss()}px`;
  canvas.style.width = canvas.style.height = css(wide);
  canvas.style.margin = [top, over - left, over - top, left].map(css).join(' ');
}
