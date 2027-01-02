/**
 * 主页的模组棋盘怎么分页，更新日志怎么拆开。
 */
import assert from 'node:assert/strict';
import { intoPages } from '../xs/launcher/boardPages.ts';
import { hideSequence, parseNotes, splitLead } from '../xs/launcher/notesText.ts';

// -- 棋盘分页 ------------------------------------------------------------------
const group = (name: string, count: number) => Array.from({ length: count }, (_, index) => `${name}${index + 1}`);

const sizesOf = (counts: number[], most: number) => intoPages(counts.map((count, index) => group(`第${index + 1}类-`, count)), 8, most).map((page) => page.length);

// 1. 放得下就一页。最后一格留给“浏览工坊”，所以正好摆满时要分页。
assert.deepEqual(intoPages([], 8, 5), [[]]);
assert.deepEqual(sizesOf([20, 19], 5), [39]);
assert.deepEqual(sizesOf([20, 20], 5), [39, 1]);

// 2. 要翻页，前面的页就一定铺满：第一页只差“下一页”那一格，中间的页只差“上一页”“下一页”两格。一类放不下时接着排，不留空格子。
assert.deepEqual(sizesOf([20, 15, 13], 5), [39, 9]);
assert.deepEqual(sizesOf([30, 60], 5), [39, 38, 13]);

// 3. 窗口放得下更多行，但行数少也是这么多页时，用少的：格子大，最后一页也不会只剩一个。
assert.deepEqual(sizesOf([20, 15, 13], 6), [39, 9]);
// 少用一行就要多翻一页的，还是用满。
assert.deepEqual(sizesOf([80], 6), [47, 33]);
// 一页就放得下的，不因为想少用几行而分页。
assert.deepEqual(sizesOf([20, 15, 12], 6), [47]);

// 4. 不管怎么分，一个不少、一个不重、先后不变；页数最少，除了最后一页都铺满。
for (const sizes of [[1], [38], [39], [40], [41], [47], [48], [8, 8, 8, 8, 8], [3, 90, 2], [38, 38, 38], [20, 0, 25, 1], [39, 38], [39, 38, 38], [200]]) {
  for (const most of [5, 6, 7, 8, 12]) {
    const groups = sizes.map((count, index) => group(`第${index + 1}类-`, count));
    const pages = intoPages(groups, 8, most);
    const total = groups.flat().length;
    const told = `${sizes} / ${most}`;
    assert.deepEqual(pages.flat(), groups.flat(), told);
    assert.equal(pages.length, total < 8 * most ? 1 : 1 + Math.ceil((total - (8 * most - 1)) / (8 * most - 2)), told);
    if (pages.length === 1) continue;
    const size = pages[0].length + 1;
    assert.ok(size % 8 === 0 && size <= 8 * most, told);
    pages.forEach((page, index) => {
      if (index > 0 && index < pages.length - 1) assert.equal(page.length, size - 2, told);
      assert.ok(page.length > 0 && page.length <= size - (index > 0 ? 2 : 1), told);
    });
  }
}

// 5. 防御性保护：异常尺寸（每页 <= 2 格或非正数）不能死循环，也不丢条目。
for (const [columns, most, least] of [[0, 5, 5], [1, 2, 1], [2, 1, 1], [-1, 5, 1], [NaN, 5, 1]] as const) {
  const items = group('甲', 5);
  assert.deepEqual(intoPages([items], columns, most, least), [items], `${columns}/${most}/${least}`);
}
// 较小的 least 落入 <= 2 格时跳过，不影响正常分页。
assert.deepEqual(intoPages([group('甲', 5)], 2, 3, 1).map((page) => page.length), [5]);
assert.deepEqual(intoPages([group('甲', 10)], 2, 3, 1).map((page) => page.length), [5, 4, 1]);

// -- 更新日志 ------------------------------------------------------------------
const words = (parts: Array<{ text: string }>) => parts.map((part) => part.text).join('');

const notes = parseNotes(
  [
    '# 星枢 0.2.18',
    '发布于 12 月 23 日',
    '',
    '## 新增',
    '- **网页唤起**：点 `xingshu://` 链接即可打开',
    '  - 只认[自己的](https://example.com)地址',
    '- 没有小标题的一条',
    '  接在上一条后面的字',
    '---',
    '```',
    '# 代码块里的不算标题',
    '```',
    '<script>alert(1)</script>',
  ].join('\r\n'),
);
assert.deepEqual(notes.map((block) => block.kind), ['heading', 'para', 'heading', 'list', 'code', 'para']);
const list = notes[3];
assert.ok(list.kind === 'list');
assert.equal(words(list.items[0].title ?? []), '网页唤起');
assert.equal(words(list.items[0].body), '点 xingshu:// 链接即可打开');
assert.deepEqual(list.items[0].body.map((part) => part.kind), ['text', 'code', 'text']);
assert.deepEqual(list.items[0].children.map(words), ['只认自己的地址']);
assert.equal(list.items[1].title, null);
assert.equal(words(list.items[1].body), '没有小标题的一条 接在上一条后面的字');
assert.deepEqual(notes[4], { kind: 'code', text: '# 代码块里的不算标题' });
assert.deepEqual(notes[5], { kind: 'para', text: [{ kind: 'text', text: '<script>alert(1)</script>' }] });

// 代码块忘了收尾，内容也不能丢；空的日志就是空的。
assert.deepEqual(parseNotes('```\n一行'), [{ kind: 'code', text: '一行' }]);
assert.deepEqual(parseNotes(''), []);

// 大标题弹窗上已经有了，开头几行单独放；没有分节的日志，正文不能被当成开头收走。
const { lead, rest } = splitLead(notes);
assert.deepEqual(lead.map(words), ['发布于 12 月 23 日']);
assert.equal(rest[0].kind, 'heading');
assert.deepEqual(splitLead(parseNotes('只有一段话。')), { lead: [], rest: parseNotes('只有一段话。') });

// 内部用的发布序号不给玩家看，拿掉以后不留空括号。
const seqBlock = parseNotes('0.2.18（`sequence=128`），适配 1.4')[0];
assert.equal(seqBlock.kind, 'para');
if (seqBlock.kind === 'para') {
  assert.equal(words(hideSequence(seqBlock.text)), '0.2.18，适配 1.4');
}

console.log('mod board pages and release notes: PASS');
