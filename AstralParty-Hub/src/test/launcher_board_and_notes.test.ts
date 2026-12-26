/**
 * 主页的模组棋盘怎么分页，更新日志怎么拆开。
 */
import assert from 'node:assert/strict';
import { intoPages } from '../xs/launcher/boardPages.ts';
import { hideSequence, parseNotes, splitLead } from '../xs/launcher/notesText.ts';

// -- 棋盘分页 ------------------------------------------------------------------
const group = (name: string, count: number) => Array.from({ length: count }, (_, index) => `${name}${index + 1}`);

// 1. 放得下就一页。最后一格留给“浏览工坊”，所以正好摆满时要分页。
assert.deepEqual(intoPages([], 40), [[]]);
assert.deepEqual(intoPages([group('甲', 20), group('乙', 19)], 40).length, 1);
assert.deepEqual(intoPages([group('甲', 20), group('乙', 20)], 40).length, 2);

// 2. 剩下的地方放不下一整类时，这一类从下一页开始，不拆成两半。
const apart = intoPages([group('甲', 20), group('乙', 15), group('丙', 10)], 40);
assert.deepEqual(apart.map((page) => page.length), [35, 10]);
assert.ok(apart[1].every((name) => name.startsWith('丙')));

// 3. 一类多到一页放不下，反正要拆：这一页还空着一半以上就接着放，不留大片空白。
assert.deepEqual(intoPages([group('甲', 5), group('乙', 60)], 40).map((page) => page.length), [38, 27]);
assert.deepEqual(intoPages([group('甲', 30), group('乙', 60)], 40).map((page) => page.length), [30, 38, 22]);

// 4. 不管怎么分，一个不少、一个不重、先后不变，每页都给翻页留出两格。
for (const sizes of [[1], [38], [39], [40], [41], [8, 8, 8, 8, 8], [3, 90, 2], [38, 38, 38], [20, 0, 25, 1]]) {
  for (const size of [40, 48, 64]) {
    const groups = sizes.map((count, index) => group(`第${index + 1}类-`, count));
    const pages = intoPages(groups, size);
    assert.deepEqual(pages.flat(), groups.flat(), `${sizes} / ${size}`);
    if (pages.length > 1) assert.ok(pages.every((page) => page.length > 0 && page.length <= size - 2), `${sizes} / ${size}`);
  }
}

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
