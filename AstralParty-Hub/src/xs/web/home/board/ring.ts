import { clamp, cornersOf, mod, onPath } from './path.ts';
import type { RingShape } from './plan.ts';
import { isCalm as calm } from '../../useMedia.ts';

/**
 * 外圈：一条绕着走的传送带。只管每一格此刻在哪、走多快；格子里画什么、中间显示什么都不归它管。
 *
 * 第 i 格的位置是 s = o + i（绕圈）。o 变大，整圈就顺时针走。
 *
 * 平时匀速走的那段交给浏览器的动画线程（cruise），主线程一帧都不用算；
 * 起步、刹车、拖动、掷骰子这些一两秒的动作才逐帧算位置（tick）。
 */

/** 一段写好的走法：到了 now 这一刻该在哪，走完没有。 */
type Walk = (now: number) => { o: number; done: boolean };

interface Plan {
  at: Walk;
  end: () => void;
  /** 走完时留下的速度。 */
  v: number;
}

export interface RingOptions {
  /** 每一格的元素，下标就是模组的编号。 */
  tiles: readonly HTMLElement[];
  /** 每画一次都会叫：粉色那块要跟着挪。匀速走的时候不叫。 */
  onDraw?: () => void;
  /** 平时要不要自己走，变了就叫。 */
  onState?: () => void;
  speed?: number;
}

const GONE = 'gone';
/** 离四角中心近到这个距离时完全藏进角底，远到 FULL 时完全显出：避免格子进出四角时切出半截字。 */
const CORNER_HIDE = 0.36;
const CORNER_FULL = 0.92;
const outCubic = (u: number) => 1 - (1 - u) ** 3;
const clock = () => Number(document.timeline.currentTime ?? performance.now());
const chromium = () => 'userAgentData' in navigator;

function cornerAlpha(G: RingShape, s: number, corners: readonly number[]): number {
  if (s >= G.P) return 0;
  let near = Math.min(s, G.P - s);
  for (let i = 1; i < corners.length - 1; i++) near = Math.min(near, Math.abs(s - corners[i]));
  if (near >= CORNER_FULL) return 1;
  if (near <= CORNER_HIDE) return 0;
  return Math.round(((near - CORNER_HIDE) / (CORNER_FULL - CORNER_HIDE)) * 100) / 100;
}

export class Ring {
  /** 排在圈上的模组编号，按顺时针的先后。 */
  list: readonly number[] = [];
  /** 摆开不走时，每一格放在哪；绕着走的时候是 null。 */
  laid: readonly number[] | null = null;
  /** 绕一整圈有多少格：圈上放不下的也算。 */
  L = 1;
  G: RingShape | null = null;
  /** 此刻多快，格/秒。 */
  v = 0;
  /** 平时要不要自己走。 */
  moving = false;
  /** 正被手抓着。 */
  held = false;

  private readonly tiles: readonly HTMLElement[];
  private readonly onDraw: () => void;
  private readonly onState: () => void;
  private readonly speed: number;
  /** o 的值。匀速走的时候由时间推出来，见下面的 o。 */
  private at = 0;
  private t0 = 0;
  /** 匀速走时，每一格的动画和共用的路线。 */
  private run: Animation[] | null = null;
  private frames: Keyframe[] = [];
  /** 跟着某一格一起走的东西（粉色那块）。 */
  private rider: { el: HTMLElement; i: number } | null = null;
  private riding: Animation | null = null;
  private plan: Plan | null = null;
  private pulled = 0;
  /** 入场时已经走出来多少格。 */
  private born = Infinity;
  private readonly was: string[];
  private readonly wasAlpha: number[];
  private corners: readonly number[] = [];
  /** 上一帧要检查的第一格。换清单、换尺寸、从动画线程接回来时，重新核对所有格子的显隐。 */
  private first = -1;
  private last = 0;
  private raf = 0;

  constructor({ tiles, onDraw, onState, speed = 0.34 }: RingOptions) {
    this.tiles = tiles;
    this.onDraw = onDraw ?? (() => {});
    this.onState = onState ?? (() => {});
    this.speed = speed;
    this.was = tiles.map(() => '');
    this.wasAlpha = tiles.map(() => -1);
  }

  get o() {
    return this.run ? this.at + (this.v * (clock() - this.t0)) / 1000 : this.at;
  }

  set o(x: number) {
    this.at = x;
  }

  /** 正有一段写好的走法在走（滑行、掷骰子、入场）。 */
  get busy() {
    return this.plan !== null;
  }

  /** 停着不动。这时格子对齐屏幕像素，边沿才清楚；走着的时候对齐会抖。 */
  get still() {
    return !this.raf && !this.held && !this.run;
  }

  /* ---------- 摆法 ---------- */
  measure(G: RingShape) {
    this.leave();
    this.G = G;
    // 首尾都是左上角。拖动、入场、命中判断和匀速渐隐共用这组坐标。
    this.corners = [...cornersOf(G), G.P];
    this.first = -1;
    this.L = Math.max(this.list.length, G.P);
    this.was.fill('');
    this.wasAlpha.fill(-1);
    this.draw();
  }

  /** 绕着走。 */
  load(list: readonly number[], o = this.o) {
    this.leave();
    this.list = list;
    this.first = -1;
    this.laid = null;
    this.L = Math.max(list.length, this.G ? this.G.P : 1);
    this.o = o;
    this.halt();
    this.draw();
  }

  /** 摆开不走：第 i 个放在 slots[i]。 */
  lay(list: readonly number[], slots: readonly number[]) {
    this.leave();
    this.list = list;
    this.first = -1;
    this.laid = slots;
    this.halt();
    this.draw();
  }

  /** 正在走的那一段到此为止，停在这一刻的位置。 */
  halt() {
    this.leave();
    const { plan } = this;
    this.plan = null;
    this.v = 0;
    this.born = Infinity;
    plan?.end();
  }

  /** 收掉所有的动画和计时，离开页面时用。 */
  dispose() {
    this.moving = false;
    this.halt();
    cancelAnimationFrame(this.raf);
    this.raf = 0;
  }

  slot(i: number) {
    return this.laid ? this.laid[i] : mod(this.o + i, this.L);
  }

  /** 第 i 格看得见吗：没有停在左上角底下，也没有正好被某个角盖住。 */
  seen(i: number) {
    if (!this.G) return false;
    const s = this.slot(i);
    return s < this.G.P && !this.corners.some((c) => Math.abs(s - c) < 0.55);
  }

  /** 停在 s 这一格的是第几个；没有就是 -1。 */
  under(s: number) {
    if (this.laid) return this.laid.findIndex((x) => Math.abs(x - s) < 0.5);
    const i = mod(Math.round(s - this.o), this.L);
    return i < this.list.length ? i : -1;
  }

  /** 离 s 最近、有模组的是第几个：圈上有空格时，s 上不一定有。一个都没有就是 -1。 */
  near(s: number) {
    for (let d = 0; d <= this.L; d++) {
      for (const at of d ? [s + d, s - d] : [s]) {
        const i = this.under(at);
        if (i >= 0) return i;
      }
    }
    return -1;
  }

  /* ---------- 画 ---------- */
  draw() {
    const { G, tiles, list, laid, L } = this;
    if (!G) return;
    const scale = this.still ? window.devicePixelRatio || 1 : 100;
    const o = this.o;
    // 长清单只有连续 P 格露在外面。两端各多算一格，恰好跨过整数时仍由原来的浮点坐标判断。
    // 偏移大到相邻整数无法区分时，不能再由第一格推算其余格。
    const exact = Math.abs(o) <= Number.MAX_SAFE_INTEGER - list.length;
    const count = laid || !exact ? list.length : Math.min(list.length, G.P + 2);
    const first = count < list.length ? mod(-Math.floor(o) - 1, L) : 0;
    if (this.first < 0) {
      const on = new Set<number>();
      for (let j = 0; j < count; j++) on.add(list[(first + j) % list.length]);
      for (let k = 0; k < tiles.length; k++) if (!on.has(k)) this.put(k, GONE);
    } else if (first !== this.first) {
      // 只收起刚走出去的；拖得很远、跨过首尾也一样。
      for (let j = 0; j < count; j++) {
        const i = (this.first + j) % list.length;
        if (mod(i - first, L) >= count) this.put(list[i], GONE);
      }
    }
    this.first = exact ? first : -1;
    for (let j = 0; j < count; j++) {
      const i = (first + j) % list.length;
      const s = laid ? laid[i] : mod(o + i, L);
      // 入场：每条边从它起头的那个角底下往外走，走到哪、哪里才有。
      let out = s >= G.P;
      if (!out && this.born < 99) {
        const c = this.corners;
        const start = s >= c[3] ? c[3] : s >= c[2] ? c[2] : s >= c[1] ? c[1] : c[0];
        out = s - start > this.born;
      }
      if (out) {
        this.put(list[i], GONE);
        continue;
      }
      const [x, y] = onPath(G, s);
      this.put(list[i], `translate3d(${Math.round(x * scale) / scale}px,${Math.round(y * scale) / scale}px,0)`, cornerAlpha(G, s, this.corners));
    }
    this.onDraw();
  }

  private put(k: number, to: string, alpha = 1) {
    const { style } = this.tiles[k];
    const was = this.was[k];
    if (was !== to) {
      if (to === GONE) style.visibility = 'hidden';
      else {
        if (was === GONE || was === '') style.visibility = 'visible';
        style.transform = to;
      }
      this.was[k] = to;
    }
    if (to !== GONE && this.wasAlpha[k] !== alpha) {
      style.opacity = alpha === 1 ? '' : String(alpha);
      this.wasAlpha[k] = alpha;
    }
  }

  /* ---------- 匀速走：交给动画线程 ---------- */
  /** 绕完整一圈的路线，每一格都用它，只是出发的地方不同。经过四角底下平滑渐隐，停在左上角底下等的那一段不显示。 */
  private route(G: RingShape): Keyframe[] {
    const { L } = this;
    const frame = (s: number, opacity: number): Keyframe & { offset: number } => {
      const [x, y] = onPath(G, s);
      return { offset: s / L, transform: `translate3d(${x}px,${y}px,0)`, opacity };
    };
    const stops = this.corners;
    const frames: Array<Keyframe & { offset: number }> = [];
    for (let e = 0; e < stops.length - 1; e++) {
      const a = stops[e];
      const b = stops[e + 1];
      const span = b - a;
      const full = Math.min(CORNER_FULL, span / 2);
      const hide = Math.min(CORNER_HIDE, full * 0.6);
      frames.push(frame(a, 0));
      if (hide > 0.01) frames.push(frame(a + hide, 0));
      if (full > hide + 0.01) frames.push(frame(a + full, 1));
      if (b - full > a + full + 0.01) frames.push(frame(b - full, 1));
      if (b - hide > b - full + 0.01) frames.push(frame(b - hide, 0));
    }
    frames.push(frame(G.P, 0));
    if (L > G.P) frames.push(frame(L, 0));
    // 高刷新率的屏幕一秒重画 240 次，每次只挪不到 0.2 个像素，看不出区别，显卡却一直在忙：一秒只走 60 小步。
    // 每格的步数取整，所有格子才会在同一刻挪。别的浏览器遇到 steps() 可能不再交给动画线程，所以只在 Chromium 里这样做。
    if (chromium()) {
      const per = Math.max(1, Math.round(60 / this.v));
      frames.forEach((f, i) => {
        const n = Math.round(((frames[i + 1]?.offset ?? 1) - f.offset) * L * per);
        if (n > 0) f.easing = `steps(${n})`;
      });
    }
    return frames;
  }

  private launch(el: HTMLElement, i: number) {
    const duration = (this.L / this.v) * 1000;
    const run = el.animate(this.frames, { duration, iterations: Infinity, delay: -(mod(this.at + i, this.L) / this.L) * duration });
    run.startTime = this.t0;
    return run;
  }

  private cruise(G: RingShape) {
    this.t0 = clock();
    this.frames = this.route(G);
    this.first = -1; // 下面会放出所有格子，下次 draw 时不能只检查刚走出去的。
    this.run = this.list.map((k, i) => {
      this.tiles[k].style.visibility = 'visible';
      this.tiles[k].style.opacity = '';
      this.was[k] = '';
      this.wasAlpha[k] = -1;
      return this.launch(this.tiles[k], i);
    });
    this.mount();
  }

  /** 收回来自己控制：停在这一刻的位置，速度不变。改动位置之前都要先叫它。 */
  private leave() {
    if (!this.run) return;
    const { o, run } = this;
    this.run = null;
    this.at = o;
    this.draw();
    run.forEach((animation) => animation.cancel());
    this.riding?.cancel();
    this.riding = null;
  }

  /** 让一个元素跟着第 i 格走；i 是 -1 就放它下来。 */
  ride(el: HTMLElement, i: number) {
    const same = this.rider?.el === el && this.rider.i === i;
    this.rider = i < 0 ? null : { el, i };
    if (this.run && !same) this.mount();
  }

  private mount() {
    this.riding?.cancel();
    this.riding = this.rider ? this.launch(this.rider.el, this.rider.i) : null;
  }

  /* ---------- 走 ---------- */
  private wake() {
    if (this.raf || this.run) return;
    this.last = performance.now();
    this.raf = requestAnimationFrame(this.tick);
  }

  private readonly tick = (now: number) => {
    const { G } = this;
    if (!G) {
      this.raf = 0;
      return;
    }
    const dt = Math.min(48, Math.max(0, now - this.last)) / 1000;
    this.last = now;
    let alive = true;
    if (this.plan) {
      const from = this.o;
      const { o, done } = this.plan.at(now);
      this.o = o;
      if (dt) this.v = (o - from) / dt;
      if (this.born < 99) this.born += Math.max(0, o - from);
      if (done) {
        const { v, end } = this.plan;
        this.plan = null;
        this.v = v;
        end();
      }
      alive = this.plan !== null || this.moving || this.v !== 0;
    } else if (this.held) {
      this.v += (this.pulled / Math.max(dt, 0.004) - this.v) * (1 - Math.exp(-dt / 0.05));
      this.pulled = 0;
    } else {
      const go = this.moving && !this.laid;
      const want = go ? this.speed : 0;
      this.v += (want - this.v) * (1 - Math.exp(-dt / (want > this.v ? 0.3 : 0.055)));
      if (!go && Math.abs(this.v) < 0.012) this.v = 0;
      if (go && this.born === Infinity && Math.abs(this.v - want) < want * 0.03) {
        this.v = want;
        this.raf = 0;
        this.cruise(G);
        return;
      }
      const d = this.v * dt;
      this.o += d;
      if (this.born < 99) this.born += d;
      alive = go || this.v !== 0;
    }
    if (this.born > G.C + 1) this.born = Infinity;
    if (!alive) {
      this.raf = 0;
      if (Math.abs(this.o) > 1e4) this.o = mod(this.o, this.L);
    }
    this.draw();
    if (alive) this.raf = requestAnimationFrame(this.tick);
  };

  /** 平时走不走。 */
  go(on: boolean) {
    if (on === this.moving) {
      if (on) this.wake();
      return;
    }
    this.leave();
    if (!on && this.born !== Infinity) {
      // 入场到一半就被指住：不等了，都放出来。
      this.halt();
      this.draw();
    }
    this.moving = on;
    this.onState();
    this.wake();
  }

  /** 按一段写好的走法走完。中途被别的动作打断也算走完。 */
  private follow(at: Walk, v = 0): Promise<void> {
    this.leave();
    this.plan?.end();
    return new Promise((end) => {
      this.plan = { at, end, v };
      this.wake();
    });
  }

  /** 平稳地走到 to，默认按远近决定用多久。 */
  glide(to: number, ms?: number): Promise<void> {
    const from = this.o;
    const far = Math.abs(to - from);
    if (far < 0.001 || calm()) {
      this.halt();
      this.o = to;
      this.draw();
      return Promise.resolve();
    }
    const long = ms ?? clamp(140 + far * 46, 160, 620);
    let t0 = 0;
    return this.follow((now) => {
      t0 ||= now;
      const u = clamp((now - t0) / long, 0, 1);
      return { o: from + (to - from) * outCubic(u), done: u >= 1 };
    });
  }

  /** 让第 i 个走到 s 那一格，走近的那一边。 */
  bring(i: number, s: number, ms?: number) {
    let d = mod(s - i - this.o, this.L);
    if (d > this.L / 2) d -= this.L;
    return this.glide(Math.round(this.o + d), ms);
  }

  /** 入场：四个角把格子放出来，跑一圈边长，慢下来接着平时的速度走。 */
  enter(): Promise<void> {
    this.leave();
    this.born = 0;
    const from = this.o;
    const v1 = this.moving ? this.speed : 0;
    const need = (this.G?.C ?? 0) + 0.5;
    const tau = 0.46;
    let t0 = 0;
    this.draw();
    return this.follow((now) => {
      t0 ||= now;
      const t = (now - t0) / 1000;
      const gone = need * (1 - Math.exp(-t / tau)) + v1 * t;
      const done = t > tau * 5.2;
      return { o: done && !v1 ? Math.round(from + need) : from + gone, done };
    }, v1);
  }

  /** 按住骰子：整圈往回收半格，像上了劲的发条。返回的函数是松开。 */
  wind(): () => void {
    this.leave();
    this.moving = false;
    const from = this.o;
    let t0 = 0;
    void this.follow((now) => {
      t0 ||= now;
      const t = (now - t0) / 1000;
      const pull = 0.62 * (1 - Math.exp(-t / 0.22));
      return { o: from - pull - (t > 0.35 ? Math.sin(t * 46) * 0.012 : 0), done: false };
    });
    const { plan } = this;
    return () => {
      if (plan && this.plan === plan) this.halt();
    };
  }

  /** 松手：快转一阵，慢下来，正好停在整格上，留着一点速度给后面的一格一格走。 */
  whirl(slots: number, ms = 1080, out = 5.4): Promise<void> {
    const from = this.o;
    const to = Math.ceil(from + 0.001) + slots;
    const T = ms / 1000;
    let t0 = 0;
    return this.follow((now) => {
      t0 ||= now;
      const u = clamp((now - t0) / ms, 0, 1);
      const h01 = u * u * (3 - 2 * u);
      const h11 = u * u * (u - 1);
      return { o: u >= 1 ? to : from + (to - from) * h01 + h11 * T * out, done: u >= 1 };
    });
  }

  /** 走一格，咔嗒一下停住。 */
  notch(ms: number, d = 1): Promise<void> {
    const from = Math.round(this.o);
    let t0 = 0;
    return this.follow((now) => {
      t0 ||= now;
      const u = clamp((now - t0) / ms, 0, 1);
      const e = 1 + 1.9 * (u - 1) ** 3 + 0.9 * (u - 1) ** 2; // 冲过一点点再回来
      return { o: u >= 1 ? from + d : from + d * e, done: u >= 1 };
    });
  }

  /* ---------- 用手拖 ---------- */
  grab() {
    this.halt();
    this.held = true;
    this.pulled = 0;
    this.wake();
  }

  pull(d: number) {
    this.o += d;
    this.pulled += d;
  }

  /** 松手：带着惯性滑出去，停在整格上。fit 可以把要停的地方挪一挪。 */
  release(fit: (to: number) => number = (to) => to): Promise<void> {
    this.held = false;
    const v0 = clamp(this.v, -26, 26);
    const x0 = this.o;
    const to = fit(Math.round(x0 + v0 * 0.34));
    const w = clamp(Math.abs(v0) / Math.max(0.6, Math.abs(to - x0)) + 3.2, 7, 13);
    let t0 = 0;
    // 临界阻尼的弹簧：不来回晃，快的滑得远，慢的就近停。
    return this.follow((now) => {
      t0 ||= now;
      const t = (now - t0) / 1000;
      const a = x0 - to;
      const x = (a + (v0 + w * a) * t) * Math.exp(-w * t);
      const done = t > 0.12 && Math.abs(x) < 0.004;
      return { o: done ? to : to + x, done };
    });
  }
}
