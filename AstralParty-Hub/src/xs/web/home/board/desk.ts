import { cornersOf, mod, nearest, onPath, type Point, type Side } from './path.ts';
import type { BoardPlan } from './plan.ts';
import { Ring } from './ring.ts';
import { CALM, isCalm as calm } from '../../useMedia.ts';

/**
 * 棋盘的手感都在这里：鼠标、手指、滚轮、键盘和骰子怎么动外圈，什么时候停、什么时候接着转。
 *
 * 它只管“现在说的是哪一格”，中间画什么由页面照着 DeskView 去画。外圈的位置不经过 React：
 * 一秒要动几十次，每次都重画页面会卡。
 */

/** 哪一格：从 0 起是圈上的第几个模组；四个角记成 ~0、~1、~2、~3，都是负数。 */
export type Spot = number;

export interface DeskView {
  /** 中间正说着哪一格。null 是哪格都没指，中间问“你想要什么？”。 */
  hot: Spot | null;
  /** 骰子掷出去了，还没有停。 */
  rolling: boolean;
  /** 正按着哪一颗骰子摇：中间那颗大的，还是按钮上那颗小的。 */
  shaking: 'die' | 'button' | null;
  /** 掷过了，按钮改写“再掷一次”。 */
  rolled: boolean;
  /** 骰子朝上的点数。0 是点数已经走完。 */
  pips: number;
  /** 外圈停着，要按一下才接着转。 */
  stopped: boolean;
  /** 都摆开了，没有什么可转的。 */
  laid: boolean;
}

export interface DeskStore {
  get: () => DeskView;
  set: (change: Partial<DeskView>) => void;
  subscribe: (listener: () => void) => () => void;
}

/** hot：一打开就说着哪一格（从介绍页回来时）。 */
export function deskStore(hot: Spot | null = null): DeskStore {
  let view: DeskView = { hot, rolling: false, shaking: null, rolled: false, pips: 5, stopped: false, laid: false };
  const listeners = new Set<() => void>();
  return {
    get: () => view,
    set: (change) => {
      const next = { ...view, ...change };
      if ((Object.keys(next) as Array<keyof DeskView>).every((key) => next[key] === view[key])) return;
      view = next;
      listeners.forEach((listener) => listener());
    },
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };
}

/** 离开首页时记下的样子，回来时照着摆。 */
export interface Kept {
  /** 外圈转到了哪。 */
  o: number | null;
  /** 刚看过介绍的那个模组：回来时粉块还在它上面。 */
  id: string;
  /** 自己按过暂停。没按过是 null，按系统的“减少动态效果”来。 */
  paused: boolean | null;
  /** 入场已经演过一次。 */
  entered: boolean;
  /** 是用键盘进去的：回来时焦点还在那一格上。 */
  focus: boolean;
}

/**
 * 鼠标在哪、往哪边走、多快。清单换了一份，外圈要整个重新摆过，鼠标却还在原处没动：
 * 所以由页面留着，前后两个 Desk 用的是同一份。
 */
export interface Hand {
  x: number;
  y: number;
  t: number;
  v: number;
  vx: number;
  vy: number;
  /** 就在棋盘上。 */
  here: boolean;
  /** 正拖着的时候换了一份清单：松手后紧跟着的那一下点击不算。 */
  dragged: boolean;
}

export const freshHand = (): Hand => ({ x: 0, y: 0, t: 0, v: 0, vx: 0, vy: 0, here: false, dragged: false });

export interface DeskParts {
  /** 整个棋盘。指针的位置从它的左上角量。 */
  board: HTMLElement;
  /** 外圈：四个角、所有格子和粉色那块都在里面。 */
  ring: HTMLElement;
  /** 圈上每一格，下标就是第几个模组。里面第一个元素画着底色和字。 */
  tiles: readonly HTMLElement[];
  /** 粉色那块：第一个元素是实心的一块，第二个是空框。 */
  piece: HTMLElement;
  /** 中间那颗大骰子。 */
  die: HTMLElement;
}

export interface DeskOptions extends DeskParts {
  store: DeskStore;
  kept: Kept;
  hand: Hand;
  /** 回来时粉块要站的那一格；没有就是 -1。 */
  back: number;
  /** 掷骰子的时候，正在搜的词、正在看的类别都不算了。 */
  onReset: () => void;
  /** 念给读屏软件听：转到了哪个，或者走到了哪个。 */
  onTell: (what: 'rolled' | 'moved', spot: Spot) => void;
}

/** 鼠标离开棋盘多久，中间回到“你想要什么？”。 */
const LEAVE = 700;
/** 掷出来的结果至少留多久。 */
const KEEP = 6000;
/** 掷完、从介绍页回来，外圈先停多久再转，让人看清停在哪。 */
const HUSH = 3200;
/** 没有人动它，多久以后不再转。 */
const NAP = 180_000;
/** 离外圈多近就算要去指它，先停下来等。 */
const NEAR = 16;
/** 拖动要先走开这么远，免得点一下也被当成拖。 */
const SLOP = 7;

const EASE = 'cubic-bezier(.2,0,0,1)';
/** 从外圈往棋盘中间去，在上、右、下、左四条边上各是哪个方向。 */
const INWARD: ReadonlyArray<Point> = [[0, 1], [-1, 0], [0, -1], [1, 0]];

const rest = (ms: number) => new Promise<void>((done) => window.setTimeout(done, ms));
const cornerOf = (spot: Spot) => (spot < 0 ? ~spot : -1);

interface Press {
  id: number;
  x: number;
  y: number;
  /** 按在圈上的哪个位置。 */
  s: number;
  touch: boolean;
  moved: boolean;
}

interface Hold {
  id: number;
  on: 'die' | 'button';
  /** 已经摇起来了。 */
  going: boolean;
  wait: number;
  stop?: () => void;
}

export class Desk {
  readonly ring: Ring;
  private readonly parts: DeskOptions;
  private readonly off = new AbortController();
  private readonly every: readonly number[];
  private G: BoardPlan | null = null;
  /** 掷骰子、用键盘选、手机上滑着选时，停在第几格。 */
  private pointer = 0;

  /** 指针正停在哪一格。 */
  private peeked: Spot | null = null;
  /** 骰子、键盘、搜索或手指选定的那一格。 */
  private pinned: Spot | null = null;
  private hits: readonly number[] | null = null;
  /** 刚摆出来，还没有按搜索和类别摆过。 */
  private fresh = true;
  /** 正看着全部，而不是搜到的。这时才记转到了哪。 */
  private whole = true;
  private home = 0;
  /** 上一次摆的时候在找什么。 */
  private question = '';

  private over = false;
  private focus = false;
  private touch = false;
  private away = false;
  private asleep = false;
  private swiping = false;
  private paused: boolean;
  private rolling = false;
  /** 第几次掷。掷到一半去做别的，这个数就变了，剩下的不再往下走。 */
  private turn = 0;
  /** 甩出去还在滑：路过的格子都不算。 */
  private flung: object | null = null;
  private quietUntil = 0;
  private keepUntil = 0;
  private hold: Hold | null = null;
  private press: Press | null = null;
  /** 刚拖完，紧跟着的那一下点击不算。 */
  private block = false;
  /** 按下去时圈还在滑：这一下是让它停住，不进介绍页。 */
  private caught = false;
  private readonly mouse: Hand;
  /** 能用 Tab 停到的那一格。 */
  private stop = -1;

  private timer = 0;
  private later = 0;
  private nap = 0;
  private stirred = performance.now();

  constructor(options: DeskOptions) {
    this.parts = options;
    this.every = options.tiles.map((_, k) => k);
    this.paused = options.kept.paused ?? calm();
    this.mouse = options.hand;
    this.block = options.hand.dragged;
    options.hand.dragged = false;
    this.ring = new Ring({
      tiles: options.tiles,
      onDraw: () => {
        if (this.swiping) this.passing();
        this.stand();
      },
      onState: () => this.publish(),
    });
    this.listen();
  }

  /* ---------- 开场和收场 ---------- */
  /** 头一次摆出来。plan 之后还会变（改窗口大小），那时叫 measure。 */
  open(plan: BoardPlan, pointer: number) {
    const { ring } = this;
    const { kept, back } = this.parts;
    this.G = plan;
    this.pointer = pointer;
    ring.measure(plan);
    if (!this.every.length) {
      this.stand();
      this.sync();
      return;
    }
    ring.load(this.every, kept.o ?? Math.floor(Math.random() * this.every.length));
    if (back >= 0) {
      // 离开以后窗口可能变了，也可能在介绍页换看了别的：那一格不在眼前的，摆到骰子旁边。
      if (kept.o === null || !this.inView(back)) ring.o = pointer - back;
      this.pinned = back;
      this.hush();
      ring.draw();
    }
    this.stand();
    this.sync();
    if (back >= 0 && kept.focus) {
      const tile = this.parts.tiles[back];
      if (document.activeElement !== tile) tile.focus({ preventScroll: true });
      else { // 换了一份清单，焦点没动过：再叫一次 focus() 什么也不会发生
        this.parts.board.classList.add('keys');
        this.focus = true;
        this.tabTo(back);
        this.sync();
      }
    }
    kept.focus = false;
    if (kept.entered || back >= 0 || calm()) kept.entered = true;
    else {
      void ring.enter();
      const seen = window.setTimeout(() => { kept.entered = true; }, 60);
      this.off.signal.addEventListener('abort', () => window.clearTimeout(seen));
    }
    if (this.mouse.here) {
      this.look();
      this.sync();
    }
  }

  /** 棋盘换了大小。 */
  measure(plan: BoardPlan, pointer: number) {
    if (plan === this.G) return;
    const { ring } = this;
    this.G = plan;
    this.pointer = pointer;
    ring.measure(plan);
    if (this.hits) this.relay(plan.small ? this.hot : null);
    // 一圈的格数变了，选着的那一格可能转到了看不见的地方：带回骰子旁边。
    const i = this.hot === null || this.hot < 0 || ring.laid || this.inView(this.hot) ? -1 : ring.list.indexOf(this.hot);
    if (i >= 0) {
      ring.halt();
      ring.o = pointer - i;
      ring.draw();
    }
    this.stand();
    this.sync();
  }

  dispose() {
    const { ring, parts } = this;
    if (this.every.length) parts.kept.o = this.whole ? ring.o : this.home; // 清单还没读到时，圈没有转过
    parts.kept.focus = this.focus && this.hot !== null && this.hot >= 0;
    parts.hand.dragged = Boolean(this.press?.moved);
    this.turn++;
    this.off.abort();
    for (const id of [this.timer, this.later, this.nap, this.hold?.wait ?? 0]) window.clearTimeout(id);
    this.hold = null;
    this.press = null;
    ring.dispose();
    if (parts.tiles[this.stop]) parts.tiles[this.stop].tabIndex = -1;
    parts.board.classList.remove('keys', 'grabbing', 'holding');
    parts.store.set({ hot: null, rolling: false, shaking: null, pips: 5 });
  }

  /** 刚才是用手指点的。 */
  get byTouch() {
    return this.touch;
  }

  /* ---------- 说的是哪一格 ---------- */
  private get hot() {
    return this.peeked ?? this.pinned;
  }

  /** 手指选中了一格就停着，等第二下：屏幕窄的走远了看不见，平板上也不好追着点。 */
  private get held() {
    return Boolean((this.G?.small || this.touch) && this.hot !== null && !this.rolling);
  }

  private publish() {
    this.parts.store.set({
      hot: this.rolling ? null : this.hot,
      rolling: this.rolling,
      stopped: this.paused || this.held,
      laid: this.ring.laid !== null || this.hits?.length === 0,
    });
  }

  /** 什么时候自己转：只要没有人在用它，就一直转。 */
  private sync() {
    window.clearTimeout(this.later);
    const wait = this.quietUntil - performance.now();
    if (wait > 0) this.later = window.setTimeout(() => this.sync(), wait + 10);
    this.ring.go(
      this.every.length > 0 && !this.paused && wait <= 0 && !this.over && !this.focus && !this.rolling && !this.hold && !this.press
      && !this.away && !this.asleep && !this.ring.laid && !(this.G?.small && this.hits) && !this.held,
    );
    this.publish();
  }

  private hush() {
    this.quietUntil = performance.now() + HUSH;
  }

  /* ---------- 粉色那块：选中了是实心的，站在那一格上；掷的时候是空框，等着接住一格 ---------- */
  private at(s: number): Point {
    return onPath(this.G!, s);
  }

  /** 那一格此刻在哪。不在圈上就是 null。 */
  private where(spot: Spot | null): Point | null {
    const { G, ring } = this;
    if (spot === null || !G) return null;
    const i = ring.list.indexOf(spot);
    if (spot >= 0 && i < 0) return null;
    const [x, y] = this.at(spot < 0 ? cornersOf(G)[cornerOf(spot)] : ring.slot(i));
    if (spot >= 0 && !ring.still) return [x, y];
    // 四个角一直对齐屏幕像素，格子停下来时也是：粉块跟着对齐，才盖得严。
    const dpr = window.devicePixelRatio || 1;
    return [Math.round(x * dpr) / dpr, Math.round(y * dpr) / dpr];
  }

  /** 这一格整个看得见：没有压在角底下，手机上也没有伸到屏幕外面。 */
  private inView(spot: Spot) {
    const { ring, G } = this;
    const i = ring.list.indexOf(spot);
    if (!G || i < 0) return false;
    const s = ring.slot(i);
    if (s >= G.P) return false;
    if (!G.small) return [...cornersOf(G), G.P].every((c) => Math.abs(s - c) >= 0.98);
    const [x] = this.at(s);
    return x >= 0 && x + G.t <= G.W;
  }

  private stand() {
    const { ring, G } = this;
    if (!G) return;
    const { piece } = this.parts;
    const spot = this.rolling || this.swiping ? null : this.hot;
    const solid = this.where(spot);
    const waiting = ring.list.length > 0 && !ring.laid && (this.rolling || this.swiping || this.hold);
    const at = solid ?? (waiting ? this.at(this.pointer) : null);
    piece.classList.toggle('hollow', !solid);
    piece.classList.toggle('none', !at);
    piece.classList.toggle('top', !solid || (spot !== null && spot < 0));
    this.parts.board.classList.toggle('on', Boolean(solid));
    if (at) piece.style.transform = `translate3d(${at[0].toFixed(3)}px,${at[1].toFixed(3)}px,0)`;
    ring.ride(piece, solid && spot !== null && spot >= 0 ? ring.list.indexOf(spot) : -1);
    this.doorway();
  }

  /** 用 Tab 走到圈上时停在哪一格：选着的那一格，没有就是此刻骰子旁边的。 */
  private doorway() {
    if (this.focus) return;
    const { ring, pinned } = this;
    const chosen = pinned !== null && (ring.laid || this.inView(pinned)) ? ring.list.indexOf(pinned) : -1;
    this.tabTo(ring.list[chosen >= 0 ? chosen : ring.laid ? 0 : ring.near(this.pointer)]);
  }

  /** 整圈只有一格能用 Tab 停到，其余的用方向键走。 */
  private tabTo(k: number | undefined) {
    if (k === undefined || k === this.stop) return;
    const { tiles } = this.parts;
    if (tiles[this.stop]) tiles[this.stop].tabIndex = -1;
    tiles[k].tabIndex = 0;
    this.stop = k;
  }

  /** 从一格滑到另一格。隔得远就直接落下来，不横穿整个棋盘。 */
  private slide(from: Point | null) {
    const to = this.where(this.hot);
    const face = this.parts.piece.firstElementChild;
    if (!to || !face || calm()) return;
    if (!from || Math.hypot(to[0] - from[0], to[1] - from[1]) > this.G!.sx * 2.4) {
      face.animate([{ translate: '0 -16px', scale: 1.06 }, {}], { duration: 130, easing: 'cubic-bezier(.3,0,.2,1)' });
    } else {
      face.animate([{ translate: `${from[0] - to[0]}px ${from[1] - to[1]}px` }, {}], { duration: 110, easing: EASE });
    }
  }

  private peek(spot: Spot) {
    if (spot === this.peeked) return;
    const from = this.where(this.hot);
    this.peeked = spot;
    this.settle(spot);
    this.stand();
    this.slide(from);
    this.sync();
  }

  /** 选中的那一格有半截压在角底下（手机上是半截在屏幕外面）：整圈挪一点，把它完整露出来。 */
  private settle(spot: Spot) {
    const { ring, G } = this;
    if (spot < 0 || ring.laid || !G) return;
    const s = ring.slot(ring.list.indexOf(spot));
    if (G.small) {
      const [x] = this.at(s);
      const by = x < GUTTER ? GUTTER - x : Math.min(0, G.W - GUTTER - G.t - x);
      if (!by) return;
      ring.go(false);
      void ring.glide(ring.o + (s < G.C ? by : -by) / G.sx, 150);
      return;
    }
    for (const c of [...cornersOf(G), G.P]) {
      const d = s - c;
      if (!d || Math.abs(d) >= 0.98) continue;
      ring.go(false);
      void ring.glide(ring.o + Math.sign(d) - d, 150);
      return;
    }
  }

  /** 哪格都不选。 */
  clear() {
    if (this.hot === null) return;
    this.peeked = this.pinned = null;
    this.stand();
    this.sync();
  }

  /** 鼠标走开以后回到“你想要什么？”。搜到的、正用键盘看着的不清。 */
  private readonly goBack = () => {
    const keep = this.hits !== null || this.focus;
    if (this.peeked === null && (keep || this.pinned === null)) return;
    this.peeked = null;
    if (!keep) this.pinned = null;
    this.stand();
    this.sync();
  };

  /* ---------- 摆格子 ---------- */
  /**
   * 只看这几个（搜到的、某一类的）；null 是全部。first：一摆出来就选中第一个。
   * question：在找什么。找的东西没变、只是清单重读以后先后换了，选着的那一格不动。
   */
  deal(list: readonly number[] | null, first: boolean, question = '') {
    if (!this.G || !this.every.length) return;
    const { hits } = this;
    const best = first && list?.length ? list[0] : null;
    const same = this.fresh || question === this.question;
    this.fresh = false;
    this.question = question;
    // 还是那几个（后台又读了一遍清单，或者多打了一个字、结果没变）：不重摆，选着的也不动。
    if (list === hits || (list && hits && list.length === hits.length && list.every((k, i) => k === hits[i]))) {
      this.hits = list;
      if (best === null || this.hot !== null) return;
      this.pinned = best;
      this.stand();
      this.sync();
      return;
    }
    const stay = same && this.pinned !== null && list?.includes(this.pinned) ? this.pinned : null;
    this.quit();
    this.hits = list;
    // 圈上放不下、要绕着转的，把选中的带到骰子旁边。手机上从头摆起，第一个本来就在眼前。
    this.relay(stay ?? (this.focus ? this.stop : this.G.small ? null : best));
    this.peeked = null;
    this.pinned = stay ?? best;
    this.stand();
    this.sync();
  }

  /** keep：要留在眼前的那一格，摆到骰子旁边。 */
  private relay(keep: Spot | null = null) {
    const { ring, hits } = this;
    const from = new Map(ring.list.map((k, i) => [k, ring.slot(i)] as const).filter(([k]) => this.parts.tiles[k].style.visibility !== 'hidden'));
    if (this.whole) this.home = ring.o;
    this.whole = !hits;
    const free = spareSlots(this.G!);
    const at = keep === null ? -1 : (hits ?? this.every).indexOf(keep);
    if (!hits) ring.load(this.every, at >= 0 ? this.pointer - at : Math.round(this.home));
    else if (hits.length <= free.length) ring.lay(hits, free.slice(0, hits.length));
    else ring.load(hits, at >= 0 ? this.pointer - at : this.G!.small ? free[0] : Math.round(ring.o));
    if (calm()) return;
    let n = 0;
    ring.list.forEach((k, i) => {
      const s = ring.slot(i);
      if (s >= this.G!.P) return;
      const delay = Math.min(n++ * 9, 200);
      if (from.get(k) === s) return;
      this.parts.tiles[k].firstElementChild?.animate([{ opacity: 0, transform: 'scale(.7)' }, {}], { duration: 170, delay, fill: 'backwards', easing: EASE });
    });
  }

  /** 前一个、后一个。摆开时是粉块在走；绕着转时是整圈挪一格。 */
  async step(d: 1 | -1) {
    const { ring } = this;
    const { list } = ring;
    if (!list.length) return;
    const from = this.where(this.hot);
    let i = list.indexOf(this.hot ?? -1);
    if (ring.laid) {
      if (i < 0) i = d > 0 ? -1 : list.length;
      this.moveTo(list[mod(i + d, list.length)]);
      this.stand();
      this.slide(from);
      if (this.focus) this.parts.tiles[this.pinned!].focus();
      return;
    }
    if (i < 0) i = ring.near(this.pointer);
    let j = i + d;
    while (mod(j, ring.L) >= list.length) j += d;
    j = mod(j, ring.L);
    this.moveTo(list[j]);
    const arrive = ring.bring(j, this.pointer, 190);
    if (this.focus) this.parts.tiles[this.pinned!].focus({ preventScroll: true });
    await arrive;
    if (this.off.signal.aborted) return;
    this.stand();
    this.sync();
  }

  private moveTo(spot: Spot) {
    this.peeked = null;
    this.pinned = spot;
    this.publish();
    if (!this.focus) this.parts.onTell('moved', spot);
  }

  /* ---------- 听谁的 ---------- */
  private listen() {
    const { board, ring } = this.parts;
    const { signal } = this.off;
    board.addEventListener('pointerdown', (e) => { this.touch = e.pointerType === 'touch'; }, { signal, capture: true });
    board.addEventListener('pointermove', this.onHover, { signal });
    board.addEventListener('pointerleave', this.onLeave, { signal });
    board.addEventListener('wheel', this.onWheel, { signal, passive: false });
    board.addEventListener('pointerdown', this.onPress, { signal }); // 圈上空着的地方也能抓着拖
    // 安卓按住一格时不弹链接菜单；触屏电脑是手指抬起来才弹，摇骰子也会碰到。
    board.addEventListener('contextmenu', (e) => {
      if (this.touch && e.target instanceof Element && e.target.closest('.xsb-ring, .xsb-die, .xsb-roll')) e.preventDefault();
    }, { signal });
    ring.addEventListener('click', this.onClick, { signal });
    ring.addEventListener('dragstart', (e) => e.preventDefault(), { signal });
    ring.addEventListener('focusin', this.onFocus, { signal });
    ring.addEventListener('focusout', this.onBlur, { signal });
    ring.addEventListener('keydown', this.onKey, { signal });
    // 摇起来以后，手指上下动也不滚页面。
    board.addEventListener('touchmove', (e) => { if (this.hold?.going && e.cancelable) e.preventDefault(); }, { signal, passive: false });

    window.addEventListener('pointermove', this.onDrag, { signal });
    window.addEventListener('pointerup', this.onUp, { signal });
    window.addEventListener('pointercancel', this.onCancel, { signal });
    window.addEventListener('blur', this.lost, { signal });
    // 圈一直在转，按 Tab 的那一刻才定下停在哪一格：早定下的多半已经走开，甚至藏到了角底下。
    window.addEventListener('keydown', (e) => { if (e.key === 'Tab') this.doorway(); }, { signal, capture: true });
    window.matchMedia(CALM).addEventListener('change', this.onCalm, { signal });
    for (const name of ['pointermove', 'pointerdown', 'keydown', 'scroll', 'focus']) window.addEventListener(name, this.stir, { signal, passive: true });
    this.doze();

    // 棋盘滚出了屏幕：不转，选着的也放下。
    const eye = new IntersectionObserver(([seen]) => {
      this.away = !seen.isIntersecting;
      if (this.away && !this.hits && !this.focus && !this.rolling) this.clear();
      this.sync();
    });
    eye.observe(board);
    signal.addEventListener('abort', () => eye.disconnect());
  }

  /** 三分钟没有人动就停下来，不一直占着显卡；一动就接着转。 */
  private readonly doze = () => {
    const left = this.stirred + NAP - performance.now();
    if (left > 0) this.nap = window.setTimeout(this.doze, left + 50);
    else {
      this.asleep = true;
      this.sync();
    }
  };

  private readonly stir = () => {
    this.stirred = performance.now();
    if (!this.asleep) return;
    this.asleep = false;
    this.sync();
    this.doze();
  };

  /** 中途打开了“减少动态效果”：马上停下来。关掉以后，照自己按没按过暂停来。 */
  private readonly onCalm = () => {
    if (calm()) {
      this.paused = true;
      this.ring.halt();
      this.ring.draw();
    } else this.paused = this.parts.kept.paused ?? false;
    this.sync();
  };

  /* ---------- 鼠标：靠近外圈就先停住；慢下来才换，一扫而过不算 ---------- */
  private local(e: MouseEvent): Point {
    const box = this.parts.board.getBoundingClientRect();
    return [e.clientX - box.left, e.clientY - box.top];
  }

  /** 这一点底下是哪一格。 */
  private under(x: number, y: number): { off: number; side: Side; spot: Spot | null } {
    const { G, ring } = this;
    if (!G) return { off: Infinity, side: 0, spot: null };
    const { s, off, side } = nearest(G, x, y);
    if (off > 0) return { off, side, spot: null };
    if (!G.small) {
      const c = cornersOf(G).findIndex((k) => Math.abs(mod(s - k + G.P / 2, G.P) - G.P / 2) < 0.5);
      if (c >= 0) return { off, side, spot: ~c };
    }
    const k = ring.list[ring.under(s)];
    return { off, side, spot: k ?? null };
  }

  /** 记住鼠标在哪、往哪边走、多快。 */
  private track(e: PointerEvent) {
    const { mouse } = this;
    const [x, y] = this.local(e);
    const dt = Math.max(1, e.timeStamp - mouse.t);
    const k = Math.min(1, dt / 40);
    mouse.vx += ((x - mouse.x) / dt - mouse.vx) * k;
    mouse.vy += ((y - mouse.y) / dt - mouse.vy) * k;
    mouse.v += (Math.hypot(x - mouse.x, y - mouse.y) / dt - mouse.v) * k;
    Object.assign(mouse, { x, y, t: e.timeStamp, here: true });
  }

  /** 已经选中一格，正往棋盘中间去：多半是要去按“在启动器里安装”，路过的格子不算，停下来才算。 */
  private leaving(side: Side) {
    const { vx, vy } = this.mouse;
    const v = Math.hypot(vx, vy);
    return this.hot !== null && v > 0.05 && (vx * INWARD[side][0] + vy * INWARD[side][1]) / v > 0.15;
  }

  private readonly look = () => {
    if (!this.mouse.here || this.hold || this.press || this.rolling) {
      this.over = false;
      return;
    }
    const { off, spot } = this.under(this.mouse.x, this.mouse.y);
    this.over = off < NEAR;
    if (off === 0 && spot !== null) this.peek(spot);
  };

  private readonly onHover = (e: PointerEvent) => {
    if (e.pointerType === 'touch') return;
    this.touch = false;
    this.track(e);
    if (this.rolling || this.hold || this.press) return;
    const { off, side, spot } = this.under(this.mouse.x, this.mouse.y);
    const near = off < NEAR;
    if (near !== this.over) {
      this.over = near;
      this.sync();
    }
    window.clearTimeout(this.timer);
    if (off > 0 || spot === null || spot === this.peeked || this.flung) return;
    const going = this.leaving(side);
    if (!going && this.mouse.v < (this.peeked === null ? 0.6 : 1.7)) this.peek(spot);
    // 电脑忙的时候，两次移动会隔很久，看着像停住了：刚才还走得快、又正往中间去的，多等一会儿。
    else this.timer = window.setTimeout(this.look, going && this.mouse.v > 0.4 ? 220 : 90);
  };

  private readonly onLeave = (e: PointerEvent) => {
    if (e.pointerType === 'touch') return;
    this.mouse.here = false;
    this.over = false;
    window.clearTimeout(this.timer);
    if (this.rolling || this.hold) return;
    this.timer = window.setTimeout(this.goBack, Math.max(LEAVE, this.keepUntil - performance.now()));
    this.sync();
  };

  /** 触摸板左右滑、按住 Shift 滚轮：拨着外圈转。上下滚照常滚页面。 */
  private readonly onWheel = (e: WheelEvent) => {
    const { ring, G } = this;
    const d = (e.deltaX || (e.shiftKey ? e.deltaY : 0)) * (e.deltaMode ? 33 : 1);
    if (!d || !G || (!e.shiftKey && Math.abs(e.deltaX) < Math.abs(e.deltaY)) || ring.laid || this.rolling || this.hold || this.press) return;
    const [x, y] = this.local(e);
    if (this.under(x, y).off > 0) return;
    e.preventDefault();
    Object.assign(this.mouse, { x, y, here: true });
    ring.go(false);
    ring.halt();
    ring.o -= d / G.sx;
    ring.draw();
    window.clearTimeout(this.timer);
    this.timer = window.setTimeout(async () => {
      await ring.glide(Math.round(ring.o), 160);
      if (this.off.signal.aborted) return;
      this.look();
      this.sync();
    }, 90);
  };

  /* ---------- 拖着转：抓住哪格，哪格就跟着手走 ---------- */
  private readonly onPress = (e: PointerEvent) => {
    const { ring, G } = this;
    this.block = false;
    if (!e.button && e.target instanceof Node && this.parts.ring.contains(e.target)) this.parts.ring.classList.add('down');
    // 又来了一根“第一根手指”：上一次松手没有收到，先放开再接新的。别的手指不算。
    if (this.press && e.isPrimary) void this.drop(null);
    if (this.press || e.button || this.rolling || ring.laid || !G) return;
    const [x, y] = this.local(e);
    const { off, spot } = this.under(x, y);
    // 模组比格数少的时候，圈上有空着的地方，那里也抓得住。中间和四个角不算。
    if (this.tileOf(e.target) < 0 && (off > 0 || spot !== null)) return;
    this.caught = this.flung !== null && (e.pointerType === 'touch' || Math.abs(ring.v) > 1.5);
    if (ring.busy) { // 还在滑的圈，一按就停住
      ring.halt();
      ring.draw();
    }
    this.press = { id: e.pointerId, x, y, s: nearest(G, x, y).s, touch: e.pointerType === 'touch', moved: false };
    if (this.press.touch) this.sync();
  };

  private readonly onDrag = (e: PointerEvent) => {
    const { ring, press, G } = this;
    if (e.pointerType === 'mouse' && !e.buttons && (press || this.hold)) {
      this.lost();
      return;
    }
    if (!press || !G || e.pointerId !== press.id) return;
    const [x, y] = this.local(e);
    if (!press.moved) {
      if (Math.hypot(x - press.x, y - press.y) < SLOP) return;
      if (press.touch && Math.abs(y - press.y) > Math.abs(x - press.x)) { // 竖着划是要滚页面
        this.press = null;
        this.sync();
        return;
      }
      press.moved = true;
      window.clearTimeout(this.timer);
      ring.go(false);
      ring.grab();
      if (!press.touch) this.parts.board.classList.add('grabbing');
      else {
        this.peeked = this.pinned = null;
        this.swiping = true;
        this.stand();
      }
    }
    const { s } = nearest(G, x, y);
    let d = s - press.s;
    if (d > G.P / 2) d -= G.P;
    if (d < -G.P / 2) d += G.P;
    press.s = s;
    if (Math.abs(d) < 2.5) ring.pull(d);
  };

  private async drop(e: PointerEvent | null) {
    const { ring, press, mouse, G } = this;
    this.press = null;
    if (!press) return;
    if (!press.moved) {
      if (press.touch) this.sync();
      return;
    }
    this.block = true;
    window.setTimeout(() => { this.block = false; }, 0);
    this.parts.board.classList.remove('grabbing');
    if (!press.touch) {
      this.peeked = null;
      this.stand();
      if (e) {
        this.track(e);
        // 在棋盘外面松的手，就是已经离开了。看位置，不看松在谁身上：拖的时候，整个窗口都盖着棋盘里的一层。
        mouse.here = G !== null && mouse.x >= 0 && mouse.y >= 0 && mouse.x <= G.W && mouse.y <= G.H;
        mouse.v = mouse.vx = mouse.vy = 0;
      }
    }
    const mine = {};
    this.flung = mine;
    await ring.release(press.touch ? this.filled : undefined);
    if (this.flung === mine) this.flung = null;
    if ((this.press as Press | null)?.moved || this.off.signal.aborted) return; // 等的时候又抓住了
    if (press.touch) {
      this.swiping = false;
      if (!this.hold?.going && !this.rolling) { // 还在滑就按住了骰子的，不再选中停下来的这一格
        const i = ring.under(this.pointer);
        this.pinned = i >= 0 ? ring.list[i] : null;
        this.stand();
        this.slide(null);
      }
    } else this.look();
    this.sync();
  }

  /** 手指滑完要停在有模组的那一格上，不停在空处。 */
  private readonly filled = (to: number) => {
    const { ring, pointer } = this;
    for (let d = 0; d <= ring.L; d++) {
      for (const o of [to + d, to - d]) if (mod(pointer - o, ring.L) < ring.list.length) return o;
    }
    return to;
  };

  /** 手指滑着转时，中间跟着框里的那一格换。太快就不换，免得闪。 */
  private passing() {
    const { ring } = this;
    const k = ring.list[ring.under(this.pointer)];
    if (k === undefined || k === this.pinned || Math.abs(ring.v) > 7) return;
    this.pinned = k;
    this.publish();
  }

  private readonly onUp = (e: PointerEvent) => {
    this.parts.ring.classList.remove('down');
    if (this.press?.id === e.pointerId) void this.drop(e);
    if (this.hold?.id === e.pointerId) this.letGo(true);
  };

  private readonly onCancel = (e: PointerEvent) => {
    this.parts.ring.classList.remove('down');
    if (this.press?.id === e.pointerId) void this.drop(e);
    if (this.hold?.id === e.pointerId) this.letGo(false);
  };

  /** 松手那一下没有收到（切走了窗口、在窗口外面松的手）：当作放开，不接着摇、不接着跟。 */
  private readonly lost = () => {
    this.parts.ring.classList.remove('down');
    if (this.hold) this.letGo(false);
    if (this.press) void this.drop(null);
  };

  /* ---------- 点 ---------- */
  private tileOf(target: EventTarget | null) {
    const tile = target instanceof Element ? target.closest<HTMLElement>('[data-m]') : null;
    return tile ? Number(tile.dataset.m) : -1;
  }

  /** 鼠标点一下就进介绍页；手指第一下是选中，第二下才进。 */
  private readonly onClick = (e: MouseEvent) => {
    if (this.block && e.detail > 0) { // 按回车也算一次点击，那时 detail 是 0
      this.block = false;
      e.preventDefault();
      return;
    }
    const k = this.tileOf(e.target);
    if (k < 0) return;
    const caught = this.caught && e.detail > 0;
    this.caught = false;
    if (this.rolling) e.preventDefault();
    else if (this.touch && (caught || k !== this.pinned)) {
      e.preventDefault();
      const from = this.where(this.hot);
      this.peeked = null;
      this.pinned = k;
      this.settle(k);
      this.stand();
      this.slide(from);
      this.sync();
    } else if (caught) {
      e.preventDefault();
      this.look();
    }
  };

  /** 停住，或者接着转。手指选中的那一格也放下。照按钮上正写着的来：手指换成鼠标以后，held 会先变。 */
  toggle() {
    const { ring, parts } = this;
    const { stopped } = parts.store.get();
    this.quietUntil = 0;
    if (stopped && (this.held || !this.paused)) {
      this.peeked = this.pinned = null;
      this.stand();
    }
    this.paused = !stopped;
    parts.kept.paused = this.paused;
    this.sync();
    if (this.paused && !ring.laid && !this.rolling && !this.hold) void ring.glide(Math.ceil(ring.o - 0.02), 320);
  }

  /* ---------- 键盘：Tab 进来停在骰子旁边那一格，方向键走，回车进介绍 ---------- */
  private readonly onFocus = (e: FocusEvent) => {
    const { target } = e;
    if (!(target instanceof HTMLElement) || !target.matches(':focus-visible')) return;
    const { ring } = this;
    const { board, tiles } = this.parts;
    board.classList.add('keys');
    const k = this.tileOf(target);
    if (k < 0) { // 走到了四个角：中间换成那个角的说明。圈照常转，选着的也不放下
      this.focus = false;
      this.peek(~Number(target.dataset.c));
      this.sync();
      return;
    }
    // 圈一直在转，Tab 停到的那一格多半已经走开了：换成此刻在骰子旁边的那一格。
    if (!this.focus && !ring.laid) {
      const near = ring.list[ring.near(this.pointer)];
      if (near !== undefined && near !== k && this.pinned !== k) {
        this.tabTo(near);
        this.focus = true;
        this.pinned = near;
        this.stand();
        this.sync();
        tiles[near].focus({ preventScroll: true });
        return;
      }
    }
    this.focus = true;
    this.tabTo(k);
    if (this.hot !== k) {
      this.peeked = null;
      this.pinned = k;
      if (ring.laid) this.stand();
      else void ring.bring(ring.list.indexOf(k), this.pointer, 190);
    }
    this.sync();
  };

  private readonly onBlur = (e: FocusEvent) => {
    const to = e.relatedTarget;
    if (to instanceof Node && this.parts.ring.contains(to)) return;
    if (document.activeElement === e.target) return; // 只是切到了别的窗口，回来还在这一格上
    this.parts.board.classList.remove('keys');
    this.focus = false;
    if (this.peeked !== null && this.peeked < 0) this.peeked = null;
    this.stand();
    this.sync();
    // 中间那块跟着换了样子，正要去的那个按钮可能就在这时被换掉。
    if (to instanceof HTMLElement) window.setTimeout(() => { if (!to.isConnected && document.activeElement === document.body) this.rescue(); }, 0);
  };

  /** 焦点落空了：放到骰子上。骰子翻过去看不见的时候，放到“掷一次骰子”上。 */
  rescue() {
    const { board, die } = this.parts;
    const to = getComputedStyle(die).visibility === 'hidden' ? board.querySelector<HTMLElement>('.xsb-roll') : die;
    to?.focus({ preventScroll: true });
  }

  private readonly onKey = (e: KeyboardEvent) => {
    if (e.altKey || e.ctrlKey || e.metaKey) return; // Alt 加方向键是浏览器的后退
    const d = ({ ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 } as Record<string, 1 | -1 | undefined>)[e.key];
    if (!d || this.tileOf(e.target) < 0) return;
    e.preventDefault();
    void this.step(d);
  };

  /* ---------- 骰子：按住摇，整圈往回收半格；松手，整圈冲出去 ---------- */
  grip(e: PointerEvent, on: 'die' | 'button') {
    if (this.hold || this.rolling || e.button || !this.every.length) return;
    e.preventDefault();
    this.hold = { id: e.pointerId, on, going: false, wait: 0 };
    this.parts.board.classList.add('holding');
    // 手指从骰子上往上划，是想滚页面：按稳了才开始摇。
    if (e.pointerType === 'touch') this.hold.wait = window.setTimeout(this.shake, 120);
    else this.shake();
  }

  private readonly shake = () => {
    const { hold, ring, parts } = this;
    if (!hold || hold.going) return;
    hold.going = true;
    this.peeked = this.pinned = null;
    this.reset();
    // 手机上手指正挡着小骰子，摇的是大的那颗。
    parts.store.set({ shaking: this.G?.small ? 'die' : hold.on });
    this.stand();
    this.publish();
    if (calm()) return;
    parts.piece.lastElementChild?.animate([{ scale: 1.5, opacity: 0 }, {}], { duration: 160, easing: EASE });
    ring.go(false);
    hold.stop = ring.wind();
    const spin = () => {
      if (this.hold !== hold) return;
      parts.store.set({ pips: 1 + Math.floor(Math.random() * 6) });
      window.setTimeout(spin, 80);
    };
    window.setTimeout(spin, 110);
  };

  private letGo(yes: boolean) {
    const { hold, ring, parts } = this;
    if (!hold) return;
    this.hold = null;
    window.clearTimeout(hold.wait);
    parts.board.classList.remove('holding');
    hold.stop?.();
    parts.store.set({ shaking: null });
    if (yes) void this.roll(true);
    else if (hold.going) {
      parts.store.set({ pips: 5 });
      void ring.glide(Math.round(ring.o));
      this.stand();
      this.sync();
    }
  }

  /** 正在搜的、正在看的类别都取消，整圈放回来。 */
  private reset() {
    if (!this.hits) return;
    this.hits = null;
    this.relay();
    this.parts.onReset();
  }

  /** 掷到一半去搜索、换类别：这一次不算了。 */
  private quit() {
    if (!this.rolling) return;
    this.turn++;
    this.rolling = false;
    this.parts.die.getAnimations().forEach((animation) => animation.cancel());
    this.parts.store.set({ pips: 5 });
  }

  /** 抛两下：第一下高，第二下矮。在空中换点数，落地正好是 n。 */
  private toss(n: number, off: () => boolean) {
    this.parts.die.animate([
      { transform: 'translateY(0) rotate(0) scale(.97)' },
      { offset: 0.3, transform: 'translateY(-19%) rotate(-15deg) scale(.93)', easing: 'cubic-bezier(.5,0,.9,.6)' },
      { offset: 0.56, transform: 'translateY(0) rotate(4deg) scale(1.02,.96)', easing: 'cubic-bezier(.1,.5,.5,1)' },
      { offset: 0.76, transform: 'translateY(-7%) rotate(5deg) scale(.98)', easing: 'cubic-bezier(.5,0,.9,.6)' },
      { offset: 0.92, transform: 'translateY(1%) rotate(0) scale(1.02,.97)' },
      {},
    ], { duration: 1020, easing: 'cubic-bezier(.1,.5,.5,1)' });
    const show = (pips: number, ms: number) => window.setTimeout(() => { if (!off()) this.parts.store.set({ pips }); }, ms);
    [0, 70, 140, 215, 295, 380, 475, 580, 700].forEach((ms, k) => show(((n + 2 + k * 2) % 6) + 1, ms));
    show(n, 840);
  }

  async roll(byHand = false) {
    const { ring, parts } = this;
    if (this.rolling || !this.every.length) return;
    this.reset();
    const mine = ++this.turn;
    const off = () => mine !== this.turn;
    this.peeked = this.pinned = null;
    this.rolling = true;
    ring.go(false);
    this.stand();
    this.publish();
    const n = 1 + Math.floor(Math.random() * 6);
    let far = 11 + Math.floor(Math.random() * 5);
    const from = Math.ceil(ring.o + 0.001);
    // 圈上有几格是空的（模组不够摆满一圈）：不停在空格上。
    while (mod(this.pointer - (from + far + n), ring.L) >= ring.list.length) far++;
    if (calm()) {
      ring.halt();
      ring.o = from + far + n;
      ring.draw();
    } else {
      this.toss(n, off);
      await ring.whirl(far, 1060);
      if (off()) return;
      await rest(130);
      if (off()) return;
      // 先一阵快转，停一下，再照点数一格一格走。走一格，点数少一点。
      for (let k = n; k > 0; k--) {
        parts.store.set({ pips: k - 1 });
        parts.piece.lastElementChild?.animate([{ scale: 1 }, { scale: 1.07 }, { scale: 1 }], { duration: 150 });
        await ring.notch(k === 1 ? 250 : 118 + (n - k) * 16);
        if (off()) return;
      }
      await rest(60);
      if (off()) return;
    }
    // 掷到一半改了窗口大小，停下的地方可能正好空着：取最近的一格。
    const spot = ring.list[ring.near(this.pointer)];
    this.rolling = false;
    this.pinned = spot;
    this.over = this.mouse.here && this.under(this.mouse.x, this.mouse.y).off < NEAR;
    this.keepUntil = performance.now() + KEEP;
    if (byHand && !this.touch && !this.mouse.here) {
      window.clearTimeout(this.timer);
      this.timer = window.setTimeout(this.goBack, KEEP);
    }
    this.hush();
    parts.store.set({ rolled: true, pips: n });
    this.stand();
    this.slide(null);
    this.sync();
    parts.onTell('rolled', spot);
  }
}

/** 手机上，选中的那一格离屏幕边至少这么远。 */
const GUTTER = 8;

/**
 * 摆开时能放在哪。电脑上是四个角以外的一整圈；手机上是屏幕里看得全的那几格，先上排、再下排，都从左往右。
 */
export function spareSlots(G: BoardPlan): number[] {
  if (!G.small) {
    const corners = cornersOf(G);
    return Array.from({ length: G.P }, (_, s) => s).filter((s) => !corners.includes(s));
  }
  const n = Math.floor((G.W + G.g) / G.sx);
  const first = ((G.W - n * G.sx + G.g) / 2 - G.x) / G.sx;
  const row = Array.from({ length: n }, (_, i) => first + i);
  return [...row, ...row.map((c) => 2 * G.C + G.R - 3 - c)];
}
