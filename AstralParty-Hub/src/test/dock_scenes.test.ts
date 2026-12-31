import assert from 'node:assert/strict';
import { draw } from '../xs/launcher/scenes/dockFigures.ts';
import { POKE } from '../xs/launcher/scenes/scene.ts';
import type { Scene } from '../xs/launcher/scenes/scene.ts';
import { SCENES, scenesOn } from '../xs/launcher/scenes/scenes.ts';
import { seasonOf } from '../xs/launcher/scenes/season.ts';
import { HIGH, Stage, WIDE, figureInks } from '../xs/launcher/scenes/stage.ts';

// 每个场景的每一拍、每一拍上点一下，都画得出来，颜色都写对了。
for (const scene of SCENES) {
  const seen = new Set<string>();
  assert.ok(scene.still < scene.beats && scene.beats % 2 === 0, scene.id);
  assert.ok(scene.name.zh && scene.name.en, scene.id);
  for (let beat = 0; beat < scene.beats; beat += 1) {
    for (let poke = -1; poke < POKE; poke += 1) {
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
assert.equal(new Set(SCENES.map((one) => one.id)).size, SCENES.length);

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
assert.deepEqual(scenesOn(on('2027-07-01')), { often: [], others: [] });
assert.equal(scenesOn(on('2026-12-31')).only?.id, 'owl');
assert.equal(scenesOn(on('2027-01-01')).only?.id, 'bonnie');
const plain = scenesOn(on('2027-01-05'));
assert.ok(!plain.only && plain.often.length === 0 && plain.others.every((one) => !one.day && one.season === 'winter'), '平常的日子不放跨年夜和春节的');
const spring = scenesOn(on('2027-02-06'));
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

// 春节那几天，十次里七次是春节的。
let last: string | null = null;
let springs = 0;
for (let i = 0; i < 20000; i += 1) {
  // 固定的一串“随机数”，每次跑结果都一样。
  let seed = i * 2;
  const one: Scene | undefined = draw(spring, last, () => { seed += 1; return (seed * 0.6180339887498949) % 1; });
  assert.ok(one && one.id !== last);
  last = one.id;
  if (one.season === 'spring') springs += 1;
}
assert.ok(Math.abs(springs / 20000 - 0.7) < 0.02, `春节的占了 ${springs / 200}%`);

console.log(`dock scenes passed: ${SCENES.length}`);
