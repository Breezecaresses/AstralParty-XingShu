import assert from 'node:assert/strict';
import { draw, rareSeen, sceneNow } from '../xs/launcher/scenes/dockFigures.ts';
import { RARE } from '../xs/launcher/scenes/rare/index.ts';
import { beatOf, pokesOf } from '../xs/launcher/scenes/scene.ts';
import type { Scene } from '../xs/launcher/scenes/scene.ts';
import { album, noteSeen, readAlbum } from '../xs/launcher/scenes/album.ts';
import { SCENES, scenesOn } from '../xs/launcher/scenes/scenes.ts';
import { seasonOf } from '../xs/launcher/scenes/season.ts';
import { HIGH, Stage, WIDE, figureInks } from '../xs/launcher/scenes/stage.ts';

// 每个场景的每一拍、每一拍上点一下，都画得出来，颜色都写对了。
for (const scene of [...SCENES, ...RARE]) {
  const seen = new Set<string>();
  assert.ok(scene.still < scene.beats && scene.beats % 2 === 0, scene.id);
  assert.ok(scene.name.zh && scene.name.en, scene.id);
  for (let beat = 0; beat < scene.beats; beat += 1) {
    for (let poke = -1; poke < pokesOf(scene); poke += 1) {
      // 隐藏款拍数多，错开着点，每一拍点两种。
      if (scene.from && poke >= 0 && (beat + poke) % 8) continue;
      const stage = new Stage();
      scene.draw(stage, beat, poke < 0 ? undefined : poke);
      assert.equal(stage.cells.length, WIDE * HIGH);
      for (const cell of stage.cells) assert.match(cell, /^(#[0-9a-f]{6})?$/, `${scene.id} 第 ${beat} 拍`);
      const filled = stage.cells.filter(Boolean).length;
      assert.ok(filled > 300, `${scene.id} 第 ${beat} 拍太空了`);
      if (poke < 0) seen.add(stage.cells.join());
    }
  }
  assert.ok(seen.size >= 6, `${scene.id} 只有 ${seen.size} 种画面，看着像没动`);
  // 点了要看得出反应。
  const plain = new Stage();
  const poked = new Stage();
  scene.draw(plain, scene.still);
  scene.draw(poked, scene.still, 3);
  assert.ok(plain.cells.filter((cell, i) => cell !== poked.cells[i]).length > 20, `${scene.id} 点了没反应`);
}
assert.equal(new Set([...SCENES, ...RARE].map((one) => one.id)).size, SCENES.length + RARE.length);

// 隐藏款：从平常的那个接过去、接回来都看不出断开，开头两秒多一模一样；走得快一倍，点一下的反应还是一样长。
const shot = (scene: Scene, beat: number, poke?: number) => {
  const stage = new Stage();
  scene.draw(stage, beat, poke);
  return stage.cells.join();
};
for (const scene of RARE) {
  const usual = SCENES.find((one) => one.id === scene.from);
  assert.ok(usual && !usual.day && !scene.day && usual.season === scene.season, scene.id);
  const joins = scene.joins ?? 0;
  assert.ok(joins < usual.beats && scene.still > 20, scene.id);
  for (let beat = 0; beat < 20; beat += 1) assert.ok(shot(scene, beat) === shot(usual, (joins + (beat >> 1)) % usual.beats), `${scene.id} 第 ${beat} 拍就看得出来`);
  assert.ok(shot(scene, 0, 6) === shot(usual, joins, 3), `${scene.id} 接过去时点的反应断了`);
  // 水墨最后收成笔尖上的几点墨，差几格不算。
  const [end, before] = [shot(scene, scene.beats - 1).split(','), shot(usual, ((scene.returns ?? joins) + usual.beats - 1) % usual.beats).split(',')];
  assert.ok(end.filter((cell, i) => cell !== before[i]).length < 10, `${scene.id} 接不回平常的`);
  assert.equal(beatOf(scene) * pokesOf(scene), beatOf(usual) * pokesOf(usual));
}

// 小人：角色和怪物都读得到，翻过来、转一圈还是它自己。
assert.equal(figureInks(124).length, 256);
assert.equal(figureInks(1013).length, 256);
assert.throws(() => figureInks(999999));
const upright = new Stage();
upright.figure(124, 5, 5);
const round = new Stage();
round.figure(124, 5, 5, { turn: 4 });
assert.deepEqual(round.cells, upright.cells);
const over = new Stage();
over.figure(124, -8, 25, { turn: 1 });
assert.equal(over.cells.length, WIDE * HIGH, '画到外面的不算');

// 什么日子放：元旦前一天到元宵节，小年起有春节的。
const on = (text: string) => new Date(`${text}T12:00:00`);
for (const [day, season] of [['2026-12-30', undefined], ['2026-12-31', 'winter'], ['2027-01-15', 'winter'], ['2027-02-06', 'spring'], ['2027-01-29', 'winter'], ['2027-01-30', 'spring'], ['2027-02-20', 'spring'], ['2027-02-21', undefined], ['2027-07-01', undefined], ['2027-11-20', undefined], ['2028-01-26', 'spring'], ['2028-03-01', undefined], ['2030-02-02', 'spring'], ['2030-02-17', 'spring'], ['2030-02-18', undefined]] as const) {
  assert.equal(seasonOf(on(day)), season, day);
}
assert.deepEqual(scenesOn(on('2027-07-01')), { often: [], others: [], rare: [] });
assert.equal(scenesOn(on('2026-12-31')).only?.id, 'owl');
assert.equal(scenesOn(on('2027-01-01')).only?.id, 'bonnie');
const plain = scenesOn(on('2027-01-05'));
assert.ok(!plain.only && plain.often.length === 0 && plain.others.every((one) => !one.day && one.season === 'winter'), '平常的日子不放跨年夜和春节的');
const spring = scenesOn(on('2027-02-06'));
assert.ok(plain.rare.length > 0 && plain.rare.every((one) => one.season === 'winter'), '春节的隐藏款不提前放');
assert.equal(spring.rare.length, RARE.length);
assert.ok(spring.often.length >= 4 && spring.often.every((one) => one.season === 'spring'));

// 挑哪个：当天的先放，不和上次一样，只有一个时也放得出来。
const [a, b, c] = [{ id: 'a' }, { id: 'b' }, { id: 'c' }];
const three = { often: [], others: [a, b, c] };
assert.equal(draw({ ...three, only: b }, null)?.id, 'b');
assert.notEqual(draw({ ...three, only: b }, 'b')?.id, 'b');
for (let part = 0; part < 1; part += 0.05) assert.notEqual(draw(three, 'a', () => part)?.id, 'a');
assert.equal(draw({ often: [], others: [a] }, 'a')?.id, 'a');
assert.equal(draw({ often: [], others: [] }, null), undefined);
assert.equal(draw(three, null, () => 1)?.id, 'c');

// 隐藏款：五十次里一次，抽中了当天专属的也让开，变之前的样子不和上次的一样。
const withRare = { ...three, only: b, rare: [{ id: 'r', from: 'a' }, { id: 's', from: 'c' }] };
assert.equal(draw(withRare, null, () => 0.019)?.id, 'r');
assert.equal(draw(withRare, 'a', () => 0.019)?.id, 's');
assert.equal(draw(withRare, null, () => 0.02)?.id, 'b');
assert.equal(draw({ ...withRare, rare: [{ id: 'r', from: 'a' }] }, 'a', () => 0)?.id, 'r');

// 抽中以后先放它变之前的样子，换页面回来还在等着变；看到了就不再有。
const dice = Math.random;
Math.random = () => 0;
const first = sceneNow(plain);
Math.random = dice;
assert.ok(first?.rare && first.scene.id === first.rare.from);
assert.deepEqual(sceneNow(plain), first);
rareSeen();
assert.deepEqual(sceneNow(plain), { scene: first.scene, rare: undefined });

// 春节那几天，十次里七次是春节的。
let last: string | null = null;
let springs = 0;
for (let i = 0; i < 20000; i += 1) {
  // 固定的一串“随机数”，每次跑结果都一样。
  let seed = i * 2;
  const one: Scene | undefined = draw({ ...spring, rare: [] }, last, () => { seed += 1; return (seed * 0.6180339887498949) % 1; });
  assert.ok(one && one.id !== last);
  last = one.id;
  if (one.season === 'spring') springs += 1;
}
assert.ok(Math.abs(springs / 20000 - 0.7) < 0.02, `春节的占了 ${springs / 200}%`);

// 看过哪些：只记第一次的时间；记录坏了、混进别的东西时不出错。
noteSeen(['teru'], new Date(2027, 0, 1, 21, 5, 59));
noteSeen(['teru', 'foxfire'], new Date(2027, 0, 9, 0, 0));
assert.deepEqual(album(), { teru: '2027-01-01 21:05', foxfire: '2027-01-09 00:00' });
for (const text of [null, '', '{', '[]', '1', 'null']) assert.deepEqual(readAlbum(text), {});
assert.deepEqual(readAlbum('{"teru":"2027-01-01","owl":5,"dud":"2027-01-01 21:5","duck":"2027-01-01 21:05","a b":"2027-01-01","lion":"<b>"}'), { teru: '2027-01-01', duck: '2027-01-01 21:05' });
for (const scene of [...SCENES, ...RARE]) assert.ok(readAlbum(JSON.stringify({ [scene.id]: '2027-01-01' }))[scene.id], scene.id);

console.log(`dock scenes passed: ${SCENES.length} + ${RARE.length}`);
