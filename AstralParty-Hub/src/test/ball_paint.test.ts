import assert from 'node:assert/strict';
import gameCatalog from '../shared/gameCatalog.generated.json' with { type: 'json' };
import { Cells } from '../xs/launcher/ball/paint/cells.ts';
import { FIGURES, figureOf, LOOKS, lookOf, type BallFigure, type LookId } from '../xs/launcher/ball/paint/index.ts';
import { paint, paintPuff, PARTS, PUFFS, REST, sheetOf, type BallPose } from '../xs/launcher/ball/paint/look.ts';
import { BallMotion, type MotionState } from '../xs/launcher/ball/paint/motion.ts';
import { fitOf } from '../xs/launcher/ball/paint/screen.ts';
import golden from './fixtures/ball_paint.json' with { type: 'json' };

// 桌面上的球要和游戏里的一模一样。ball_paint.json 是用游戏里的代码画出来的，改了球的样子或动作，
// 先改 XingShu-Dev 的 UI/Ball，运行 XingShu-Dev/tests/InGameHud/make_ball_paint.ps1，再改这边。

function hashOf({ ink }: Cells): string {
  let hash = 0x811c9dc5;
  for (const one of ink) {
    hash = Math.imul(hash ^ (one & 0xffffff), 0x01000193);
    hash = Math.imul(hash ^ (one < 0 ? 1 : 0), 0x01000193);
  }
  return (hash >>> 0).toString(16).padStart(8, '0').slice(2);
}

const PLACES = ['open', 'press', 'hop', 'idle', 'carry', 'lean', 'land', 'hide', 'tick'] as const;
const textOf = (pose: BallPose) => [...PLACES.map((name) => pose[name] || 0), pose.speed || '-', pose.mirror ? 1 : 0].join(' ');
function poseOf(text: string): BallPose {
  const parts = text.split(' ');
  return { ...REST, ...Object.fromEntries(PLACES.map((name, i) => [name, Number(parts[i])])), speed: parts[9] === '-' ? '' : parts[9], mirror: parts[10] === '1' };
}

// 小人：游戏发来的 256 格要画成一样的颜色。
const figures = golden.figures.map(({ id, hue, shades, cells }) => {
  const figure = figureOf(id, cells);
  assert.equal(figure.hue, hue, `${id} 的主色`);
  assert.deepEqual([figure.light, figure.mid, figure.dark, figure.darkest], shades, `${id} 的四档颜色`);
  assert.deepEqual(figure.ink, figureOf(id).ink, '和这里存着的格子是同一张');
  assert.equal(figureOf(id, cells), figure, '同样的格子不重新做一个');
  return figure;
});

// 每种样式、每个姿势、每个小人，一格一格都一样。
let pictures = 0;
assert.deepEqual(LOOKS.map((one) => one.id), Object.keys(golden.looks), '样式和次序');
for (const [id, want] of Object.entries(golden.looks)) {
  const look = lookOf(id as LookId);
  assert.equal(look.name.zh, want.name);
  const steps = [[look.side, look.margin, look.ms.open, look.ms.close, look.ms.hop, look.ms.idle], look.opening, look.closing, look.hopping, look.idling];
  assert.equal(steps.map((one) => one.join(' ')).join(' | '), want.steps, `${id} 的步子`);
  const sheet = sheetOf(look);
  for (const [text, hashes] of Object.entries(want.poses)) {
    const drawn = figures.map((figure) => {
      paint(look, sheet, figure, poseOf(text));
      return hashOf(sheet);
    });
    assert.equal(drawn.join(' '), hashes, `${id} 的姿势 ${text}`);
    pictures += drawn.length;
  }
}
const smoke = new Cells(PARTS, 3);
const puffs = Array.from({ length: PUFFS }, (_, i) => {
  paintPuff(smoke, i + 1);
  return hashOf(smoke);
});
assert.equal(puffs.join(' '), golden.puffs, '换样式时的烟');

// 动作：同样的时候发生同样的事，每一步都一样。
const calm = (look: string): MotionState => ({ look: lookOf(look as LookId), figure: figures[0], open: false, press: false, drag: false, hover: false, speed: '', across: 0 });
for (const { step, until, look, script, seen } of golden.motions) {
  const motion = new BallMotion();
  let state = calm(look);
  let last = '';
  const found: string[] = [];
  const waiting = script.map((line) => line.split(' '));
  for (let now = 0; now <= until; now += step) {
    while (waiting.length && Number(waiting[0][0]) <= now) {
      const [, what, value] = waiting.shift()!;
      const changed = { look: lookOf(value as LookId), figure: figures[Number(value)], speed: value, across: Number(value) }[what] ?? value === '1';
      state = { ...state, [what]: changed };
    }
    motion.step(now, state);
    const stands = `${motion.look.id} ${motion.figure.id} ${motion.puff} ${textOf(motion.pose)}`;
    if (stands !== last) found.push(`${now} ${stands}`);
    last = stands;
  }
  assert.deepEqual(found, seen, `${look} 的动作：${script.join('，')}`);
}

// 跳一下，跳完自己停；不用动的时候说得出还能歇多久。
{
  const motion = new BallMotion();
  const state = calm('duck');
  const hops = (from: number) => Array.from({ length: 20 }, (_, i) => {
    motion.step(from + i * 16, state);
    return motion.pose.hop;
  });
  motion.step(0, state);
  assert.ok(motion.quietFor(0) >= 8000 && motion.quietFor(0) <= 13_000);
  motion.hop(0);
  assert.equal(motion.quietFor(0), 0);
  assert.deepEqual([...new Set(hops(0))], [1, 2, 0]);
  const rest = motion.quietFor(320);
  assert.ok(rest > 0 && rest < Infinity);
  motion.step(320 + rest, state);
  assert.equal(motion.pose.idle, 1, '歇够了自己动一下');

  motion.step(20_000, { ...state, open: true });
  assert.equal(motion.quietFor(20_000), 0);
  motion.step(21_000, { ...state, open: true });
  assert.equal(motion.quietFor(21_000), Infinity, '开着就停在那里');
  motion.hop(21_000);
  motion.step(21_000, { ...state, open: true });
  assert.equal(motion.pose.hop, 0, '开着时不跳');

  // 放下以后也要接着自己动，不能一直睡着。
  motion.step(22_000, { ...state, drag: true });
  motion.step(23_000, state);
  let now = 23_000;
  for (; motion.quietFor(now) === 0; now += 16) motion.step(now, state);
  assert.ok(now < 24_000 && motion.quietFor(now) < Infinity);

  // 同一个小人换成颜色更准的格子，不缩下去再冒出来。
  const exact: BallFigure = { ...figures[0] };
  motion.step(now, { ...state, figure: exact });
  assert.equal(motion.figure, exact);
  assert.equal(motion.pose.hide, 0);
}

// 能选的小人：角色在前，名字和图鉴一致，一个不少。
const names = new Map(gameCatalog.characters.filter((one) => one.gallery).map((one) => [one.id, one.name]));
const heroes = FIGURES.filter((one) => !one.monster);
assert.deepEqual(new Map(heroes.map((one) => [one.id, one.name.zh])), names);
assert.deepEqual(FIGURES.slice(0, heroes.length), heroes);
assert.equal(new Set(FIGURES.map((one) => one.id)).size, FIGURES.length);
for (const { id, name, pal, px, ink } of FIGURES) {
  assert.ok(name.zh && name.en, `${id} 有名字`);
  assert.equal(px.length, 256);
  assert.deepEqual(Array.from(px, (cell) => pal[cell] ?? -1), [...ink]);
}
const MISSING = 99_999;
assert.equal(figureOf(MISSING).id, 107, '认不出时是恋');
assert.equal(figureOf(129, 'zz').id, 129, '格子坏了就用存着的');
assert.equal(figureOf(MISSING, golden.figures[0].cells).id, MISSING, '新出的小人照发来的格子画');

// 放到屏幕上：画布总是从整数个实际像素开始，盖得住整张格子纸，也不超出窗口给它留的四份。
for (const { id } of LOOKS) {
  for (let part = 1; part <= 12; part += 1) {
    const sheet = sheetOf(lookOf(id));
    const { cell, even, left, top, wide, inset } = fitOf(sheet, part);
    for (const one of [left, top, wide]) assert.ok(Number.isInteger(one), `${id} ${part}`);
    if (even) assert.ok(Number.isInteger(cell));
    assert.ok(inset >= 0 && inset < 1 && inset + sheet.wide * cell <= wide);
    assert.ok(Math.abs(cell * sheet.side - part * PARTS) <= part * PARTS * 0.05);
    assert.ok(left >= -4 * part - 1 && left + wide <= 25 * part + 1, `${id} ${part} 左右`);
    assert.ok(top >= -4 * part - 1 && top + wide <= 25 * part + 1, `${id} ${part} 上下`);
  }
}

console.log(`桌面上的球：${pictures} 张图、${golden.motions.length} 段动作和游戏里的一样`);
