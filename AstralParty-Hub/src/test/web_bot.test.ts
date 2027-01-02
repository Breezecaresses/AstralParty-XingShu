/**
 * Bot 页：指令怎么拆、复制什么、旧链接去哪、怎么找；问题反馈里要算的（xs/web/bot/facts.ts、feedback/facts.ts）。
 * node --experimental-strip-types src/test/web_bot.test.ts
 * 换一份教程来查：XS_BOT=文件.json，内容是 { profile: 类别, "faq-noat": 问答, qq1: 群 }。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { BOT_CATEGORIES, BOT_DISCORD_INVITE, BOT_EXPERIENCE_GROUPS, BOT_FAQS, type BotCategorySpec, type BotFaqItem } from '../pages/workshop-atelier/botGuideData.ts';
import * as g from '../xs/web/bot/facts.ts';
import * as f from '../xs/web/bot/feedback/facts.ts';

const text = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');

/* -- 指令怎么拆 -- */
assert.deepEqual(g.bitsOf('uid1556514'), [{ text: 'uid' }, { slot: 'own' }], 'uid 后面接的是自己的');
assert.deepEqual(g.bitsOf('查询UID?1556514'), [{ text: '查询UID?' }, { slot: 'uid' }], '查别人的，不写成“你的 UID”');
assert.deepEqual(g.bitsOf('uid @群友'), [{ text: 'uid ' }, { slot: 'friend' }]);
assert.deepEqual(g.bitsOf('趴开黑 1556514 151220'), [{ text: '趴开黑 ' }, { slot: 'uid' }, { text: ' ' }, { slot: 'uid' }]);
assert.deepEqual(g.bitsOf('趴绑定 12345678'), [{ text: '趴绑定 ' }, { slot: 'code' }]);
assert.deepEqual(g.bitsOf('趴绑定 8位码'), [{ text: '趴绑定 ' }, { slot: 'code' }]);
assert.deepEqual(g.bitsOf('趴看房 C103921'), [{ text: '趴看房 ' }, { slot: 'room' }]);
assert.deepEqual(g.bitsOf('C103921'), [{ slot: 'room' }], '一开头就要自己填');
assert.deepEqual(g.bitsOf('趴战绩 1..9'), [{ text: '趴战绩 ' }, { slot: 'number' }]);
assert.deepEqual(g.bitsOf('/读网页 https://example.com'), [{ text: '/读网页 ' }, { slot: 'url' }]);
for (const command of ['/xschar102_pve', '/xsmap82017', '/xschip50009', '趴战绩 0', '趴开车 森秋 疯狂', '/帮助 2']) assert.deepEqual(g.bitsOf(command), [{ text: command }], '本来就要照发的编号不动');

assert.deepEqual(g.sendOf('查询UID?1556514'), { text: '查询UID?', then: 'uid' }, '不会把别人的 UID 复制出去');
assert.deepEqual(g.sendOf('趴战绩 2 @群友'), { text: '趴战绩 2 ', then: 'friend' }, '@ 要在群里选人，粘贴过去的不算');
assert.deepEqual(g.sendOf('趴手牌'), { text: '趴手牌', then: null });
assert.deepEqual(g.sendOf('趴开黑 1556514 151220'), { text: '趴开黑 ', then: 'uid' }, '有几处要填的，停在第一处');
assert.equal(g.copiedSaid('趴开黑 1556514', true), '已复制“趴开黑”，后面接上 UID。');
assert.equal(g.copiedSaid('uid1556514', true), '已复制“uid”，后面接上你的 UID。');
assert.equal(g.copiedSaid('趴手牌', true), '已复制“趴手牌”。');
for (const command of ['趴开黑 1556514 151220', '查询UID?1556514 图片']) assert.match(g.copiedSaid(command, true), /，后面照着写完。$/u, command);
assert.match(g.copiedSaid('趴战绩 1..9', true), /，后面写 1 到 9，1 是倒数第 2 局。$/u);
assert.equal(g.copiedSaid('uid @群友', false), 'Copied “uid”, then @ someone in the group.');
assert.equal(g.spoken('趴视奸1556514', true), '趴视奸 UID');
assert.deepEqual([g.howOf('趴看房 C103921', true), g.howOf('趴手牌 / 趴筹码', true)], ['趴看房 观战码 怎么用', '趴手牌 怎么用'], '例子里的号码不念，几个名字念头一个');

/* -- 名字、别的发法、说明 -- */
assert.deepEqual(g.namesOf('趴手牌 / 趴筹码 / 趴数据'), ['趴手牌', '趴筹码', '趴数据']);
assert.deepEqual(g.namesOf('/点歌 / /搜歌'), ['/点歌', '/搜歌']);
assert.deepEqual(g.namesOf('/xschars · /xschar102'), ['/xschars', '/xschar102']);
const item = (command: string, aliases: string[], examples: string[]) => ({ id: 'x', command, aliases, summary: '', details: '', auth: 'public' as const, examples: examples.map((cmd) => ({ cmd, note: '' })) });
assert.deepEqual(g.othersOf(item('趴战绩 0', ['趴战绩0', '趴分析 0', '趴战绩 2', '趴分析0'], ['趴战绩 2'])), ['趴分析 0'], '名字、示例里有的，只差空格的，都不再列');
assert.deepEqual(g.othersOf(item('趴登录', ['趴绑定 8位码', '趴登录 换号'], ['趴绑定 12345678'])), ['趴登录 换号'], '号码不同、画出来一样的，也不再列');
assert.deepEqual([{ supportsAt: true }, { supportsAt: true, details: '可以 @ 群友。' }, {}].map((more) => g.canName({ ...item('趴手牌', [], ['趴手牌']), ...more })), [true, false, false], '哪里都没有写的才补一句');
assert.deepEqual(g.proseOf('发 `uid` 看「自己」。'), [{ text: '发 ', code: false }, { text: 'uid', code: true }, { text: ' 看“自己”。', code: false }]);
assert.deepEqual(g.linesOf('第一段\n\n- **一** 条\n  • 又一条').map((line) => line.map((part) => part.text).join('')), ['第一段', '一 条', '又一条'], '一行一段，行首的记号不要');
assert.equal(g.quoted('发「uid」'), '发“uid”');
assert.equal(g.questionOf({ id: 'x', question: '发 `uid`，星枢没有「回应」？\n补一句', answer: '' }), '发 uid，星枢没有“回应”？');
assert.deepEqual([g.needOf('login', true), g.needOf('uid', true), g.needOf('public', true)], ['需要登录授权', '需要绑定 UID', '']);
assert.deepEqual([g.firstOf('login'), g.firstOf('uid'), g.firstOf('public')], [g.LOGIN, g.BIND, '']);

/* -- 类别 -- */
const spec = (id: string, navTitle: string): BotCategorySpec => ({ id, navTitle, title: '', subtitle: '', menuCommand: '', accent: 'rose', commands: [] });
assert.deepEqual(g.groupsOf([spec('match', '战绩与实时对局')], true).map(({ cell, title, lines }) => [cell, title, lines.length]), [['战绩对局', '战绩和正在打的局', 2]]);
assert.deepEqual(g.groupsOf([spec('festival', '节日、抽奖与红包')], true).map(({ cell, title, lines, glyph }) => [cell, title, lines, glyph]), [['节日', '节日、抽奖与红包', ['节日、抽奖与红包'], 'ball']], '以后多出来的类别也写得出来');
assert.equal(g.groupsOf([spec('constructor', '构造')], true)[0].title, '构造');

/* -- 找（用现在这份教程） -- */
const groups = g.groupsOf(BOT_CATEGORIES, true);
const found = (query: string) => g.findCommands(groups, query).map(({ id }) => id);
assert.ok(found('手牌').includes('live-hands'));
assert.ok(found('shoupai').includes('live-hands'), '拼音');
assert.ok(found('/战绩').includes('history'));
assert.ok(found('/手牌').includes('live-hands'), '多打了斜杠也找得到');
assert.ok(found('查信誉').includes('credit'));
assert.deepEqual(found('没有这种东西的'), []);
for (const word of ['', ' / ']) assert.deepEqual(found(word), groups.flatMap(({ commands }) => commands.map(({ id }) => id)), '没有打字、只打了斜杠的，照原来的先后全列出来');
assert.ok(g.findFaqs(g.FAQS, '安全').length > 0 && g.findFaqs(g.FAQS, '安全').length < g.FAQS.length);
assert.equal(g.findFaqs(g.FAQS, ' ').length, g.FAQS.length);
assert.deepEqual(g.findFaqs(g.FAQS, 'mod'), []);

/* -- 每一份教程都要成立的：仓库里的，再加上 XS_BOT 指的那一份 -- */
interface Guide {
  categories: readonly BotCategorySpec[];
  faqs: readonly BotFaqItem[];
  groups: readonly { qq?: string }[];
}
const guides: Guide[] = [{ categories: BOT_CATEGORIES, faqs: BOT_FAQS, groups: BOT_EXPERIENCE_GROUPS }];
if (process.env.XS_BOT) {
  const { profile, qq1, 'faq-noat': faqs } = JSON.parse(readFileSync(process.env.XS_BOT, 'utf8'));
  guides.push({ categories: profile, faqs, groups: qq1 });
}

/** 发出去过的链接：第一版教程里的编号，和它原来在的那一格。 */
const OLD_LINKS = {
  profile: 'uid query-uid identity',
  match: 'history match-detail live-hands watch-room',
  account: 'login friends sync town shop auto-host',
  social: 'credit duo collection reports fleet mod-search',
  rank: 'rank-hero giveup-rank guild',
  watch: 'stalk-add special-watch stalk-manage',
  catalog: 'char-catalog chip-map-catalog fenjue random-team guess-hero',
  tools: 'web-search reset-chat help-cmds',
};
/** 改过编号的，现在的编号当然也找得到。 */
const NEW_LINKS = ['counts', 'stalk-special', 'stalk-list', 'catalog-char', 'catalog-chip-map', 'random-roll', 'guess-matrix'];

for (const { categories, faqs, groups: qq } of guides) {
  const all = g.groupsOf(categories, true);
  const english = g.groupsOf(categories, false);
  const asked = [...faqs, ...g.FAQS.filter(({ id }) => id === 'faq-join')];
  for (const faq of asked) assert.match(g.questionOf(faq), /^[^`「」*]+$/u, faq.id);
  const at = (section: string | null, hash = '') => g.spotOf(section, hash, all, asked);

  // 类别：编号不重复，每一格写得下，中英文都登记过。
  assert.equal(new Set(categories.map(({ id }) => id)).size, categories.length);
  const ids = categories.flatMap(({ commands }) => commands.map(({ id }) => id));
  assert.equal(new Set(ids).size, ids.length, '指令的编号有重复的');
  all.forEach((group, i) => {
    assert.ok([...group.cell].length <= 4, `格子里写不下：${group.cell}`);
    assert.ok(english[i].cell.length <= 9, `英文格子里写不下：${english[i].cell}`);
    assert.equal(group.lines.length, 2, `${group.id} 没有写两行大标题`);
    assert.notEqual(english[i].title, group.title, `${group.id} 没有写英文`);
    for (const line of group.lines) assert.ok([...line].length <= 10, `手机上一行放不下：${line}`);
  });

  // 每一条能发的：复制出来有字，不带着别人的 UID。
  for (const command of categories.flatMap(({ commands }) => commands)) {
    for (const one of [...g.namesOf(command.command), ...g.othersOf(command), ...command.examples.map(({ cmd }) => cmd)]) {
      assert.ok(g.sendOf(one).text.trim(), `复制出来是空的：${one}`);
      assert.ok(!/\d{6}/u.test(g.bitsOf(one).map((bit) => bit.text ?? '').join('')), `还留着别人的 UID：${one}`);
    }
  }

  // 旧链接一条都不断。
  for (const [section, old] of Object.entries(OLD_LINKS)) {
    assert.deepEqual(at(section), { section, all: false, item: '' });
    for (const id of old.split(' ')) {
      const spot = at(section, `#cmd-${id}`);
      assert.ok(spot.item && ids.includes(spot.item), `#cmd-${id} 找不到了`);
      assert.deepEqual(at(null, `#cmd-${id}`), spot, '没有写 ?section= 的，也去它在的那一格');
    }
  }
  assert.ok(ids.includes(at(null, '#cmd-matches-summary').item));
  for (const id of NEW_LINKS) assert.ok(ids.includes(at(null, `#cmd-${id}`).item), `#cmd-${id} 找不到`);
  assert.deepEqual(at('overview'), { section: '', all: true, item: '' }, '指令总览');
  for (const [asked, section] of [[null, ''], ['start', ''], ['match', 'match'], [' FAQ ', 'faq'], ['feedback', ''], ['没有的', ''], ['toString', '']] as const) assert.equal(at(asked).section, section, String(asked));
  for (const id of ['faq-login-safety', 'faq-mobile-bind', 'faq-slang', 'faq-no-reply', 'faq-noat', 'faq-join']) assert.ok(asked.some((faq) => faq.id === at(null, `#${id}`).item), `#${id} 找不到了`);
  assert.deepEqual(at('match', '#faq-没有了的'), { section: 'faq', all: false, item: '' }, '问题删掉了，也去常见问题');
  assert.equal(at('match', '#cmd-没有了的').section, 'match');

  // 开头那一页：八句都有指令对得上，右边照着发的几句教程里都有。
  assert.equal(g.quickOf(all, true).length, 8, '常用的几句少了');
  const credit = g.quickOf(all, true).find(({ ask }) => ask.includes('队友'));
  assert.deepEqual(g.sendOf(credit!.command.command), { text: '趴信誉 ', then: 'uid' }, '问的是队友，不能复制成查自己的');
  for (const line of [g.BIND, '/战绩', '趴手牌', g.LOGIN, g.HELP]) {
    const name = g.sendOf(line).text;
    assert.ok(categories.some(({ commands }) => commands.some((command) => g.namesOf(command.command).includes(name))), `教程里没有 ${name}`);
  }

  // 找：最对得上的在最前面，开头那一页自己写的问法、平常的说法都找得到。
  const first = (query: string) => g.findCommands(all, query)[0]?.id;
  assert.deepEqual(['/帮助', '登录', '登陆', '黑话', '好友', 'mod', '趴mod', '模组'].map(first), ['help-cmds', 'login', 'login', 'fenjue', 'friends', 'mod-search', 'mod-search', 'mod-search']);
  assert.deepEqual(['队友', '跑路', '掉线', '中途离开', '组队', '趴开车', '好友上线'].map((word) => g.findCommands(all, word).some(({ id }) => id === (word === '好友上线' ? 'stalk-add' : ['组队', '趴开车'].includes(word) ? 'fleet' : 'credit'))), Array(7).fill(true));
  for (const word of ['没反应', '没有反应', '没回复', '没有回应']) assert.equal(g.findFaqs(asked, word)[0]?.id, faqs[0].id, word);
  for (const word of ['加群', '拉群', '邀请', '免@', '免 @']) assert.ok(g.findFaqs(asked, word).length, word);
  assert.equal(g.findFaqs(asked, '加群')[0].id, 'faq-join');

  // 群号和下载窗口、页脚那边的一样。
  const contact = text('../shared/contact.ts');
  assert.deepEqual([...contact.matchAll(/value: '(\d+)'/gu)].map(([, value]) => value), qq.map((one) => one.qq), '两处的群号不一样');
  assert.ok(contact.includes(BOT_DISCORD_INVITE));
}

/* -- Bot 反馈迁至许愿反馈：旧链接重定向，Bot 页不再展示反馈格 -- */
assert.equal(g.botFeedbackRedirectOf('?section=feedback'), '/bot-feedback');
assert.equal(g.botFeedbackRedirectOf('?section=FEEDBACK&from=qq'), '/bot-feedback?from=qq');
assert.equal(g.botFeedbackRedirectOf('?section=faq'), null);
assert.equal(g.botFeedbackRedirectOf('?section=match'), null);
assert.equal(g.botFeedbackRedirectOf(''), null);
{
  const botPageSrc = text('../xs/web/bot/BotPage.tsx');
  assert.ok(!botPageSrc.includes("id: 'feedback'"), 'BotPage 不再列出问题反馈格');
  assert.ok(!botPageSrc.includes('<Board'), 'BotPage 不再直接渲染 Bot 反馈板');
  assert.ok(botPageSrc.includes('botFeedbackRedirectOf'), 'BotPage 保留 ?section=feedback 客户端兜底重定向');
  const guideSrc = text('../xs/web/bot/Guide.tsx');
  assert.ok(guideSrc.includes('to="/bot-feedback"') && !guideSrc.includes('section=feedback'), 'Bot FAQ 底部反馈链接指向 /bot-feedback');
}

/* -- 问题反馈 -- */
const counts = { all: 13, open: 5, investigating: 0, resolved: 8, closed: 0 };
assert.deepEqual(f.filtersOf(counts, '').map(({ id, count }) => [id, count]), [['', 13], ['open', 5], ['resolved', 8]], '没有的那几步不列');
assert.deepEqual(f.filtersOf(counts, 'closed').map(({ id }) => id), ['', 'open', 'resolved', 'closed'], '正在看的那一步没有了也留着');
assert.equal(f.leadOf(counts, true), '已经收到 13 条，解决了 8 条。不登录也能写，处理的结果会写在这里。');
for (const empty of [undefined, { all: 0 }]) assert.equal(f.leadOf(empty, true), '不登录也能写，处理的结果会写在这里。', '没读到、一条都没有的时候不写数字');
assert.equal(f.statusName('不认识的' as never, true), '待处理');
assert.equal(f.kindName('不认识的' as never, true), '其他');
assert.deepEqual([f.voteName('bug', true), f.voteName('suggestion', true)], ['我也遇到', '我也想要']);

const draft = { ...f.EMPTY, title: '两字', detail: '不到六字' };
assert.deepEqual(Object.keys(f.troublesOf(f.EMPTY, true)).sort(), ['detail', 'title'], '只有标题和经过是必填的');
assert.deepEqual(Object.keys(f.troublesOf(draft, true)).sort(), ['detail', 'title']);
assert.deepEqual(f.troublesOf({ ...draft, title: '三个字', detail: '正好六个字呀' }, true), {});
assert.deepEqual(Object.keys(f.troublesOf({ ...draft, title: '长'.repeat(81), detail: '长'.repeat(1501), contact: '长'.repeat(65), commandRef: '长'.repeat(49) }, true)).length, 4);
assert.deepEqual([f.LIMITS.title.most, f.LIMITS.commandRef.most, f.LIMITS.detail.most, f.LIMITS.contact.most, f.NAME_MOST], [80, 48, 1500, 64, 24], '服务器按这几个长度收');

assert.deepEqual([0, 1, 10, 11, 25].map((total) => f.pagesOf({ total, pageSize: 10 })), [1, 1, 1, 2, 3]);
assert.equal(f.pagesOf({ total: 25, pageSize: 0 }), 3, '服务器没有写一页几条的，按这一页自己的算');
const list = { items: [{ id: 'a', upvotes: 1 }, { id: 'b', upvotes: 2 }], total: 2, counts, page: 1, pageSize: 10, hasMore: false } as never;
assert.deepEqual(f.swapped(list, 'b', { upvotes: 3 }).items.map(({ upvotes }) => upvotes), [1, 3]);

console.log(`[OK] Bot 页：指令怎么拆、复制什么、旧链接去哪、怎么找，问题反馈（查了 ${guides.length} 份教程）`);
