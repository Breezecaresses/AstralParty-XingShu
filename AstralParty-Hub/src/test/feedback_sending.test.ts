/**
 * 写反馈：草稿归谁、提交到哪一步了、没有等到答复怎么办、写好的记在谁名下。
 * 请求都在这里答，不联网。
 */
import assert from 'node:assert/strict';

const rows = new Map<string, string>();
const localStorage = {
  getItem: (key: string) => rows.get(key) ?? null,
  setItem: (key: string, value: string) => void rows.set(key, value),
  removeItem: (key: string) => void rows.delete(key),
};
Object.defineProperty(globalThis, 'localStorage', { value: localStorage });
Object.defineProperty(globalThis, 'window', { value: Object.assign(new EventTarget(), { localStorage, setTimeout: () => 0 }) });

/** 要过多久才算等不到，记下来，不真的等。 */
const limits: number[] = [];
const late: AbortController[] = [];
AbortSignal.timeout = (ms: number) => {
  const control = new AbortController();
  limits.push(ms);
  late.push(control);
  return control.signal;
};

const api = await import('../shared/platformAccountClient.ts');
const { claimed, dropDraft, EMPTY_KEPT, keepDraft, meNow, openDraft, pick, readDraft, sees } = await import('../xs/feedback/draft.ts');
const { EMPTY_FEEDBACK } = await import('../xs/feedback/facts.ts');
const { hushFailed, hushSent, sendFeedback, sendingNow } = await import('../xs/feedback/sending.ts');
const { claimMine, readMine, takeMine } = await import('../xs/feedback/useMine.ts');
const { feedbackDesk } = await import('../xs/launcher/feedback/feedbackDesk.ts');

type Item = Parameters<typeof takeMine>[1][number];
type Kept = Parameters<typeof keepDraft>[0];
const itemOf = (id: string, more: Record<string, unknown> = {}) => ({
  id, title: '手牌监视挡住按钮', detail: '打开以后挡住了结束按钮', kind: 'bug', platform: 'pc', status: 'open', repliedAt: 0,
  createdAt: Date.now() / 1000, canDelete: true, canManage: false, authorUid: null, ...more,
}) as Item;

let users: Record<string, { id: string; uid: number } | undefined> = {};
/** 提交时怎么答；清单里有什么，空的就是清单也没有读到。 */
let post: (signal?: AbortSignal | null) => Promise<Response> = async () => Response.json({ ok: true, item: itemOf('a') });
let list: Item[] | null = [];
const calls: string[] = [];
globalThis.fetch = async (path, options) => {
  const { pathname } = new URL(String(path), 'https://fixture.invalid');
  const method = options?.method ?? 'GET';
  calls.push(`${method} ${pathname}`);
  if (pathname === '/api/platform/login') {
    const { username } = JSON.parse(String(options?.body));
    return Response.json({ token: `mock-${username}`, user: { id: username, uid: 1, username } });
  }
  if (pathname === '/api/platform/logout') return Response.json({});
  if (pathname === '/api/platform/me') {
    const user = users[new Headers(options?.headers).get('Authorization') ?? ''];
    return user ? Response.json({ user, gameBindings: [] }) : Response.json({ error: '坏了' }, { status: 500 });
  }
  if (method === 'POST') return post(options?.signal);
  if (!list) throw new TypeError('Failed to fetch');
  return Response.json({ items: list, total: list.length, counts: {}, page: 1, pageSize: 10, hasMore: false });
};
const login = (username: string) => api.loginPlatformAccount({ username, password: 'synthetic-only', rememberLogin: false });
const words = { ...EMPTY_FEEDBACK, title: '手牌监视挡住按钮', detail: '打开以后挡住了结束按钮' };
const report = { kind: words.kind, platform: words.platform, title: words.title, detail: words.detail };
const kept = (more: Partial<Kept> = {}): Kept => ({ ...EMPTY_KEPT, draft: words, ...more });
const said = () => [sendingNow().at, Boolean(sendingNow().unsure)];

await api.refreshPlatformAccount();

// 1. 草稿归谁：只有计算的部分
{
  const guest = { guest: true, id: '', login: 1 };
  const a = { guest: false, id: 'a', login: 2 };
  const b = { guest: false, id: 'b', login: 3 };
  const unread = { guest: false, id: '', login: 4 };
  const his = { owner: a, guest: false };
  assert.equal(sees({ owner: null, guest: true }, guest), 'yes');
  assert.equal(sees({ owner: null, guest: true }, b), 'yes', '没有登录时写的，归第一个登录的人');
  assert.equal(sees(his, { ...a, login: 9 }), 'yes', '重新登录的还是他，接着写');
  assert.equal(sees(his, guest), 'wait', '不知道是不是自己退出的，没有登录的人看不到，也不清');
  assert.equal(sees({ ...his, guest: true }, guest), 'yes', '写着写着登录过期的，还能接着写');
  assert.equal(sees(his, unread), 'wait', '登录了、账号没有读到，先不给看，也不清');
  assert.equal(sees({ ...his, guest: true }, unread), 'wait', '过期过的也一样');
  assert.equal(sees(his, b), 'never', '换成另一个账号就清空');
  assert.equal(sees({ owner: unread, guest: false }, { ...unread, id: 'a' }), 'yes', '同一次登录里账号读到了');
  assert.equal(sees({ owner: unread, guest: false }, { ...unread, login: 5 }), 'never', '两次都没有读到，再也分不清是谁的');

  const free = claimed(kept(), a);
  assert.deepEqual([free.draft, free.owner, free.guest], [words, a, false]);
  assert.equal(sees(free, b), 'never', '归了第一个人，第二个账号看不到');
  assert.deepEqual(claimed(kept({ owner: a }), unread), kept({ owner: a, guest: false }), '不知道是谁的人来过，再退出也看不到');
  const blank = kept({ draft: EMPTY_FEEDBACK });
  assert.equal(pick([blank, free], a), free, '写了字的在前');
  assert.equal(pick([blank, free], b), blank);
  assert.equal(pick([free], b), EMPTY_KEPT);
}

// 2. 草稿：标题和说明都空着的不留；表单没有开着时换了账号也算
{
  keepDraft(kept({ draft: { ...EMPTY_FEEDBACK, targetModId: 'system.runtime', contact: '123' } }));
  assert.equal(readDraft(), EMPTY_KEPT, '只有带来的“哪里有问题”，不算写过');
  keepDraft(kept({ nick: '小明' }));
  await login('a');
  assert.deepEqual([readDraft().draft, readDraft().nick], [words, '小明']);
  await login('b');
  assert.equal(readDraft(), EMPTY_KEPT);
  keepDraft(kept({ owner: meNow(), guest: false }));
  dropDraft({ ...words, title: '别的' });
  assert.equal(readDraft().draft, words, '提交的不是这一份，不动');
  await api.logoutPlatformAccount();
  assert.equal(readDraft(), EMPTY_KEPT, '关掉以后才退出的，没有登录的人看不到');

  // 没有登录的人另写一份，盖不掉原来那份；登录回来，先接着写屏幕上的。
  const other = { ...words, title: '另写的一份' };
  keepDraft(kept({ draft: other }));
  await login('b');
  assert.equal(readDraft().draft, other);
  dropDraft(other);
  assert.equal(readDraft().draft, words, '原来那份还在');

  // 表单开着时登录没有了，接着写；关掉再打开也在。
  const close = openDraft();
  await api.logoutPlatformAccount();
  assert.equal(readDraft().draft, words);
  close();
  assert.equal(readDraft().draft, words);
  await login('a');
  assert.equal(readDraft(), EMPTY_KEPT, '第二个账号看不到');
  await api.logoutPlatformAccount();
  await login('b');
  assert.equal(readDraft(), EMPTY_KEPT, '第二个账号来过，就清掉了');
  await api.logoutPlatformAccount();
}

// 2.1 在别的标签页里登录：先知道登录了，再知道是谁
{
  /** 换成这个凭据。返回读到账号以前，草稿能不能看到。 */
  const elsewhere = async (token: string) => {
    if (token) rows.set('xingshu.platform.token', token);
    else {
      rows.delete('xingshu.platform.token');
      rows.delete('xingshu.platform.temporaryLogin');
    }
    let early: unknown;
    const off = api.subscribePlatformAccount(() => { if (token && !api.getPlatformAccountSnapshot().user) early ??= readDraft(); });
    window.dispatchEvent(Object.assign(new Event('storage'), { key: 'xingshu.platform.token' }));
    await api.refreshPlatformAccount();
    off();
    return early;
  };
  users = { 'Bearer mock-a': { id: 'a', uid: 1 }, 'Bearer mock-b': { id: 'b', uid: 2 } };
  for (const next of ['mock-a', 'mock-b']) {
    await login('a');
    keepDraft(kept({ owner: meNow(), guest: false, draft: { ...words, contact: '123' } }));
    const close = openDraft();
    await elsewhere('');
    assert.equal(readDraft().draft.contact, '123');
    assert.equal(await elsewhere(next), EMPTY_KEPT, '账号没有读到，先不给看');
    assert.equal(readDraft().draft.contact, next === 'mock-a' ? '123' : '', '读到了：是他就还给他，不是就清掉');
    close();
    keepDraft(EMPTY_KEPT);
  }
  // 一直没有读到就退出了：可能是另一个人，没有登录的人也不能看。
  await login('a');
  keepDraft(kept({ owner: meNow(), guest: false }));
  users = {};
  const close = openDraft();
  assert.equal(await elsewhere('mock-b'), EMPTY_KEPT);
  assert.equal(readDraft(), EMPTY_KEPT);
  await elsewhere('');
  assert.equal(readDraft(), EMPTY_KEPT);
  close();
  await login('a');
  assert.equal(readDraft().draft, words, '他自己登录回来还在');
  keepDraft(EMPTY_KEPT);
  await api.logoutPlatformAccount();
}

// 3. 提交好了：记下来，草稿不留；忙着时不再交一次；面板关掉再打开，看得到到了哪一步
{
  let answer = (_: Response) => {};
  post = () => new Promise((done) => { answer = done; });
  keepDraft(kept());
  limits.length = 0;
  feedbackDesk.open({ platform: 'pc' });
  const first = sendFeedback(report, words);
  assert.deepEqual(said(), ['busy', false]);
  assert.deepEqual(limits, [20_000], '只等二十秒');
  feedbackDesk.close();
  await sendFeedback(report, words);
  assert.equal(calls.filter((one) => one.startsWith('POST /api/workshop')).length, 1);
  assert.deepEqual(said(), ['busy', false], '关掉面板，还是正在提交');
  answer(Response.json({ ok: true, item: itemOf('one') }));
  await first;
  assert.deepEqual(readMine('guest').map(({ id }) => id), ['one'], '面板关着也记下来');
  assert.equal(readDraft(), EMPTY_KEPT);
  feedbackDesk.open();
  assert.deepEqual(said(), ['sent', false], '重新打开看得到');
  feedbackDesk.close();
  assert.deepEqual(said(), ['none', false], '看过了就不再说');
}

// 4. 服务器拒绝了：照原来说，不去找，草稿还在
{
  post = async () => Response.json({ error: '标题不合适' }, { status: 400 });
  keepDraft(kept());
  calls.length = 0;
  await sendFeedback(report, words);
  assert.deepEqual(said(), ['failed', false]);
  assert.equal((sendingNow().reason as Error).message, '标题不合适');
  assert.deepEqual(calls, ['POST /api/workshop/feedback']);
  assert.equal(readDraft().draft, words);
  feedbackDesk.open();
  feedbackDesk.close();
  assert.equal(sendingNow().at, 'failed', '草稿还在，没有成功也还要说');
  hushSent();
  assert.equal(sendingNow().at, 'failed');
  assert.equal(hushFailed(), false, '明确没有收下的，不用重读清单');
  assert.equal(sendingNow().at, 'none');
}

// 4.1 登录了交的：登录过期的，表单关着也还能接着写；自己退出的，不再说没有成功
{
  await login('a');
  keepDraft(kept({ owner: meNow(), guest: false }));
  post = async () => Response.json({ error: 'x' }, { status: 401 });
  await sendFeedback(report, words);
  assert.equal(meNow().guest, true);
  assert.deepEqual(said(), ['failed', false]);
  assert.equal(readDraft().draft, words, '点“接着写”不是空的');
  await login('a');
  assert.deepEqual([sendingNow().at, readDraft().draft], ['none', words], '登录回来了，不再说登录已过期');

  post = async () => Response.json({ error: '坏了' }, { status: 500 });
  await sendFeedback(report, words);
  assert.equal(sendingNow().at, 'failed');
  await api.logoutPlatformAccount();
  assert.deepEqual([sendingNow().at, readDraft()], ['none', EMPTY_KEPT]);
  await login('a');
  assert.equal(readDraft().draft, words);

  // 提交的途中自己退出。
  let answer = (_: Response) => {};
  post = () => new Promise((done) => { answer = done; });
  const sending = sendFeedback(report, words);
  await api.logoutPlatformAccount();
  answer(Response.json({ error: 'x' }, { status: 500 }));
  await sending;
  assert.deepEqual([sendingNow().at, readDraft()], ['none', EMPTY_KEPT]);
  await login('b');
  await api.logoutPlatformAccount();
}

// 5. 没有等到答复：先去找，找到就当成功；找不到、也没有读到，就说说不准
{
  const lost = async () => { throw new TypeError('Failed to fetch'); };
  post = lost;
  list = [itemOf('别人的', { canDelete: false }), itemOf('two')];
  limits.length = 0;
  await sendFeedback(report, words);
  assert.deepEqual(said(), ['sent', false]);
  assert.equal(readMine('guest')[0].id, 'two');
  assert.deepEqual(limits, [20_000, 8000], '去找也只等一会儿');
  for (const found of [[itemOf('别人的', { canDelete: false })], null]) {
    list = found;
    keepDraft(kept());
    await sendFeedback(report, words);
    assert.deepEqual(said(), ['failed', true]);
    assert.equal(readDraft().draft, words);
  }
  assert.equal(readMine('guest').length, 2, '没有认错');

  // 一直没有答复。
  list = [];
  post = (signal) => new Promise((_, fail) => signal?.addEventListener('abort', () => fail(signal.reason)));
  late.length = 0;
  const waiting = sendFeedback(report, words);
  late[0].abort(new DOMException('', 'TimeoutError'));
  await waiting;
  assert.deepEqual(said(), ['failed', true]);
  assert.equal(hushFailed(), true, '说不准的，回到清单要重读');
  assert.equal(hushFailed(), false, '只重读一次');
}

// 6. 登录了、账号没有读到时写的：读到以后记到他名下；换了登录的不归给别人
{
  post = async () => Response.json({ ok: true, item: itemOf('late') });
  rows.set('xingshu.platform.token', 'mock-c');
  await api.refreshPlatformAccount();
  const { token, user } = api.getPlatformAccountSnapshot();
  assert.deepEqual([Boolean(token), user], [true, null]);
  assert.equal(meNow().guest, false, '有登录凭据，不算没有登录');
  await sendFeedback(report, words);
  assert.equal(sendingNow().at, 'sent');
  assert.equal(readMine('guest').length, 2, '没有记到没有登录的那一份里');
  const { login: used } = meNow();
  claimMine('c', used);
  assert.deepEqual(readMine('c').map(({ id }) => id), ['late']);
  claimMine('c', used);
  assert.equal(readMine('c').length, 1);

  await sendFeedback(report, words);
  await login('d');
  assert.notEqual(meNow().login, used, '换一次登录就变');
  claimMine('d', meNow().login);
  assert.deepEqual(readMine('d'), []);
  assert.equal(JSON.stringify([...rows.values()].filter((value) => value.includes('late'))).includes('mock-'), false, '登录凭据不跟着存下来');
}

// 7. 提交的途中换成另一个账号：结果不说给他听
{
  let answer = (_: Response) => {};
  post = () => new Promise((done) => { answer = done; });
  const sending = sendFeedback(report, words);
  await login('e');
  assert.equal(sendingNow().at, 'none');
  answer(Response.json({ ok: true, item: itemOf('d-one') }));
  await sending;
  assert.equal(sendingNow().at, 'none');
  assert.deepEqual(readMine('e'), []);
}

console.log('feedback sending: ok');
