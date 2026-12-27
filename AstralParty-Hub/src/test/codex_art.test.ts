import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import type { EncyclopediaAssetOverride } from '../shared/encyclopediaMods.ts';

// Exercise the real hooks with fake IPC and effect cleanup. No artwork is read.
const source = readFileSync(new URL('../shared/encyclopediaMods.ts', import.meta.url), 'utf8')
  .replace(/^import .*$/gm, '').replace(/^export /gm, '');
const art = readFileSync(new URL('../xs/launcher/data/codex/art.tsx', import.meta.url), 'utf8');
const cards = readFileSync(new URL('../xs/launcher/data/codex/CardsPage.tsx', import.meta.url), 'utf8');
const characters = readFileSync(new URL('../xs/launcher/data/codex/CharactersPage.tsx', import.meta.url), 'utf8');
const runtime = readFileSync(new URL('../shared/runtime.ts', import.meta.url), 'utf8');
const runtimeCode = runtime.slice(runtime.indexOf('export function isTauriRuntime'), runtime.indexOf('export function routerBasename'))
  .replace(/^export /gm, '').replaceAll('import.meta', 'platform');
let storageReads = 0;
const platform = { env: { MODE: 'launcher', BASE_URL: '/hub/' } };
const routes = runInNewContext(stripTypeScriptTypes(runtimeCode) + '\n({ installedArtworkUrl, assetUrl })', {
  __TAURI_INTERNALS__: {}, platform, webApiBaseUrl: () => 'https://test.invalid',
  localStorage: { getItem(key: string) {
    storageReads++;
    if (key === 'extensions.channel') return 'STEAM_CN';
    return key === 'extensions.target.STEAM_CN' ? 'stale' : null;
  } },
});
const main = 'UT_HandCard_10001';
const spine = 'SpineHandCard_13020001';
const selected = 'new_folder-2';
const base = 'http://game-art.localhost/' + selected + '/';
assert.equal(routes.installedArtworkUrl(main, selected), base + main);
assert.equal(routes.assetUrl('/catalog/' + main + '.webp', selected), base + main);
for (const part of ['skeleton.skel', 'atlas.atlas', spine + '.png']) {
  assert.equal(routes.assetUrl('/catalog/spine/' + spine + '/' + part, selected), base + spine + '/' + part);
}
assert.equal(storageReads, 0, 'a resolved folder avoids reading preferences in every tile');
assert.equal(routes.installedArtworkUrl('../bad', selected), '');
for (const choice of [undefined, '', '../bad', 'x'.repeat(101)]) {
  assert.equal(routes.installedArtworkUrl(main, choice), 'http://game-art.localhost/stale/' + main);
}
assert.equal(routes.assetUrl('/catalog/video/demo.mp4', selected), 'https://test.invalid/xingshu-hub/catalog/video/demo.mp4');
platform.env.MODE = 'web';
assert.equal(routes.installedArtworkUrl(main, selected), '');
assert.equal(routes.assetUrl('/catalog/' + main + '.webp', selected), '/hub/catalog/' + main + '.webp');
assert.equal(routes.assetUrl('/catalog/spine/' + spine + '/atlas.atlas', selected), '/hub/catalog/spine/' + spine + '/atlas.atlas');
assert.match(art, /installedArtworkUrl\(asset, installationId\)/);
for (const page of [art, characters]) assert.match(page, /<ArtInstallation\.Provider value=\{codex\.installationId\}>/);
assert.match(cards, /assetUrl\(spine\.skeleton, mods\.installationId\)/);
assert.match(cards, /assetUrl\(spine\.atlas, mods\.installationId\)/);
assert.match(cards, /<CardFigure key=\{figure\}/);
const artMods = art.slice(art.indexOf('export function useArtMods('), art.indexOf('export type ArtMods')).replace('export ', '');
const launch = { installationId: '', target: { channel: 'STEAM_CN', targets: [{ id: 'foreign' }] } };
const keep = () => {};
const observer = art.slice(art.indexOf('const artVisibility'), art.indexOf('function ReplacedArt'));
// Run the actual mount state up to the JSX branch choosing a mod or original image.
const beginImage = art.indexOf('function ReplacedArt');
const replaced = art.slice(beginImage, art.indexOf('  return (', beginImage)) + '  return src;\n}';
let inSide = false;
const document = Object.assign(new EventTarget(), { hidden: false });
const visible = (shown: boolean) => {
  document.hidden = !shown;
  document.dispatchEvent(new Event('visibilitychange'));
};
const settle = () => new Promise(resolve => setImmediate(resolve));
const reads: { cmd: string; args: any; resolve: (value: any) => void; reject: () => void }[] = [];
const invoke = (cmd: string, args: unknown) =>
  new Promise((resolve, reject) => reads.push({ cmd, args, resolve, reject: () => reject(new Error('unavailable')) }));
const state: any[] = [];
let slot = 0;
const effects: (() => void)[] = [];
function useState(initial: unknown) {
  const i = slot++;
  if (!(i in state)) state[i] = typeof initial === 'function' ? initial() : initial;
  return [state[i], (value: unknown) => { state[i] = value; }];
}
function useMemo(fn: () => unknown, deps: unknown[]) {
  const i = slot++;
  if (!state[i] || deps.some((v, k) => !Object.is(v, state[i].deps[k]))) state[i] = { deps, value: fn() };
  return state[i].value;
}
function useEffect(fn: () => unknown, deps: unknown[]) {
  const i = slot++;
  useMemo(() => effects.push(() => { state[i]?.(); state[i] = fn(); }), deps);
}
const observers: Observer[] = [];
const resizes: SideResize[] = [];
class Observer {
  targets = new Set<object>();
  disconnected = false;
  callback: (rows: any[]) => void;
  options: IntersectionObserverInit;
  constructor(callback: (rows: any[]) => void, options: IntersectionObserverInit) {
    this.callback = callback;
    this.options = options;
    observers.push(this);
  }
  observe(target: object) { this.targets.add(target); }
  unobserve(target: object) { this.targets.delete(target); }
  disconnect() { this.disconnected = true; }
}
class SideResize {
  target?: object;
  changed: () => void;
  constructor(callback: () => void) { this.changed = callback; resizes.push(this); }
  observe(target: object) { this.target = target; }
  disconnect() { this.target = undefined; }
}
const hooks = runInNewContext(stripTypeScriptTypes([source, observer, artMods, replaced].join('\n')) +
  '\n({ requestPreview, previewKey, previewCache, previews, waiting, featured, remember, observeArt, ReplacedArt, useArtMods, useModTexturePreview, useEncyclopediaModOverrides, info: () => [active, cachedChars] });', {
  ArtInSide: {}, useContext: () => inSide,
  useLaunch: () => launch, useKept: (_key: string, value: boolean) => [value, keep],
  document, invoke, isTauriRuntime: () => true, isTauri: () => true, IntersectionObserver: Observer, ResizeObserver: SideResize,
  useState, useMemo, useRef: (initial: unknown) => state[slot++] ??= { current: initial },
  useCallback: (fn: unknown, deps: unknown[]) => useMemo(() => fn, deps), useEffect,
});
function render<T>(fn: () => T) {
  slot = 0;
  const value = fn();
  for (const effect of effects.splice(0)) effect();
  return value;
}
const item = (id: number) => ({ assetName: String(id), bundlePath: 'images', sha256: 'v1',
  entityId: String(id), kind: 'card', enabled: true } as EncyclopediaAssetOverride);
const tile = item(123);
const report = (id: string) => ({ installationId: id, installedMods: [], overrides: [tile] });
const book = (id: string) => render(() => hooks.useEncyclopediaModOverrides('card', id));
const mods = () => render(() => hooks.useArtMods('card'));
assert.equal(mods().replacedCount, 0);
await settle();
const cn = mods();
assert.equal(mods(), cn, 'moving focus reuses stable artwork props');
launch.target.channel = 'TAPTAP';
assert.notEqual(mods(), cn, 'original artwork URLs can change even if neither channel has a registered folder');
assert.equal(reads.length, 0, 'no folder in this channel must not trigger a scan or borrow a different channel');
state.length = 0;
book('a');
book('b');
book('a');
assert.equal(reads.length, 2, 'sharing a pending report does not scan game directories again');
assert.ok(reads.every(r => r.cmd === 'get_encyclopedia_mod_overrides'));
reads.shift()!.resolve(report('a'));
await settle();
assert.equal(book('a').replacedCount, 1);
reads.shift()!.resolve(report('b'));
await settle();
assert.equal(book('a').installationId, 'a', 'late reports cannot replace the selected game');
assert.equal(book('b').replacedCount, 0, 'old artwork is hidden even before effect cleanup');
reads.shift()!.resolve(report('other'));
await settle();
assert.equal(book('b').replacedCount, 0);
state.length = 0;

const image = (id: string, enabled = true) => render(() => hooks.useModTexturePreview(id, tile, enabled));
assert.equal(image('a').src, null);
reads.shift()!.resolve('art A');
await settle();
assert.equal(image('a').src, 'art A');
assert.equal(image('b').src, null, 'never paint installation A under installation B');
assert.equal(image('b', false).src, null);
reads.shift()!.resolve('late B');
await settle();
assert.equal(image('b').src, null);
reads.shift()!.reject();
await settle();
assert.equal(image('b').loading, false);
image('b', false);
assert.equal(image('a').src, 'art A', 'a cached full quality preview is ready on first paint');

const unsigned = { ...tile, sha256: '' };
assert.equal(hooks.previewKey('a', unsigned), hooks.previewKey('a', unsigned));
assert.notEqual(hooks.previewKey('a', unsigned), hooks.previewKey('a', { ...unsigned }));
const got: number[] = [];
const enqueue = (i: number) => hooks.requestPreview('tile-' + i, 'a', item(i), () => got.push(i));
const cancel = Array.from({ length: 60 }, (_, i) => enqueue(i));
assert.equal(reads.length, 3, 'bound simultaneous native texture extraction');
assert.equal(hooks.waiting.size, 57);
const duplicate = enqueue(0);
assert.equal(reads.length, 3);
cancel[0]();
for (let i = 3; i < 59; i++) cancel[i]();
visible(false);
for (const r of reads.splice(0)) r.resolve('preview');
await settle();
assert.deepEqual(got, [0, 1, 2]);
assert.equal(reads.length, 0, 'wait for visibility to start the next extraction');
visible(true);
assert.equal(reads.length, 1);
assert.equal(reads[0].args.assetName, '59');
reads.shift()!.resolve('last');
await settle();
duplicate();
assert.equal(hooks.previews.size, 0);
assert.equal(hooks.info()[0], 0);

// The selected card is also in the grid. A click should promote its pending
// extraction, without a second IPC or interrupting the three current reads.
state.length = 0;
const page = Array.from({ length: 24 }, (_, i) => item(i));
const choice = (i: number, focused = true, near = true) =>
  render(() => hooks.useModTexturePreview('grid', page[i], near, focused));
const stopTiles = page.map(row => hooks.requestPreview(hooks.previewKey('grid', row), 'grid', row, () => {}));
const batch = async () => {
  const active = reads.splice(0);
  assert.ok(active.length > 0 && active.length <= 3);
  for (const r of active) r.resolve('image-' + r.args.assetName);
  await settle();
  return active.map(r => Number(r.args.assetName));
};
choice(22);
assert.deepEqual(await batch(), [0, 1, 2]);
assert.deepEqual(await batch(), [22, 3, 4], 'the first free slot goes to the selected card');
assert.equal(choice(22).src, 'image-22');
choice(23);
choice(21);
assert.deepEqual(await batch(), [5, 6, 7]);
assert.deepEqual(await batch(), [21, 8, 9], 'a new selection restores the previous tile to normal order');
choice(23);
choice(23, false);
assert.deepEqual(await batch(), [10, 11, 12]);
assert.deepEqual(await batch(), [13, 14, 15], 'a detail inside only the preload margin is no longer urgent');
choice(23);
choice(23, false, false);
assert.deepEqual(await batch(), [16, 17, 18]);
assert.deepEqual(await batch(), [19, 20, 23], 'leaving the detail keeps its grid subscription in order');
stopTiles.forEach(stop => stop());
assert.equal(reads.length, 0);
assert.equal(hooks.previews.size, 0);
assert.equal(hooks.featured.size, 0);
assert.equal(hooks.info()[0], 0);

// Two details can refer to the same asset. Dropping one does not demote
// the other. Unmounting the last viewer cancels the queued task entirely.
visible(false);
state.length = 0;
const queued = () => render(() => hooks.useModTexturePreview('other', tile, true, true));
queued();
const firstViewer = state.splice(0);
queued();
assert.equal(hooks.featured.size, 1);
const unmount = () => state.splice(0).forEach(entry => { if (typeof entry === 'function') entry(); });
unmount();
assert.equal(hooks.featured.size, 1);
state.push(...firstViewer);
unmount();
assert.equal(hooks.featured.size, 0);
assert.equal(hooks.waiting.size, 0);
visible(true);
assert.equal(reads.length, 0);
for (let i = 0; i < 65; i++) hooks.remember('lru-' + i, 'value');
assert.equal(hooks.previewCache.size, 64);
assert.equal(hooks.previewCache.has('lru-0'), false);
hooks.requestPreview('lru-1', 'a', item(1), () => {});
hooks.remember('extra', 'value');
assert.equal(hooks.previewCache.has('lru-1'), true);
assert.equal(hooks.previewCache.has('lru-2'), false);
const large = 'X'.repeat(13 * 1024 * 1024);
hooks.remember('large1', large);
hooks.remember('large2', large);
assert.equal(hooks.previewCache.size, 1);
assert.equal(hooks.info()[1], large.length);
hooks.remember('oversize', large + large);
assert.equal(hooks.previewCache.has('oversize'), false);

const shell = {};
const side = { clientHeight: 360, scrollHeight: 360 };
const cell = (panel?: object, page: object | null = shell, figure = false) => ({
  closest: (name: string) => name === '.xs-shell-content' ? page : name === '.xs-codex-side' ? panel ?? null
    : name === '.xs-codex-figure' && figure ? {} : null,
});
const elements = Array.from({ length: 80 }, () => cell());
const events: boolean[] = [];
const watch = (element: object) => hooks.observeArt(element, (flag: boolean) => events.push(flag));
const off = elements.map(watch);
const portrait = cell(side);
const stopPortrait = watch(portrait), stopSkin = watch(cell(side));
assert.equal(observers.length, 1, 'a short detail panel shares the page scroller');
const outer = observers[0];
assert.equal(outer.options.root, shell);
assert.equal(outer.options.rootMargin, '220px');
assert.equal(outer.targets.size, 82);
assert.equal(resizes.length, 1);
assert.equal(resizes[0].target, side);
side.clientHeight = 260;
side.scrollHeight = 940;
resizes[0].changed();
assert.equal(observers.length, 2, 'a newly scrollable legacy panel gets its own preload area');
const inner = observers[1];
assert.equal(inner.options.root, side);
assert.equal(inner.options.rootMargin, '220px');
assert.equal(inner.targets.size, 2);
assert.equal(outer.targets.size, 80);
outer.callback([{ target: portrait, isIntersecting: false }]);
inner.callback([{ target: portrait, isIntersecting: true }]);
assert.deepEqual(events, [true], 'ignore late notifications from the previous root');
stopSkin();
assert.equal(inner.targets.size, 1);
side.clientHeight = side.scrollHeight;
resizes[0].changed();
assert.ok(inner.disconnected);
assert.ok(outer.targets.has(portrait));
stopPortrait();
assert.equal(resizes[0].target, undefined);
outer.callback([{ target: elements[0], isIntersecting: false }]);
off.forEach(stop => stop());
outer.callback([{ target: elements[0], isIntersecting: true }]);
assert.deepEqual(events, [true, false]);
assert.ok(outer.disconnected);

Object.assign(Observer.prototype, { scrollMargin: '0px' });
side.clientHeight = 260;
const stopGrid = watch(cell()), stopDetail = watch(cell(side));
assert.equal(observers.length, 3, 'one modern observer covers both scrollports');
const modern = observers[2];
assert.equal(modern.options.root, shell);
assert.equal(modern.options.scrollMargin, '220px');
assert.equal(modern.options.rootMargin, undefined, 'do not double the margin on the shell');
assert.equal(resizes.length, 1, 'nested scroll margins follow panel resizes automatically');
stopGrid();
assert.equal(modern.disconnected, false);
stopDetail();
assert.ok(modern.disconnected);
const stopOutside = watch(cell(undefined, null));
assert.equal(observers[3].options.root, null);
assert.equal(observers[3].options.rootMargin, '220px');
stopOutside();
const selectedArt = cell(side, shell, true), skinTile = cell();
const detailVisibility: boolean[] = [];
const mark = (value: boolean) => detailVisibility.push(value);
const offSkin = hooks.observeArt(skinTile, keep, mark);
const offDetail = hooks.observeArt(selectedArt, keep, mark);
const preload = observers[4], onScreen = observers[5];
assert.equal(preload.targets.size, 2);
assert.ok(onScreen.targets.has(selectedArt));
assert.ok(!onScreen.targets.has(skinTile), 'skin preview cells are ordinary thumbnails');
assert.equal(onScreen.options.rootMargin, undefined);
assert.equal(onScreen.options.scrollMargin, undefined);
preload.callback([{ target: selectedArt, isIntersecting: true }]);
assert.deepEqual(detailVisibility, []);
onScreen.callback([{ target: selectedArt, isIntersecting: true }, { target: selectedArt, isIntersecting: false }]);
assert.deepEqual(detailVisibility, [true, false], 'priority ends before leaving the preload area');
offDetail();
assert.ok(onScreen.disconnected);
offSkin();

// Mount before the first visibility notification. A warm detail must not
// flash the original, but neither a cold detail nor the wall starts work yet.
const figure = (override = tile, installationId = 'warm', preview = true) =>
  render(() => hooks.ReplacedArt({ installationId, override, preview }));
hooks.remember(hooks.previewKey('warm', tile), 'hot');
inSide = true;
state.push({ current: selectedArt });
const firstObserver = observers.length;
assert.equal(figure(), 'hot', 'detail uses a warm preview before intersection is known');
assert.match(art, /<ArtInSide\.Provider value=\{true\}>/);
assert.match(art, /<ReplacedArt [^>]+ preview=\{preview\}/);
assert.equal(figure(tile, 'other'), null);
assert.equal(figure({ ...tile, sha256: 'changed' }), null);
assert.equal(figure({ ...tile, bundlePath: 'another' }), null);
assert.equal(figure(unsigned), null);
assert.equal(reads.length, 0, 'no speculative extraction');
const near = observers[firstObserver];
near.callback([{ target: selectedArt, isIntersecting: true }]);
assert.equal(figure(), 'hot');
near.callback([{ target: selectedArt, isIntersecting: false }]);
assert.equal(figure(), null, 'a known distant detail releases its image');
unmount();
assert.equal(figure(tile, 'warm', false), null, 'related thumbnails stay lazy in the side panel');
unmount();
inSide = false;
for (const row of page) {
  hooks.remember(hooks.previewKey('warm', row), 'hot-' + row.assetName);
  assert.equal(figure(row), null, 'the skin grid also uses preview, but is not the selected detail');
  unmount();
}
assert.equal(reads.length, 0);
assert.ok(observers.every(observer => observer.disconnected && !observer.targets.size));
console.log('PASS codex reports, preview identity, cancellation, bounded cache and shared visibility');
