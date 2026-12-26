import assert from 'node:assert/strict';
import { getPlatformAccountSnapshot, loginPlatformAccount } from '../shared/platformAccountClient.ts';
import { draftOf, hasDraft } from '../xs/web/account/draft.ts';
import { addMine, changeMine, lastOf, lostOf, readMine, setLost, watchMine } from '../xs/web/account/myMods.ts';
import { clock, isOwn, markOf, needsLook, partsOf, passwordTroubles, profileTroubles, uidTrouble } from '../xs/web/account/rules.ts';
import { readTab, TABS, toRecord, toTab, type TabId } from '../xs/web/account/tabs.ts';
import { inTurn } from '../xs/web/inTurn.ts';
import { everySaved, forget, isSaved, moveInto, save, unsave } from '../xs/web/mods/saved.ts';
import { lostLogin, signOut, switchAccount } from '../xs/web/switchAccount.ts';

/** 关网页之前会不会先问一句。 */
const asking = new Set<unknown>();
Object.assign(globalThis, { window: { addEventListener: (_: string, job: unknown) => asking.add(job), removeEventListener: (_: string, job: unknown) => asking.delete(job) } });

/* -- 六格和地址 -- */
const at = (query: string) => readTab(new URLSearchParams(query));
assert.equal(TABS.length, 6);
// 旧网页里的每一个地址都还打得开，落在该去的那一格。
const OLD: ReadonlyArray<[string, TabId, boolean]> = [
  ['', 'profile', false],
  ['tab=profile', 'profile', false],
  ['tab=profile&matches=all', 'profile', true],
  ['matches=all', 'profile', true],
  ['tab=game-data', 'profile', true],
  ['tab=game-bindings', 'game-bindings', false],
  ['tab=projects', 'projects', false],
  ['tab=collections', 'collections', false],
  ['tab=edit-profile', 'edit-profile', false],
  ['tab=settings', 'settings', false],
  ['tab=settings&matches=all', 'settings', false],
  ['tab=不认识的', 'profile', false],
];
for (const [query, tab, matches] of OLD) assert.deepEqual(at(query), { tab, matches }, query || '什么都不写');

const go = (query: string, id: TabId) => toTab(new URLSearchParams(query), id);
assert.equal(go('', 'settings'), '?tab=settings');
assert.equal(go('tab=settings', 'profile'), '', '战绩的地址最短，不写 tab');
assert.equal(go('tab=collections&folder=c1&q=手牌', 'projects'), '?tab=projects', '上一格里的筛选不带过去');
assert.equal(go('tab=projects&download=1&launcher=1', 'collections'), '?download=1&launcher=1&tab=collections', '不认识的留着');
assert.equal(go('matches=all&download=1', 'profile'), '?download=1');
for (const { id } of TABS) assert.equal(at(go('tab=projects&category=tool', id).slice(1)).tab, id, '写出去的自己读得回来');
// 看哪个游戏账号的战绩写在地址里：新标签页里打开也是它；去别的格子不带着。
const record = toRecord(new URLSearchParams('tab=game-bindings&download=1'), 'b.2 号');
assert.deepEqual(at(record.slice(1)), { tab: 'profile', matches: false });
assert.deepEqual([...new URLSearchParams(record)], [['download', '1'], ['binding', 'b.2 号']]);
assert.equal(go(record.slice(1), 'settings'), '?download=1&tab=settings');

/* -- 哪些是自己的 -- */
const me = { id: 'u.1', username: 'Player' };
const ownItem = (more: Record<string, unknown> = {}) => ({ isSeed: false, ...more }) as Parameters<typeof isOwn>[0];
assert.equal(isOwn(ownItem({ ownerUserId: 'u.1' }), me), true);
assert.equal(isOwn(ownItem({ ownerUserId: 'u.2', ownerUsername: 'player' }), me), false, '有编号的只认编号');
assert.equal(isOwn(ownItem({ ownerUsername: ' player ' }), me), true);
assert.equal(isOwn(ownItem({ ownerUsername: 'other' }), me), false);
assert.equal(isOwn(ownItem({}), me), true, '没有写是谁的：接口本来只给自己的');
assert.equal(isOwn(ownItem({ ownerUserId: 'u.1', isSeed: true }), me), false, '内置的都不算自己的，和启动器一样');
assert.equal(isOwn(ownItem({ ownerUserId: 'u.1', isOfficialSeed: true }), me), false);

const item = (more: Record<string, unknown> = {}) => ({ status: 'approved', visibility: 'public', versions: [], ...more }) as never;
const mark = (more: Record<string, unknown> = {}, zh = true) => markOf(item(more), zh);
assert.equal(mark(), null, '上架了、人人看得到的没有要说的');
assert.deepEqual(mark({ status: 'pending' }), { text: '待审核' });
assert.deepEqual(mark({ status: 'rejected', visibility: 'private' }), { text: '未通过' }, '要注意的先说');
assert.deepEqual(mark({ status: 'unpublished' }), { text: '已下架' });
assert.deepEqual(mark({ status: 'draft' }), { text: '草稿', mild: true });
assert.deepEqual(mark({ pendingVersionCount: 1, visibility: 'unlisted' }), { text: '新版本待审核' });
assert.deepEqual(mark({ visibility: 'private' }), { text: '仅自己可见', mild: true });
assert.deepEqual(mark({ visibility: 'unlisted' }, false), { text: 'Link only', mild: true });
assert.deepEqual(markOf(item({ visibility: 'private' }), true, false), { text: '仅作者可见', mild: true }, '管理员看别人的，不能说成“仅自己可见”');
assert.deepEqual(['approved', '', 'pending', 'rejected', 'unpublished', '以后多出来的'].map((status) => needsLook({ status } as never)), [false, false, true, true, true, true]);
// 排在最前面的那一组，每一个都要写得出为什么在那里。
for (const status of ['pending', 'rejected', 'unpublished', '以后多出来的']) assert.ok(mark({ status })?.text, status);

/* -- 清单分成几份 -- */
const listed = (id: string, status: string, more: Record<string, unknown> = {}) =>
  ({ item: { id, status, ownerUserId: 'u.1', isSeed: false, ...more } }) as Parameters<typeof partsOf>[0][number] & { item: { id: string } };
const parts = partsOf([
  listed('别人上架的', 'approved', { ownerUserId: 'u.2' }), listed('上架的', 'approved'), listed('内置的', 'approved', { isSeed: true }), listed('待审核', 'pending'), listed('别人待审核', 'pending', { ownerUserId: 'u.2' }), listed('草稿', '以后多出来的'),
], me);
assert.deepEqual(Object.fromEntries(Object.entries(parts).map(([name, some]) => [name, some.map((entry) => (entry as { item: { id: string } }).item.id)])), {
  off: ['待审核', '草稿'], rest: ['上架的'], others: ['别人待审核', '别人上架的', '内置的'],
});

/* -- 要填的 -- */
assert.equal(uidTrouble(' 10086421 ', true), '');
assert.equal(uidTrouble('  ', true), '请填写游戏内的 UID。');
for (const wrong of ['123', '1008642a', '１００８６', '1'.repeat(19)]) assert.equal(uidTrouble(wrong, true), 'UID 是 4 到 18 位数字。', wrong);
assert.equal(uidTrouble('1'.repeat(18), true), '', '公开查询最长收 18 位，再长的绑上也读不到战绩');
assert.deepEqual([0, 9, 65, 119, 600].map(clock), ['0:00', '0:09', '1:05', '1:59', '10:00']);

const form = (more = {}) => profileTroubles({ displayName: '南瓜', email: '', bio: '', ...more }, true);
assert.deepEqual(form(), { displayName: '', email: '', bio: '' }, '邮箱和介绍都可以不填');
assert.ok(form({ displayName: '   ' }).displayName);
assert.ok(form({ displayName: '名'.repeat(33) }).displayName);
assert.equal(form({ displayName: '名'.repeat(32) }).displayName, '');
assert.ok(form({ bio: '字'.repeat(301) }).bio);
assert.equal(form({ email: ' name@example.com ' }).email, '');
for (const wrong of ['name', 'name@', 'name@example', 'a b@example.com']) assert.ok(form({ email: wrong }).email, wrong);

assert.deepEqual(passwordTroubles('旧的', '新'.repeat(8), true), { old: '', next: '' });
assert.ok(passwordTroubles('', '新'.repeat(8), true).old);
assert.ok(passwordTroubles('旧的', '1234567', true).next);
assert.equal(passwordTroubles('旧的', ' 23456 8', true).next, '', '空格也算一位');
assert.ok(passwordTroubles('旧的', '1'.repeat(129), true).next);

/* -- 没保存的资料按账号分开 -- */
assert.equal(hasDraft('u.1'), false);
draftOf('u.1').current = { bio: '写到一半' };
assert.equal(hasDraft('u.1'), true);
assert.equal(hasDraft('u.2'), false, '换一个账号看不到');
assert.equal(draftOf('u.1').current.bio, '写到一半');

/* -- 以下要一个假的服务器 -- */
const kept = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', { value: { getItem: (key: string) => kept.get(key) ?? null, setItem: (key: string, value: string) => kept.set(key, value), removeItem: (key: string) => kept.delete(key) } });
const server = { follows: ['旧关注的', '两边都有'], bookmarks: ['两边都有'], collections: [{ id: 'c1', name: '开黑', modIds: ['只在收藏夹里'] }] };
const said: string[] = [];
let mine: (() => Promise<Response>) | null = null;
const expired = new Set<string>();
globalThis.fetch = (async (input: string, init: { method?: string; body?: string; headers?: HeadersInit } = {}) => {
  const path = String(input).replace(/^https?:\/\/[^/]+/u, '');
  const sent = init.body ? JSON.parse(init.body) : {};
  const people: Record<string, string> = { player: 'u.1', other: 'u.2' };
  const session = (username: string) => Response.json({ token: `TEST-${username}`, user: { id: people[username], username }, gameBindings: [], ...server });
  if (path === '/api/platform/login') return session(sent.username);
  const who = new Headers(init.headers).get('authorization')?.replace('Bearer TEST-', '') ?? '';
  if (expired.has(who)) return Response.json({ error: 'Login session expired' }, { status: 401 });
  if (path === '/api/platform/me') return session(who);
  if (path === '/api/platform/logout') return Response.json({});
  if (path === '/api/platform/favorites/toggle') {
    said.push(`${sent.kind} ${sent.modId}`);
    const list = sent.kind === 'follow' ? 'follows' : 'bookmarks';
    const active = !server[list].includes(sent.modId);
    server[list] = active ? [...server[list], sent.modId] : server[list].filter((id) => id !== sent.modId);
    return Response.json({ active, follows: server.follows, bookmarks: server.bookmarks });
  }
  if (path === '/api/platform/collections/c1/mods') {
    const [folder] = server.collections;
    folder.modIds = sent.action === 'add' ? [...folder.modIds, sent.modId] : folder.modIds.filter((id) => id !== sent.modId);
    return Response.json({ collection: folder, collections: [{ ...folder }] });
  }
  if (path === '/api/workshop/my-projects' && mine) return mine();
  throw new Error(`没有准备这个接口：${path}`);
}) as never;
const signIn = (username: string) => loginPlatformAccount({ username, password: 'TEST-ONLY', rememberLogin: true });
const now = () => getPlatformAccountSnapshot();
await signIn('player');

/* -- “关注”和“收藏”合成一样 -- */
assert.deepEqual(['旧关注的', '两边都有', '没收藏过', '只在收藏夹里'].map((id) => isSaved(now(), id)), [true, true, false, false]);
assert.deepEqual(everySaved(now()), ['两边都有', '旧关注的', '只在收藏夹里'], '合起来不重复');
await unsave('两边都有');
assert.deepEqual([server.follows, server.bookmarks], [['旧关注的'], []], '取消时两个都取消');
await unsave('旧关注的');
assert.equal(isSaved(now(), '旧关注的'), false);
await save('没收藏过');
assert.equal(isSaved(now(), '没收藏过'), true);
// 在别的设备上已经收藏过，这里还不知道：点“收藏”以后仍然是收藏着的。
server.bookmarks = ['没收藏过', '别处收藏的'];
said.length = 0;
await save('别处收藏的');
assert.ok(server.bookmarks.includes('别处收藏的'), '不能变成取消');
assert.equal(said.length, 2);
// 在别处已经取消了，这里还不知道：点“取消收藏”以后仍然是没收藏。
await save('别处取消的');
server.bookmarks = server.bookmarks.filter((id) => id !== '别处取消的');
await unsave('别处取消的');
assert.ok(!server.bookmarks.includes('别处取消的'), '不能变成收藏');
await moveInto('c1', '没收藏过', true);
assert.deepEqual(now().collections[0].modIds, ['只在收藏夹里', '没收藏过']);
await moveInto('c1', '没收藏过', false);
assert.deepEqual(now().collections[0].modIds, ['只在收藏夹里']);
// 连着点几个：每次答复都是一整份，同时发出去的话，晚到的旧清单会盖掉新的。
said.length = 0;
await Promise.all([save('甲'), unsave('甲'), save('乙')]);
assert.deepEqual(said, ['bookmark 甲', 'bookmark 甲', 'bookmark 乙'], '一件一件来，后一件看的是前一件做完以后的样子');
assert.deepEqual([isSaved(now(), '甲'), isSaved(now(), '乙')], [false, true]);
// 清单里已经没有的模组，要能从收藏和每个收藏夹里一起拿掉。
await moveInto('c1', '乙', true);
await forget('乙');
assert.ok(!everySaved(now()).includes('乙'));
await forget('只在收藏夹里');
assert.deepEqual(now().collections[0].modIds, []);

/* -- 我的模组：上次那一份 -- */
const mods = (...ids: string[]) => ids.map((id) => ({ id, name: `模组 ${id}` }));
mine = async () => Response.json({ items: [...mods('a', 'b'), { id: '没有名字的' }, null] });
assert.deepEqual((await readMine('u.1')).map(({ id }) => id), ['a', 'b'], '缺了东西的丢掉，不会整页打不开');
assert.equal(lastOf('u.2'), null, '别的账号拿不到');
changeMine('a', { ...lastOf('u.1')![0], name: '改过名字' });
assert.deepEqual(lastOf('u.1')!.map(({ name }) => name), ['改过名字', '模组 b']);
changeMine('b', null);
assert.deepEqual(lastOf('u.1')!.map(({ id }) => id), ['a']);
mine = async () => Response.json({ error: '坏了' }, { status: 500 });
await assert.rejects(readMine('u.1'));
assert.deepEqual(lastOf('u.1')!.map(({ id }) => id), ['a'], '没读到时，上次的还在');
mine = () => new Promise(() => {});
await assert.rejects(readMine('u.1', 20), '一直没有答复的，到时间就算没读到');
// 读到一半时删掉的、改过名字的：读到的是改之前的，不能又冒出来。
let answer = (_: Response) => {};
mine = () => new Promise((done) => { answer = done; });
const halfway = readMine('u.1');
await new Promise((done) => { setTimeout(done, 5); });
changeMine('a', null);
changeMine('b', { id: 'b', name: '刚改的名字' } as never);
answer(Response.json({ items: mods('a', 'b', 'c') }));
assert.deepEqual((await halfway).map(({ name }) => name), ['刚改的名字', '模组 c']);
assert.deepEqual(lastOf('u.1')!.map(({ id }) => id), ['b', 'c']);
mine = async () => Response.json({ items: mods('a', 'b') });
assert.deepEqual((await readMine('u.1')).map(({ name }) => name), ['模组 a', '模组 b'], '之后读的，服务器说什么就是什么');
// 正开着清单时投好了一个：马上告诉它；读到一半时投好的，读到的那份里还没有，也不能丢。
let told = 0;
const deaf = watchMine(() => { told += 1; });
addMine('u.1', { id: 'c', name: '刚投的' } as never);
assert.deepEqual([told, lastOf('u.1')!.map(({ id }) => id)], [1, ['c', 'a', 'b']]);
addMine('u.2', { id: 'd', name: '别人的' } as never);
assert.deepEqual([told, lastOf('u.1')!.length], [1, 3], '别的账号的不放进来');
mine = () => new Promise((done) => { answer = done; });
const during = readMine('u.1');
await new Promise((done) => { setTimeout(done, 5); });
addMine('u.1', { id: 'e', name: '上传完了' } as never);
answer(Response.json({ items: mods('a', 'c') }));
assert.deepEqual((await during).map(({ name }) => name), ['上传完了', '模组 a', '模组 c']);
// 人走了以后没有投稿成功的，写给投稿的那个账号看，关掉就没有了。
told = 0;
setLost({ user: 'u.1', name: '月下', why: '网址标识已被占用。' });
assert.deepEqual([lostOf('u.1')?.name, lostOf('u.2'), told], ['月下', null, 1]);
setLost(null);
setLost(null);
assert.deepEqual([lostOf('u.1'), told], [null, 2]);
deaf();
addMine('u.1', { id: 'f', name: '没人听了' } as never);
assert.equal(told, 2);

/* -- 排队：一件一件做，轮到时换了账号的不做 -- */
const did: string[] = [];
const held = (name: string) => {
  let done = () => {};
  const job = () => new Promise<void>((finish) => {
    did.push(name);
    done = finish;
  });
  return { job, finish: () => done() };
};
const soon = () => new Promise((done) => { setTimeout(done, 5); });
const first = held('第一件');
const jobs = [inTurn('甲队', first.job), inTurn('甲队', async () => { did.push('第二件'); }), inTurn('乙队', async () => { did.push('别的队'); })];
await soon();
assert.deepEqual(did.splice(0), ['第一件', '别的队'], '同一队的等着，别的队不用等');
first.finish();
await Promise.all(jobs);
assert.deepEqual(did.splice(0), ['第二件']);
await assert.rejects(inTurn('甲队', async () => { throw new Error('没有成功'); }), /没有成功/u);
assert.equal(await inTurn('甲队', async () => '照常'), '照常', '前一件没有成功，不妨碍后一件');
void inTurn('甲队', held('卡住的').job);
assert.equal(await inTurn('甲队', async () => '不陪着等', 20), '不陪着等');
// 排着三件，第一件卡住：第二件等够了就做，第三件要等第二件做完，不能两件一起。
did.length = 0;
const second = held('第二件');
void inTurn('丙队', held('卡住的').job);
void inTurn('丙队', second.job, 20);
const third = inTurn('丙队', async () => { did.push('第三件'); }, 200);
await new Promise((done) => { setTimeout(done, 60); });
assert.deepEqual(did, ['卡住的', '第二件'], '等的时间从前一件开始做的时候算');
second.finish();
await third;
assert.deepEqual(did, ['卡住的', '第二件', '第三件']);
did.length = 0;
const slow = held('甲的头像');
const avatar = inTurn('资料', slow.job);
const profile = inTurn('资料', async () => { did.push('甲的资料'); });
await soon();
await signIn('other');
slow.finish();
await avatar;
await assert.rejects(profile, /账号已切换/u);
assert.deepEqual(did, ['甲的头像'], '排着队时换了账号：不能存到别人名下');

/* -- 登录是自己退出的，还是失效了；关网页之前看谁的 -- */
draftOf('u.1').current = {};
assert.equal(asking.size, 0);
await signIn('player');
draftOf('u.1').current = { bio: '写到一半' };
assert.deepEqual([asking.size, lostLogin()], [1, null], '写了没保存的，关网页之前问一句');
expired.add('player');
await assert.rejects(save('随便哪个'));
assert.deepEqual([lostLogin()?.user, asking.size], ['u.1', 1], '在别的页上失效的也记着；写的还在，还要问');
expired.clear();
await signIn('player');
assert.deepEqual([lostLogin(), asking.size], [null, 1], '又登录回来');
signOut();
assert.deepEqual([now().user, lostLogin(), asking.size], [null, null, 0], '自己退出的：不说登录失效，也不再问');
await signIn('player');
assert.equal(asking.size, 1, '再登录回来，写的还在');
await signIn('other');
assert.deepEqual([lostLogin(), asking.size], [null, 0], '换成别人的账号，不为前一个人的草稿问');
await switchAccount('u.1');
assert.deepEqual([now().user?.id, lostLogin(), asking.size], ['u.1', null, 1], '切换回来');
expired.add('other');
await switchAccount('u.2');
assert.deepEqual([now().user, lostLogin(), asking.size], [null, null, 0], '没有切换过去的有另外的说明，不说登录失效');
draftOf('u.1').current = {};

console.log('自己的账号：全部通过');
