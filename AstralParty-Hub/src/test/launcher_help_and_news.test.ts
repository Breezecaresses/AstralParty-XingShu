/**
 * 出问题时好求助：版本信息、反馈页的地址、诊断包的几类、游戏更新以后主页说的话。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { feedbackSearch, readFeedbackSeed } from '../shared/feedbackLink.ts';
import { carrySeen, gameNews, keepSeen, loadSeen, newerGame, newsMood, seeGame, type GameSeen } from '../xs/launcher/gameNews.ts';
import { BUNDLE_PARTS, feedbackUrl, versionLine, versionShort } from '../xs/launcher/help.ts';
import type { LauncherDiskState } from '../pages/launcher/launcherModel.ts';

const DAY = 24 * 60 * 60 * 1000;
const disk = (more: Partial<LauncherDiskState>): LauncherDiskState => ({ state: 'installed', installerAvailable: true, gameVersion: '3.4.0', ...more });
const adapted = (status: 'ready' | 'active' | 'failed', pausedModules: string[] = []) => ({ status, gameVersion: '3.4.0', pausedModules });

// 1. 版本信息：没装插件要说出来，没读到游戏版本就不写。
{
  const all = { launcher: '0.3.10', plugin: 'r9.06', game: '3.4.0', channel: 'Steam 国服' };
  assert.equal(versionLine(all, true), '启动器 0.3.10，插件 r9.06，游戏 3.4.0，Steam 国服');
  assert.equal(versionLine({ launcher: '0.3.10', channel: 'TapTap' }, true), '启动器 0.3.10，未安装插件，TapTap');
  // 没有查出来，不能说成没装。
  assert.equal(versionLine({ launcher: '0.3.10', plugin: null, channel: 'TapTap' }, true), '启动器 0.3.10，插件版本未读到，TapTap');
  assert.equal(versionShort({ launcher: '0.3.10', plugin: null, channel: 'TapTap' }, true), 'v0.3.10 / 插件未知 / TapTap');
  // 反馈表单那一格最多 48 个字，最长的渠道名也放得下。
  assert.ok(versionShort({ ...all, launcher: '10.13.100', plugin: 'r99.99', game: '13.14.15', channel: 'Steam 国际服' }, true).length <= 48);
}

// 2. 反馈页的地址：带过去的读得回来；乱写的当没写。
{
  const seed = { mod: 'system.launcher', kind: 'crash', platform: 'pc', version: 'v0.3.10 / r9.06 / 游戏 3.4.0' } as const;
  const url = new URL(feedbackUrl('https://example.com/hub', seed));
  assert.equal(url.pathname, '/hub/feedback');
  assert.equal(url.searchParams.get('write'), '1');
  assert.deepEqual(readFeedbackSeed(url.searchParams), seed);
  const wild = readFeedbackSeed(new URLSearchParams({ kind: 'evil', on: 'toaster', v: `a\u0000b${'x'.repeat(200)}`, mod: 'm'.repeat(500) }));
  assert.equal(wild.kind, undefined);
  assert.equal(wild.platform, undefined);
  assert.equal(wild.mod, undefined);
  assert.equal(wild.version?.length, 48);
  assert.ok(!wild.version?.includes('\u0000'));
  assert.equal(feedbackSearch({}), 'write=1');
}

// 3. 诊断包的几类和后端对得上。
{
  const rust = readFileSync(new URL('../../src-tauri/src/diagnostics/bundle.rs', import.meta.url), 'utf8');
  for (const { id } of BUNDLE_PARTS) assert.ok(rust.includes(`"${id}"`), `后端没有 ${id} 这一类`);
}

// 4. 版本新旧按数字比，不按字比。
{
  assert.ok(newerGame('3.10.0', '3.9.9'));
  assert.ok(newerGame('3.4.0.1', '3.4.0'));
  assert.ok(!newerGame('3.4.0', '3.4.0'));
  assert.ok(!newerGame('3.3.9', '3.4.0'));
}

// 5. 只有亲眼见过从旧变新才算更新：第一次见、退回旧版都不算。
{
  assert.deepEqual(seeGame(null, '3.4.0', 5), { version: '3.4.0', at: 5 });
  const old: GameSeen = { version: '3.3.0', at: 1 };
  assert.deepEqual(seeGame(old, '3.4.0', 5), { version: '3.4.0', from: '3.3.0', at: 5 });
  assert.deepEqual(seeGame({ version: '3.4.0', from: '3.3.0', at: 5 }, '3.3.0', 9), { version: '3.3.0', at: 9 });
  assert.equal(seeGame(old, undefined, 5), old);
  assert.equal(seeGame(old, '3.3.0', 5), old);
}

// 6. 能不能用只看这台电脑上查出来的。
{
  assert.equal(newsMood(null), null);
  assert.equal(newsMood(disk({})), 'ok');
  assert.equal(newsMood(disk({ adaptation: adapted('active', ['hand-monitor']) })), 'part');
  assert.equal(newsMood(disk({ state: 'installable', adaptation: adapted('ready') })), 'wait');
  // 装着旧的适配插件：启动时不会自动重做。
  assert.equal(newsMood(disk({ state: 'updateAvailable', adaptation: adapted('ready') })), null);
  assert.equal(newsMood(disk({ adaptation: adapted('failed') })), 'down');
  assert.equal(newsMood(disk({ state: 'incompatible', installerAvailable: false })), 'down');
  // 没有连上服务器、还不能确认的，不能说死“不能用”。
  assert.equal(newsMood(disk({ state: 'incompatible', installerAvailable: false, channelOffline: true })), null);
  assert.equal(newsMood(disk({ state: 'incompatible', installerAvailable: false, channelOffline: false })), 'down');
}

// 7. 说的话：没见过更新、点过“知道了”不说；照常能用的只说三天，用不了的一直说。
{
  const seen: GameSeen = { version: '3.4.0', from: '3.3.0', at: 0 };
  const say = (d: LauncherDiskState, paused: string[] = [], now = 1, s: GameSeen = seen, usesCore = true) => gameNews(s, d, paused, usesCore, now, true);
  assert.equal(say(disk({}), [], 1, { version: '3.4.0', at: 0 }), null);
  assert.equal(say(disk({}), [], 1, { ...seen, read: true }), null);
  assert.deepEqual(say(disk({}))?.headline, ['游戏更新到 3.4.0，', '星枢照常能用。']);
  assert.equal(say(disk({}), [], 4 * DAY), null);
  assert.equal(say(disk({ adaptation: adapted('failed') }), [], 9 * DAY)?.mood, 'down');
  // 游戏比插件旧的，请人更新游戏，不叫人等插件。
  const failed = disk({ state: 'incompatible', installerAvailable: false, adaptation: adapted('failed') });
  assert.match(say(failed)?.note ?? '', /等待插件更新/);
  const behind = [true, false].map((zh) => gameNews(seen, { ...failed, gameBehind: true }, [], true, 1, zh)?.note ?? '');
  assert.match(behind[0], /请先更新游戏/);
  assert.match(behind[1], /Update the game first/);
  assert.doesNotMatch(behind.join(), /等待插件|Wait for a plugin/);
  assert.equal(say(disk({ state: 'incompatible', installerAvailable: false, channelOffline: true })), null);
  // 查不出是哪一版时，不能拿上一次更新的版本号来说。
  assert.equal(say(disk({ state: 'incompatible', installerAvailable: false, gameVersion: undefined })), null);
  assert.equal(say(disk({ gameVersion: '3.5.0' })), null);
  // 没有启用要靠插件的模组，启动时不会去适配。
  const wait = disk({ state: 'installable', adaptation: adapted('ready') });
  assert.equal(say(wait)?.mood, 'wait');
  assert.equal(say(wait, [], 1, seen, false), null);
  // 停着的都没启用，对这位玩家就是照常能用。
  const part = disk({ adaptation: adapted('active', ['hand-monitor']) });
  assert.equal(say(part)?.mood, 'ok');
  assert.deepEqual(say(part, ['手牌监视'])?.headline, ['游戏更新到 3.4.0，', '有 1 个模组暂停使用。']);
  assert.match(say(part, ['甲', '乙', '丙', '丁'])?.note ?? '', /^甲、乙、丙 等 4 个要等/);
}

// 8. 游戏换了文件夹：带过去的是以前的版本，新位置已经有记录的不动。
{
  const box = new Map<string, string>();
  Object.assign(globalThis, { localStorage: { getItem: (key: string) => box.get(key) ?? null, setItem: (key: string, value: string) => { box.set(key, value); } } });
  keepSeen('old', { version: '3.3.0', from: '3.2.0', at: 7, read: true });
  carrySeen('old', 'new');
  assert.deepEqual(loadSeen('new'), { version: '3.3.0', at: 7 });
  assert.equal(seeGame(loadSeen('new'), '3.4.0', 9)?.from, '3.3.0');
  keepSeen('new', { version: '3.4.0', at: 9 });
  carrySeen('old', 'new');
  assert.equal(loadSeen('new')?.version, '3.4.0');
}

console.log('launcher_help_and_news: ok');
