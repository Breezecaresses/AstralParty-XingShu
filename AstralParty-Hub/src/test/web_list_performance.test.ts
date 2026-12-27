import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { listCalendar, listData } from '../xs/web/home/listData.ts';
import { dayOf } from '../xs/web/mod/when.ts';
import type { WebMod } from '../xs/web/mods/webMod.ts';

let reads = 0;
const row = (id: string, updatedAt = '', submittedAt = '') =>
  ({ id, item: { get updatedAt() { reads++; return updatedAt; }, submittedAt } }) as WebMod;

// 指向来回变化只查已经算好的结果。下载排序也不该读取日期。
const mods = Array.from({ length: 100 }, (_, id) => row(String(id), '2021-08-03'));
const parts = [{ name: '一', mods: mods.slice(0, 60) }, { name: '二', mods: mods.slice(60) }];
assert.equal(listData(parts, false, true).last, undefined);
assert.equal(reads, 0);
const data = listData(parts, true, true);
assert.equal(reads, mods.length);
const label = `${dayOf('2021-08-03', true)}更新`;
for (let step = 0; step < 30; step++) {
  const index = (step * 13) % mods.length;
  const id = String(index);
  assert.equal(data.pointed(id), mods[index]);
  assert.deepEqual(data.groups.map(({ ids }) => ids.has(id)), [index < 60, index >= 60]);
  for (const mod of mods) assert.equal(data.last?.(mod), label);
}
assert.equal(reads, mods.length);
assert.equal(data.pointed('已筛掉'), mods[0]);
assert.equal(listData([], true, true).pointed(''), undefined);

// 两行有相同编号时，以排在前面的为准。重排和资料更新都要用新的一份。
const next = row('0', '无效日期', '2020-04-04');
const changed = listData([{ name: '', mods: [] }, { name: '', mods: [next, mods[0]] }], true, false);
assert.equal(changed.pointed('0'), next);
assert.equal(changed.pointed(''), next);
assert.equal(changed.last?.(next), `Updated ${dayOf('2020-04-04', false)}`);
assert.equal(data.pointed('0'), mods[0]);

// 年份按浏览器当地时间判断。年、语言切换后更新文案，时间戳按本地日历，纯日期保留原日。
const days = [row('date', '2026-01-01'), row('utc', '2026-01-01T04:30:00Z'), row('empty')];
const section = [{ name: '', mods: days }];
mock.timers.enable({ apis: ['Date'], now: new Date(2026, 11, 31, 23, 59, 59) });
try {
  const year = listCalendar();
  const first = listData(section, true, true);
  assert.equal(first.last?.(days[0]), '1 月 1 日更新');
  assert.equal(first.last?.(days[1]), `${dayOf('2026-01-01T04:30:00Z', true)}更新`);
  assert.equal(first.last?.(days[2]), '');
  mock.timers.tick(2_000);
  assert.notEqual(listCalendar(), year);
  assert.equal(listData(section, true, true).last?.(days[0]), '2026 年 1 月 1 日更新');
  assert.equal(listData(section, true, false).last?.(days[0]), 'Updated Jan 1, 2026');
} finally {
  mock.timers.reset();
}

console.log('PASS home list selection, cached dates, group membership, language and local year rollover');
