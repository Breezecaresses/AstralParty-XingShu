/**
 * 网页上的“用星枢启动器安装”在启动器这一边接得上：
 * 后端给的地址认得出、点名的模组和版本读得对，而且接收写在启动器自己的入口里（不是网页的入口）。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { buildLauncherRouteForMod, HANDS_GUIDE_ROUTE } from '../shared/launcherDeepLink.ts';
import { resolveRouteMeta } from '../xs/launcher/routeMeta.ts';
import { otherVersionPicked, readWebOpen, readWebOpenState } from '../xs/launcher/webOpen.ts';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const paramsOf = (route: string) => new URL(route, 'http://localhost').searchParams;

// 1. 后端和网页用的是同一种地址，启动器要认得出来。
assert.deepEqual(readWebOpen(paramsOf(buildLauncherRouteForMod('landing-threat-count', 'v1.0.0'))), {
  modRef: 'landing-threat-count',
  version: '1.0.0',
});
assert.deepEqual(readWebOpen(paramsOf('/extensions/launcher?openMod=xingshu.launcher.hand-monitor')), {
  modRef: 'xingshu.launcher.hand-monitor',
  version: '',
});

// 2. 没点名的、写得不对的，都当作没有；版本号写得不对时只丢掉版本号。
for (const route of ['/extensions/launcher', '/extensions/launcher?view=workshop', '/extensions/launcher?openMod=', '/extensions/launcher?openMod=..%2Fevil', '/extensions/launcher?openMod=-flag', '/extensions/launcher?openMod=a%2Fb']) {
  assert.equal(readWebOpen(paramsOf(route)), null, route);
}
assert.deepEqual(readWebOpen(paramsOf('/extensions/launcher?openMod=nunnan-cards&openVer=1.0%20%3Cb%3E')), { modRef: 'nunnan-cards', version: '' });
// 后端拼地址时不转义，版本号里的加号要能读回来；转义过的也一样。
for (const route of ['/extensions/launcher?openMod=a&openVer=1.0.0+hotfix', '/extensions/launcher?openMod=a&openVer=1.0.0%2Bhotfix']) {
  assert.deepEqual(readWebOpen(paramsOf(route)), { modRef: 'a', version: '1.0.0+hotfix' }, route);
}

// 3. 介绍页只认自己的那个标记，别的来路（比如从工坊清单点进来）不算。
assert.deepEqual(readWebOpenState({ xsFromWeb: { version: '1.5.0' } }), { version: '1.5.0' });
assert.equal(readWebOpenState({ xsBack: { to: '/extensions/launcher' } }), null);
assert.equal(readWebOpenState(null), null);
assert.equal(readWebOpenState(undefined), null);

// 4. 网页上点的和启动器会装的不是同一个版本时才需要说明。
assert.equal(otherVersionPicked('1.5.0', '1.6.1'), '1.5.0');
assert.equal(otherVersionPicked('1.6.1', 'v1.6.1'), '');
assert.equal(otherVersionPicked('1.6', '1.6.0'), '');
assert.equal(otherVersionPicked('', '1.6.1'), '');
assert.equal(otherVersionPicked('1.5.0', undefined), '');
// 点的那个版本已经装着，就不用再说去哪里下载；装着的是别的版本，照说。
assert.equal(otherVersionPicked('1.5.0', '1.6.1', 'v1.5.0'), '');
assert.equal(otherVersionPicked('1.5.0', '1.6.1', '1.4.0'), '1.5.0');
assert.equal(otherVersionPicked('1.5.0', '1.6.1', undefined), '1.5.0');

// 5. 启动器的入口真的接了：已经开着时听事件，原本没开时去取；名字和后端对得上。
const backend = read('../../src-tauri/src/deep_link.rs');
const backendMain = read('../../src-tauri/src/lib.rs');
const entry = read('../app/LauncherApp.tsx');
assert.ok(backend.includes('/extensions/launcher?openMod={}&openVer={}'), '后端交来的地址变了，webOpen.ts 要跟着改');
assert.ok(backendMain.includes('"xingshu:deep-link"'), '后端的事件名变了，LauncherApp.tsx 要跟着改');
assert.ok(entry.includes("'xingshu:deep-link'"), '启动器入口要监听唤起事件');
assert.ok(entry.includes('takePendingDeepLink('), '启动器入口要取走启动时存着的唤起');
const modsPage = read('../xs/launcher/ModsPage.tsx');
assert.ok(modsPage.includes('readWebOpen(params)'), '模组页要认唤起的地址');
// Navigate 的 state 每次重绘都是新对象的话，介绍页载入完之前会反复跳几百次。
assert.ok(/useMemo<WebOpenState \| undefined>/.test(modsPage) && modsPage.includes('state={webState}'), '转跳带的 state 要用 useMemo 固定住');

// 6. 游戏里“去登录”“用自己的”打开的那一页：入口放行、有这个地址、外壳认得它，归在模组下面。
assert.ok(entry.includes('link.route === HANDS_GUIDE_ROUTE ||'), '启动器入口要放行 /hands');
assert.ok(entry.includes(`path: '${HANDS_GUIDE_ROUTE.slice(1)}'`), '启动器要有 /hands 这一页');
assert.ok(entry.includes('<AltFollower />'), '自己的小号要在哪一页都能跟着进房间');
assert.ok(read('../app/layout/Layout.tsx').includes(`'${HANDS_GUIDE_ROUTE}'`), '外壳要认得 /hands');
assert.deepEqual([resolveRouteMeta(HANDS_GUIDE_ROUTE).tab, resolveRouteMeta(HANDS_GUIDE_ROUTE).subPage?.titleZh], ['mods', '看到队友的手牌']);
assert.equal(readWebOpen(paramsOf(HANDS_GUIDE_ROUTE)), null);

console.log('launcher_web_open.test.ts passed');
