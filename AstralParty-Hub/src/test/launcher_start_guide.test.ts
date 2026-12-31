/**
 * 第一次使用的几步，和游戏文件夹里其他插件的加载文件。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { errorText } from '../xs/launcher/errorText.ts';
import { fileNames, keptFor, loadersToAsk, readKept, rememberKept, startPhase, startSteps, type OtherLoaders } from '../xs/launcher/otherLoaders.ts';

// 1. 一次只有一步是现在做的；前面的没做完，后面的等着。
const steps = (game: boolean, asking: boolean, modsOn: boolean, connected = false) => startSteps({ game, asking, modsOn, connected }).join(' ');
assert.equal(steps(false, false, false), 'now later later later');
assert.equal(steps(true, true, false), 'done now later later');
assert.equal(steps(true, false, false), 'done done now later');
assert.equal(steps(true, false, true), 'done done done now');
// 在右边棋盘上先启用了模组也算数，但还是先把其他插件的事说完。
assert.equal(steps(true, true, true), 'done now done later');
assert.equal(steps(true, false, true, true), 'done done done done');
// 游戏位置丢了，之前读到的开关不作数。
assert.equal(steps(false, false, true), 'now later later later');

// 2. 什么时候显示。
const phase = (over: Partial<Parameters<typeof startPhase>[0]> = {}) =>
  startPhase({ memory: null, looking: false, game: true, ready: true, modsOn: false, connected: false, ...over });
assert.equal(phase(), 'open');
assert.equal(phase({ modsOn: true }), 'over', '用过的人不打扰');
assert.equal(phase({ game: false }), 'open');
// 还没弄清楚之前先不显示，也不下结论。
assert.equal(phase({ game: false, looking: true }), null);
assert.equal(phase({ ready: false }), null);
// 已经显示着的，启用了模组、连上了游戏也留着，让人看完最后一步；退出游戏以后收起，不再叫人启动。
assert.equal(phase({ memory: 'open', modsOn: true }), 'open');
assert.equal(phase({ memory: 'open', modsOn: true, connected: true }), 'linked');
assert.equal(phase({ memory: 'linked', modsOn: true, connected: true }), 'linked');
assert.equal(phase({ memory: 'linked', modsOn: true }), 'over');
assert.equal(phase({ memory: 'over' }), 'over');
assert.equal(phase({ connected: true }), 'over');

// 3. 说过保留的不再问，换了一份文件会再问。
const loader = (file: string, stamp = `${file}:1:1`) => ({ file, stamp });
const loaders: OtherLoaders = { active: [loader('version.dll'), loader('dwmapi.dll')], aside: [loader('winmm.dll')] };
assert.deepEqual(loadersToAsk(null, []), []);
assert.deepEqual(loadersToAsk(loaders, ['version.dll:1:1']).map((item) => item.file), ['dwmapi.dll']);
assert.deepEqual(loadersToAsk(loaders, ['version.dll:2:2']).length, 2);
assert.equal(fileNames(loaders.active, true), 'version.dll、dwmapi.dll');
assert.equal(fileNames(loaders.active, false), 'version.dll, dwmapi.dll');
for (const raw of [null, '', '{}', '"x"', '[1,{}]', '[', 'null']) assert.deepEqual(readKept(raw), []);
assert.deepEqual(readKept(JSON.stringify([...Array(30)].map((_, index) => `${index}`))).length, 20);

// 存得进去就存着；存不进去时只在这次打开期间记着，重读也不会丢。
const store = new Map<string, string>();
let full = false;
Object.assign(globalThis, {
  localStorage: {
    getItem: (key: string) => store.get(key) ?? null,
    setItem: (key: string, value: string) => {
      if (full) throw new Error('full');
      store.set(key, value);
    },
  },
});
rememberKept('a', ['one']);
assert.deepEqual(keptFor('a'), ['one']);
assert.deepEqual(keptFor('b'), [], '换一处游戏另算');
full = true;
rememberKept('a', ['one', 'two']);
assert.deepEqual(keptFor('a'), ['one', 'two']);

// 4. 界面上不点名是哪一家的插件，只说“其他插件”和文件名。
const read = (name: string) => readFileSync(new URL(`../xs/launcher/${name}`, import.meta.url), 'utf8');
const controller = read('modsController.tsx');
assert.ok(!controller.includes('item.pluginName'), '冲突清单也不照后端猜的名字写');

// 5. 前后端对得上：命令、参数、文件名和报错的代号。
const rust = readFileSync(new URL('../../src-tauri/src/other_loaders.rs', import.meta.url), 'utf8');
const commands = readFileSync(new URL('../../src-tauri/src/lib.rs', import.meta.url), 'utf8');
for (const command of ['launcher_other_loaders', 'launcher_move_loaders']) {
  assert.ok(controller.includes(`'${command}'`) && rust.includes(`fn ${command}(`) && commands.includes(`other_loaders::${command},`), command);
}
for (const code of ['LOADER_DENIED', 'LOADER_MOVE', 'LOADER_BACKUPS', 'LOADER_UNFINISHED', 'LOADER_CHANGED', 'LOADER_TAKEN']) {
  assert.ok(rust.includes(`"${code}"`), code);
  assert.equal(errorText({ code, message: '后端的话' }, true), '后端的话');
  assert.doesNotMatch(errorText({ code, message: '后端的话' }, false), /[一-鿿]/);
}

// 6. “启用全部官方模组”碰上冲突：备份安装完接着启用，不用再点一次。
assert.match(controller, /if \(\(await installCore\(true\)\) && batch\) await enableAllOfficial\(\);/);
assert.ok(!controller.includes('请再次点击“启用全部官方模组”'));
