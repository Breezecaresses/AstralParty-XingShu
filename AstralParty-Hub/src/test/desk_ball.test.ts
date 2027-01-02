import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { cellOf, LEAST, MOST, sizeOfCell } from '../xs/launcher/ball/ballSize.ts';
import { speaksUp, switchName, tipOf, titleOf } from '../xs/launcher/ball/words.ts';
import type { DeskBallState } from '../xs/launcher/ball/useDeskBall.ts';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8').replaceAll('\r\n', '\n');
const state = (next: Partial<DeskBallState>): DeskBallState => ({
  phase: 'idle', atDesk: true, shown: true, leave: 'desk', inMatch: false, turn: false, speed: '', look: 'duck', figure: 0, usual: 0,
  size: 64, alpha: 1, cells: null, quick: [], pendingSwitches: false, installationId: 'one', ...next,
});

// 提示写的是现在左键能做什么。轮到自己时整条能点，而且不等鼠标停上来。
assert.deepEqual(tipOf(state({}), true), { title: '星枢', lines: ['左键：启动游戏、常用开关', '右键：打开星枢'] });
assert.equal(tipOf(state({ phase: 'away' }), true).lines[0], '左键：回到游戏、常用开关');
assert.equal(tipOf(state({ phase: 'unlinked' }), true).lines[0], '左键：回到游戏', '插件没连上时没有开关');
assert.deepEqual(tipOf(state({ phase: 'starting' }), true), { title: '正在启动游戏', lines: [] });
assert.deepEqual(tipOf(state({ phase: 'away', turn: true }), true), { title: '轮到你行动了', lines: ['点这里回到游戏'], hot: true });
assert.deepEqual(['idle', 'starting', 'away', 'unlinked'].map((phase) => speaksUp(state({ phase: phase as DeskBallState['phase'] }))), [false, true, false, false]);
assert.ok(speaksUp(state({ phase: 'away', turn: true })));

assert.equal(titleOf(state({}), true), '吉星派对');
assert.equal(titleOf(state({ phase: 'away' }), true), '游戏正在运行');
assert.equal(titleOf(state({ phase: 'away', inMatch: true }), true), '对局进行中');
for (const phase of ['idle', 'starting', 'inside', 'away', 'unlinked'] as const) {
  for (const turn of [false, true]) {
    const { title, lines } = tipOf(state({ phase, turn }), false);
    assert.doesNotMatch([title, ...lines, titleOf(state({ phase, turn }), false)].join(), /[一-鿿]/, `${phase} 的英文里还有中文`);
  }
}

for (const id of ['game-speed', 'knockback-preview', 'hand-monitor', 'hand-organizer']) assert.doesNotMatch(switchName(id, '加速', false), /[一-鿿]/);
assert.equal(switchName('game-speed', '加速', true), '加速');
assert.equal(switchName('my-plugin', '我的插件', false), '我的插件');

// 球叫主窗口做事之前，先问一次游戏在不在运行，不能用上次留下的。
const asks = read('../xs/launcher/ball/useBallAsks.ts');
assert.ok(asks.indexOf('if (unsure) return;') > 0 && asks.indexOf('if (unsure) return;') < asks.indexOf("launch.action === 'running'"));

// 启动动画一直画不出来时，也要让主窗口露出来。
const splash = read('../xs/launcher/splash/Splash.tsx');
assert.match(splash.slice(splash.indexOf('const timers'), splash.indexOf('GIVE_UP_MS);')), /onReveal/u);

// 桌面上的大小一格一格地调：哪种缩放下，每一档都不一样，存下去再读出来还是那一档。
for (const pixels of [1, 1.25, 1.5, 1.75, 2, 3]) {
  const all = [];
  for (let cell = cellOf(LEAST, pixels); cell <= cellOf(MOST, pixels); cell++) {
    assert.equal(cellOf(sizeOfCell(cell, pixels), pixels), cell, `${pixels} 倍缩放的第 ${cell} 档`);
    all.push(Math.round(sizeOfCell(cell, pixels)));
  }
  assert.ok(all.length >= 8 && new Set(all).size === all.length, `${pixels} 倍缩放：${all}`);
}
const limits = read('../../src-tauri/src/desk_ball/prefs.rs').match(/fn tidy_size.*?clamp\(([\d.]+), ([\d.]+)\)/su);
assert.deepEqual(limits?.slice(1).map(Number), [LEAST, MOST], '后端收的大小和页面上能调的不一样');

// 藏起来以后还能叫回来：小窗里说的那一行，托盘菜单里要有。
const line = '在桌面上显示悬浮球';
assert.ok(read('../xs/launcher/ball/DeskPanel.tsx').includes(line) && read('../../src-tauri/src/lib.rs').includes(`"tray_ball", "${line}"`));

// 页面叫的命令、听的消息，后端都要有。
const pages = ['useDeskBall.ts', 'useBallAsks.ts', 'DeskBall.tsx', 'DeskPanel.tsx'].map((name) => read(`../xs/launcher/ball/${name}`)).join('\n') + read('../xs/launcher/CloseDialog.tsx');
const backend = ['desk_ball.rs', 'desk_ball/window.rs', 'desk_ball/rules.rs'].map((name) => read(`../../src-tauri/src/${name}`)).join('\n');
const registered = read('../../src-tauri/src/lib.rs');
const commands = new Set([...pages.matchAll(/'(desk_ball_\w+|show_main_window)'/gu)].map(([, name]) => name));
assert.ok(commands.size > 10);
for (const name of commands) assert.ok(registered.includes(`desk_ball::${name}`), `后端没有登记 ${name}`);
for (const [, name] of pages.matchAll(/'(desk-ball:\/\/\w+)'/gu)) assert.ok(backend.includes(name), `后端没有发 ${name}`);

// 这两个窗口一直开着，不能把整个启动器读进来。
const main = read('../main.tsx');
assert.ok(main.includes('"desk-ball", "desk-ball-panel"') && main.indexOf('ball/DeskBall"') < main.indexOf('./app/LauncherApp"'));
for (const name of ['DeskBall.tsx', 'DeskPanel.tsx', 'DeskPicker.tsx', 'useDeskBall.ts']) {
  assert.doesNotMatch(read(`../xs/launcher/ball/${name}`), /launchController|modsController|gameLibrary|gameCatalog/u, `${name} 不能用主窗口的那些`);
}

console.log('[PASS] floating ball on the desktop: words and backend contract');
