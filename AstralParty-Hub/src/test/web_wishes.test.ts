import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { feedbackSearch, readFeedbackSeed } from '../shared/feedbackLink.ts';
import { placeOf } from '../xs/web/placeOf.ts';
import {
  alikeQueries,
  EMPTY_FEEDBACK,
  fbLeadOf,
  fbTroublesOf,
  fits,
  freshItem,
  hasNews,
  justSent,
  keptMine,
  mayHaveSent,
  mergedMine,
  MINE_MOST,
  pagesOf,
  seeded,
  seenMine,
  settled,
  whoOf,
  withMine,
} from '../xs/feedback/facts.ts';
import { EMPTY_WISH, wishCategoryName, wishesTabOf, wishLeadOf, wishStatusName, wishTroublesOf } from '../xs/web/wishes/facts.ts';

// 1. Wish validation
{
  const errs = wishTroublesOf(EMPTY_WISH, true);
  assert.ok(errs.title, '空标题应当报错');
  assert.ok(errs.detail, '空说明应当报错');

  const ok = wishTroublesOf(
    {
      category: 'tool',
      platform: 'both',
      title: '合作模式一键标点路线',
      detail: '希望能直接在棋盘上右键给队友标记推荐路线与安全格。',
      referenceNote: '手牌监视同款风格',
    },
    true,
  );
  assert.deepEqual(ok, {});
}

// 2. Plugin feedback validation
{
  const errs = fbTroublesOf(EMPTY_FEEDBACK, true);
  assert.ok(errs.title);
  assert.ok(errs.detail);

  const ok = fbTroublesOf(
    {
      kind: 'crash',
      platform: 'android',
      targetModId: 'xingshu.launcher.hand-monitor',
      targetModName: '手牌监视',
      appVersion: 'v0.3.4 / preview8.98',
      title: '安卓切后台回来手牌窗口错位',
      detail: '从微信切回游戏后右侧手牌栏偏移到屏幕外半截。',
      contact: '',
    },
    true,
  );
  assert.deepEqual(ok, {});
}

// 3. Lead summaries, labels, and pagination
assert.equal(wishCategoryName('skin', true), '皮肤');
assert.equal(wishStatusName('shipped', true), '已实装');
assert.ok(wishLeadOf({ all: 12, planned: 2, building: 1, shipped: 3 }, true).includes('12'));
assert.ok(fbLeadOf({ all: 8, open: 3, investigating: 1, resolved: 4 }, true).includes('4'));
assert.equal(pagesOf(0, 15), 1);
assert.equal(pagesOf(16, 15), 2);

// 4. 从启动器带来的：写进地址、读回来是一样的；乱写的当作没写
{
  const seed = { mod: 'system.launcher', kind: 'crash', platform: 'pc', version: 'v0.3.10 / r9.06 & 国服' } as const;
  const params = new URLSearchParams(feedbackSearch(seed));
  assert.equal(params.get('write'), '1');
  assert.deepEqual(readFeedbackSeed(params), seed);
  const none = { mod: undefined, kind: undefined, platform: undefined, version: undefined };
  assert.deepEqual(readFeedbackSeed(new URLSearchParams()), none);
  assert.deepEqual(readFeedbackSeed(new URLSearchParams({ mod: '  ', kind: 'toString', on: 'PC', v: '\u0000\n ' })), none);
  assert.deepEqual(readFeedbackSeed(new URLSearchParams({ mod: 'x'.repeat(121) })), none, '长到不像编号的不要');
  assert.equal(readFeedbackSeed(new URLSearchParams({ v: `v1\n${'9'.repeat(80)}` })).version?.length, 48);
  assert.equal(readFeedbackSeed(new URLSearchParams({ v: 'v1\u0007r2' })).version, 'v1 r2');
}

// 5. 带来的填进草稿：空着的才填，自己写过、选过的不动
{
  const seed = { mod: 'system.launcher', kind: 'crash', platform: 'android', version: 'v0.3.10' } as const;
  const filled = seeded(EMPTY_FEEDBACK, seed, '星枢启动器');
  assert.deepEqual(filled, { ...EMPTY_FEEDBACK, targetModId: 'system.launcher', targetModName: '星枢启动器', kind: 'crash', platform: 'android', appVersion: 'v0.3.10' });
  const half = { ...EMPTY_FEEDBACK, kind: 'ux', platform: 'web', targetModId: 'a', targetModName: '甲', appVersion: 'v0.1', title: '写到一半' } as const;
  assert.deepEqual(seeded(half, seed, '星枢启动器', true), half);
  assert.deepEqual(seeded(half, {}, '', true), half);
  assert.equal(seeded(half, seed, '').appVersion, 'v0.3.10', '版本没有自己改过，就换成新读到的');
  assert.equal(seeded({ ...half, appVersion: '' }, seed, '', true).appVersion, '', '自己删掉的不再填回来');
}

// 6. 找相似的：先整句，再用标点隔开的最长一段
assert.deepEqual(alikeQueries(' 闪退 '), [], '不到三个字不找');
assert.deepEqual(alikeQueries(' 手牌监视挡住了 '), ['手牌监视挡住了']);
assert.deepEqual(alikeQueries('闪退！打开手牌监视以后，没有报错'), ['闪退！打开手牌监视以后，没有报错', '打开手牌监视以后']);
assert.deepEqual(alikeQueries('手牌监视 挡住了'), ['手牌监视 挡住了', '手牌监视']);
assert.deepEqual(alikeQueries('Hand monitor overlaps, badly'), ['Hand monitor overlaps, badly', 'Hand monitor overlaps'], '英文不按空格拆');
assert.deepEqual(alikeQueries('闪退。。'), ['闪退。。'], '隔开以后太短的不用');
assert.deepEqual(alikeQueries('？！。…'), ['？！。…']);

// 7. 我提交的：记下、换上新的、有没有新动静
{
  const item = (id: string, more = {}) => ({ id, title: `第 ${id} 条`, createdAt: 100, status: 'open', repliedAt: 0, ...more }) as Parameters<typeof withMine>[1];
  let list = withMine([], item('a'));
  assert.deepEqual(list, [{ id: 'a', title: '第 a 条', at: 100, status: 'open', repliedAt: 0, seenStatus: 'open', seenReply: 0 }]);
  assert.equal(hasNews(list[0]), false, '刚写好的没有新动静');
  list = withMine(list, item('b'));
  assert.deepEqual(withMine(list, item('a')).map(({ id }) => id), ['a', 'b'], '同一条不记两遍');

  assert.equal(mergedMine(list, [item('a'), item('别人的', { status: 'closed' })]), list, '什么都没变，不用再存');
  const moved = mergedMine(list, [item('a', { status: 'investigating' }), item('b', { repliedAt: 200 })]);
  assert.deepEqual(moved.map(hasNews), [true, true], '进度变了、有新回复，都算');
  const newA = item('a', { status: 'investigating' });
  assert.equal(seenMine(moved, item('a')), moved, '看的是旧内容，不算看过');
  const seen = seenMine(moved, newA);
  assert.deepEqual(seen.map(({ id, status }) => [id, status]), [['b', 'open'], ['a', 'investigating']]);
  assert.deepEqual(seen.map(hasNews), [true, false]);
  assert.equal(seenMine(seen, newA), seen, '看过的不用再存');
  const cleared = mergedMine(seenMine(moved, item('b', { repliedAt: 200 })), [item('b')]);
  assert.equal(hasNews(cleared[0]), false, '回复撤掉了，不算新回复');

  // 存进去、读出来是一样的；存坏了的不要，也不会出错。
  assert.deepEqual(keptMine(JSON.stringify(moved)), moved);
  for (const bad of [null, '', '{', '{}', '"a"', 'null', '[null, 1, {"id":""}, {"id":"a"}]']) assert.deepEqual(keptMine(bad), [], String(bad));
  assert.deepEqual(keptMine('[{"id":"a","title":"甲","status":"没有的","at":"昨天"},{"id":"a","title":"乙"}]'), [{ id: 'a', title: '甲', at: 0, status: 'open', repliedAt: 0, seenStatus: 'open', seenReply: 0 }]);

  // 手上的内容旧了就不用，几份里挑一份不旧的；都旧了是空的。
  const full = (id: string, more = {}) => item(id, more) as Parameters<typeof freshItem>[1];
  const [mineA] = mergedMine([seen[1]], [item('a', { status: 'resolved', repliedAt: 9 })]);
  const [old, fresh] = [full('a'), full('a', { status: 'resolved', repliedAt: 9 })];
  assert.equal(freshItem(mineA, old, undefined, fresh), fresh);
  assert.equal(freshItem(mineA, old, null), null);
  // 服务器多了一种进度、时间是空的：记下来、再读出来，还是对得上，不会一直重新去问。
  const odd = item('z', { status: '以后多出来的', repliedAt: null });
  assert.equal(fits(odd, withMine([], odd)[0]), true);
  assert.equal(fits(odd, keptMine(JSON.stringify(withMine([], odd)))[0]), true);
  assert.equal(mergedMine(withMine([], odd), [odd]).length, 1);
  // 了结了、看过了的才不用再问。
  assert.equal(settled(mineA), false, '了结了，但还没有看过');
  assert.equal(settled(seenMine([mineA], fresh!)[0]), true);
  assert.equal(settled(list[0]), false);

  let many = list;
  for (let i = 0; i < 30; i += 1) many = withMine(many, item(String(i)));
  assert.deepEqual([many.length, many[0].id], [MINE_MOST, '29'], '最多留二十条，旧的先去掉');
}

// 8. 记在谁名下：还不知道是谁时不能当成没有登录
{
  const user = { id: 'u1' } as Parameters<typeof whoOf>[0]['user'];
  assert.equal(whoOf({ loaded: false, token: '', user: null }), null);
  assert.equal(whoOf({ loaded: true, token: '', user: null }), 'guest');
  assert.equal(whoOf({ loaded: true, token: 't', user: null }), null, '有登录凭据、账号没有读到');
  assert.equal(whoOf({ loaded: true, token: 't', user }), 'u1');
}

// 9. 提交以后没有等到答复：哪些说不准，哪些是服务器拒绝了
{
  for (const reason of [new Error('暂时无法连接星枢平台服务，请检查网络后重试。'), { status: 504 }, { status: 502 }, { status: 524 }, { answered: 502 }, { answered: 200 }, null]) assert.equal(mayHaveSent(reason), true, JSON.stringify(reason));
  for (const reason of [{ status: 400 }, { status: 401 }, { status: 403 }, { status: 429 }, { status: 500 }, { status: 503 }, { answered: 403 }]) assert.equal(mayHaveSent(reason), false, JSON.stringify(reason));
}

// 10. 从清单里认出自己刚写的：拿不准的一律不认
{
  type Item = Parameters<typeof justSent>[0][number];
  const sent = { title: '手牌监视挡住按钮', detail: '打开以后挡住了结束按钮', kind: 'bug', platform: 'pc' } as const;
  const at = { since: 1000, now: 1025, uid: null };
  const item = (more = {}) => ({ ...sent, id: 'a', createdAt: 1003, canDelete: true, canManage: false, authorUid: null, ...more }) as Item;
  const known = (more = {}, who: Parameters<typeof justSent>[2] = at) => justSent([item(more)], sent, who)?.id;
  assert.equal(known(), 'a');
  assert.equal(known({ title: ' 手牌监视挡住按钮 ' }), 'a', '首尾的空白不算');
  assert.equal(known({ createdAt: 960 }), 'a', '两边的时钟差一点');
  assert.equal(known({ canDelete: false }), undefined, '不归自己管的，是别人写的');
  assert.equal(known({ detail: '别人写的另一件事' }), undefined, '只有标题一样');
  assert.equal(known({ kind: 'crash' }), undefined);
  assert.equal(known({ createdAt: 500 }), undefined, '以前写的');
  assert.equal(known({ createdAt: 9000 }), undefined);
  assert.equal(known({ authorUid: 7 }), undefined, '没有登录，不会有 UID');
  assert.equal(known({ authorUid: 7 }, { ...at, uid: 7 }), 'a');
  assert.equal(known({ authorUid: 8, canManage: true }, { ...at, uid: 7 }), undefined, '管理员谁写的都能删，要对上 UID');
  assert.equal(known({ canManage: true }, { ...at, uid: 7 }), undefined, '没有登录的人写的，管理员也能删');
}

// 11. 许愿反馈三格路由与顶栏高亮：/wishes、/feedback、/bot-feedback
{
  assert.equal(wishesTabOf('/wishes', new URLSearchParams()), 'wishes');
  assert.equal(wishesTabOf('/feedback', new URLSearchParams()), 'feedback');
  assert.equal(wishesTabOf('/wishes', new URLSearchParams('tab=feedback')), 'feedback');
  assert.equal(wishesTabOf('/bot-feedback', new URLSearchParams()), 'bot-feedback');
  assert.equal(wishesTabOf('/wishes', new URLSearchParams('tab=bot-feedback')), 'bot-feedback');
  assert.equal(wishesTabOf('/wishes', new URLSearchParams('tab=BOT-FEEDBACK')), 'bot-feedback');

  assert.equal(placeOf('/wishes'), 'wishes');
  assert.equal(placeOf('/feedback'), 'wishes');
  assert.equal(placeOf('/bot-feedback'), 'wishes', '顶栏“许愿反馈”在 Bot 反馈页保持高亮');
  assert.equal(placeOf('/bot'), 'bot');

  const wishesPageSrc = readFileSync(new URL('../xs/web/wishes/WishesPage.tsx', import.meta.url), 'utf8');
  assert.ok(wishesPageSrc.includes("id: 'bot-feedback'") && wishesPageSrc.includes("to: '/bot-feedback'"), 'WishesPage 必须包含 Bot 反馈格');
  const pluginFbSrc = readFileSync(new URL('../xs/web/wishes/PluginFeedbackBoard.tsx', import.meta.url), 'utf8');
  assert.ok(pluginFbSrc.includes('to="/bot-feedback"') && !pluginFbSrc.includes('section=feedback'), '问题反馈页右侧链接指向 /bot-feedback');
}

console.log('web wishes: ok');
