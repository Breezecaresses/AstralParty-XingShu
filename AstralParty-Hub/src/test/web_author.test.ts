import assert from 'node:assert/strict';
import { read } from '../xs/web/read.ts';
import { bioOf, factsOf, isMine, joinedOf, nameFrom, titleOf, worksOf } from '../xs/web/author/who.ts';

/* -- 清单里哪些是这位作者的 -- */
const mod = (id: string, author: string, more: Record<string, unknown> = {}) => ({ id, author, downloads: 1, ...more }) as never;
const all = [
  mod('xingshu.launcher.hand-monitor', '星枢官方', { authorKey: '1', authorUid: 1 }),
  mod('xingshu.launcher.game-speed', '星枢官方', { authorKey: '1', authorUid: 1 }),
  mod('xingshu.community.anan', '抚夏不是拂夏', { authorKey: '1', authorUid: 1 }),
  mod('xingshu.community.qipao', 'Foxe（狐e）', { authorKey: 'Foxe（狐e）', authorUid: null }),
  mod('xingshu.community.adi', '阿底', { authorKey: '阿底' }),
  mod('xingshu.community.nobody', ''),
];
const ids = (key: string) => worksOf(all, key).map((item) => (item as { id: string }).id.split('.').pop());
assert.deepEqual(ids('1'), ['hand-monitor', 'game-speed', 'anan']);
assert.deepEqual(ids('official'), ['hand-monitor', 'game-speed', 'anan'], 'official 就是官方那个账号');
assert.deepEqual(ids('OFFICIAL'), ['hand-monitor', 'game-speed', 'anan']);
assert.deepEqual(ids('foxe（狐E）'), ['qipao'], '不分大小写');
assert.deepEqual(ids(' 阿底 '), ['adi']);
assert.deepEqual(ids(''), [], '空的不能对上没写作者的模组');
assert.deepEqual(ids('没有这个人'), []);
assert.deepEqual(worksOf([mod('xingshu.launcher.x', '星枢官方')], 'official').length, 1, '旧清单里没有 authorKey，官方的照样认得出');
assert.deepEqual(worksOf([], 'official'), []);

/* -- 名字 -- */
assert.equal(nameFrom(worksOf(all, '阿底'), true), '阿底');
assert.equal(nameFrom(worksOf(all, '1'), true), '', '写着两个名字时先空着，不闪一个错的');
assert.equal(nameFrom(worksOf(all, '1'), false), '星枢官方', '等不来了，用写得最多的那个');
assert.equal(nameFrom([], true), '');
assert.equal(nameFrom([], false), '');

/* -- 大标题 -- */
assert.deepEqual(titleOf('抚夏不是拂夏', 37, true), ['抚夏不是拂夏，', '做了 37 个模组。']);
assert.deepEqual(titleOf('', 37, true), ['', '做了 37 个模组。'], '名字还不知道，位置留着');
assert.deepEqual(titleOf('阿底', 0, true), ['阿底，', '还没有发布过模组。']);
assert.deepEqual(titleOf('Foxe', 1, false), ['Foxe', 'made 1 mod.']);
assert.deepEqual(titleOf('Foxe', 7, false), ['Foxe', 'made 7 mods.']);

/* -- 几个数字 -- */
const day = new Date(2026, 10, 21, 12).getTime() / 1000;
assert.equal(joinedOf(day, true), '2026 年 11 月 21 日');
assert.equal(joinedOf(day, false), 'Nov 21, 2026');
for (const nothing of [0, null, undefined, NaN]) assert.equal(joinedOf(nothing, true), '');
const who = (more: Record<string, unknown> = {}) => ({ id: 'u1', uid: 1, username: 'abc', displayName: '甲', bio: '', avatarColor: '', role: 'user', isOfficial: false, createdAt: day, modCount: 2, totalDownloads: 7534, totalReactions: 1013, ...more }) as never;
const two = [mod('a', '甲', { downloads: 3, reactionTotal: 2 }), mod('b', '甲', { downloads: null })];
assert.deepEqual(factsOf(who(), two, true), [['累计下载', '7,534 次'], ['收到的表情', '1,013 个'], ['加入时间', '2026 年 11 月 21 日'], ['UID', '1']]);
assert.deepEqual(factsOf(null, two, true), [['累计下载', '3 次'], ['收到的表情', '2 个']], '资料没读到：用清单里的数');
{
  const official = worksOf(all, '1');
  assert.deepEqual(factsOf(null, official, true, true), [['累计下载', '3 次'], ['加入时间', '\u00a0'], ['UID', '1']], '资料还在路上：位置先留好');
  assert.deepEqual(factsOf(null, official, true, false), [['累计下载', '3 次'], ['UID', '1']], '等不来了，就不留');
  assert.deepEqual(factsOf(null, worksOf(all, '阿底'), true, true), [['累计下载', '1 次']], '没有账号的作者本来就没有这两样');
}
assert.deepEqual(factsOf(who({ id: null, uid: null, createdAt: null, totalReactions: 0 }), two, false), [['Downloads', '7,534']], '没有的不写');
assert.deepEqual(factsOf(who({ totalDownloads: 0, totalReactions: 0 }), [], true), [['加入时间', '2026 年 11 月 21 日'], ['UID', '1']], '一个模组也没有，不写“0 次”');

/* -- 简介 -- */
assert.equal(bioOf(who({ bio: '  做模组的。 ' })), '做模组的。');
assert.equal(bioOf(who({ id: null, bio: '星枢工坊创作者（尚未关联独立星枢平台账号）。' })), '', '服务器替他填的那句不算');
assert.equal(bioOf(who({ bio: null })), '');
assert.equal(bioOf(null), '');

/* -- 是不是本人 -- */
const me = (id: string, role = 'user') => ({ id, role }) as never;
assert.equal(isMine(who(), me('u1')), true);
assert.equal(isMine(who(), me('u2')), false);
assert.equal(isMine(who(), null), false);
assert.equal(isMine(null, me('u1')), false);
assert.equal(isMine(who({ id: null }), me('')), false, '没有账号的作者，谁也不是');
assert.equal(isMine(who({ isOfficial: true, role: 'official' }), me('u9', 'admin')), false, '管理员去“编辑资料”，改的是他自己的，不是官方的');
assert.equal(isMine(who({ id: null, isOfficial: true }), me('u9', 'official')), true, '资料里没有编号时，官方账号自己认得出');

/* -- 读数据 -- */
const real = globalThis.fetch;
const asked: Array<{ url: string; headers: Record<string, string> }> = [];
const answer = (status: number, body: unknown) => {
  globalThis.fetch = (async (url: string, init: { headers?: Record<string, string> } = {}) => {
    asked.push({ url: String(url), headers: init.headers ?? {} });
    return new Response(typeof body === 'string' ? body : JSON.stringify(body), { status });
  }) as never;
};
answer(200, { a: 1 });
assert.deepEqual(await read('/api/x'), { data: { a: 1 }, problem: '', status: 200 });
assert.ok(asked[0].url.endsWith('/api/x'));
assert.deepEqual(asked[0].headers, {}, '没有登录凭据就不带');
await read('/api/x', { token: 'TEST' });
assert.deepEqual(asked[1].headers, { Authorization: 'Bearer TEST' });
for (const [status, problem] of [[404, 'missing'], [410, 'missing'], [500, 'failed'], [502, 'failed'], [429, 'failed']] as const) {
  answer(status, { error: '…' });
  assert.deepEqual(await read('/api/x'), { data: null, problem, status });
}
answer(200, '<html>网关的错误页</html>');
assert.deepEqual(await read('/api/x'), { data: null, problem: 'failed' }, '回来的不是数据');
globalThis.fetch = (() => Promise.reject(new TypeError('Failed to fetch'))) as never;
assert.deepEqual(await read('/api/x'), { data: null, problem: 'failed' });
// 一直不回：到时间就断开。
globalThis.fetch = ((_: string, { signal }: { signal: AbortSignal }) => new Promise((_ok, no) => signal.addEventListener('abort', () => no(signal.reason)))) as never;
assert.deepEqual(await read('/api/x', { wait: 30 }), { data: null, problem: 'failed' });
// 开头回了，后面的一直不来：也要断开。
globalThis.fetch = (async (_: string, { signal }: { signal: AbortSignal }) => ({ ok: true, status: 200, json: () => new Promise((_ok, no) => signal.addEventListener('abort', () => no(signal.reason))) })) as never;
assert.deepEqual(await read('/api/x', { wait: 30 }), { data: null, problem: 'failed' });
globalThis.fetch = real;

console.log('作者的主页：全部通过');
