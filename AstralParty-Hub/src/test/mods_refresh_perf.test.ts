import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { sameSnapshot } from '../shared/serialRefresh.ts';
import { detectWorkshopModUpdate, uniqueWorkshopTargets } from '../shared/workshopUpdate.ts';

// 用控制器里实际的读取结果处理和列表合并逻辑。只模拟宿主的返回值与 React 的依赖比较。
const code = readFileSync(new URL('../xs/launcher/modsController.tsx', import.meta.url), 'utf8');
const clip = (from: string, to: string) => code.slice(code.indexOf(from), code.indexOf(to, code.indexOf(from)));
const { readByPlugin, installedFiles, FILE_BUDGET } = Function('uniqueWorkshopTargets', stripTypeScriptTypes(clip('const PLUGIN_FOLDERS =', 'type ModRow =')) +
  'return { readByPlugin, installedFiles, FILE_BUDGET };')(uniqueWorkshopTargets);
assert.equal(readByPlugin(undefined), false);
assert.equal(readByPlugin(['image/modimg/path', 'modimg-backup/file', 'xingshu_dynamic_cards']), false);
assert.equal(readByPlugin(['image/card', 'XingShu_Dynamic_Cards\\card']), true);
assert.equal(readByPlugin(['ModImg/image']), true);
const count = 50;
const workshopItems = Array.from({ length: count }, (_, n) => ({
  id: 'm' + n, name: 'mod ' + n, version: '2.0', downloadable: true, downloadUrl: '/api/workshop/file',
}));
const local = (id: string, phase = 'installed', source = 'workshop') => ({
  modId: id, phase, source, canRestore: true, installKind: 'image', installedVersion: '1.0',
  installedFileHashes: { 'image/a': 'abc' } as Record<string, string>,
});
const fresh = () => ({
  catalog: { ready: true, modules: [{ id: 'official', name: 'official', installed: true, disabled: false }] },
  rows: [local('m0', 'disabled', 'library'), ...workshopItems.slice(0, 10).map((m) => local(m.id)), local('a'), local('b')],
  dropped: [{ modId: 'old', name: 'local', phase: 'disabled', targets: ['a'], canRestore: true }],
  art: { mode: 'steam_native', supported: true, enabled: false },
  loaders: { active: [{ file: 'version.dll', stamp: 'version.dll:1:1' }], aside: [] },
});
const state: Record<string, any> = { snapshot: { rows: {}, skipCompare: false } };
const set = (key: string) => (v: any) => {
  state[key] = typeof v === 'function' ? v(state[key]) : v;
  if (key === 'snapshot') state.localStates = state.snapshot.rows;
};
const switched = { current: new Map() }, wishedNow = { current: new Map() };
const shownFor = { current: '' };
const apply = Function('sameSnapshot', 'installedFiles', 'FILE_BUDGET', 'switched', 'wishedNow', 'shownFor', 'setCatalog', 'setLocalSnapshot', 'setDropped', 'setNativeArt', 'setLoaders', 'setKeptLoaders', 'keptFor',
  'return (modCat,localList,droppedList,art,others,installationId,wasQuiet)=>{' +
  stripTypeScriptTypes(clip('const keep = wasQuiet', 'setLoadedFor(installationId)')) + '}'
)(sameSnapshot, installedFiles, FILE_BUDGET, switched, wishedNow, shownFor, set('catalog'), set('snapshot'), set('dropped'), set('nativeArt'), set('loaders'), set('kept'), () => []);
const value = (data: unknown) => ({ status: 'fulfilled', value: data });
function publish(data = fresh(), dir = 'folder', quiet = true) {
  apply(value(data.catalog), value(data.rows), value(data.dropped), value(data.art), value(data.loaders), dir, quiet);
}

let lists = 0, checks = 0, memoIndex = 0;
const memo: Array<{ value: any; deps: unknown[] }> = [];
const fixed = {
  workshopItems, detailed: new Map(), ready: true, pluginMods: null, pausedMods: [] as string[], target: { channel: 'STEAM_CN' },
  workshopError: '', workshopFresh: true, zh: true, RETIRED: new Map(), NATIVE_ART_ID: 'art',
  isTauriRuntime: () => true, getLauncherModuleMeta: () => ({ group: 'utility' }),
  normalizeModuleSlug: (s: string) => s, withoutTempId: (s: string) => s, readByPlugin, installedFiles,
  adaptationText: () => 'adaptation',
  detectWorkshopModUpdate(...args: Parameters<typeof detectWorkshopModUpdate>) { checks++; return detectWorkshopModUpdate(...args); },
  useMemo(f: () => unknown, deps: unknown[]) {
    const n = memoIndex++;
    if (!memo[n] || deps.some((v, i) => !Object.is(memo[n].deps[i], v))) {
      memo[n] = { value: f(), deps };
    }
    return memo[n].value;
  },
};
const make = Function(...Object.keys(fixed), 'return ({catalog,localStates,dropped,nativeArt},{workshopItems,detailed,workshopFresh,pausedMods})=>{' +
  stripTypeScriptTypes(clip('// One anonymous, serial detail read', 'const compared =') +
    clip('// -- 把三种来源合成一张清单', 'const foundNow =')) + 'return {found,variantIds};}'
)(...Object.values(fixed));
let previous: unknown, requests = '';
function render() {
  memoIndex = 0;
  const { found, variantIds } = make(state, fixed);
  if (previous !== found) lists++;
  previous = found;
  requests = variantIds;
  return found;
}
publish();
const first = render();
const firstChecks = checks;
const firstLoaders = state.loaders;
assert.equal(state.localStates.m0.source, 'workshop');
assert.equal(first.length, count + 5);
for (let i = 0; i < 20; i++) {
  publish();
  render();
}
console.log('First checks:', firstChecks, '20 quiet refreshes, additional list calculations:', lists - 1, 'community checks:', checks - firstChecks);
assert.equal(lists, 1);
assert.equal(state.loaders, firstLoaders, '其他插件的文件没变，不换新对象');
assert.equal(firstChecks, 12, '十个工坊记录、两个本机记录，每个只判断一次');
assert.equal(checks, firstChecks);
assert.equal(render(), first);

// 摘要要求补查版本时不提前挂更新标记。相同编号的新详情必须单独判定。
const selection = fresh();
Object.assign(selection.rows[1], { installedSha256: 'a'.repeat(64) });
const simple = { ...workshopItems[0], versionCount: 2, sha256: 'b'.repeat(64) };
fixed.workshopItems = [simple, ...workshopItems.slice(1)];
publish(selection);
assert.equal(render().find((item: any) => item.key === 'm0').hasUpdate, false);
assert.equal(requests, 'm0');
fixed.detailed = new Map([['m0', { ...simple, versionCount: 1 }]]);
assert.equal(render().find((item: any) => item.key === 'm0').hasUpdate, true);
fixed.workshopItems = workshopItems;
fixed.detailed = new Map();
fixed.workshopFresh = false;
assert.equal(render().find((item: any) => item.key === 'm0').hasUpdate, false);
assert.equal(requests, '');
fixed.workshopFresh = true;

// 老记录按规范化目标取最后一个有效值。即使只有键顺序变化也不能沿用旧的更新标记。
const conflicting = fresh();
const lower = 'textures\\hero.png';
const upper = 'Textures/Hero.png';
const a = 'a'.repeat(64), b = 'b'.repeat(64);
conflicting.rows[1].installedVersion = '';
conflicting.rows[1].installedFileHashes = { [upper]: a, [lower]: b };
const fallback = { ...workshopItems[0], files: [{ target: 'textures/hero.png', sha256: b }] };
fixed.workshopItems = [fallback, ...workshopItems.slice(1)];
publish(conflicting);
assert.equal(render().find((item: any) => item.key === 'm0').hasUpdate, false);
const reversed = structuredClone(conflicting);
reversed.rows[1].installedFileHashes = { [lower]: b, [upper]: a };
publish(reversed);
assert.equal(render().find((item: any) => item.key === 'm0').hasUpdate, true, '同名路径重新排序后要重算');
fixed.workshopItems = workshopItems;

// 触发文件变化、勾选、安装来源顺序变化、切目录，不能被复用掩盖。
const hash = fresh();
hash.rows[1].installedFileHashes['image/a'] = 'updated';
publish(hash);
assert.equal(render().find((m: any) => m.id === 'm0').localState.installedFileHashes['image/a'], 'updated');
const changed = fresh();
changed.rows[1].phase = 'disabled';
changed.art.enabled = true;
changed.dropped[0].phase = 'installed';
changed.catalog.modules[0].disabled = true;
publish(changed);
const after = render();
const enabled = (key: string) => after.find((m: any) => m.key === key).enabled;
assert.equal(enabled('m0'), false);
assert.equal(enabled('art'), true);
assert.equal(enabled('dropped:old'), true);
assert.equal(enabled('xingshu.launcher.official'), false);
const swapped = fresh();
const tail = swapped.rows.splice(-2);
publish();
const order = render();
swapped.rows.push(...tail.reverse());
publish(swapped);
assert.notEqual(render(), order);
assert.deepEqual(render().slice(-3, -1).map((m: any) => m.id), ['b', 'a']);
// 自动适配时停下的官方模组：只标出来，开关照旧；插件更新后标记就没有了。
fixed.pausedMods = ['official'];
const stopped = render().find((m: any) => m.id === 'xingshu.launcher.official');
assert.equal(stopped.paused, true);
assert.equal(stopped.enabled, true);
assert.equal(stopped.hasInGameSettings, false, '暂停的模组在游戏里找不到设置');
assert.ok(render().filter((m: any) => m.paused).length === 1);
fixed.pausedMods = [];
assert.equal(render().find((m: any) => m.id === 'xingshu.launcher.official').paused, false);
const last = render();
publish(swapped, 'other');
assert.notEqual(render(), last);
const large = fresh();
large.rows[1].installedFileHashes = Object.fromEntries(Array.from({ length: 300 }, (_, i) => ['image/' + i, 'abc']));
publish(large, 'other');
const withFiles = render();
publish(structuredClone(large), 'other');
assert.notEqual(render(), withFiles, '文件很多时直接采用新快照，避免逐文件比对');
let countedLists = 0;
for (let cycle = 0; cycle <= 20; cycle++) {
  const current = structuredClone(large);
  const changes = current.rows[1].installedFileHashes;
  changes['image/140'] = 'revision-' + cycle;
  current.rows[1].installedFileHashes = new Proxy(changes, {
    ownKeys(target) { countedLists++; return Reflect.ownKeys(target); },
  });
  publish(current, 'big');
  const shown = render().find((item: any) => item.key === 'm0');
  assert.equal(shown.localState.installedFileHashes['image/140'], 'revision-' + cycle);
}
assert.equal(countedLists, 1, '静默连读时只探一次大清单的大小，但每次都采用最新文件值');
publish(large, 'other');
publish(structuredClone(large), 'other');
const plugin = structuredClone(large);
const files = plugin.rows[1].installedFileHashes;
files['ModImg/card.png'] = 'xyz';
let scans = 0;
plugin.rows[1].installedFileHashes = new Proxy(files, {
  ownKeys(target) { scans++; return Reflect.ownKeys(target); },
});
const viaPlugin = () => render().find((item: any) => item.key === 'm0').viaPlugin();
publish(plugin, 'other');
render();
assert.equal(scans, 0, '普通列表不使用插件提示时不枚举大记录');
assert.equal(viaPlugin(), true);
assert.equal(scans, 1, '大清单的文件数量与插件路径判断共用一次枚举');
publish(large, 'other');
assert.equal(viaPlugin(), false);
const packaged = structuredClone(large);
packaged.rows[1].installKind = 'plugin_mod';
let unused = 0;
packaged.rows[1].installedFileHashes = new Proxy(files, {
  ownKeys(target) { unused++; return Reflect.ownKeys(target); },
});
publish(packaged, 'other');
assert.equal(viaPlugin(), true);
publish(packaged, 'other');
assert.equal(viaPlugin(), true);
assert.equal(unused, 0, '安装类型已经确定时，不额外枚举插件文件');
const paths = fresh();
paths.dropped[0].targets = Array.from({ length: 300 }, (_, i) => 'path/' + i);
const watched = structuredClone(paths);
let pathReads = 0;
watched.dropped[0].targets = new Proxy(watched.dropped[0].targets, {
  get(target, key, receiver) {
    if (typeof key === 'string' && /^\d+$/.test(key)) pathReads++;
    return Reflect.get(target, key, receiver);
  },
});
for (const linked of [false, true]) {
  if (linked) Object.assign(watched.rows[1], { linkedDropId: 'old' });
  pathReads = 0;
  publish(watched, 'other', false);
  const shown = render().find((item: any) => item.key === (linked ? 'm0' : 'dropped:old'));
  assert.equal(pathReads, 0);
  for (let n = 0; n < 10; n++) assert.equal(shown.viaPlugin(), false);
  assert.equal(pathReads, 300, '同一行的图标、按钮和操作只查一遍本机导入路径');
}
publish(paths, 'other');
const withPaths = render();
publish(structuredClone(paths), 'other');
assert.notEqual(render(), withPaths);
publish(swapped, 'other');
const next = render();
publish(swapped, 'other', false);
assert.notEqual(render(), next);
for (const flow of [switched, wishedNow]) {
  const prior = render();
  flow.current.set('m0', {});
  publish(swapped, 'other');
  assert.notEqual(render(), prior, '开关结算仍然需要新清单');
  flow.current.clear();
}
const prior = render();
const error = { status: 'rejected' };
apply(error, error, error, error, error, 'other', true);
assert.equal(render(), prior);
apply(error, error, error, error, error, 'third', true);
assert.equal(state.catalog, undefined);
assert.deepEqual(state.localStates, {});
assert.deepEqual(state.dropped, []);
assert.equal(state.loaders, null);
console.log('PASS local mods, file changes, order, toggles, failures and directory changes');

// 实际 effect 的重复触发。旧宿主读取不可取消，新的状态必须在上一次结束后重新查。
const pollCode = clip('// -- 读本机的模组状态', '}, [installationId, target.channel, revision, diskState]);') +
  '}, [installationId, target.channel, revision, diskState]);';
const disk = new Map<string, Promise<unknown>>();
const reads: Array<{ dir: string; done: (rows: any[]) => void; fail: (why: Error) => void }> = [];
const callbacks: number[] = [];
const updates: string[] = [];
const waiters = { current: [] as Array<{ at: number; done: () => void }> };
let cancel: () => void = () => {};
let sequence = 0;
const probe = {
  sameSnapshot, installedFiles, FILE_BUDGET, switched, wishedNow, shownFor, readers: waiters,
  quiet: { current: false }, landed: { current: 0 }, target: { channel: 'STEAM_CN' }, diskState: 'ok',
  useRef: () => ({ current: disk }), useEffect: (f: () => () => void) => { cancel = f(); },
  setCatalog: set('catalog'), setLocalSnapshot: set('snapshot'), setDropped: set('dropped'), setNativeArt: set('nativeArt'),
  setLoaders: set('loaders'), setKeptLoaders: set('kept'), keptFor: () => [],
  isTauriRuntime: () => true, setLoading() {}, setLoadedFor(dir: string) { updates.push(dir); },
  settle() {}, setNotice() {}, errorText() { return 'failed'; }, zh: true,
  invoke: async () => ({ ready: true }),
  api: {
    workshopListLocalState: (dir: string) => new Promise<any[]>((done, fail) => { reads.push({ dir, done, fail }); }),
    listDroppedMods: async () => [],
  },
};
const poll = Function(...Object.keys(probe), 'return (installationId,revision)=>{' + stripTypeScriptTypes(pollCode) + '}')(...Object.values(probe));
const tick = () => new Promise<void>((done) => setImmediate(done));
const refresh = async (dir: string) => {
  cancel();
  const turn = ++sequence;
  waiters.current.push({ at: turn, done: () => callbacks.push(turn) });
  poll(dir, turn);
  await tick();
};
await refresh('A');
for (let n = 0; n < 20; n++) await refresh('A');
console.log('21 events during a large scan, initial reads:', reads.length);
assert.equal(reads.length, 1);
reads[0].done([local('stale')]);
await tick();
assert.equal(reads.length, 2);
assert.equal(updates.length, 0);
reads[1].done([local('after')]);
await tick();
assert.deepEqual(updates, ['A']);
assert.deepEqual(Object.keys(state.localStates), ['after']);
assert.equal(callbacks.length, 21, '结算等最新一轮');
await refresh('A');
await refresh('A');
await refresh('B');
assert.deepEqual(reads.slice(2).map((r) => r.dir), ['A', 'B']);
reads[3].done([local('new-dir')]);
reads[2].fail(Error('previous failed'));
await tick();
assert.equal(reads.length, 4);
assert.deepEqual(Object.keys(state.localStates), ['new-dir']);
await refresh('A');
await refresh('A');
reads[4].fail(Error('offline'));
await tick();
assert.equal(reads.length, 6);
reads[5].done([local('recovered')]);
await tick();
assert.deepEqual(Object.keys(state.localStates), ['recovered']);
await refresh('A');
await refresh('A');
cancel();
reads[6].done([]);
await tick();
assert.equal(reads.length, 7);
assert.equal(disk.size, 0);
assert.deepEqual(Object.keys(state.localStates), ['recovered']);
console.log('PASS disk scan coalescing, fresh reads after writes, directory changes, retries and cleanup');
