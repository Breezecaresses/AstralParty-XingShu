/**
 * 星枢插件装不上的时候，启动器各处照实说，不再说“一切就绪”“下次启动游戏时生效”。
 * 原因只在 pluginIssue.ts 里判断一次，各页都从那里取，不各写一套。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { errorText, isCoreConflict, isGameGone, locationError } from '../xs/launcher/errorText.ts';
import { absentIssue, conflictIssue, fileWarnings, pluginBlocks, pluginIssue, pluginIssueKind } from '../xs/launcher/pluginIssue.ts';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8').replace(/\r\n/g, '\n');
const steam = { id: 'STEAM_CN', name: 'Steam 国服' };
const zh = (state: Parameters<typeof pluginIssue>[0], channel = steam) => pluginIssue(state, channel, true);

// 1. 已经装着、启动时会自动装、还没读到结果：都没有问题要说。
for (const state of ['installed', 'updateAvailable', 'installable'] as const) {
  assert.equal(pluginIssueKind({ state, installerAvailable: true }), null, state);
}
assert.equal(pluginIssueKind(undefined), null);
assert.equal(zh(undefined), null);

// 2. 后端用同一个 incompatible 表示两件事：游戏程序对不上，和程序对得上、但要替换的文件不认得。要分得开。
assert.equal(pluginIssueKind({ state: 'incompatible', installerAvailable: false }), 'version');
assert.equal(pluginIssueKind({ state: 'incompatible', installerAvailable: true }), 'files');
assert.equal(pluginIssueKind({ state: 'resourceMissing', installerAvailable: true }), 'resource');
assert.equal(pluginIssueKind({ state: 'unsupported', installerAvailable: false }), 'channel');
assert.equal(pluginIssueKind({ state: 'packageMissing', installerAvailable: false }), 'unknown');
const backend = read('../../src-tauri/src/launcher.rs');
const diskState = backend.slice(backend.indexOf('fn disk_state('), backend.indexOf('pub struct LauncherSession'));
assert.ok(
  diskState.indexOf('state.state = "incompatible"') > 0 && diskState.indexOf('state.state = "incompatible"') < diskState.indexOf('state.installer_available = true'),
  '后端判断的先后变了：installerAvailable 不再能分清两种 incompatible，pluginIssue.ts 要跟着改',
);

// 3. 说法：Steam 渠道仍能启动；别的渠道版本对不上时，后端不让从星枢启动，不能说“仍可启动”。
const version = { state: 'incompatible', installerAvailable: false } as const;
assert.match(zh(version)?.note ?? '', /仍可启动游戏/);
assert.doesNotMatch(zh(version, { id: 'TAPTAP', name: 'TapTap' })?.note ?? '', /仍可启动/);
assert.match(zh(version, { id: 'TAPTAP', name: 'TapTap' })?.note ?? '', /官方启动器启动/);
// 只有“版本对不上、又不是 Steam 渠道”时才说从星枢启动不了，主页和启动栏据此改口。
assert.equal(zh(version, { id: 'TAPTAP', name: 'TapTap' })?.officialOnly, true);
assert.equal(zh(version)?.officialOnly, false);
assert.equal(zh({ state: 'incompatible', installerAvailable: true }, { id: 'TAPTAP', name: 'TapTap' })?.officialOnly, false);
assert.match(zh({ state: 'unsupported', installerAvailable: false }, { id: 'STEAM_GLOBAL', name: 'Steam 国际服' })?.title ?? '', /Steam 国际服/);
// 文件不认得时，里面可能就是能用的插件，只能说“可能”。
assert.equal(zh({ state: 'incompatible', installerAvailable: true })?.effect, '可能不会生效');
assert.equal(zh(version)?.effect, '暂时不会生效');
for (const state of ['incompatible', 'resourceMissing', 'unsupported', 'packageMissing'] as const) {
  for (const installerAvailable of [true, false]) {
    for (const chinese of [true, false]) {
      const issue = pluginIssue({ state, installerAvailable }, steam, chinese);
      assert.ok(issue?.title && issue.note && issue.effect, `${state} 要有原因、办法和后果`);
      // 原因后面要能接上半句话，办法是完整的句子。
      assert.doesNotMatch(issue.title, /[。.]$/);
      assert.match(issue.note, chinese ? /。$/ : /\.$/);
    }
  }
}

// 开房、网桥、观战、数据页都用这一句：确定装不上的说“暂时”，文件不认得的说“可能”。
const steamVersion = zh(version);
const steamFiles = zh({ state: 'incompatible', installerAvailable: true });
assert.ok(steamVersion && steamFiles);
assert.equal(pluginBlocks(steamVersion, { zh: '开房', en: 'rooms' }, true), '星枢插件暂不支持当前的游戏版本，暂时无法开房。');
assert.equal(pluginBlocks(steamFiles, { zh: '开房', en: 'rooms' }, true), '星枢插件要用的游戏文件已被改动，可能无法开房。');

// 有冲突文件也是同一种说法：检查插件状态时看不出来，安装或启动被拦下才知道。
assert.equal(pluginBlocks(conflictIssue(true), { zh: '从游戏同步', en: 'syncing from the game' }, true), '游戏文件夹中存在与星枢冲突的文件，暂时无法从游戏同步。');
for (const chinese of [true, false]) assert.match(conflictIssue(chinese).note, chinese ? /。$/ : /\.$/);
// 插件只是没装：说清去哪里装，不说“暂时”。
assert.equal(pluginBlocks(absentIssue(true), { zh: '从游戏同步', en: 'syncing from the game' }, true), '游戏中尚未安装星枢插件，在模组页安装后才能从游戏同步。');

// 4. 报错：两句写死的英文、两句看不出怎么办的，换成能照着做的话；其余照后端原文。
const coded = (code: string, message: string) => Object.assign(new Error(message), { code });
assert.match(errorText(coded('INSTALL_GAME_RUNNING', 'Game is currently running'), true), /先退出游戏/);
assert.match(errorText(coded('GAME_NOT_FOUND', 'Game installation not found'), true), /重新选择游戏位置/);
assert.match(errorText(coded('INCOMPATIBLE', '所选渠道的版本需要检查。'), true), /无法安装星枢插件/);
assert.match(errorText(coded('INCOMPATIBLE', '请从官方渠道启动新版游戏，核对安装位置后重试。'), true), /官方启动器/);
assert.match(errorText(coded('INCOMPATIBLE', '请先用官方启动器更新并启动一次游戏，再核对安装位置后重试。'), true), /官方启动器/);
assert.match(errorText(coded('ANTI_CENSOR_ES3', '游戏原生存档 SaveFile.es3 结构无效。'), true), /没有做任何更改。请启动一次游戏/);
assert.doesNotMatch(errorText(coded('ANTI_CENSOR_ES3', '游戏原生存档 SaveFile.es3 结构无效。'), false), /[一-鿿]/);
assert.equal(errorText(coded('INCOMPATIBLE', '别的说明'), true), '别的说明');
assert.equal(errorText(coded('OTHER', '原样显示'), true), '原样显示');
assert.ok(isCoreConflict(coded('CONFLICT_CONFIRM_REQUIRED', '')) && !isCoreConflict(coded('INCOMPATIBLE', '')));
// 换掉的是后端写死的原文，后端改了措辞，这里就认不出来了。
for (const text of ['"所选渠道的版本需要检查。"', '"请先用官方启动器', '"CONFLICT_CONFIRM_REQUIRED"']) assert.ok(backend.includes(text), `后端没有这句了：${text}`);
const codes = read('../../src-tauri/src/domain/error.rs');
for (const text of ['"INSTALL_GAME_RUNNING"', '"GAME_NOT_FOUND"']) assert.ok(codes.includes(text), `后端没有这个代号了：${text}`);
assert.ok(backend.includes('"GAME_MISSING"'), '后端没有这个代号了：GAME_MISSING');
for (const code of ['GAME_NOT_FOUND', 'GAME_MISSING']) assert.ok(isGameGone(coded(code, 'x')));
assert.ok(!isGameGone(coded('CHECK_FAILED', 'x')));
// 这两句在后端也是写死的英文：游戏正在更新时读不了文件，和磁盘空间不够。
for (const [code, file, words] of [
  ['FILE_READ_ERROR', 'security/hash.rs', /稍后重试/],
  ['INSUFFICIENT_DISK_SPACE', 'install/gates.rs', /磁盘空间不足/],
] as const) {
  assert.ok(read(`../../src-tauri/src/${file}`).includes(`"${code}"`), `后端没有这个代号了：${code}`);
  assert.match(errorText(coded(code, 'Failed'), true), words);
}

// 选游戏位置时的报错：兼容旧英文开头与纯中文原文，认不出版本的换一句，其余照后端的中文。
assert.ok(
  codes.includes('Self::new("GAME_NOT_FOUND", detail, "GAME")') || codes.includes('Astral Party installation not found: {detail}'),
  '后端 GAME_NOT_FOUND 构造方式变了，请同步核对 locationError',
);
assert.ok(read('../../src-tauri/src/extension_center.rs').includes('唯一确认渠道'), '后端认不出版本时的说法改了');
assert.equal(locationError('Astral Party installation not found: 请选择 AstralParty.exe 或对应的游戏目录。', true), '请选择 AstralParty.exe 或对应的游戏目录。');
assert.equal(locationError('请选择 AstralParty.exe 或对应的游戏目录。', true), '请选择 AstralParty.exe 或对应的游戏目录。');
assert.match(locationError('无法从 GameAssembly.dll 唯一确认渠道，请检查游戏完整性和星枢版本。', true), /^星枢无法识别这个文件夹中的游戏版本/);
assert.equal(locationError('', true), '');

// 5. 检查问题页不重复列“星枢插件”那一行已经说过的提醒。
const inventory = read('../../src-tauri/src/extension_center.rs');
for (const text of ['与已知版本不一致', '同定位冲突插件文件']) assert.ok(inventory.includes(text), `后端没有这句了：${text}`);
const warnings = ['当前游戏资源与本版运行时指纹不同；……', '当前游戏文件未安装星枢插件或与已知版本不一致；请在「模组」页核对安装或更新。', '检测到同定位冲突插件文件（a.dll）。……', '别的提醒'];
assert.deepEqual(fileWarnings(warnings, null), ['检测到同定位冲突插件文件（a.dll）。……', '别的提醒']);
assert.deepEqual(fileWarnings(warnings, 'version'), ['检测到同定位冲突插件文件（a.dll）。……', '别的提醒']);
for (const kind of ['files', 'conflict'] as const) assert.deepEqual(fileWarnings(warnings, kind), ['别的提醒']);

// 6. 各处都用这一份判断。
const page = (name: string) => read(`../xs/launcher/${name}`);
const home = page('HomePage.tsx');
const ready = home.indexOf('个模组已经待命');
const blocked = home.indexOf('launch.pluginIssue.effect');
assert.ok(blocked > 0 && blocked < ready, '主页要先看有没有不会生效的模组，再说“已经待命”');
assert.ok(home.includes('if (plugin && (blocked > 0 || officialOnly)) todos.push(plugin)'), '有模组不会生效、或者从星枢启动不了时，主页要把原因列进待处理');
const promised = home.indexOf(': officialOnly');
assert.ok(promised > blocked && promised < ready, '从星枢启动不了的版本，不能说“一切就绪”');
const dock = page('Dock.tsx');
assert.ok(dock.includes('mods.blockedCount') && dock.includes('count - blocked'), '启动栏不能把不会生效的模组算进“启动后载入”');
assert.ok(dock.includes('failure || idleNote'), '有冲突或检查没成功时，启动栏先说还差哪一步，不说“启动后载入”');
const official = dock.indexOf(': pluginIssue?.officialOnly');
assert.ok(official > 0 && official < dock.indexOf('本次为原版启动'), '从星枢启动不了的版本，启动栏先说从哪里启动');
const shared: Record<string, string> = {
  'HomePage.tsx': 'useLaunchNotes()',
  'Dock.tsx': 'useLaunchNotes()',
  'ModsPage.tsx': 'useLaunchNotes()',
  'ModPresets.tsx': 'useLaunchNotes()',
  'ModPage.tsx': 'launch.pluginIssue',
  // 模组“现在怎样”那句话：清单、说明卡和介绍页都用这里的。
  'ModRows.tsx': 'launch.waitsForPlugin',
  'modsController.tsx': 'launch.waitsForPlugin',
  'GameLookPage.tsx': 'launch.pluginIssue',
  'DiagnosticsPage.tsx': 'launch.blocker',
  'tools/RoomPage.tsx': 'pluginBlocks(issue',
  'tools/BridgePage.tsx': 'launch.blocker',
  'tools/spectator/SpectatorPage.tsx': 'pluginBlocks(followIssue',
  'data/AccountBar.tsx': 'pluginBlocks(blocked',
  'data/ReplayCode.tsx': 'pluginBlocks(blocked',
  'data/MatchDialog.tsx': 'pluginBlocks(blocked',
  // 数据页要把原因传进去，组件里的参数是可选的，漏传了编译也能过。
  'data/MatchesPage.tsx': 'pluginIssue={blocker}',
  'data/ProfilePage.tsx': 'issue={blocker}',
  'data/codex/CharactersPage.tsx': 'issue={blocker}',
};
// 要从游戏里读数据的几页，插件没装、启动也不会顺带装上时要说清，不能只请人“从星枢启动游戏”。
for (const name of ['data/MatchesPage.tsx', 'data/ProfilePage.tsx', 'data/codex/CharactersPage.tsx', 'account/GameAccountsPage.tsx', 'tools/spectator/SpectatorPage.tsx']) {
  assert.ok(page(name).includes('usePluginGate()'), `${name} 要用 usePluginGate`);
}
for (const [name, token] of Object.entries(shared)) {
  const text = page(name);
  assert.ok(text.includes(token), `${name} 要用同一份判断`);
  // 检查冲突文件时，后端另有一份只看文件坏没坏的结果，那一处例外。
  assert.doesNotMatch(
    text.replace("report.targetState === 'incompatible'", ''),
    /'(incompatible|unsupported|resourceMissing|packageMissing)'/,
    `${name} 不要自己再判断一遍插件状态`,
  );
}

// 7. 备份安装会把冲突的文件移走，要先列出是哪些；文件只是损坏时装不上，不给这个按钮。
const controller = page('modsController.tsx');
const inspect = controller.slice(controller.indexOf('const inspectCore = async'), controller.indexOf('const installCore = async'));
assert.ok(inspect.indexOf("report.targetState === 'incompatible'") > 0, '文件损坏要单独说');
assert.ok(inspect.indexOf("report.targetState === 'incompatible'") < inspect.indexOf('report.hasConflicts'), '先排除文件损坏，再说冲突');
assert.ok(!home.includes('installCore(true)'), '主页不直接备份安装，先让人看到是哪些文件');

console.log('launcher_plugin_issue.test.ts passed');
