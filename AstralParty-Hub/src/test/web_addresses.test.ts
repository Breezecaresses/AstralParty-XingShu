/** 网页的旧地址都要继续有效：每一条去对地方，带的参数不丢。 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { isOld, Reopen } from '../app/missed.ts';
import { movedTo, OLD_ADDRESSES } from '../app/oldAddresses.ts';
import { placeOf } from '../xs/web/placeOf.ts';

const at = (path: string) => `https://example.test${path}`;
const target = (from: string) => {
  const found = OLD_ADDRESSES.find((entry) => entry[0] === from);
  assert.ok(found, `缺少旧地址 ${from}`);
  return found[1];
};

// 1. 参数原样带过去。旧网页的 /bot-guide 会把参数丢掉。
assert.equal(movedTo(target('bot-guide'), at('/bot-guide?section=commands&q=战绩')), `/bot?${new URLSearchParams({ section: 'commands', q: '战绩' })}`);
assert.equal(movedTo('/dashboard', at('/?category=skin')), '/dashboard?category=skin');
assert.equal(movedTo('/dashboard', at('/')), '/dashboard');

// 2. 目标自己带的参数说了算。
assert.equal(movedTo(target('settings'), at('/settings')), '/account?tab=settings');
assert.equal(movedTo(target('settings'), at('/settings?tab=other&x=1')), '/account?tab=settings&x=1');

// 3. 编号接在清单地址后面的，去那个模组的介绍页。
assert.equal(movedTo(target('extensions/mods/:modId'), at('/extensions/mods/pc-voice?ver=2'), { modId: 'pc-voice' }), '/mod/pc-voice?ver=2');
assert.equal(movedTo('/mod/:modId', at('/x'), { modId: 'a/b c' }), '/mod/a%2Fb%20c');

// 4. 旧网页认得的地址一条都不少。
for (const from of [
  'index.html', 'atelier', 'atelier/*', 'data', 'bot-guide', 'extensions/bot-guide', 'tools', 'tools/plugin-guide', 'settings', 'extensions/launcher', 'extensions/plugins',
  'extensions/packages', 'extensions/import', 'player/profile', 'player/accounts', 'account/center', 'player/characters', 'player/cards', 'player/chips',
  'player/maps', 'player/matches', 'room', 'runtime', 'spectator', 'bridge', 'diagnostics', 'maintenance/transactions', 'maintenance/backups',
  // 网站地图里公布过的
  'characters', 'matches', 'replay',
]) target(from);
assert.equal(target('replay'), '/player/replay');

const router = readFileSync(new URL('../app/router.tsx', import.meta.url), 'utf8');
for (const path of ['dashboard', 'extensions/mods', 'mod/:modId', 'author/:authorKey', 'extensions/creator', 'extensions/plugin-guide', 'stats', 'stats/me', 'player/replay', 'player/card', 'wishes', 'feedback', 'bot-feedback', 'bot', 'account', 'platform-account', 'admin', '*']) {
  assert.ok(router.includes(`path: '${path}'`), `缺少页面 ${path}`);
}
assert.equal(new Set(OLD_ADDRESSES.map((entry) => entry[0])).size, OLD_ADDRESSES.length, '有重复的旧地址');
// 重做过的几页，地址指着的是新的那一份。
const files = new Map([...router.matchAll(/path: '([^']+)', lazy: \w+\(\(\) => import\('([^']+)'\)/gu)].map(([, path, file]) => [path, file]));
for (const [path, file] of [
  ['dashboard', 'home/HomePage'], ['extensions/mods', 'home/HomePage'], ['mod/:modId', 'mod/ModPage'], ['author/:authorKey', 'author/AuthorPage'],
  ['account', 'account/AccountPage'], ['platform-account', 'account/AccountPage'], ['player/card', 'account/record/CardPage'],
  ['stats', 'stats/StatsPage'], ['stats/me', 'stats/me/MePage'], ['wishes', 'wishes/WishesPage'], ['feedback', 'wishes/WishesPage'], ['bot-feedback', 'wishes/WishesPage'], ['bot', 'bot/BotPage'], ['player/replay', 'replay/ReplayPage'],
]) assert.equal(files.get(path), `../xs/web/${file}`, `/${path} 指着的不是重做过的那一页`);
assert.ok(router.includes('botFeedbackRedirectOf') && router.includes('loader: botLoader'), '/bot 路由挂了 ?section=feedback 重定向 loader');
assert.equal(placeOf('/wishes'), 'wishes');
assert.equal(placeOf('/feedback'), 'wishes');
assert.equal(placeOf('/bot-feedback'), 'wishes');
assert.equal(placeOf('/bot'), 'bot');

// 5. 去的都是真有的页面，不会再转一次，也不会落到“找不到这一页”。
const pages = new Set([...router.matchAll(/path: '([^']+)'/gu)].map(([, path]) => `/${path}`));
for (const [from, to] of OLD_ADDRESSES) assert.ok(pages.has(to.split('?')[0]), `/${from} 去的 ${to} 没有这一页`);

// 6. 一页的代码没有取到：头一次给说明和按钮；以后再进同一类页面，路由拿出来的还是那个旧的错，就替人重新载入。
{
  const error = new TypeError('Failed to fetch dynamically imported module');
  const a = { pathname: '/mod/a', key: '1' };
  const b = { pathname: '/mod/b', key: '2' };
  assert.equal(isOld(error, a), false, '头一次：多半是断网了');
  assert.equal(isOld(error, a), false, '还在这里，多画几次也不算');
  assert.equal(isOld(error, b), true, '又进了一次同一类页面');
  assert.equal(isOld(error, { ...a }), true, '后退、前进回到同一条历史：key 一样，也是又进了一次');
  assert.equal(isOld(new TypeError('Failed to fetch dynamically imported module'), b), false, '另一个页面自己的错，是头一次');
  assert.equal(isOld(new Reopen(), a), true, '样式没有取到过：进没去过的页面，直接重新载入');
  for (const odd of [undefined, null, 'x', 404]) assert.deepEqual([isOld(odd, a), isOld(odd, b)], [false, false]);
}

console.log('web addresses: ok');
