/**
 * 许愿提交的途中离开：结果还在，不会交两次，成功了记到自己名下。
 * 请求都在这里答，不联网。
 */
import assert from 'node:assert/strict';

const rows = new Map<string, string>();
const storage = {
  getItem: (key: string) => rows.get(key) ?? null,
  setItem: (key: string, value: string) => void rows.set(key, value),
  removeItem: (key: string) => void rows.delete(key),
};
Object.defineProperty(globalThis, 'localStorage', { value: storage });
Object.defineProperty(globalThis, 'sessionStorage', { value: storage });
Object.defineProperty(globalThis, 'window', { value: Object.assign(new EventTarget(), { localStorage: storage, sessionStorage: storage, location: { origin: 'http://localhost' }, setTimeout, clearTimeout }) });

const limits: number[] = [];
const late: AbortController[] = [];
AbortSignal.timeout = (ms: number) => {
  const control = new AbortController();
  limits.push(ms);
  late.push(control);
  return control.signal;
};

let answer: (response: Response) => void = () => {};
let failFetch: (reason: unknown) => void = () => {};
let asked = 0;
globalThis.fetch = ((_input: unknown, init?: RequestInit) => {
  asked += 1;
  return new Promise<Response>((done, fail) => {
    answer = done;
    failFetch = fail;
    init?.signal?.addEventListener('abort', () => fail(init.signal?.reason));
  });
}) as typeof fetch;
const reply = (status: number, body: unknown) => answer(new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } }));

const { sendWish, wishSendingOf, hushWish } = await import('../xs/web/wishes/wishSending.ts');
const { wishBook } = await import('../xs/feedback/useMine.ts');
const wish = { category: 'tool', platform: 'both', title: '显示回合数', detail: '写在左上角就好' } as const;
const item = { id: 'w1', title: wish.title, createdAt: Date.now() / 1000, status: 'open', repliedAt: 0 };

// 1. 还没有交完时再交一次：不发第二个请求
{
  let cleared = 0;
  const first = sendWish(wish, '', 'guest', () => { cleared += 1; });
  assert.equal(wishSendingOf('').at, 'busy');
  await sendWish(wish, '', 'guest', () => { cleared += 1; });
  assert.equal(asked, 1);
  hushWish();
  assert.equal(wishSendingOf('').at, 'busy', '正在交的不能当看过了');
  reply(200, { ok: true, item });
  await first;
  assert.deepEqual([wishSendingOf('').at, cleared], ['sent', 1]);
  assert.deepEqual(wishBook.readMine('guest').map(({ id }) => id), ['w1']);
  hushWish();
  assert.equal(wishSendingOf('').at, 'none');
}

// 2. 没有成功：原因留着，草稿不清；看过了才不写
{
  let cleared = 0;
  const failing = sendWish(wish, 'u1', 'u1', () => { cleared += 1; });
  assert.equal(wishSendingOf('u2').at, 'none', '另一个人看不到');
  reply(500, { error: '坏了' });
  await failing;
  assert.deepEqual([wishSendingOf('u1').at, cleared], ['failed', 0]);
  assert.ok(wishSendingOf('u1').reason);
  hushWish();
  assert.equal(wishSendingOf('u1').at, 'none');
}

// 3. 换了一个人又交了一条，上一个人的结果不盖住他的
{
  const before = sendWish(wish, 'u1', 'u1', () => {});
  const answerBefore = answer;
  const after = sendWish(wish, 'u2', 'u2', () => {});
  answerBefore(new Response(JSON.stringify({ ok: true, item }), { status: 200, headers: { 'content-type': 'application/json' } }));
  await before;
  assert.equal(wishSendingOf('u2').at, 'busy');
  reply(200, { ok: true, item: { ...item, id: 'w2' } });
  await after;
  assert.equal(wishSendingOf('u2').at, 'sent');
  hushWish();
}

// 4. 提交超时不会永久卡在 busy；createModWish 带上 20 秒超时
{
  limits.length = 0;
  late.length = 0;
  const stalled = sendWish(wish, 'u3', 'u3', () => {});
  assert.deepEqual(limits, [20_000], '许愿提交应设置 20 秒超时');
  assert.equal(wishSendingOf('u3').at, 'busy');
  late[0].abort(new DOMException('', 'TimeoutError'));
  await stalled;
  assert.equal(wishSendingOf('u3').at, 'failed', '超时后必须退出 busy');
  hushWish();
  void failFetch;
}

console.log('wish sending: ok');
