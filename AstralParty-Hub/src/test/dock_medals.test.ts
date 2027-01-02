import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import { ART, type ArtId } from '../xs/launcher/scenes/medals/art.ts';
import { BOOKS, findMedal, haveOf, MEDALS, type Book, type Medal, tellingOf } from '../xs/launcher/scenes/medals/books.ts';
import { advance, factsOf, marksAt, type MedalCase, readCase, tallyOf, writeCase } from '../xs/launcher/scenes/medals/case.ts';
import { coinInks, coinSide, lockedInks, pixelsOf, tierInk } from '../xs/launcher/scenes/medals/coin.ts';
import { fireworksAt, flyAt, hopPose, MERGE, mergeAt, type Move, PARADE, paradeAt, POP, popAt, popLeaves, popPlace, rockPose, rockTurn, standAt } from '../xs/launcher/scenes/medals/parade.ts';
import { RARE } from '../xs/launcher/scenes/rare/index.ts';
import { SCENES } from '../xs/launcher/scenes/scenes.ts';
import { aroundNewYear } from '../xs/launcher/scenes/season.ts';

const EMPTY = readCase(null, {});
const NOW = '2027-01-05 12:00';
/** 这些时间看到了这些场景以后，记录是什么样。 */
function after(views: ReadonlyArray<readonly [scene: string, when: string]>, box: MedalCase = EMPTY): MedalCase {
  return views.reduce((was, [scene, when]) => advance({ ...was, seen: { [scene]: when, ...was.seen } }, marksAt(when), when), box);
}
const has = (box: MedalCase, id: string) => Boolean(box.got[id]);

// 名单：id 不重，中英文都有，图都画得出来。
assert.deepEqual(BOOKS.map((book) => book.medals.length), [10, 8, 8]);
assert.equal(new Set(MEDALS.map((medal) => medal.id)).size, MEDALS.length);
assert.equal(new Set(MEDALS.map((medal) => medal.name.zh)).size, MEDALS.length);
for (const medal of MEDALS) {
  assert.match(medal.id, /^[a-z0-9-]{1,40}$/);
  assert.ok(!/[一二两三四五六七八九十]+(个|天|枚|分|点到)/.test(medal.how.zh.replace('第一个', '')), `${medal.id}：数目用阿拉伯数字`);
  for (const words of [medal.name, medal.how]) assert.ok(words.zh && words.en && !/[一-鿿]/.test(words.en), medal.id);
  assert.ok(medal.need > 0, medal.id);
  assert.equal(coinSide(medal.art), medal.tier === 4 ? 72 : 64, medal.id);
  assert.equal(findMedal(medal.id), medal);
}

assert.deepEqual(MEDALS.map((medal) => medal.art).sort(), Object.keys(ART).sort(), '每张图正好用一次');

// 条件里写到的场景都真的有，写错一个字就永远拿不到。
const real = new Set([...SCENES, ...RARE].map((scene) => scene.id));
for (const medal of MEDALS) medal.have({ seen: (ids) => { for (const id of ids) assert.ok(real.has(id), `${medal.id}：${id}`); return 0; }, count: () => 0, got: () => false });

// 每一枚都拿得到，只属于一天的场景一个没看，不隐藏的也都拿得到。
const usual = SCENES.filter((scene) => !scene.day);
const party = [...usual.map((scene, i) => [scene.id, `2027-02-${String(4 + (i % 8)).padStart(2, '0')} 12:00`] as const), ['lion', '2027-02-07 00:09'], ['lion', '2027-02-07 02:00'], ['lion', '2027-02-07 05:00']] as const;
const poked = [...usual.slice(0, 5).map((scene) => `poke-${scene.id}`), 'again'];
const open = advance(after(party), poked, NOW);
for (const book of BOOKS) for (const medal of [...book.medals, book.large]) assert.equal(has(open, medal.id), !medal.hidden, medal.id);
const full = after(RARE.map((scene) => [scene.id, NOW] as const), open);
assert.deepEqual(tallyOf(full), { all: 29, had: 29 });
assert.deepEqual(tallyOf(open, BOOKS[0]), { all: 10, had: 9 }, '只数架子上的');
for (const medal of MEDALS) assert.equal(haveOf(medal, factsOf(full)), medal.need, '进度不超过满的');

// 大奖章不要求隐藏的，差一枚也不给。
for (const book of BOOKS) {
  assert.equal(book.large.need, book.medals.filter((medal) => !medal.hidden).length);
  const some = book.medals.filter((medal) => !medal.hidden).slice(1);
  const box = { ...EMPTY, got: Object.fromEntries(some.map((medal) => [medal.id, NOW])) };
  assert.equal(haveOf(book.large, factsOf(box)), book.large.need - 1);
}

// 读写来回一样；坏了、混进别的东西时不出错；新版才有的奖章留着，但不拿出来演。
assert.deepEqual(readCase(writeCase(full), full.seen), full);
assert.equal(advance(full, marksAt(NOW), NOW), full, '什么都没变就还是原来那个');
for (const text of [null, '', '{', '[]', '1', 'null', '{"got":[],"marks":{},"untold":1,"fresh":null}', '{"got":null,"marks":[1,null,"<b>"]}']) assert.deepEqual(readCase(text, {}), EMPTY, String(text));
const mixed = readCase('{"got":{"first":"2027-01-01 21:15","teru":5,"mochi":"昨天","a b":"2027-01-01","later":"2028-01-01"},"marks":["night","night","A"],"untold":["first","teru","later","first"],"fresh":["nobody","first"]}', {});
assert.deepEqual({ ...mixed, seen: 0 }, { got: { first: '2027-01-01 21:15', later: '2028-01-01' }, marks: ['night'], untold: ['first'], fresh: ['first'], seen: 0 });

// 以后加了新的：拿到的不收回，大奖章也在，新的那枚从头算。
const extra: Medal = { ...BOOKS[0].medals[0], id: 'brand-new', need: 99 };
const larger = BOOKS.map((book, i): Book => (i ? book : { ...book, medals: [...book.medals, extra], large: { ...book.large, need: 10 } }));
const kept = advance(full, [], '2029-01-01 12:00', larger);
assert.deepEqual(kept.got, full.got);
assert.ok(has(kept, 'winter-large') && !has(kept, 'brand-new'));
assert.ok(has(advance(full, [], NOW, [...BOOKS, { ...BOOKS[0], id: 'next', medals: [{ ...extra, need: 1 }], large: { ...extra, id: 'next-large', need: 1 } }]), 'next-large'), '末尾加一批就能用');

// 几点看到的：两头的那一分钟都要对，只有日子没有几点的不算时间。
const only = (when: string) => marksAt(when).filter((mark) => !/^(day|spring)-/.test(mark)).join();
for (const [when, marks] of [
  ['2027-01-01 00:00', 'midnight'], ['2027-01-01 00:09', 'midnight'], ['2027-01-01 00:10', ''], ['2026-12-31 23:59', ''],
  ['2027-01-09 01:59', ''], ['2027-01-09 02:00', 'night'], ['2027-01-09 04:59', 'night'], ['2027-01-09 05:00', 'dawn'], ['2027-01-09 07:59', 'dawn'], ['2027-01-09 08:00', ''],
  ['2027-01-09', ''], ['2027-07-01 00:05', ''], ['2027-07-01 03:00', 'night'],
  // 除夕和初一。2027 年浏览器自带的农历差一天，2028 年的是准的。
  ['2027-02-04 12:00', ''], ['2027-02-05 12:00', 'eve'], ['2027-02-06', 'eve'], ['2027-02-07 12:00', ''],
  ['2028-01-24 12:00', ''], ['2028-01-25 23:59', 'eve'], ['2028-01-26 12:00', 'eve'], ['2028-01-27 12:00', ''],
  ['2030-02-02 12:00', 'eve'], ['2030-02-03 12:00', 'eve'], ['2030-02-04 12:00', ''],
] as const) assert.equal(only(when), marks, when);
assert.ok(!aroundNewYear(new Date(2027, 0, 1)));
// 天数只数过节的日子，一天看几次都算一天。
const [three, two] = [['2026-12-31', '2027-01-09', '2028-01-02'], ['2027-01-09', '2027-01-09 20:00', '2027-02-25', '2027-02-26', '2028-01-02']].map((days) => after(days.map((day) => ['teru', day] as const)));
assert.ok(has(three, 'days-3') && !has(two, 'days-3'));
assert.equal(haveOf(findMedal('days-3')!, factsOf(two)), 2);
assert.ok(!has(after([['lion', '2027-01-29']]), 'spring-days'));

// 和同一个场景打几次招呼都算一个。
const greeted = ['poke-teru', 'poke-teru', 'poke-owl'].reduce((box, mark) => advance(box, [mark], NOW), EMPTY);
assert.equal(haveOf(findMedal('poke-5')!, factsOf(greeted)), 2);

// 隐藏的没拿到时，名字、条件、等级都不露。
for (const medal of MEDALS.filter((one) => one.hidden)) {
  for (const zh of [true, false]) {
    const said = JSON.stringify(tellingOf(medal, false, zh));
    for (const word of [medal.name.zh, medal.name.en, medal.how.zh, medal.how.en, '隐藏款', '稀有', '传说']) assert.ok(!said.includes(word), `${medal.id}：${word}`);
    assert.ok(!/\brare\b|uncommon|legendary/i.test(said), medal.id);
    assert.ok(tellingOf(medal, false, zh).secret && !tellingOf(medal, true, zh).secret);
  }
  assert.equal(tellingOf(medal, true, true).name, medal.name.zh);
}
assert.deepEqual(tellingOf(BOOKS[0].large, false, true), { short: '冬日大奖章', name: '冬日大奖章', how: '集齐这一批的奖章后合成，还没发现的成就不计入', tier: '大奖章', secret: false });

// 存在电脑上的那一份：打开时补上以前看过的，之后有变化就告诉页面。
const disk = new Map([['xingshu.launcher.dockFigures.seen', '{"teru":"2027-01-01","mochi":"2027-01-02 03:00","duck":"2027-01-03"}']]);
Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: { getItem: (key: string) => disk.get(key) ?? null, setItem: (key: string, value: string) => disk.set(key, value) } });
const store = await import('../xs/launcher/scenes/medals/case.ts');
const KEY = 'xingshu.launcher.dockFigures.medals';
const before = store.medalCase();
assert.deepEqual(Object.keys(before.got), ['first', 'teru', 'mochi', 'night'], '只有日子的那次也算看过，不算时间');
assert.equal(store.medalCase(), before, '没变就一直是同一个');
assert.deepEqual(readCase(disk.get(KEY)!, before.seen), before, '补上的马上存');
assert.deepEqual(store.tell(), { medal: findMedal('night'), others: 3 }, '演最好的那枚');
assert.equal(store.tell(), undefined, '只演一次');
assert.equal(store.medalCase().fresh.length, 4, '演过了，成就页里还是新的');
store.saw(['snowman'], new Date(2027, 0, 9, 12, 0));
assert.equal(store.medalCase().got['days-3'], '2027-01-09 12:00');
assert.equal(JSON.parse(disk.get('xingshu.launcher.dockFigures.seen')!).snowman, '2027-01-09 12:00', '收藏那边也记下了');
const same = store.medalCase();
store.saw(['snowman'], new Date(2027, 0, 9, 13, 0));
assert.equal(store.medalCase(), same);
store.saw(['hearth'], new Date(2027, 0, 9, 14, 0));
assert.equal(factsOf(store.medalCase()).seen(['hearth']), 1, '没有新奖章，进度也要跟上');
store.poked('hearth');
store.replayed();
assert.ok(has(store.medalCase(), 'poke') && has(store.medalCase(), 'again'));
store.saw(['hearth', 'foxfire'], new Date(2027, 0, 10, 0, 5));
assert.ok(has(store.medalCase(), 'rare-1'));
assert.equal(store.tell()?.medal.id, 'midnight');
store.lookedAt();
assert.ok(!store.medalCase().fresh.length && !store.medalCase().untold.length);
assert.deepEqual(readCase(disk.get(KEY)!, store.medalCase().seen), store.medalCase());
store.untell();
assert.ok(!store.medalCase().untold.length, '在成就页里看过了，就不用再演');

// 没看清就被打断的放回去，隔一会儿再演，和新拿到的一起；每次打开最多放回三次。
store.saw(['lion'], new Date(2027, 1, 6, 12, 0));
let clock = 100_000;
const won = ['lion', 'eve', 'seen-5'];
assert.equal(store.tell(clock)?.medal.id, 'eve');
assert.deepEqual(JSON.parse(disk.get(KEY)!).untold, []);
store.untell(clock);
assert.deepEqual([...store.medalCase().untold].sort(), [...won].sort());
assert.deepEqual(JSON.parse(disk.get(KEY)!).untold, store.medalCase().untold, '放回去的也存下，这时退出了下次还演');
const put = store.medalCase();
store.untell(clock);
assert.equal(store.medalCase(), put, '打断一次只放回一次');
assert.equal(store.tell(clock + 19_999), undefined, '要隔一会儿');
store.saw(['firewatch'], new Date(2027, 1, 6, 13, 0));
for (let i = 0; i < 3; i += 1) {
  clock += 20_000;
  assert.deepEqual(store.tell(clock), { medal: findMedal('eve'), others: won.length }, `第 ${i + 2} 次`);
  store.untell(clock);
}
assert.ok(!store.medalCase().untold.length, '第四次打断就不再放回');
assert.ok(won.every((id) => store.medalCase().fresh.includes(id)), '成就页里还是新的');

// 关着不演的时候照样拿得到，成就页里是新的；再打开，关着时攒下的不补演，新拿到的照样演。
const { turnPops } = await import('../xs/launcher/scenes/medals/waiting.ts');
const POPS = 'xingshu.launcher.medalPops';
assert.equal(disk.get(POPS), undefined, '没动过就是开着，不用存');
store.lookedAt();
await turnPops(false);
assert.equal(disk.get(POPS), 'off');
for (const scene of ['teru', 'owl', 'lion', 'duck']) store.poked(scene, new Date(2027, 1, 7, 12, 0));
const held = ['poke-5'];
assert.deepEqual([store.medalCase().untold, store.medalCase().fresh], [held, held]);
await turnPops(true);
assert.equal(disk.get(POPS), 'on');
assert.deepEqual([store.medalCase().untold, store.medalCase().fresh], [[], held]);
assert.deepEqual(JSON.parse(disk.get(KEY)!).untold, [], '清掉的也存下');
assert.equal(store.tell(clock + 60_000), undefined);
store.saw(['teru'], new Date(2027, 1, 7, 5, 0));
await turnPops(true);
assert.equal(store.tell(clock + 60_000)?.medal.id, 'dawn', '本来就开着，不动攒下的');

// 启动栏只问有没有要演的，不用把场景都载进来。只读存着的那一份，所以每种情况都重新载入一次。
const asks = async (medals?: string) => {
  if (medals === undefined) disk.delete(KEY);
  else disk.set(KEY, medals);
  return (await import(`../xs/launcher/scenes/medals/waiting.ts?${asks.round += 1}`) as typeof import('../xs/launcher/scenes/medals/waiting.ts')).paradeDue();
};
asks.round = 0;
assert.equal(await asks(undefined), true, '看过小场景、还没有奖章的记录，要补发');
assert.equal(await asks(writeCase({ ...EMPTY, got: { first: NOW }, untold: ['first'] })), true, '上次留着没演的');
assert.equal(await asks(writeCase({ ...EMPTY, got: { first: NOW }, fresh: ['first'] })), false, '都演过了');

// 画法：每一枚转一圈、扫光、没拿到、只有问号，都和定稿一格不差。
const DRAWN: Record<ArtId, number> = {
  ribbon: 0x5bb55603, kotatsu: 0x7d85f7fa, mochi: 0x48efa138, penguin: 0xf5b62f11,
  snowman: 0xfcd82def, visits: 0x59952303, cocoa: 0x7e6dadf0, midnight: 0xd660fab1,
  hearth: 0x3ae2fac2, capsules: 0xfaac0f6d, 'winter-large': 0x83a80743, lion: 0xa421986b,
  firecracker: 0x4bd1961d, 'new-years-eve': 0x519c095a, drum: 0xbb7b6d2f, fortune: 0x7e792c5e,
  greetings: 0xcb829c5e, pinwheel: 0x715c76ca, 'golden-lion': 0x55295f7b, 'spring-large': 0xa397eedf,
  replay: 0x7acfa7b7, jar: 0x6f442752, friends: 0xaa2fe712, 'night-cat': 0xba939b16,
  rooster: 0xa26d79b8, 'star-dome': 0x7269157e, chest: 0xcd3a0423, gourd: 0xff3a4646,
  'always-large': 0x2785c010,
};
for (const { art, tier } of MEDALS) {
  let hash = 2166136261;
  const add = (inks: Int32Array) => { for (const ink of inks) hash = Math.imul(hash ^ (ink & 0x1ffffff), 16777619) >>> 0; };
  for (let i = 0; i < 24; i += 1) add(coinInks(art, tier, { spin: i * 0.27 + (i ? 0.013 : 0), sheen: i % 3 ? undefined : i / 24 }));
  add(lockedInks(art, tier));
  if (tier !== 4) add(lockedInks(art, tier, true));
  assert.equal(hash, DRAWN[art], art);
}
assert.deepEqual([1, 2, 3, 4].map((tier) => tierInk(tier as Medal['tier'])), ['#a78bfa', '#ff4f93', '#ffc83d', '#ffc83d']);
const empty = lockedInks();
assert.equal(empty.length, 64 * 64);
assert.ok(!empty.some((ink) => [0x554c74, 0x8a7fb0].includes(ink)), '空位子里什么都没有');
const front = coinInks('ribbon', 1);
const pixels = pixelsOf(front);
assert.deepEqual([...pixels.slice(0, 4)], [0, 0, 0, 0]);
assert.equal(pixels.filter((_, i) => i % 4 === 3).reduce((sum, alpha) => sum + Number(alpha === 255), 0), front.filter((ink) => ink >= 0).length);

// 摆姿势：不动就不挪；压扁时脚底不动；圆底滚过去，最低点还在脚底；平底绕着角倒，那个角不动；往右倒时顶往右。
const close = (a: number, b: number) => assert.ok(Math.abs(a - b) < 1e-9, `${a} ${b}`);
for (const [side, foot] of [[64, 29], [72, 35]]) {
  assert.deepEqual(standAt({}, side), { x: 0, y: 0, wide: 1, high: 1 });
  /** 图上离正中间 (x, y) 格的那一点，摆好以后在哪里。 */
  const put = (move: Move, x: number, y: number) => {
    const at = standAt(move, side);
    const [sin, cos] = [Math.sin(move.tilt ?? 0), Math.cos(move.tilt ?? 0)];
    return { x: at.x + x * at.wide * cos - y * at.high * sin, y: at.y + x * at.wide * sin + y * at.high * cos };
  };
  for (const squash of [0.17, -0.05]) close(put({ squash }, 0, foot).y, foot);
  close(standAt({ up: 5 }, side).y, -5);
  for (const tilt of [0.3, -0.3]) {
    const still = side === 64 ? [0, foot - 27] : [24 * Math.sign(tilt), foot];
    const at = put({ tilt }, still[0], still[1]);
    close(at.y, still[1]);
    close(at.x, side === 64 ? 27 * tilt : still[0]);
    assert.equal(Math.sign(put({ tilt }, 0, -side / 2).x), Math.sign(tilt), '往哪边倒，顶就往哪边');
  }
}

// 两种动法：每轮从站好到站好，中间不跳。蹲完起跳、落地的那两下本来就是一下子的。
const numbers = ({ spin = 0, tilt = 0, up = 0, squash = 0 }: Move) => [Math.sin(spin), Math.cos(spin), tilt, up, squash];
const smooth = (poses: readonly Move[], sudden: readonly number[] = []) => {
  for (let t = 1; t < poses.length; t += 1) {
    const [was, now] = [numbers(poses[t - 1]), numbers(poses[t])];
    for (const [i, most] of [0.03, 0.03, 0.005, 0.1, 0.02].entries()) assert.ok(Math.abs(now[i] - was[i]) < most || (i === 4 && sudden.includes(t)), `${t} ${i}`);
  }
};
for (const [side, jump] of [[64, 13], [72, 8]]) {
  const hops = Array.from({ length: 6001 }, (_, t) => hopPose(t, side));
  smooth(hops, [530, 550, 1150]);
  assert.ok(hops.every((pose, t) => (t >= 350 && t < 3400) || !Object.keys(pose).length), '每轮首尾静止');
  assert.equal(Math.max(...hops.map(({ up = 0 }) => up)), jump);
  assert.ok(hops.every(({ up, spin }, t) => (t >= 550 && t < 1150) || (!up && !spin)), '离了地才转');
  assert.ok(hops.every(({ sheen }, t) => (sheen !== undefined) === (t >= 2700 && t < 3400)));
  // 跳到最高，也不超出上面空的那几格：扭蛋上面有 19 格，大奖章 9 格。
  for (const { up = 0, squash = 0 } of hops) assert.ok(up + Math.max(0, -squash) * (side === 64 ? 61 : 71) < (side === 64 ? 19 : 9));

  const rocks = Array.from({ length: 4001 }, (_, t) => rockPose(t, side));
  smooth(rocks);
  assert.ok([0, 1800, 1999, 2000, 4000].every((t) => !rocks[t].tilt), '轮到下一枚时已经站好');
  const most = Math.max(...rocks.map(({ tilt = 0 }) => Math.abs(tilt)));
  assert.ok(most > (side === 64 ? 0.15 : 0.05) && most * 27 < 4.8, '看得出在晃，扭蛋最多滚 4.8 格');
}
assert.deepEqual([0, 1999, 2000, 5999, 6000].map((t) => rockTurn(t, 3)), [0, 0, 1, 2, 0], '一枚接一枚，轮完从头来');

// 演出：从空的开始，演完什么都不剩，中间不跳。
for (const width of [1080, 1920, 2600]) {
  const nothing = (step: ReturnType<typeof paradeAt>) => step.dim === 0 && step.flash === 0 && step.bar.w < 1 && step.name.alpha === 0 && step.line.alpha === 0 && step.rays.size === 0 && step.sparks.every((spark) => !spark.alpha);
  assert.ok(nothing(paradeAt(0, width, 64)) && nothing(paradeAt(PARADE.ends, width, 64)));
  assert.ok(paradeAt(PARADE.ends, width, 72).medal.x > width + 36 * PARADE.medal, '奖章走到窗口外面去了');
  const held = paradeAt(2000, width, 64);
  // 名字在横条里面。
  assert.deepEqual([held.medal.cell, held.rays.size, held.name.size, held.line.size], [5, 648, 112, 40]);
  assert.deepEqual([held.name.y, held.line.y].map(Math.round), [680, 772]);
  assert.ok(held.line.y + held.line.size < held.bar.y + held.bar.h / 2);
  assert.ok(paradeAt(PARADE.named, width, 64).name.alpha === 1 && paradeAt(PARADE.named - 1, width, 64).name.alpha < 1, '到这时名字才看得清');
  assert.ok(held.bar.x - held.bar.w / 2 < 0 && held.bar.x + held.bar.w / 2 > width);
  assert.ok(held.name.alpha === 1 && held.line.alpha === 1 && held.medal.x === width / 2);
  for (let t = 0; t < PARADE.ends; t += 16) {
    const { bar, medal, rays, name, line } = paradeAt(t, width, 64);
    assert.ok([...Object.values(bar), ...Object.values(rays), ...Object.values(name), ...Object.values(line), medal.x, medal.y, medal.cell, medal.spin, medal.tilt, medal.squash].every(Number.isFinite), String(t));
  }
}
// 奖章自己：落地压一下，整颗转一圈，再晃几下，中间不跳。
for (const side of [64, 72]) {
  const steps = Array.from({ length: PARADE.ends - 700 }, (_, i) => paradeAt(700 + i, 1920, side).medal);
  smooth(steps, [251]);
  assert.ok(steps.every(({ tilt, spin }, i) => (i <= 1250 ? !tilt : !spin)), '转完了才晃');
}
// 小提示：从启动栏后面出来，再沉回去，中间不跳。1280×800 和最小的 900×620，名字一短一长；提前走的，从什么时候走都一样。
for (const [wide, tall, side] of [[1280, 800, 128], [900, 620, 64], [1920, 1080, 102.4]]) {
  const dock = { left: 24, right: wide - 24, top: tall - 104 };
  for (const words of [60, 130, 2000]) {
    const place = popPlace(dock, side, words);
    assert.equal(place.words, Math.min(words, place.words), '字只会缩小');
    assert.ok(words === 2000 ? place.words > 400 : place.words === words, '长的名字也放得下');
    for (const cut of [undefined, 0, 300, 650, 800, 1200, 2700]) {
      const leaves = cut === undefined ? POP.leaves : popLeaves(cut);
      const ends = leaves + POP.ends - POP.leaves;
      const steps = Array.from({ length: ends + 1 }, (_, t) => popAt(t, place, leaves));
      const top = ({ y, squash }: { y: number; squash: number }) => y + (side * 29) / 64 - (1 - squash) * side * (61 / 64);
      for (const step of [steps[0], steps[ends]]) {
        assert.ok(top(step.medal) > dock.top, `${cut}：藏在启动栏后面`);
        assert.ok(step.board.w < 1e-9);
      }
      smooth(steps.map(({ medal: { spin, squash, tilt } }) => ({ spin, squash, tilt })), [POP.lands]);
      for (let t = 1; t <= ends; t += 1) {
        const [was, now] = [steps[t - 1], steps[t]];
        assert.ok(Math.abs(now.medal.x - was.medal.x) < 1 && Math.abs(now.medal.y - was.medal.y) < 2, `${cut} ${t}`);
        assert.ok(Math.abs(now.board.w - was.board.w) < place.full / 60 && Math.abs(now.board.y - was.board.y) < 2, `${cut} ${t}`);
      }
      for (const { medal, board } of steps) {
        assert.ok(board.right - board.w - 3 >= dock.left - 1e-9 && board.right === medal.x, '只往左展开，不伸出去');
        assert.ok(board.y + place.high / 2 + 3 < dock.top, '板不碰启动栏');
        assert.ok(top(medal) > 0 && medal.x + side / 2 < dock.right);
      }
      if (leaves < POP.named) assert.ok(steps.every(({ board }) => board.w < place.full), '没看清就走了');
    }
    const steps = Array.from({ length: POP.ends + 1 }, (_, t) => popAt(t, place));
    assert.deepEqual([steps[POP.lands].medal.squash, steps[POP.lands].medal.x, steps[POP.lands].medal.y], [0.15, place.stop, place.floor - (side * 29) / 64], '落在启动栏上，压扁一下');
    assert.ok(steps.every(({ medal: { spin, tilt } }, t) => (t < POP.lands ? !tilt : !spin)), '转完了才晃');
    assert.ok(steps[0].medal.x - place.stop === 34 && dock.right - place.stop === 250 && place.floor - (side * 29) / 64 - Math.min(...steps.map(({ medal }) => medal.y)) === 74, '从右边跳过来，不碰小猫');
    assert.ok(Math.max(...steps.map(({ medal }) => Math.abs(medal.tilt))) > 0.1);
    assert.ok(steps.every(({ medal }, t) => (medal.sheen !== undefined) === (t > 1520 && t < 2020)));
    const still = steps.slice(POP.named, POP.leaves + 1);
    assert.ok(still.every(({ board, medal }) => medal.y - (side * 30) / 64 < board.y - place.high / 2 - 3), '板不从奖章后面露出来');
    assert.ok(still.every(({ board, words: clear }) => board.w === place.full && clear === 1) && steps[POP.named - 1].words < 1, '到这时名字才看得清');
    // 字在板里面，也不压到奖章。
    assert.ok(still.every(({ board, medal }) => board.left === medal.x - place.full + 20 && board.left + place.words <= medal.x - side / 2));
  }
}
assert.deepEqual([0, 400, 1000, 5000].map(popLeaves), [400, 400, 1000, POP.leaves], '还在半空的先落地');

// 方向键：屏幕缩放 125% 时一格高 139.19，取整成 139，也要走得到旁边跨两层的大奖章。
const art = readFileSync(new URL('../xs/launcher/data/codex/art.tsx', import.meta.url), 'utf8');
const source = art.slice(art.indexOf('function neighbour('), art.indexOf('export function useCells('));
const neighbour = runInNewContext(`${stripTypeScriptTypes(source)}\nneighbour`);
for (const high of [139, 139.19, 139.49, 139.5, 140.8]) {
  const place = (left: number, top: number, height: number) => ({ offsetHeight: Math.round(height), matches: () => false, getBoundingClientRect: () => ({ left, top, width: 90, height }) });
  const shelf = Array.from({ length: 10 }, (_, i) => place((i % 5) * 90, Math.floor(i / 5) * high, high));
  const all = [...shelf, place(466, 0, high * 2)];
  for (const last of [4, 9]) assert.equal(neighbour(all[last], all, 'ArrowRight'), all[10], `${high}：${last}`);
  assert.equal(neighbour(all[3], all, 'ArrowRight'), all[4], '不跳到另一层');
  assert.ok([4, 9].includes(all.indexOf(neighbour(all[10], all, 'ArrowLeft'))));
}

const [from, to] = [{ x: 10, y: 20 }, { x: 300, y: 90 }];
assert.deepEqual(flyAt(0, 3, 9, from, to, 80), { ...from, size: 1, turn: 0 });
const met = flyAt(MERGE.meets, 3, 9, from, to, 80);
assert.ok(Math.abs(met.x - to.x) < 1e-6 && Math.abs(met.y - to.y) < 1e-6 && met.size === 0.5 && met.turn % 360 === 0, '滚到那里时正好是正的');
assert.equal(mergeAt(MERGE.meets - 1).size, 0);
const spins = Array.from({ length: 20 }, (_, i) => mergeAt(MERGE.meets + (i * (MERGE.ends - MERGE.meets)) / 19).spin);
assert.ok(spins.slice(2).every((spin, i) => spin > spins[i + 1] && spin - spins[i + 1] < spins[i + 1] - spins[i]), '越转越慢');
assert.ok(Math.abs(Math.sin(spins[19])) < 1e-9 && Math.cos(spins[19]) > 0, '演完是正面');
assert.deepEqual([mergeAt(MERGE.ends).size, mergeAt(MERGE.ends).flash, mergeAt(MERGE.ends).rays], [1, 0, 0]);
assert.ok(fireworksAt(1600, 100, 100, 3).some((spark) => spark.alpha) && [0, MERGE.ends].every((t) => fireworksAt(t, 100, 100, 3).every((spark) => !spark.alpha)));

console.log(`dock medals passed: ${MEDALS.length}`);
