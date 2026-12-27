/** 工坊搜索只查需要的字段，保留原有的分数、同分顺序和输入法联想。 */
import assert from 'node:assert/strict';
import { findAll } from '../xs/web/mods/search.ts';

let reads = 0;
const mods = Array.from({ length: 300 }, (_, i) => ({
  name: '蓝色皮肤', say: '彩色皮肤', brief: '替换服装', author: '作者', tags: ['外观'],
  kindName: '皮肤', ids: [`test-${i}`], downloads: i,
  get description() {
    reads++;
    return '文字'.repeat(200);
  },
}));

assert.deepEqual(findAll(mods, '手牌'), []);
assert.ok(reads <= mods.length, '纯汉字未命中，不再按拼音重读每条长介绍');
reads = 0;
const result = findAll(mods, '我想要蓝色皮肤');
assert.equal(result.length, mods.length);
assert.equal(result[0].item, mods[mods.length - 1], '分数相同，下载次数多的排前面');
assert.ok(reads <= mods.length, '去掉开头后，保留第一次的分数，不再查一遍整句');
reads = 0;
assert.deepEqual(findAll(mods, '手牌 监控'), []);
assert.ok(reads <= 2 * mods.length, '第一个词未命中，直接转到整句话匹配');

const items = [
  { ...mods[0], name: '队友的手牌', say: '看清队友的手牌', downloads: 30, description: '' },
  { ...mods[1], name: '手牌监视', say: '显示卡牌', downloads: 2, description: '' },
  { ...mods[2], name: '怪物路线', say: '看清怪物路线', downloads: 20, description: '手牌' },
  { ...mods[3], name: '卡牌替换', say: '卡牌', downloads: 2, description: '手牌' },
  { ...mods[4], name: '卡牌替换', say: '卡牌', downloads: 2, description: '手牌' },
];
const rank = (q: string) => findAll(items, q).map(({ item, score }) => [items.indexOf(item), score]);
assert.deepEqual(rank('手牌'), [[0, 6.6], [1, 6], [2, 1], [3, 1], [4, 1]]);
assert.deepEqual(rank('我想要看到手牌的模组'), rank('手牌'));
assert.deepEqual(rank('队友手牌'), [[0, 6.2]]);
assert.deepEqual(rank('手牌 监视'), [[1, 5.5]]);
assert.deepEqual(rank('手牌的皮肤'), [[0, 4.8], [1, 4.5], [2, 2], [3, 2], [4, 2]]);
assert.deepEqual(rank('怪物l'), [[2, 6.6]]);
assert.deepEqual(rank("怪物lu'xian"), [[2, 6]]);
assert.deepEqual(rank('ＳＨＯＵＰＡＩ'), [[0, 5.4], [1, 4.6]]);

console.log('PASS web search description reads, scores, stable ties and mixed input');
