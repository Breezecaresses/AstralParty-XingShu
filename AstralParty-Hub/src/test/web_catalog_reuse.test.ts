import assert from 'node:assert/strict';
import { current, reloadCatalog } from '../xs/web/mods/catalogStore.ts';
import { around } from '../xs/web/mods/types.ts';

const originalFetch = globalThis.fetch;
const rows = Array.from({ length: 300 }, (_, i) => ({
  id: 'm' + i, name: '换装' + i, downloads: 0, tags: ['外观'],
  versions: [{ platforms: ['STEAM_CN'], changelog: { notes: ['第一版'], draft: false } }],
}));
let data: unknown[] = rows;
try {
  globalThis.fetch = async () => Response.json({ items: data, total: data.length });
  await reloadCatalog();
  const first = current().items;
  data = rows.map(({ name, downloads, tags, versions, id }) => ({ versions, tags, id, downloads, name }));
  await reloadCatalog();
  assert.equal(current().items, first, '字段顺序改变不影响清单');

  data = rows.map((row, i) => i === 123 ? { ...row, downloads: 7 } : row);
  await reloadCatalog();
  const changed = current().items;
  assert.equal(changed.filter((item, i) => item === first[i]).length, 299);
  assert.equal(changed[123].downloads, 7);
  assert.equal(first[123].downloads, 0);
  data.reverse();
  await reloadCatalog();
  const reversed = current().items;
  assert.notEqual(reversed, changed);
  assert.ok(reversed.every((item, i) => item === changed[changed.length - i - 1]));

  data[0] = { ...reversed[0], versions: [{ platforms: ['STEAM_CN'], changelog: { notes: ['第二版'], draft: false } }] };
  await reloadCatalog();
  const edited = current().items;
  assert.notEqual(edited[0], reversed[0]);
  assert.equal(edited[1], reversed[1]);
  assert.deepEqual(edited[0].versions, [{ platforms: ['STEAM_CN'], changelog: { notes: ['第二版'], draft: false } }]);
  data = [data[0], data[1], { id: 'new', name: '新模组' }];
  await reloadCatalog();
  assert.equal(current().items.length, 3);
  assert.equal(current().items[0], edited[0]);
  assert.equal(current().items[2].id, 'new');
} finally {
  globalThis.fetch = originalFetch;
}

// 初次摆放与原来的先后规则一致。下载数更新时仍保持上次的棋盘位置。
for (const n of [0, 1, 4, 17, 50, 300]) {
  for (const own of [0, 1, Math.floor(n / 2), n]) {
    const mods = rows.slice(0, n).map((row, i) => ({ ...row, official: i < own, downloads: n - i }));
    const arranged = around(mods);
    assert.deepEqual(arranged.filter((m) => m.official), mods.slice(0, own));
    assert.deepEqual(arranged.filter((m) => !m.official), mods.slice(own));
    const order = arranged.map((mod) => mod.id);
    assert.deepEqual(around([...mods].reverse(), order).map((mod) => mod.id), order);
  }
}
console.log('PASS row reuse, ordering, partial updates, nested changes and previous snapshots');
