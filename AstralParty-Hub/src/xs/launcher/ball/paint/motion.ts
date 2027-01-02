import type { BallFigure } from './figures.ts';
import { openedOf, PUFFS, REST, type BallLook, type BallPose } from './look.ts';

/**
 * 球什么时候做什么。告诉它现在的情况，它回答球这一刻是什么姿势。时间都是毫秒。
 * 和游戏里的 BallMotion.cs 是同一套，桌面上不贴边收起，也没有新版本的圆点。
 */
export interface MotionState {
  look: BallLook;
  figure: BallFigure;
  open: boolean;
  press: boolean;
  drag: boolean;
  hover: boolean;
  speed: string;
  /** 横着走得多快，一秒几格，往右是正的。 */
  across: number;
}

const LANDING = [1, 1, 2, 0];
const BLINKS = [1, 0, 1, 0];
const LAND_STEP = 55;
const HIDE_STEP = 55;
const BLINK_STEP = 90;
const PUFF_STEP = 65;
const CARRY_STEP = 150;
const LEAN_STEP = 90;
const HOP_AGAIN = 1200;
const IDLE_FROM = 8000;
const IDLE_MORE = 5000;

/** 照着一串步子走，走完就停。 */
class Run {
  private path: readonly number[] | null = null;
  private ms = 0;
  private from = 0;

  get on() {
    return this.path !== null;
  }
  stop() {
    this.path = null;
  }
  start(path: readonly number[], ms: number, now: number, at = 0) {
    this.path = path;
    this.ms = ms;
    this.from = now - at * ms;
  }
  /** 现在是哪一步，走完了是空的。 */
  now(now: number): number | undefined {
    if (!this.path) return undefined;
    const at = Math.floor((now - this.from) / this.ms);
    if (at < this.path.length) return this.path[Math.max(0, at)];
    this.path = null;
    return undefined;
  }
}

const stepsSince = (from: number, ms: number, now: number) => Math.max(0, Math.floor((now - from) / ms));

export class BallMotion {
  pose: BallPose = REST;
  /** 换样式时的那团烟：1 到 5，没有是 0。 */
  puff = 0;
  look!: BallLook;
  figure!: BallFigure;

  private readonly opening = new Run();
  private readonly hopping = new Run();
  private readonly idling = new Run();
  private readonly landing = new Run();
  private readonly blinking = new Run();
  private opened = 0;
  private lean = 0;
  private idles = 0;
  private isOpen = false;
  private isDrag = false;
  private isHover = false;
  private speed = '';
  private leanFrom = 0;
  private dragFrom = 0;
  private hopFrom = -1e9;
  private idleFrom = 0;
  /** 从什么时候开始的，小于 0 是没有在做。 */
  private swapFrom = -1;
  private puffFrom = -1;
  /** 没有在做别的，可以自己动。 */
  private calm = false;
  /** 开着或者按着。 */
  private held = false;

  /** 一开始就停在该有的样子上，不补动作。 */
  private reset(now: number, state: MotionState) {
    this.look = state.look;
    this.figure = state.figure;
    this.isOpen = state.open;
    this.opened = state.open ? openedOf(state.look) : 0;
    this.speed = state.speed;
    this.isHover = state.hover;
    this.isDrag = state.drag;
    this.leanFrom = this.dragFrom = now;
    this.rest(now);
  }

  private stopSmall() {
    this.hopping.stop();
    this.idling.stop();
  }

  /** 下一次自己动是什么时候，每次隔得不一样长。 */
  private rest(now: number) {
    this.idles = (this.idles * 7 + 3) & 15;
    this.idleFrom = now + IDLE_FROM + (IDLE_MORE * this.idles) / 15;
  }

  hop(now: number) {
    if (!this.look || this.isOpen || this.isDrag || this.puffFrom >= 0) return;
    this.idling.stop();
    this.hopping.start(this.look.hopping, this.look.ms.hop, now);
    this.hopFrom = now;
  }

  quietFor(now: number): number {
    const runs = [this.opening, this.hopping, this.idling, this.landing, this.blinking];
    if (!this.look || this.isDrag || this.swapFrom >= 0 || this.puffFrom >= 0 || runs.some((run) => run.on)) return 0;
    if (this.isHover || this.held) return Infinity;
    return this.calm ? Math.max(0, this.idleFrom - now) : 0;
  }

  step(now: number, state: MotionState) {
    if (!this.look) this.reset(now, state);

    // 换样式：一团烟盖住，散开时已经换好。
    if (this.puffFrom < 0 && state.look !== this.look) {
      this.puffFrom = now;
      this.stopSmall();
      for (const run of [this.opening, this.landing, this.blinking]) run.stop();
    }
    this.puff = 0;
    if (this.puffFrom >= 0) {
      const at = stepsSince(this.puffFrom, PUFF_STEP, now);
      this.puff = at < PUFFS ? at + 1 : 0;
      if (at >= 2 && this.look !== state.look) {
        this.look = state.look;
        this.opened = this.isOpen ? openedOf(this.look) : 0;
        this.figure = state.figure;
      }
      if (!this.puff) {
        this.puffFrom = -1;
        this.landing.start(LANDING, LAND_STEP, now);
      }
    }
    const { look } = this;
    const end = openedOf(look);

    // 打开、关上。走到一半反悔，就从现在这一步往回走。
    if (state.open !== this.isOpen) {
      this.isOpen = state.open;
      const path = state.open ? look.opening : look.closing;
      const passed = (step: number) => (state.open ? step >= this.opened : step <= this.opened);
      const from = this.opened !== 0 && this.opened !== end ? Math.max(0, path.findIndex(passed)) : 0;
      this.opening.start(path, state.open ? look.ms.open : look.ms.close, now, from);
      this.stopSmall();
      this.rest(now);
    }
    this.opened = this.opening.now(now) ?? (this.isOpen ? end : 0);

    // 拎着走。
    this.held = state.press || this.opened !== 0;
    const still = !this.held && !state.drag && !this.opening.on;
    if (state.drag && !this.isDrag) {
      this.dragFrom = now;
      this.stopSmall();
      this.landing.stop();
    }
    if (!state.drag && this.isDrag) {
      this.lean = 0;
      this.landing.start(LANDING, LAND_STEP, now);
      this.hopFrom = now;
      this.rest(now);
    }
    this.isDrag = state.drag;
    if (state.drag) {
      const to = state.across > 5 ? -1 : state.across < -5 ? 1 : 0;
      if (to !== this.lean && now - this.leanFrom >= LEAN_STEP) {
        // 从一边到另一边要先经过中间。
        this.lean = to && this.lean ? 0 : to;
        this.leanFrom = now;
      }
    }
    if (state.press && !state.drag) {
      this.stopSmall();
      this.rest(now);
    }

    // 换小人：缩下去，换一个，再冒上来。同一个小人只是颜色更准了，直接换。
    if (this.swapFrom < 0 && state.figure.id !== this.figure.id) this.swapFrom = now;
    if (state.figure.id === this.figure.id) this.figure = state.figure;
    let hide = 0;
    if (this.swapFrom >= 0) {
      const at = stepsSince(this.swapFrom, HIDE_STEP, now);
      hide = at < 3 ? at + 1 : Math.max(0, 5 - at);
      if (at >= 3) this.figure = state.figure;
      if (at >= 5) this.swapFrom = -1;
    }

    if (state.speed !== this.speed) {
      this.speed = state.speed;
      if (state.speed) this.blinking.start(BLINKS, BLINK_STEP, now);
    }

    // 鼠标碰上来打个招呼；平时隔一阵自己动一下。
    this.calm = still && !this.landing.on && this.swapFrom < 0 && this.puffFrom < 0;
    if (state.hover && !this.isHover) {
      if (this.calm && now - this.hopFrom > HOP_AGAIN) this.hop(now);
      this.rest(now);
    }
    this.isHover = state.hover;
    if (!this.calm) {
      this.rest(now);
    } else if (now >= this.idleFrom && !state.hover && !this.hopping.on) {
      this.idling.start(look.idling, look.ms.idle, now);
      this.rest(now + look.idling.length * look.ms.idle);
    }

    this.pose = {
      open: this.opened,
      press: state.press && !state.drag ? 1 : 0,
      hop: this.hopping.now(now) ?? 0,
      idle: this.idling.now(now) ?? 0,
      carry: state.drag ? 1 + (stepsSince(this.dragFrom, CARRY_STEP, now) % 2) : 0,
      lean: state.drag ? this.lean : 0,
      land: state.drag ? 0 : (this.landing.now(now) ?? 0),
      hide,
      tick: this.blinking.now(now) ?? 0,
      speed: this.speed,
      mirror: false,
    };
  }
}
