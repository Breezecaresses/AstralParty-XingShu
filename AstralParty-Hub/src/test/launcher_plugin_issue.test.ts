/**
 * 星枢插件装不上的时候，启动器各处照实说，不再说“一切就绪”“下次启动游戏时生效”。
 * 原因只在 pluginIssue.ts 里判断一次，各页都从那里取，不各写一套。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { errorText, isCoreConflict, isGameGone, locationError } from '../xs/launcher/errorText.ts';
import {
  absentIssue,
  adaptFailed,
  adaptReady,
  adaptText,
  conflictIssue,
  fileWarnings,
  installDetail,
  installedNote,
  installStep,
  missedUpdate,
  needsPlugin,
  noOriginal,
  notForNow,
  pausedAfter,
  pausedEffect,
  pausedModules,
  pausedNote,
  pausedOff,
  pausedRest,
  pausedState,
  pausedTitle,
  pausedUntil,
  pluginBlocks,
  pluginIssue,
  pluginIssueKind,
  readaptWords,
  removedText,
  skippedDisk,
  skippedNote,
  skippedRunning,
  skippedStays,
  skippedTitle,
} from '../xs/launcher/pluginIssue.ts';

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

// 7. 备份安装会把冲突的文件移走，要先列出是哪些；文件不是原版、又没有查出冲突时，后端说能重新下载原版才给这个按钮。
const controller = page('modsController.tsx');
const inspect = controller.slice(controller.indexOf('const inspectCore = async'), controller.indexOf('const installCore = async'));
assert.ok(inspect.indexOf("report.targetState === 'incompatible'") > 0, '文件损坏要单独说');
assert.ok(inspect.indexOf("report.targetState === 'incompatible'") < inspect.indexOf('report.hasConflicts'), '先排除文件损坏，再说冲突');
assert.ok(inspect.includes('星枢插件要用的游戏文件不是游戏原版，可能已损坏或被改过。') && inspect.includes('if (report.canReplace) await showCoreConflict(report, false, broken)'), '后端没说能修好的，不给“备份后安装”');
assert.ok(!home.includes('installCore(true)'), '主页不直接备份安装，先让人看到是哪些文件');

// 8. 游戏版本变了，星枢自己把插件适配过去：能做、做好了、没做成，各说各的。
const adaptation = (status: 'ready' | 'active' | 'failed', pausedIds: string[] = []) => ({ status, gameVersion: '3.4.0', pausedModules: pausedIds });
const canAdapt = { state: 'installable', installerAvailable: true, adaptation: adaptation('ready') } as const;
const active = { state: 'installed', installerAvailable: true, adaptation: adaptation('active', ['hand-monitor']) } as const;
const failed = { state: 'incompatible', installerAvailable: false, adaptation: adaptation('failed') } as const;

// 老的后端没有这一项，或者写的是 null：说法和原来一字不差。
for (const state of ['installed', 'updateAvailable', 'installable', 'incompatible', 'resourceMissing', 'unsupported', 'packageMissing'] as const) {
  for (const installerAvailable of [true, false]) {
    const old = { state, installerAvailable };
    for (const chinese of [true, false]) assert.deepEqual(pluginIssue({ ...old, adaptation: null }, steam, chinese), pluginIssue(old, steam, chinese));
    assert.equal(adaptReady(old) || adaptFailed(old), false);
    assert.deepEqual(pausedModules(old), []);
    assert.equal(installedNote({ ...old, adaptation: null }, '330', true), '版本 330');
  }
}
assert.equal(installedNote(undefined, undefined, true), '');

// 能适配、已经适配好的都不算问题，也不挡启动。
assert.equal(zh(canAdapt), null);
assert.equal(zh(active), null);
assert.ok(adaptReady(canAdapt) && adaptReady({ ...canAdapt, state: 'updateAvailable' }) && !adaptReady(active) && !adaptReady(failed));

// 没做成的：哪个渠道都能照常启动，不请人改用官方启动器，也不再说“请先将游戏更新到最新版本”。
for (const channel of [steam, { id: 'TAPTAP', name: 'TapTap' }]) {
  const issue = zh(failed, channel);
  assert.equal(issue?.kind, 'version');
  assert.equal(issue?.officialOnly, false);
  assert.match(issue?.note ?? '', /从星枢启动游戏，不会载入星枢插件。$/);
  // 自动还原也可能没做成，前端分不出来，不能说已经还原好了。
  assert.doesNotMatch(issue?.note ?? '', /原版|可以照常启动/);
  assert.doesNotMatch(pluginIssue(failed, channel, false)?.note ?? '', /original|restored/);
  assert.doesNotMatch(issue?.note ?? '', /官方启动器/);
}
// 没做成、游戏又比插件旧的：请人更新游戏，不叫人等插件。
for (const channel of [steam, { id: 'TAPTAP', name: 'TapTap' }]) {
  const [cn, en] = [true, false].map((chinese) => pluginIssue({ ...failed, gameBehind: true }, channel, chinese));
  assert.match(cn?.note ?? '', /请先更新游戏。.*从星枢启动游戏，不会载入星枢插件。$/);
  assert.match(en?.note ?? '', /Update the game first\..*without the plugin\.$/);
  assert.doesNotMatch(`${cn?.note}${en?.note}`, /等待插件|Wait for a plugin/);
  assert.deepEqual({ ...cn, note: '' }, { ...zh(failed, channel), note: '' });
  assert.deepEqual(zh({ ...failed, gameBehind: false }, channel), zh(failed, channel));
}
// 没有连上服务器：还不知道支不支持，不能说“暂不支持”，也不叫人等插件。连上了、认不出来的照原来说。
{
  const tap = { id: 'TAPTAP', name: 'TapTap' };
  const offline = { ...version, channelOffline: true };
  assert.deepEqual(zh({ ...version, channelOffline: false }, tap), zh(version, tap));
  for (const chinese of [true, false]) {
    const issue = pluginIssue(offline, tap, chinese);
    assert.ok(issue && issue.kind === 'version' && issue.officialOnly, '后端仍不让从星枢启动');
    assert.match(issue.title, chinese ? /没有连上.*还不能确认/ : /not reached.*not confirmed yet/);
    assert.match(issue.note, chinese ? /连接网络后重新检查。.*官方启动器启动游戏。$/ : /check again\..*official launcher\.$/);
    assert.doesNotMatch(issue.title + issue.note, /暂不支持|等待插件|does not support|wait for the plugin/i);
    assert.doesNotMatch(issue.title, /[。.]$/);
    // 适配没做成的、文件不认得的，原因是另外的。
    assert.deepEqual(pluginIssue({ ...failed, channelOffline: true }, tap, chinese), pluginIssue(failed, tap, chinese));
    const files = { state: 'incompatible', installerAvailable: true } as const;
    assert.deepEqual(pluginIssue({ ...files, channelOffline: true }, tap, chinese), pluginIssue(files, tap, chinese));
  }
}
for (const text of ['game_behind: bool', 'channel_offline: bool']) assert.ok(backend.includes(text), `后端没有这一项了：${text}`);
const failedIssue = zh(failed);
assert.ok(failedIssue);
assert.equal(pluginBlocks(failedIssue, { zh: '开房', en: 'rooms' }, true), '星枢插件未能适配当前的游戏版本，暂时无法开房。');

// “启动游戏时会自动”只在真的会自动装时说：要启用了靠插件的模组，而且还没装。重做旧的那份，启动时不会自动做。
assert.match(adaptText('launch', true), /启动游戏时会自动适配并安装/);
for (const when of ['now', 'quit', 'wait'] as const) assert.doesNotMatch(adaptText(when, true), /自动/);
assert.doesNotMatch(Object.values(readaptWords(true)).join(), /启动游戏时/);
// 正在装的时候按钮已经点过了，不再叫人去点。
assert.match(readaptWords(true).note, /点击“立即更新”/);
for (const chinese of [true, false]) {
  assert.doesNotMatch(readaptWords(chinese, true).note, /点击|立即|Click/);
  assert.equal(readaptWords(chinese, true).title, readaptWords(chinese).title);
}
for (const when of ['launch', 'now', 'quit', 'wait'] as const) for (const chinese of [true, false]) assert.match(adaptText(when, chinese).trim(), chinese ? /。$/ : /\.$/);
const launcher = page('launchController.tsx');
assert.ok(launcher.includes("behavior === 'both' && current.state === 'installable'"), '启动时自动安装的条件变了，adaptText 和 readaptWords 的说法要重新核对');
assert.ok(controller.includes("usesCore || wantsPlugin.current ? 'both' : 'start'"), '启动时自动安装的条件变了，adaptText 的说法要重新核对');
const mods = page('ModsPage.tsx');
const diagnostics = page('DiagnosticsPage.tsx');
assert.ok(mods.includes("adaptText(installing ? 'wait' : running ? 'quit' : mods.enabledNeedCore || !mods.ready ? 'launch' : 'now', zh)"));
assert.ok(mods.includes('readaptWords(zh, working)') && home.includes('readaptWords(zh, working)'), '更新进行中，旁边的说明不能再叫人点“立即更新”');
assert.ok(diagnostics.includes("adaptText(wait ? 'wait' : mods.enabledNeedCore ? 'launch' : 'now', zh)"));

// 安装进度多一步，其余的话不变。
assert.equal(installStep('adapting', true), '正在为当前的游戏版本适配星枢插件');
for (const stage of ['installing', 'done']) assert.equal(installStep(stage, true), '正在备份并安装星枢插件');
assert.ok(launcher.includes('installStep(componentProgress.stage, zh, componentProgress)') && controller.includes('installDetail(prev, payload, speaksZh)'));

// 替玩家下载游戏的新文件：写下载了多少，和下载插件那一步一样。旁边的进度条按整个安装算，写百分之几会对不上。
const MB = 1048576;
assert.equal(installStep('fetching', true), '正在下载游戏更新的文件');
assert.equal(installStep('fetching', true, { downloadedBytes: 4.1 * MB, totalBytes: 10 * MB }), '正在下载游戏更新的文件（4.1 / 10.0 MB）');
assert.equal(installStep('fetching', false, { downloadedBytes: 4.1 * MB, totalBytes: 10 * MB }), 'Downloading the updated game files (4.1 / 10.0 MB)');
assert.equal(installStep('fetching', true, { downloadedBytes: 0, totalBytes: 0 }), '正在下载游戏更新的文件');
assert.equal(installStep('adapting', true, { downloadedBytes: 1, totalBytes: 1 }), '正在为当前的游戏版本适配星枢插件');

// 另一种下载：手里没有原版的备份，卸载或“备份后安装”时重新下载，和游戏更新无关，按后端写的那句分辨。
const redo = { downloadedBytes: 4.1 * MB, totalBytes: 10 * MB, detail: '没有可用的原版备份，正在重新下载游戏原版资源…' };
assert.equal(installStep('fetching', true, redo), '正在重新下载游戏原版资源（4.1 / 10.0 MB）');
assert.equal(installStep('fetching', false, redo), 'Downloading the original game file again (4.1 / 10.0 MB)');
assert.equal(installStep('fetching', true, { detail: '正在下载新版本的游戏资源…' }), '正在下载游戏更新的文件');
assert.ok(backend.includes(redo.detail) && backend.includes('"正在下载新版本的游戏资源…"'), '后端的说法变了，installStep 就分不清是哪一种下载');
assert.equal(installDetail({ detail: '正在卸载星枢插件，还原游戏文件…' }, { stage: 'fetching', ...redo }, true).detail, '正在重新下载游戏原版资源（4.1 / 10.0 MB）…');

// 模组页的进度：没有这两步的一直是开头那一句，有的话做完接着往下说。
const steps = (stages: string[]) => {
  let shown: { percent: number; detail: string; opening?: string } = { percent: 4, detail: '开头' };
  return stages.map((stage) => (shown = installDetail(shown, { stage, downloadedBytes: 5 * MB, totalBytes: 10 * MB }, true)).detail);
};
assert.deepEqual(steps(['downloading', 'installing']), ['开头', '开头']);
assert.deepEqual(steps(['fetching', 'downloading', 'adapting', 'installing']), [
  '正在下载游戏更新的文件（5.0 / 10.0 MB）…', '开头', '正在为当前的游戏版本适配星枢插件…', '正在备份并安装星枢插件…',
]);

// 这一局没带上星枢：文件还没下载完的，要先进大厅；已经可以装的，退出再启动就行。装着、装不上的不归这一句说。
assert.equal(missedUpdate({ state: 'resourceMissing', installerAvailable: true }, true), '游戏文件刚更新，这一局没有星枢。请进入大厅后退出，再从星枢启动一次即可。');
assert.equal(missedUpdate(canAdapt, true), '游戏文件刚更新，这一局没有星枢。退出后从星枢再启动一次即可。');
for (const disk of [undefined, active, failed, { ...canAdapt, state: 'updateAvailable' }] as const) assert.equal(missedUpdate(disk, true), '');

// 启动结束后，启动栏要一直写着这一句，不能只闪一下。
assert.ok(dock.includes("launch.missed || (launch.skipped ? skippedRunning(zh) : zh ? '游戏正在运行'"));
// 检查时页面不等官方服务器，问出新的再重看；启动前要等。两边的名字要对得上。
assert.ok(launcher.includes("'xingshu:game-release-changed'") && backend.includes('"xingshu:game-release-changed"'));
assert.ok(launcher.includes('beforeLaunch: true') && backend.includes('before_launch: Option<bool>'));
// 没有原版备份时照样能卸载，会重新下载，先说明要联网。和“游戏正在运行”同时有时只说一条，菜单才放得下。
assert.ok(!mods.includes('off || launch.disk?.originalMissing') && mods.includes('launch.disk?.originalMissing') && backend.includes('original_missing: bool'));
assert.equal(noOriginal(true), '没有游戏原文件的备份，卸载时会重新下载，需要联网。');
assert.match(noOriginal(false), /downloads it again.*internet/);
// 插件要用的资源是游戏自己下载的，在 Steam 校验游戏文件修不好，哪一页都不能这样教。
for (const name of ['modsController.tsx', 'errorText.ts', 'pluginIssue.ts', 'ModsPage.tsx', 'launchNotes.ts']) {
  assert.doesNotMatch(page(name), /官方启动器中校验|校验完?游戏文件|[Vv]erify the game files/, name);
}
assert.ok(mods.includes('{why ? <p>{why}</p> : ') && mods.includes('<p>{noOriginal(zh)}</p>'));

// 这几种后端写好了怎么办，中文原样显示，英文另写一句。
const adapter = read('../../src-tauri/src/runtime_adapt.rs');
const written = (code: string) => {
  const text = (adapter + backend).match(new RegExp(`error\\(\\s*"${code}",\\s*"((?:[^"\\\\]|\\\\.)+)"`))?.[1]?.replace(/\\"/g, '"') ?? '';
  assert.ok(text, `后端没有 ${code} 了`);
  assert.equal(errorText({ code, message: text }, true), text);
  return { zh: text, en: errorText({ code, message: text }, false) };
};
const original = written('ORIGINAL_MISSING');
assert.match(original.zh, /请先卸载星枢插件，再重新安装/);
assert.match(original.en, /[Rr]emove the XingShu plugin, then install it again/);
assert.match(written('ORIGINAL_PENDING').en, /\.xingshu-backup/);
assert.match(written('ADAPT_MODIFIED').en, /another plugin/);
for (const code of ['ORIGINAL_MISSING', 'ORIGINAL_PENDING', 'ADAPT_MODIFIED']) assert.doesNotMatch(written(code).en, /[一-鿿]/, code);

// 从星枢启动时插件没装上，游戏照常启动：说清这一次没有插件、为什么、接下来怎么做。
assert.equal(skippedTitle(true), '这一次启动未载入星枢插件');
assert.equal(skippedRunning(true), '游戏正在运行，这一次启动未载入星枢插件');
const why = (code: string, message = '原因。', chinese = true) => skippedNote({ code, message }, chinese);
assert.equal(why('RUNTIME_PREFETCH'), '游戏刚更新，新的游戏文件没有下载成功。请检查网络，再次启动游戏时会重试。');
assert.equal(why('REMOTE_CONTENT'), '星枢插件下载失败。请检查网络，再次启动游戏时会重试。');
assert.equal(why('ADAPT_INCOMPLETE'), '自动适配未完成，适配程序可能被安全软件拦截。再次启动游戏时会重试。');
assert.equal(why('INSTALL_FAILED'), '星枢插件安装失败。原因。');
for (const code of ['ADAPT_MODIFIED', 'ORIGINAL_MISSING', 'CHECK_FAILED']) assert.equal(why(code), '原因。', code);
// 这两种已经有现成的提示：冲突的文件、未能适配。不另说一遍。
for (const code of ['CONFLICT_CONFIRM_REQUIRED', 'ADAPT_FAILED']) assert.equal(why(code), '', code);
for (const code of ['RUNTIME_PREFETCH', 'REMOTE_CONTENT', 'ADAPT_INCOMPLETE', 'ADAPT_MODIFIED', 'ORIGINAL_MISSING']) {
  assert.doesNotMatch(why(code, '原因。', false), /[一-鿿]/, code);
  // 都是再试一次或玩家自己能处理的，不能让人干等插件更新。
  assert.doesNotMatch(why(code) + why(code, '', false), /等待插件更新|[Ww]ait for/, code);
  assert.doesNotMatch(why(code), /本局|这一局/, code);
  assert.ok((adapter + backend + read('../../src-tauri/src/runtime_prefetch.rs') + read('../../src-tauri/src/remote_content.rs')).includes(`"${code}"`), code);
}
// 再启动一次也不会自己好的，已启用的模组不能再算进“启动后载入”。
for (const code of ['ADAPT_MODIFIED', 'ORIGINAL_MISSING']) assert.equal(skippedStays({ code, message: '' }), true, code);
for (const code of ['REMOTE_CONTENT', 'ADAPT_INCOMPLETE', 'INSTALL_FAILED']) assert.equal(skippedStays({ code, message: '' }), false, code);
assert.equal(skippedStays(null), false);
// 适配没跑完的，后端这一次答复成“适配失败”，下次检查又是可以适配。照后一种记，不然页面会同时叫人等插件更新。
const unfinished = skippedDisk({ ...failed, skipped: { code: 'ADAPT_INCOMPLETE', message: '' } });
assert.deepEqual([unfinished.state, unfinished.installerAvailable, unfinished.adaptation?.status, unfinished.skipped], ['installable', true, 'ready', undefined]);
assert.equal(zh(unfinished), null);
assert.equal(skippedDisk({ ...failed, skipped: { code: 'ADAPT_FAILED', message: '' } }).state, 'incompatible');
const launchNotes = page('launchNotes.ts');
assert.ok(launchNotes.includes('skippedNote(launch.skipped, zh)') && launchNotes.includes('launch.disk?.newerVersion'));
assert.ok(home.includes('todos.push(skipped)') && home.includes('todos.push(newer)'), '主页要列出这两件事');
assert.ok(mods.includes('conflict ?? skipped ?? plugin ?? newer'), '模组页一次只说一件，先说这一次没带上插件');
assert.ok(!dock.includes('处理冲突文件后才能启动游戏'), '有冲突的文件也会照常启动');
// 游戏更新到了新的文件夹：两边的事件名要一致，正忙着时等做完再切。
assert.ok(controller.includes("'xingshu:game-version-found'") && backend.includes('"xingshu:game-version-found"'));
assert.ok(backend.includes('skipped: Option<Skipped>') && backend.includes('newer_version: Option<String>'));

// 卸载以后照后端给的状态说话。原版要等游戏自己下载的，也是卸载成功。
const uninstall = controller.slice(controller.indexOf('const uninstallCore ='), controller.indexOf('const noteDetail ='));
assert.ok(uninstall.includes('removedText(value, zh) + back') && uninstall.includes("kind: stillThere ? 'error' : 'ok'"));
for (const disk of [canAdapt, failed]) assert.equal(removedText(disk, true), '已卸载星枢插件，游戏已还原为原版。');
assert.equal(removedText({ state: 'resourceMissing', installerAvailable: true }, true), '已卸载星枢插件，游戏下次启动时会自动下载原版文件。');
assert.match(removedText(active, true), /仍在游戏中/);
const install = controller.slice(controller.indexOf('const installCore ='), controller.indexOf('const uninstallCore ='));
assert.ok(install.includes('const why = errorText(issue, zh);') && install.includes("errorCode(issue) === 'INSTALL_FAILED'"), '只有安装助手失败时才在原因前面加话');

// 暂停的模组：装着插件才算数，一处写名字、一处写原因。
assert.deepEqual(pausedModules(active), ['hand-monitor']);
assert.deepEqual(pausedModules({ ...canAdapt, adaptation: adaptation('ready', ['hand-monitor']) }), [], '还没装，不能说哪个已经暂停');
assert.deepEqual(pausedModules({ ...failed, adaptation: adaptation('failed', ['hand-monitor']) }), []);
assert.equal(installedNote(active, '330', true), '版本 330，已由星枢自动适配当前的游戏版本。');
assert.equal(installedNote(active, undefined, true), '已由星枢自动适配当前的游戏版本。');
assert.equal(pausedTitle(['甲'], true), '“甲”暂停使用');
assert.equal(pausedTitle(['甲', '乙'], true), '2 个模组暂停使用');
assert.equal(pausedNote(true, 'release'), '当前的游戏版本暂不支持此模组，请等待插件更新。');
assert.equal(pausedNote(true, 'release', '甲、乙'), '当前的游戏版本暂不支持甲、乙，请等待插件更新。');
assert.equal(pausedAfter('星枢插件已安装，下次启动游戏时生效。', ['甲'], 'release', true), '星枢插件已安装，下次启动游戏时生效。“甲”暂停使用，请等待插件更新。');
assert.equal(pausedState(true, 'release'), '目前暂停使用，等待插件更新');

// 暂停的要等什么：没有新版插件时等作者；官方新版已经能用的，更新就恢复；要重新适配的，做完才知道。
const newer = { ...active, state: 'updateAvailable' } as const;
const again = { ...newer, adaptation: adaptation('ready', ['hand-monitor']) } as const;
assert.equal(pausedUntil(active), 'release');
assert.equal(pausedUntil(newer), 'update');
assert.equal(pausedUntil(again), 'readapt');
assert.equal(pausedUntil(undefined), 'release');
assert.equal(pausedNote(true, 'update'), '当前的星枢插件暂不支持此模组，更新后恢复使用。');
assert.equal(pausedNote(true, 'readapt', '甲、乙'), '当前的星枢插件暂不支持甲、乙，重新适配后再确认能否使用。');
assert.equal(pausedState(true, 'update'), '更新星枢插件后恢复使用');
assert.equal(pausedState(true, 'readapt'), '重新适配后再确认能否使用');
assert.equal(pausedAfter('更新约需半分钟。', ['甲', '乙'], 'update', true), '更新约需半分钟。2 个模组暂停使用，更新星枢插件后恢复使用。');
assert.equal(pausedAfter('', ['甲'], 'readapt', true), '“甲”暂停使用，重新适配后再确认能否使用。');
assert.equal(pausedEffect(true, 'update'), '更新星枢插件后恢复使用');
assert.equal(pausedEffect(true, 'update', true), '更新星枢插件后生效', '里面有新增的模组时，不能说“恢复”');
// 重新适配要另外点，直接启动的这一次还是不会生效。
for (const until of ['release', 'readapt'] as const) assert.equal(pausedEffect(true, until), notForNow(true));
// 现在就能更新的，哪一句都不能再叫人等；没有新版的，不能叫人去更新。
for (const chinese of [true, false]) {
  const all = (until: Parameters<typeof pausedState>[1]) =>
    [pausedNote(chinese, until), pausedNote(chinese, until, '甲'), pausedState(chinese, until), pausedAfter('', ['甲'], until, chinese), pausedRest(chinese, until)].join('\n');
  for (const until of ['update', 'readapt', 'launcher'] as const) assert.doesNotMatch(all(until), /等待|[Ww]ait/, until);
  assert.doesNotMatch(all('release'), /更新星枢插件|更新插件|Update the plugin/);
  for (const until of ['release', 'update', 'readapt', 'launcher'] as const) {
    assert.match(pausedNote(chinese, until), chinese ? /。$/ : /\.$/);
    assert.doesNotMatch(pausedState(chinese, until), /[。.]$/);
  }
}
assert.equal(pausedRest(true, 'release'), '暂停使用的模组需等待插件更新，其余下次启动游戏时生效。');
assert.ok(home.includes("if (paused.length > 0 && launch.pausedUntil === 'release')"), '有新版插件时，首页不单列“暂停使用”，并进更新那一条');
assert.ok(home.indexOf("[note, pausedAfter('', ") > home.indexOf("key: 'plugin-update'") && home.indexOf("[note, pausedAfter('', ") < home.indexOf("key: 'mod-updates'"));
assert.ok(launcher.includes('pausedUntil: pausedUntil(disk)'));

// 检查问题页的个数和首页、启动栏一致，只算启用着的；停用着的另写一句。
assert.equal(pausedOff(2, true), '另有 2 个已停用的模组也暂不支持。');
assert.equal(pausedOff(0, true), '');
assert.match(pausedOff(1, false), /^1 disabled mod is /);
assert.ok(diagnostics.includes('const stopped = mods.items.filter((item) => item.paused);') && diagnostics.includes('stopped.filter((item) => item.enabled)'));

// 适配失败时没有什么可处理的，检查结果里只说要等插件更新。
assert.ok(diagnostics.includes('adaptFailed(disk)') && diagnostics.includes('星枢插件更新后才能连接。'));

// 玩家自己装得上插件时才说“安装星枢插件后生效”；装不上的，说暂时不会生效。
for (const chinese of [true, false]) {
  assert.match(needsPlugin(conflictIssue(chinese), chinese), chinese ? /^安装星枢插件后生效$/ : /^takes effect once the plugin is installed$/);
  assert.equal(needsPlugin(pluginIssue({ state: 'incompatible', installerAvailable: true }, steam, chinese), chinese), needsPlugin(conflictIssue(chinese), chinese));
  for (const disk of [failed, version, { state: 'unsupported', installerAvailable: false }, { state: 'resourceMissing', installerAvailable: true }, { state: 'packageMissing', installerAvailable: false }] as const) {
    assert.equal(needsPlugin(pluginIssue(disk, steam, chinese), chinese), notForNow(chinese), disk.state);
  }
}
for (const name of ['ModRows.tsx', 'ModBoard.tsx', 'modsController.tsx']) {
  assert.ok(page(name).includes('needsPlugin(launch.blocker, zh)'), `${name} 要先看插件装不装得上`);
  assert.doesNotMatch(page(name), /安装星枢插件后生效/, `${name} 不要自己写这一句`);
}

// 用不了的时候，“手牌监视”不能再说登录好了就能看到。窄窗口的那一条也一样。
assert.ok(page('ModDetail.tsx').includes('!item.paused && !launch.waitsForPlugin && <HandMonitorLinkNote'));
assert.ok(page('ModPage.tsx').includes('!item?.paused && !launch.waitsForPlugin && <HandMonitorLinkNote'));
assert.match(page('ModDetail.tsx'), /handMonitor && !item\.adaptation && !item\.paused && !launch\.waitsForPlugin \? \(\s*<HandMonitorLinkNote/);

// 列着模组名的句子只在标点处换行，名字不从中间断开。
for (const name of ['HomePage.tsx', 'DiagnosticsPage.tsx', 'ball/BallWindow.tsx']) assert.match(page(name), /<Sentences texts=\{(notes|\[[^\n]*pausedNote\()/, `${name} 不能把模组名拆成两半`);
// 最窄的一栏放不下“重新适配后再确认能否使用。”，要有地方断开，否则句号会单独占一行。
assert.ok(page('controls.tsx').includes('text.split(/(?<=(?:更新|适配|插件)后)|(?=暂不支持)/)') && page('controls.tsx').includes('<wbr />'));

// 英文界面里，自动适配和提前下载没做成时，不显示后端的中文。
for (const [code, text] of [['ADAPT_FAILED', '星枢插件未能适配当前的游戏版本'], ['ADAPT_INCOMPLETE', '自动适配未完成'], ['RUNTIME_PREFETCH', '无法从游戏官方服务器下载']] as const) {
  assert.equal(errorText(coded(code, text), true), text);
  assert.doesNotMatch(errorText(coded(code, text), false), /[一-鿿]/, code);
  assert.ok([adapter, backend].some((source) => source.includes(`"${code}"`)), `后端没有这个代号了：${code}`);
}

// 暂停的不算进“启动后载入”和“已经待命”，首页只在有启用着的模组暂停时才列一条。
assert.ok(dock.includes('mods.blockedCount || (paused && paused + mods.lateCount)'), '启动栏不能把暂停的模组算进“启动后载入”');
assert.ok(home.includes('mods.enabledCount - mods.lateCount - mods.pausedCount'), '主页不能说暂停的模组已经待命');
assert.ok(home.includes('mods.mine.filter((item) => item.enabled && item.paused)'));
for (const name of ['ModRows.tsx', 'ModBoard.tsx', 'ModDetail.tsx', 'ModPage.tsx', 'GameLookPage.tsx']) assert.match(page(name), /paused(State|Note)\(zh, launch\.pausedUntil\)/, `${name} 要说明模组暂停使用`);
const states = page('ModRows.tsx');
assert.ok(states.indexOf('if (item.paused)') < states.indexOf("'下次启动游戏时生效'"), '暂停的模组不能说“下次启动游戏时生效”');

// 悬浮球用自己的一份数据，说法和模组页一样；后端没给时照旧。
const ball = page('ball/BallWindow.tsx');
assert.ok(ball.includes('pausedState(zh, panel.pausedUntil)') && ball.includes('pausedNote(zh, panel.pausedUntil, feature.name)') && ball.includes('texts={[pausedNote(zh, panel.pausedUntil)]}') && ball.includes('notForNow(true)'));
// 装着的插件不是最新时，也要说清是哪几个用不了，不能只说“部分功能可能不会生效”，更不能叫人等。
assert.ok(page('ball/usePanel.ts').includes("snapshot?.ready ? 'release' : 'launcher'"));
assert.ok(ball.includes('{paused.length > 0 && <p className="xs-note xs-ball-core">') && ball.includes('!first && !paused.length && ('));
assert.ok(ball.indexOf('? pausedState(zh, panel.pausedUntil)') < ball.indexOf("'下次启动游戏时生效'"), '暂停的功能不能说“下次启动游戏时生效”');
assert.ok(page('ball/usePanel.ts').includes('Boolean(snapshot?.pausedModules?.includes(id))'));
assert.doesNotMatch(notForNow(true), /。$/);
assert.ok(read('../../src-tauri/src/module_panel.rs').includes('paused_modules: Option<Vec<String>>'));

// 适配的状态也只在 pluginIssue.ts 里判断，页面用它给的结果。
for (const name of [...Object.keys(shared), 'launchController.tsx', 'launchNotes.ts']) {
  assert.doesNotMatch(page(name), /adaptation\??\.(status|pausedModules)/, `${name} 不要自己再判断一遍适配的状态`);
}

console.log('launcher_plugin_issue.test.ts passed');
