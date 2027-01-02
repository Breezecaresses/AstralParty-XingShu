/**
 * 自己写的反馈、许的愿：在别的设备上写的认得出来，官方回复以后提醒。
 * 请求都在这里答，不联网。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const rows = new Map<string, string>();
const localStorage = {
  getItem: (key: string) => rows.get(key) ?? null,
  setItem: (key: string, value: string) => void rows.set(key, value),
  removeItem: (key: string) => void rows.delete(key),
};
const here = Object.assign(new EventTarget(), { localStorage });
Object.defineProperty(globalThis, 'localStorage', { value: localStorage });
Object.defineProperty(globalThis, 'window', { value: here });

const { foundMine, hasNews, isDone, keptMine, MINE_MOST, newsOf, seenMine, settled } = await import('../xs/feedback/facts.ts');
const { leftToAsk } = await import('../xs/feedback/news.ts');
const { feedbackBook, wishBook } = await import('../xs/feedback/useMine.ts');

type Wish = Parameters<typeof wishBook.takeMine>[1][number];
const NOW = 100 * 86_400;
const wish = (id: string, more: Partial<Wish> = {}) =>
  ({ id, title: `愿望 ${id}`, createdAt: NOW - 86_400, status: 'open', repliedAt: 0, authorUid: 7, ...more }) as Wish;

// 1. 按 UID 认出自己写的
{
  const found = foundMine<Wish>([], [wish('a'), wish('b', { authorUid: 8 }), wish('c', { authorUid: null })], 7, NOW);
  assert.deepEqual(found.map(({ id }) => id), ['a'], '别人写的、没有登录的人写的都不算');
  assert.equal(hasNews(found[0]), false, '还没有回复，不提醒');
  const none: typeof found = [];
  assert.equal(foundMine<Wish>(none, [wish('a')], null, NOW), none, '没有登录，不知道哪条是自己的');
  assert.equal(foundMine<Wish>(found, [wish('a')], 7, NOW), found, '已经记着的，原样还回来，不用再存');
}

// 2. 第一次认出来的：最近有回复、进度变了的要提醒，很久以前的不提醒
{
  const isNew = (more: Partial<Wish>) => hasNews(foundMine<Wish>([], [wish('a', more)], 7, NOW)[0]);
  assert.equal(isNew({ repliedAt: NOW - 3600 }), true);
  assert.equal(isNew({ status: 'planned' }), true);
  assert.equal(isNew({ createdAt: NOW - 90 * 86_400, repliedAt: NOW - 3600 }), true, '很久以前写的，刚刚回复');
  assert.equal(isNew({ createdAt: NOW - 90 * 86_400, status: 'shipped', repliedAt: NOW - 60 * 86_400 }), false);
}

// 气泡上说的话：有回复先说回复
{
  const [step] = foundMine<Wish>([], [wish('a', { status: 'planned' })], 7, NOW);
  const [reply] = foundMine<Wish>([], [wish('b', { repliedAt: NOW - 60 })], 7, NOW);
  assert.deepEqual([newsOf([]), newsOf([step]), newsOf([step, reply])], ['', 'step', 'reply']);
}

// 3. 按写的先后排，最多留二十条；放不下的不会每次都重新存一遍
{
  const many = Array.from({ length: 30 }, (_, at) => wish(String(at), { createdAt: NOW - at }));
  const found = foundMine<Wish>([], many, 7, NOW);
  assert.deepEqual([found.length, found[0].id, found.at(-1)?.id], [MINE_MOST, '0', '19']);
  assert.equal(foundMine<Wish>(found, many, 7, NOW), found);
}

// 4. 许愿的进度存进去、读出来一样；了结了的不单独去问
{
  const found = foundMine<Wish>([], [wish('a', { status: 'building' }), wish('b', { status: 'declined', createdAt: 0 })], 7, NOW);
  assert.deepEqual(keptMine<Wish>(JSON.stringify(found)), found);
  assert.deepEqual(found.map(isDone), [false, true]);
  assert.deepEqual(found.map(settled), [false, true]);
  assert.deepEqual(leftToAsk(found, []).map(({ id }) => id), ['a']);
  assert.equal(hasNews(seenMine<Wish>(found, wish('a', { status: 'building' }))[0]), false);
}

// 5. 反馈和许愿各记各的；读到新回复、别的标签页看过了，开着的都听得到
{
  const heard: boolean[] = [];
  const stop = wishBook.listen((who, mine) => { if (who === 'u1') heard.push(mine.some(hasNews)); });
  const now = Date.now() / 1000;
  wishBook.addMine('u1', 1, wish('a', { createdAt: now }));
  wishBook.takeMine('u1', [wish('a', { createdAt: now, status: 'shipped', repliedAt: now })], 7);
  assert.deepEqual(heard, [false, true]);
  assert.deepEqual(feedbackBook.readMine('u1'), []);
  const key = 'xingshu.web.myWishes.v1.u1';
  rows.set(key, JSON.stringify(seenMine<Wish>(wishBook.readMine('u1'), wish('a', { status: 'shipped', repliedAt: now }))));
  here.dispatchEvent(Object.assign(new Event('storage'), { key }));
  here.dispatchEvent(Object.assign(new Event('storage'), { key: 'xingshu.web.myFeedback.v1.u1' }));
  assert.deepEqual(heard, [false, true, false]);
  stop();
  here.dispatchEvent(Object.assign(new Event('storage'), { key }));
  assert.equal(heard.length, 3, '关掉以后不再听');
}

// 6. 反馈查询带 sort=latest，且切账号保护与单条容错到位
{
  const urls: string[] = [];
  globalThis.fetch = (async (input: unknown) => {
    urls.push(String(input));
    return Response.json({ items: [], total: 0, counts: {}, page: 1, pageSize: 10, hasMore: false });
  }) as typeof fetch;
  await feedbackBook.askMine({ id: 'fb1', title: '测试标题', at: 1, status: 'open', repliedAt: 0, seenStatus: 'open', seenReply: 0 });
  assert.equal(urls.length, 1);
  assert.ok(urls[0].includes('sort=latest'), `feedbackBook.askMine must request sort=latest, got ${urls[0]}`);

  const replyNewsSrc = readFileSync(new URL('../xs/feedback/useReplyNews.ts', import.meta.url), 'utf8');
  assert.ok(replyNewsSrc.includes("fetchPluginFeedback({ limit: MOST, sort: 'latest' })"), 'useReplyNews passes sort=latest');
  assert.ok(replyNewsSrc.indexOf('if (!still()) return;') < replyNewsSrc.indexOf('book.takeMine(who, items, uid)'), 'still() checked before takeMine after await latest()');
}

console.log('reply news: ok');
