/**
 * 首页棋盘的手感：鼠标、手指、键盘和骰子怎么动外圈，什么时候停、什么时候接着转。
 *
 * 用一份很小的假页面和假时钟来走，几分钟的事一眨眼就完；真浏览器里的样子另外看。
 */
import assert from 'node:assert/strict';

/* ---------- 假时钟 ---------- */
let now = 1000;
let made = 0;
let jobs: Array<{ at: number; id: number; run: () => void }> = [];
const book = (at: number, run: () => void) => {
  jobs.push({ at, id: ++made, run });
  return made;
};
const unbook = (id: number) => { jobs = jobs.filter((job) => job.id !== id); };
const settle = () => new Promise<void>((done) => { setImmediate(() => setImmediate(done)); });

/** 过去这么多毫秒。 */
async function pass(ms: number) {
  const end = now + ms;
  for (;;) {
    jobs.sort((a, b) => a.at - b.at || a.id - b.id);
    if (!jobs.length || jobs[0].at > end) break;
    const [job] = jobs.splice(0, 1);
    now = Math.max(now, job.at);
    job.run();
    await settle();
  }
  now = end;
  await settle();
}

/* ---------- 假页面：只有棋盘用到的那几样 ---------- */
type Happening = Record<string, unknown> & { stopped: boolean; preventDefault: () => void };
type Listener = (e: Happening) => void;

class Fake {
  dataset: Record<string, string> = {};
  style: Record<string, string> = {};
  tabIndex = -1;
  parent: Fake | null = null;
  kids: Fake[] = [];
  names = new Set<string>();
  classList = {
    add: (...all: string[]) => all.forEach((name) => this.names.add(name)),
    remove: (...all: string[]) => all.forEach((name) => this.names.delete(name)),
    toggle: (name: string, on: boolean) => { this.names[on ? 'add' : 'delete'](name); },
  };
  private heard: Array<{ type: string; run: Listener; signal?: AbortSignal }> = [];

  add(...kids: Fake[]) {
    for (const kid of kids) kid.parent = this;
    this.kids.push(...kids);
    return this;
  }
  get firstElementChild(): Fake | null { return this.kids[0] ?? null; }
  get lastElementChild(): Fake | null { return this.kids.at(-1) ?? null; }
  get isConnected() { return true; }
  contains(other: Fake | null) {
    for (let one = other; one; one = one.parent) if (one === this) return true;
    return false;
  }
  closest(what: string) {
    assert.equal(what, '[data-m]');
    for (let one: Fake | null = this; one; one = one.parent) if (one.dataset.m !== undefined) return one;
    return null;
  }
  matches() { return byKeyboard; }
  getBoundingClientRect() { return { left: 0, top: 0 }; }
  animate() { return { cancel() {}, startTime: 0 }; }
  getAnimations() { return []; }
  addEventListener(type: string, run: Listener, { signal }: { signal?: AbortSignal } = {}) { this.heard.push({ type, run, signal }); }
  hear(type: string, e: Happening) {
    for (const one of [...this.heard]) if (one.type === type && !one.signal?.aborted) one.run(e);
  }
  /** 浏览器的先后：先告诉原来那个“走了”，再告诉新的“来了”。看不见的接不到焦点。 */
  focus() {
    const old = document.activeElement as unknown as Fake | null;
    if (old === this || this.style.visibility === 'hidden') return;
    active = null;
    if (old) tell(old, 'focusout', { relatedTarget: this });
    if (active) return;
    active = this;
    tell(this, 'focusin', { relatedTarget: old });
  }
}

let active: Fake | null = null;
let byKeyboard = true;
let calm = false;
const page = new Fake();
const media = new Fake();

/** 一件事从里往外一层层传上去，最后到整个窗口。 */
function tell(target: Fake, type: string, more: Record<string, unknown> = {}) {
  const e: Happening = { target, timeStamp: now, stopped: false, preventDefault() { e.stopped = true; }, ...more };
  for (let one: Fake | null = target; one; one = one.parent) one.hear(type, e);
  if (!type.startsWith('focus')) page.hear(type, e);
  return e;
}

Object.defineProperty(performance, 'now', { value: () => now, configurable: true });
Object.assign(globalThis, {
  Node: Fake,
  Element: Fake,
  HTMLElement: Fake,
  window: globalThis,
  devicePixelRatio: 1,
  addEventListener: page.addEventListener.bind(page),
  setTimeout: (run: () => void, ms = 0) => book(now + Math.max(0, ms), run),
  clearTimeout: unbook,
  requestAnimationFrame: (run: (t: number) => void) => book((Math.floor(now / 16) + 1) * 16, () => run(now)),
  cancelAnimationFrame: unbook,
  getComputedStyle: () => ({ visibility: 'visible' }),
  matchMedia: () => ({ get matches() { return calm; }, addEventListener: media.addEventListener.bind(media) }),
  IntersectionObserver: class { constructor(seen: (all: unknown[]) => void) { seen([{ isIntersecting: true }]); } observe() {} disconnect() {} },
  document: { get activeElement() { return active; }, body: new Fake(), documentElement: new Fake(), timeline: { get currentTime() { return now; } } },
});

const { Desk, deskStore, freshHand } = await import('../xs/web/home/board/desk.ts');
const { cornersOf, mod, onPath } = await import('../xs/web/home/board/path.ts');
const { planBoard, planStage } = await import('../xs/web/home/board/plan.ts');
type Kept = ConstructorParameters<typeof Desk>[0]['kept'];

/* ---------- 摆一张棋盘 ---------- */
const sizes = {
  电脑: { width: 1521, height: 730, dpr: 1, small: false, pad: 56, top: 72, bottom: 0 },
  手机: { width: 390, height: 664, dpr: 3, small: true, pad: 16, top: 56, bottom: 64 },
  手机横着: { width: 844, height: 340, dpr: 3, small: true, pad: 16, top: 56, bottom: 64 },
  平板: { width: 820, height: 1180, dpr: 2, small: false, pad: 24, top: 72, bottom: 0 },
};
const freshKept = (): Kept => ({ o: 0, id: '', paused: null, entered: true, focus: false });

function lay({ on = '电脑' as keyof typeof sizes, count = 48, kept = freshKept(), hand = freshHand(), back = -1 } = {}) {
  active = null;
  byKeyboard = true;
  const plan = planBoard(sizes[on]);
  const { pointer } = planStage(plan);
  const [board, stage, ring, die, piece] = [new Fake(), new Fake(), new Fake(), new Fake(), new Fake()];
  piece.add(new Fake(), new Fake());
  const corners = cornersOf(plan).map((_, c) => Object.assign(new Fake(), { dataset: { c: String(c) } }));
  const tiles = Array.from({ length: count }, (_, k) => Object.assign(new Fake(), { dataset: { m: String(k) } }).add(new Fake()));
  board.add(stage.add(die), ring.add(...corners, ...tiles, piece));
  const store = deskStore(back >= 0 ? back : null);
  const told: string[] = [];
  const desk = new Desk({
    board, ring, die, piece, tiles, store, kept, hand, back,
    onReset: () => told.push('全部'), onTell: (what: string, spot: number) => told.push(`${what} ${spot}`),
  } as unknown as ConstructorParameters<typeof Desk>[0]);
  desk.open(plan, pointer);
  desk.deal(null, false);

  /** 第 k 个模组那一格的正中。 */
  const middle = (k: number) => {
    const [x, y] = onPath(plan, desk.ring.slot(desk.ring.list.indexOf(k)));
    return { clientX: x + plan.t / 2, clientY: y + plan.t / 2 };
  };
  const press = (target: Fake, where: object, pointerType = 'mouse') => tell(target, 'pointerdown', { button: 0, buttons: 1, isPrimary: true, pointerId: 1, pointerType, ...where });
  const lift = (target: Fake, where: object, pointerType = 'mouse') => tell(target, 'pointerup', { button: 0, buttons: 0, pointerId: 1, pointerType, ...where });
  const move = (target: Fake, where: object, more: object = {}) => tell(target, 'pointermove', { buttons: 0, pointerId: 1, pointerType: 'mouse', ...where, ...more });
  return {
    plan, pointer, desk, kept, hand, board, stage, die, ring: desk.ring, tiles, corners, told, middle, press, lift, move,
    view: () => store.get(),
    /** 停在骰子旁边的是第几个模组。 */
    beside: () => desk.ring.list[desk.ring.under(pointer)],
    /** 眼前看得见的格子。 */
    shown: () => tiles.map((_, k) => k).filter((k) => tiles[k].style.visibility !== 'hidden' && desk.ring.seen(desk.ring.list.indexOf(k))),
    /** 点一下：告诉页面它是不是被拦下了（拦下就不进介绍页）。 */
    tap(k: number, pointerType = 'mouse') {
      const where = middle(k);
      press(tiles[k], where, pointerType);
      lift(tiles[k], where, pointerType);
      return tell(tiles[k], 'click', { detail: 1, ...where }).stopped;
    },
    leave: () => tell(board, 'pointerleave', { pointerType: 'mouse' }),
    /** 第 k 个模组那一格整个看得见：没有压在角底下，也没有伸到屏幕外面。 */
    whole: (k: number) => (desk as unknown as { inView: (spot: number) => boolean }).inView(k),
    /** 过去一秒，圈走了多少格。 */
    async pace() {
      const from = desk.ring.o;
      await pass(1000);
      return Math.round((desk.ring.o - from) * 100) / 100;
    },
  };
}
const key = (target: Fake, name: string, more: object = {}) => tell(target, 'keydown', { key: name, ...more });

/* ---------- 平时：匀速转；指到就停，移开接着转 ---------- */
{
  const it = lay();
  await pass(4000);
  assert.equal(await it.pace(), 0.34);
  const k = it.shown()[3];
  it.move(it.tiles[k], it.middle(k));
  await pass(120);
  assert.equal(it.view().hot, k, '指到哪个，中间就说哪个');
  await pass(600);
  assert.equal(await it.pace(), 0);
  it.leave();
  await pass(600);
  assert.equal(it.view().hot, k, '刚移开，还留一会儿');
  await pass(300);
  assert.equal(it.view().hot, null);
  await pass(3000);
  assert.equal(await it.pace(), 0.34);
  // 鼠标点一下就进介绍页
  const next = it.shown()[8];
  it.move(it.tiles[next], it.middle(next));
  await pass(500);
  assert.equal(it.tap(next), false);
  // 三分钟没有人动就停下，一动就接着转
  it.leave();
  await pass(60_000);
  assert.equal(await it.pace(), 0.34);
  await pass(125_000);
  assert.equal(await it.pace(), 0);
  tell(it.board, 'scroll');
  await pass(3000);
  assert.equal(await it.pace(), 0.34);
  it.desk.dispose();
}

/* ---------- 拖着转 ---------- */
{
  const it = lay();
  await pass(4000);
  const k = it.shown()[4];
  const { clientX, clientY } = it.middle(k);
  it.press(it.tiles[k], { clientX, clientY });
  const from = it.ring.o;
  for (let step = 1; step <= 10; step++) {
    await pass(16);
    it.move(it.tiles[k], { clientX: clientX + step * 30, clientY }, { buttons: 1 });
  }
  assert.ok(Math.abs(it.ring.o - from - 300 / it.plan.sx) < 0.05, '抓住哪格，哪格就跟着手走');
  assert.ok(it.board.names.has('grabbing'), '拖的时候，鼠标到哪都是抓着的手');
  it.lift(it.board, { clientX: clientX + 300, clientY });
  assert.equal(tell(it.tiles[k], 'click', { detail: 1 }).stopped, true, '拖完的那一下不算点');
  // 还在滑的时候点一下，只是让它停住
  await pass(60);
  assert.ok(Math.abs(it.ring.v) > 1.5);
  const sliding = it.shown()[6];
  assert.equal(it.tap(sliding), true);
  const o = it.ring.o;
  assert.equal(await it.pace(), 0);
  assert.equal(it.ring.o, o);
  assert.ok(!it.board.names.has('grabbing'));
  it.desk.dispose();
}
// 拖出棋盘再松手：就是离开了，停稳以后接着转；还在棋盘里松的手，停着等人看
for (const [far, pace] of [[-400, 0.34], [40, 0]]) {
  const it = lay();
  await pass(4000);
  const k = it.shown()[4];
  const { clientX, clientY } = it.middle(k);
  it.press(it.tiles[k], { clientX, clientY });
  for (let step = 1; step <= 4; step++) {
    await pass(16);
    it.move(it.board, { clientX: clientX + step * 6, clientY: clientY + (far * step) / 4 }, { buttons: 1 });
  }
  await pass(200);
  it.lift(it.board, { clientX: clientX + 24, clientY: clientY + far });
  await pass(5000);
  assert.equal(await it.pace(), pace);
  it.desk.dispose();
}
// 松手没有收到（窗口切走了、触控笔离开了），又按下来：先放开上一次，再从新的地方抓起
{
  const it = lay();
  await pass(4000);
  const [k, j] = [it.shown()[4], it.shown()[7]];
  const first = it.middle(k);
  it.press(it.tiles[k], first);
  await pass(16);
  it.move(it.tiles[k], { ...first, clientX: first.clientX + 60 }, { buttons: 1 });
  assert.ok(it.board.names.has('grabbing'));
  const second = it.middle(j);
  it.press(it.tiles[j], second);
  assert.ok(!it.board.names.has('grabbing'), '上一次的已经放开');
  const from = it.ring.o;
  await pass(16);
  it.move(it.tiles[j], { ...second, clientX: second.clientX + 60 }, { buttons: 1 });
  assert.ok(Math.abs(it.ring.o - from - 60 / it.plan.sx) < 0.05, '从新按的地方算起');
  it.lift(it.tiles[j], { ...second, clientX: second.clientX + 60 });
  assert.ok(!it.board.names.has('grabbing'));
  it.desk.dispose();
}
// 拖到一半清单换了一份：松手后紧跟着的那一下点击也不算
{
  const kept = freshKept();
  const hand = freshHand();
  const it = lay({ kept, hand });
  await pass(4000);
  const k = it.shown()[4];
  const { clientX, clientY } = it.middle(k);
  it.press(it.tiles[k], { clientX, clientY });
  await pass(16);
  it.move(it.tiles[k], { clientX: clientX + 60, clientY }, { buttons: 1 });
  it.desk.dispose();
  const next = lay({ kept, hand });
  assert.equal(tell(next.tiles[k], 'click', { detail: 1 }).stopped, true);
  assert.equal(hand.dragged, false);
  next.desk.dispose();
}

/* ---------- 手指：第一下选中，第二下才进 ---------- */
{
  const it = lay({ on: '手机' });
  await pass(4000);
  const [a, b] = it.shown().filter((k) => it.middle(k).clientX > 60 && it.middle(k).clientX < 330);
  assert.equal(it.tap(a, 'touch'), true);
  assert.equal(it.view().hot, a);
  await pass(500);
  assert.equal(await it.pace(), 0, '选中了就停着，等第二下');
  assert.equal(it.tap(b, 'touch'), true);
  assert.equal(it.view().hot, b);
  assert.equal(it.tap(b, 'touch'), false);
  it.desk.dispose();
}
// 手机竖过来、横过去：选着的那一格还看得见
for (const [from, to] of [['手机', '手机横着'], ['手机横着', '手机']] as const) {
  for (const o of [0, 9, 17, 26, 35, 44]) {
    const it = lay({ on: from, kept: { ...freshKept(), o } });
    await pass(300);
    for (const k of [it.shown()[1], it.shown().at(-2)!]) {
      it.tap(k, 'touch');
      if (it.view().hot !== k) it.tap(k, 'touch');
      await pass(400);
      const plan = planBoard(sizes[to]);
      it.desk.measure(plan, planStage(plan).pointer);
      await pass(300);
      assert.equal(it.view().hot, k);
      const [x] = onPath(plan, it.ring.slot(it.ring.list.indexOf(k)));
      assert.ok(x >= 0 && x + plan.t <= plan.W, `${from}转到${to}，选着的那一格跑到了屏幕外面：${x}`);
      it.desk.measure(it.plan, it.pointer);
      await pass(300);
    }
    it.desk.dispose();
  }
}
// 左右滑着选：模组不够摆满一圈时，也停在有模组的那一格上
for (const far of [-260, -120, 150, 280]) {
  const it = lay({ on: '手机', count: 9 });
  await pass(4000);
  const [k] = it.shown();
  const { clientX, clientY } = it.middle(k);
  const touch = { pointerType: 'touch', buttons: 1 };
  it.press(it.tiles[k], { clientX, clientY }, 'touch');
  for (let step = 1; step <= 8; step++) {
    await pass(16);
    it.move(it.tiles[k], { clientX: clientX + (far * step) / 8, clientY }, touch);
  }
  it.lift(it.tiles[k], { clientX: clientX + far, clientY }, 'touch');
  await pass(2000);
  assert.notEqual(it.view().hot, null, `滑了 ${far}，停在了空的地方`);
  assert.equal(it.beside(), it.view().hot);
  it.desk.dispose();
}
// 拨了一下，圈还在滑就按住了骰子：照样摇起来、掷出去，不会又选中滑停下来的那一格
{
  const it = lay({ on: '手机' });
  await pass(4000);
  const k = it.shown()[2];
  const { clientX, clientY } = it.middle(k);
  const touch = { pointerType: 'touch', buttons: 1 };
  it.press(it.tiles[k], { clientX, clientY }, 'touch');
  for (let step = 1; step <= 5; step++) {
    await pass(16);
    it.move(it.tiles[k], { clientX: clientX - step * 30, clientY }, touch);
  }
  it.lift(it.tiles[k], { clientX: clientX - 150, clientY }, 'touch');
  await pass(60);
  assert.ok(Math.abs(it.ring.v) > 0.5, '还在滑');
  it.desk.grip({ pointerId: 1, pointerType: 'touch', button: 0, preventDefault() {} } as unknown as PointerEvent, 'die');
  for (let i = 0; i < 8; i++) {
    await pass(150);
    assert.deepEqual([it.view().shaking, it.view().hot], ['die', null]);
  }
  it.lift(it.die, { clientX: 195, clientY: 300 }, 'touch');
  assert.equal(it.view().rolling, true);
  await pass(3200);
  assert.deepEqual([it.view().rolling, it.view().hot], [false, it.beside()]);
  it.desk.dispose();
}
// 竖着划是滚页面，圈不跟着动
{
  const it = lay({ on: '手机' });
  await pass(4000);
  const k = it.shown()[2];
  const { clientX, clientY } = it.middle(k);
  it.press(it.tiles[k], { clientX, clientY }, 'touch');
  it.move(it.tiles[k], { clientX: clientX + 4, clientY: clientY + 40 }, { pointerType: 'touch', buttons: 1 });
  assert.equal(it.ring.held, false);
  await pass(2500);
  assert.equal(await it.pace(), 0.34);
  it.desk.dispose();
}

/* ---------- 掷骰子 ---------- */
for (const [on, count] of [['电脑', 48], ['电脑', 20], ['手机', 5]] as const) {
  const it = lay({ on, count });
  await pass(3000);
  for (let round = 0; round < 4; round++) {
    void it.desk.roll();
    assert.equal(it.view().rolling, true);
    assert.equal(it.view().hot, null);
    await pass(3200);
    const { hot, rolling, rolled } = it.view();
    assert.deepEqual([rolling, rolled], [false, true]);
    assert.equal(hot, it.beside(), `${on} ${count} 个：掷出来的没有停在骰子旁边`);
    assert.notEqual(hot, undefined);
    assert.equal(it.told.at(-1), `rolled ${hot}`);
  }
  it.desk.dispose();
}
{
  const it = lay();
  await pass(4000);
  // 按住骰子摇一摇再松手：掷出来的结果至少留六秒，圈先停三秒多再转
  it.press(it.die, { clientX: 700, clientY: 300 });
  it.desk.grip({ pointerId: 1, pointerType: 'mouse', button: 0, preventDefault() {} } as unknown as PointerEvent, 'die');
  assert.equal(it.view().shaking, 'die');
  await pass(700);
  it.lift(it.die, { clientX: 700, clientY: 300 });
  assert.deepEqual([it.view().shaking, it.view().rolling], [null, true]);
  while (it.view().rolling) await pass(20);
  const { hot } = it.view();
  assert.equal(hot, it.beside());
  assert.equal(await it.pace(), 0);
  await pass(4800);
  assert.equal(it.view().hot, hot);
  await pass(300);
  assert.equal(it.view().hot, null);
  await pass(2000);
  assert.equal(await it.pace(), 0.34);
  // 没有松手，切走了窗口：不掷
  it.desk.grip({ pointerId: 1, pointerType: 'mouse', button: 0, preventDefault() {} } as unknown as PointerEvent, 'die');
  await pass(300);
  page.hear('blur', {} as Happening);
  assert.deepEqual([it.view().shaking, it.view().rolling], [null, false]);
  // 正搜着东西时掷：先回到全部
  it.desk.deal([3, 8, 12], true, '手牌');
  it.told.length = 0;
  void it.desk.roll();
  assert.equal(it.told[0], '全部');
  await pass(3200);
  assert.equal(it.ring.list.length, 48);
  it.desk.dispose();
}

/* ---------- 键盘 ---------- */
{
  const it = lay();
  await pass(9000);
  const door = it.tiles.filter((tile) => tile.tabIndex === 0);
  assert.equal(door.length, 1, '整圈只有一格能用 Tab 停到');
  key(it.stage, 'Tab');
  it.tiles.find((tile) => tile.tabIndex === 0)!.focus();
  await pass(400);
  const first = it.view().hot!;
  assert.equal(active, it.tiles[first]);
  assert.ok(Math.abs(it.ring.slot(it.ring.list.indexOf(first)) - it.pointer) < 1, '从骰子旁边进来');
  assert.equal(key(it.tiles[first], 'ArrowRight').stopped, true);
  await pass(400);
  const second = it.view().hot!;
  assert.equal(second, mod(first + 1, 48));
  assert.equal(active, it.tiles[second]);
  assert.equal(it.beside(), second, '圈跟着挪一格，它始终在骰子旁边');
  assert.equal(await it.pace(), 0);
  // Alt 加左键是浏览器的后退，不拦
  for (const more of [{ altKey: true }, { ctrlKey: true }, { metaKey: true }]) assert.equal(key(it.tiles[second], 'ArrowLeft', more).stopped, false);
  assert.equal(it.view().hot, second);
  // 切走窗口再回来，还在这一格上
  tell(it.tiles[second], 'focusout', { relatedTarget: null });
  await pass(30_000);
  assert.deepEqual([it.view().hot, await it.pace()], [second, 0]);
  // 走到四个角：中间换成那个角的说明，圈接着转；选着的不放下
  it.corners[2].focus();
  assert.equal(it.view().hot, ~2);
  await pass(3000);
  assert.equal(await it.pace(), 0.34);
  it.stage.focus();
  await pass(50);
  assert.equal(it.view().hot, second);
  it.desk.dispose();
}
// 鼠标点到角上，不算用键盘走到
{
  const it = lay();
  await pass(4000);
  byKeyboard = false;
  it.corners[0].focus();
  assert.equal(it.view().hot, null);
  assert.equal(await it.pace(), 0.34);
  it.desk.dispose();
}

/* ---------- 搜索、换类别 ---------- */
{
  const it = lay();
  await pass(4000);
  it.desk.deal([3, 8, 12, 20], true, '手牌');
  assert.deepEqual([it.view().hot, it.view().laid], [3, true]);
  await key(it.stage, 'Tab');
  void it.desk.step(1);
  assert.equal(it.view().hot, 8);
  // 清单又读了一遍，先后变了：选着的还是它。换了要找的，才重新选第一个
  it.desk.deal([12, 3, 20, 8], true, '手牌');
  assert.equal(it.view().hot, 8);
  it.desk.deal([12, 8, 20], true, '怪物');
  assert.equal(it.view().hot, 12);
  // 太多了摆不开，就接着转
  it.desk.deal(Array.from({ length: 40 }, (_, k) => k), false, '功能');
  assert.deepEqual([it.view().hot, it.view().laid], [null, false]);
  it.desk.deal(null, false);
  assert.equal(it.ring.list.length, 48);
  // 一个都没有
  it.desk.deal([], true, '自动钓鱼');
  assert.deepEqual([it.view().hot, it.view().laid, it.shown().length], [null, true, 0]);
  it.desk.dispose();
}

// 搜到的太多，圈上摆不开：选中的第一个也在眼前，不会转到看不见的地方去
for (const on of ['电脑', '平板', '手机', '手机横着'] as const) {
  for (let o = 0; o < 48; o += 3.5) {
    const it = lay({ on, kept: { ...freshKept(), o } });
    await pass(300);
    it.desk.deal(Array.from({ length: 34 }, (_, k) => k + 5), true, '功能');
    assert.deepEqual([it.view().hot, it.view().laid, it.whole(5)], [5, false, true], `${on}，从 ${o} 开始`);
    it.desk.dispose();
  }
}

/* ---------- 暂停、减少动态效果 ---------- */
{
  const kept = freshKept();
  const it = lay({ kept });
  await pass(4000);
  it.desk.toggle();
  await pass(500);
  assert.deepEqual([it.view().stopped, await it.pace(), Number.isInteger(it.ring.o)], [true, 0, true]);
  it.desk.dispose();
  // 去了别的页再回来，还停着
  const again = lay({ kept });
  await pass(4000);
  assert.deepEqual([again.view().stopped, await again.pace()], [true, 0]);
  again.desk.toggle();
  await pass(3000);
  assert.deepEqual([again.view().stopped, await again.pace()], [false, 0.34]);
  // 中途打开“减少动态效果”，马上停；关掉以后照自己按没按过暂停来
  calm = true;
  media.hear('change', {} as Happening);
  assert.deepEqual([again.view().stopped, await again.pace()], [true, 0]);
  calm = false;
  media.hear('change', {} as Happening);
  await pass(3000);
  assert.deepEqual([again.view().stopped, await again.pace()], [false, 0.34]);
  again.desk.dispose();
}

/* ---------- 从介绍页回来；清单来得晚 ---------- */
{
  const it = lay({ kept: { ...freshKept(), o: 5.4, focus: true }, back: 13 });
  assert.equal(it.view().hot, 13);
  assert.equal(active, it.tiles[13], '用键盘进去的，回来焦点还在那一格上');
  assert.ok(it.shown().includes(13));
  it.desk.dispose();

  // 那一格离开时不在眼前（在介绍页换看过别的、窗口变了），回来整个看得见
  for (const on of ['电脑', '平板', '手机', '手机横着'] as const) {
    for (let o = 0; o < 48; o += 0.4) {
      const here = lay({ on, kept: { ...freshKept(), o }, back: 13 });
      assert.deepEqual([here.view().hot, here.whole(13)], [13, true], `${on}，离开时在 ${o.toFixed(1)}`);
      here.desk.dispose();
    }
  }

  const quiet = lay({ kept: { ...freshKept(), o: 5.4 }, back: 13 });
  assert.equal(await quiet.pace(), 0, '先停一会儿，让人看清停在哪');
  await pass(8000);
  assert.equal(await quiet.pace(), 0.34);
  quiet.desk.dispose();

  // 清单还没读到时是一圈空格：读到以后照样从随便哪里开始，不会每次都从第一个起
  const starts = new Set<number>();
  for (let i = 0; i < 12; i++) {
    const kept: Kept = { ...freshKept(), o: null, entered: false };
    const empty = lay({ kept, count: 0 });
    await pass(900);
    empty.desk.dispose();
    assert.equal(kept.o, null);
    const full = lay({ kept });
    starts.add(Math.round(full.ring.o));
    full.desk.dispose();
  }
  assert.ok(starts.size > 3, `每次都从同一个地方开始：${[...starts].join('、')}`);
}

console.log('web_desk ok');
