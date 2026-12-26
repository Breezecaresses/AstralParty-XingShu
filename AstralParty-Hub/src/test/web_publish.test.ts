import assert from 'node:assert/strict';
import { deflateRawSync } from 'node:zlib';
import { headline, blank, filledWords, followed, hasId, idFixed, insideWords, isBad, isCode, isRefused, isTucked, lineOf, missing, pickTrouble, slugFor, spotOf, stageOf, stepsOf, tooBig, toCreate, toSubmit, troublesOf, withFile, type Draft, type Sdk, type Spot } from '../xs/web/publish/rules.ts';
import { lookInside } from '../xs/web/publish/inside.ts';
import { openZip } from '../xs/web/publish/zip.ts';
import type { WorkshopModItem } from '../shared/workshopClient.ts';

/** 拼一个压缩包。 */
function pack(files: Record<string, string>, { note = '', locked = false, store = false, naming = (path: string) => new TextEncoder().encode(path) } = {}): Blob {
  const parts: Uint8Array[] = [];
  const list: Uint8Array[] = [];
  let at = 0;
  const words = new TextEncoder();
  for (const [path, text] of Object.entries(files)) {
    const name = naming(path);
    const raw = words.encode(text);
    const body = store ? raw : new Uint8Array(deflateRawSync(raw));
    const how = store ? 0 : 8;
    const local = new DataView(new ArrayBuffer(30));
    local.setUint32(0, 0x04034b50, true);
    local.setUint16(8, how, true);
    local.setUint16(26, name.length, true);
    // 这里的附加数据和目录里的不一样长，读的时候要按这里的算。
    local.setUint16(28, 4, true);
    parts.push(new Uint8Array(local.buffer), name, new Uint8Array(4), body);
    const entry = new DataView(new ArrayBuffer(46));
    entry.setUint32(0, 0x02014b50, true);
    entry.setUint16(8, locked ? 1 : 0, true);
    entry.setUint16(10, how, true);
    entry.setUint32(20, body.length, true);
    entry.setUint32(24, raw.length, true);
    entry.setUint16(28, name.length, true);
    entry.setUint32(42, at, true);
    list.push(new Uint8Array(entry.buffer), name);
    at += 30 + name.length + 4 + body.length;
  }
  const size = list.reduce((sum, one) => sum + one.length, 0);
  const end = new DataView(new ArrayBuffer(22));
  end.setUint32(0, 0x06054b50, true);
  end.setUint16(10, Object.keys(files).length, true);
  end.setUint32(12, size, true);
  end.setUint32(16, at, true);
  const tail = words.encode(note);
  end.setUint16(20, tail.length, true);
  return new Blob([...parts, ...list, new Uint8Array(end.buffer), tail] as BlobPart[]);
}

const PLUGIN = JSON.stringify({ id: 'org.me.mapnote', name: '地图便签', version: '1.2.0', description: '在格子上写一句话。' });
const plugin = pack({ 'org.me.mapnote/plugin.json': `\uFEFF${PLUGIN}`, 'org.me.mapnote/MapNote.dll': 'x', 'org.me.mapnote/icons.bundle': 'y' });

/* -- 读压缩包 -- */
{
  const zip = await openZip(plugin);
  assert.deepEqual(zip?.names, ['org.me.mapnote/plugin.json', 'org.me.mapnote/MapNote.dll', 'org.me.mapnote/icons.bundle']);
  assert.equal(await zip?.read('org.me.mapnote/MapNote.dll'), 'x');
  assert.equal(await zip?.read('没有这个'), null);
  assert.equal(await (await openZip(pack({ 'a.txt': '没有压缩的' }, { store: true })))?.read('a.txt'), '没有压缩的');
  assert.equal(await (await openZip(pack({ 'a.txt': '加了密' }, { locked: true })))?.read('a.txt'), null);
  assert.equal(await (await openZip(pack({ 'a.txt': '后面带注释' }, { note: '打包工具写的一句话' })))?.read('a.txt'), '后面带注释');
  assert.deepEqual((await openZip(pack({ '文件夹\\里面.txt': '1' })))?.names, ['文件夹/里面.txt']);
  // 中文 Windows 上有的压缩工具按 GBK 存文件名：一个都不能少，也读得出来。
  const GBK: Record<string, number[]> = { 白: [0xb0, 0xd7], 黑: [0xba, 0xda], 色: [0xc9, 0xab] };
  const naming = (path: string) => new Uint8Array([...path].flatMap((one) => GBK[one] ?? [one.charCodeAt(0)]));
  const colours = await openZip(pack({ '白色.bundle': '1', '黑色.bundle': '2' }, { naming }));
  assert.deepEqual(colours?.names, ['白色.bundle', '黑色.bundle']);
  assert.equal(await colours?.read('黑色.bundle'), '2');
  // 解开以后特别大的不读完。
  assert.equal(await (await openZip(pack({ 'a.txt': 'a'.repeat(400_000) })))?.read('a.txt'), null);
  assert.equal(await openZip(new Blob(['这不是压缩包'])), null);
  assert.equal(await openZip(new Blob([])), null);
  // 只剩后半截的包：目录的位置对不上。
  assert.equal(await openZip(plugin.slice(200)), null);
}

/* -- 里面有什么 -- */
const inside = await lookInside(plugin);
assert.deepEqual(inside, { files: 3, code: 1, packs: 1, plugin: true, id: 'org.me.mapnote', name: '地图便签', version: '1.2.0', text: '在格子上写一句话。' });
assert.equal(await lookInside(new Blob(['x'])), null);
{
  const skin = await lookInside(pack({ 'a.bundle': '1', 'readme.txt': '2' }));
  assert.deepEqual(skin, { files: 2, code: 0, packs: 1, plugin: false, id: '', name: '', version: '', text: '' });
  const xspkg = await lookInside(pack({ 'manifest.json': JSON.stringify({ package: { id: 'x.y', name: '卡面', version: '2.0' } }), 'files/a.bundle': '1' }));
  assert.equal(xspkg?.name, '卡面');
  assert.equal(xspkg?.version, '2.0');
  // 苹果电脑打的包：每个文件多一个同名的“._”，不算进去。
  const apple = await lookInside(pack({ 'a/plugin.json': '{"name":"甲"}', 'a/a.dll': '1', '__MACOSX/a/._plugin.json': 'x', '__MACOSX/a/._a.dll': 'x', 'a/._a.dll': 'x', 'a/.DS_Store': 'x' }));
  assert.deepEqual([apple?.files, apple?.code, apple?.name], [2, 1, '甲']);
  // 里面还带着别的插件时，认最外层的那个。
  assert.equal((await lookInside(pack({ 'a/样例/b/plugin.json': '{"name":"样例"}', 'a/plugin.json': '{"name":"外层"}' })))?.name, '外层');
  // 别的 manifest.json、写坏了的 plugin.json 都不能让这一页出错。
  assert.equal((await lookInside(pack({ 'manifest.json': '[1]' })))?.name, '');
  assert.equal((await lookInside(pack({ 'a/plugin.json': '{坏的', 'a/a.dll': '' })))?.plugin, true);
  assert.equal((await lookInside(pack({ 'a/plugin.json': '{"name":3}', 'a/a.dll': '' })))?.name, '');
}

/* -- 填表 -- */
const plain: Sdk = { on: false, id: '' };
const guide: Sdk = { on: true, id: 'org.me.mapnote' };
const none: ReadonlySet<keyof Draft> = new Set();
const file = (name: string, size = 100) => ({ name, size }) as File;
const MB = 1024 * 1024;

const zip = file('org.me.mapnote-1.2.0.zip');
const filled = withFile(blank(plain), none, zip, inside, plain);
assert.equal(filled.name, '地图便签');
assert.equal(filled.version, '1.2.0');
assert.equal(filled.pluginId, 'org.me.mapnote');
assert.equal(filled.type, 'tool');
assert.equal(filled.tags, '星枢插件');
assert.deepEqual(filled.platforms, []); // 含代码的只勾自己测过的
assert.equal(blank(plain).platforms.length, 4);
// 自己写过的不盖掉；没有写过的，换成新文件里的。
{
  const own = withFile({ ...filled, name: '我起的名字' }, new Set<keyof Draft>(['name']), file('b.zip'), { ...inside!, name: '另一个', version: '3.0', text: '' }, plain);
  assert.equal(own.name, '我起的名字');
  assert.equal(own.version, '3.0');
  assert.equal(own.text, '');
}

/* 走哪个接口：含代码的不能走“建立页面”那个 */
assert.equal(isCode(filled, plain), true);
assert.equal(isCode({ way: 'file', inside: { ...inside!, code: 0 }, type: 'tool' }, plain), false);
assert.equal(isCode({ way: 'link', inside: null, type: 'tool' }, plain), true);
assert.equal(isCode({ way: 'link', inside: null, type: 'skin' }, plain), false);
assert.equal(isCode({ way: 'file', inside: null, type: 'tool' }, plain), true);
assert.equal(isCode({ way: 'later', inside, type: 'tool' }, guide), false);
assert.equal(isCode({ way: 'link', inside: null, type: 'skin' }, guide), true);
assert.equal(hasId({ way: 'link', inside: null, type: 'tool' }, plain), false);
assert.equal(hasId({ way: 'link', inside: null, type: 'tool' }, guide), true);
assert.equal(idFixed({ inside }), true);
assert.equal(idFixed({ inside: { ...inside!, id: '' } }), false);

/* 还差什么 */
const left = (draft: Draft, sdk = plain) => missing(troublesOf(draft, sdk, true));
assert.deepEqual(left(filled), ['platforms', 'game']);
assert.deepEqual(left({ ...filled, platforms: ['STEAM_CN'], game: '3.3.0' }), []);
assert.deepEqual(left(blank(plain)), ['file', 'name', 'type', 'text', 'game', 'slug']);
assert.deepEqual(left({ ...blank(plain), way: 'later' }), ['name', 'type', 'text', 'game', 'slug']);
assert.deepEqual(left({ ...blank(plain), way: 'link' }), ['link', 'name', 'type', 'text', 'game', 'slug']);
const skin: Draft = { ...blank(plain), file: file('skin.zip'), inside: { files: 2, code: 0, packs: 1, plugin: false, id: '', name: '', version: '', text: '' }, name: '月下', text: '换一身衣服。', type: 'skin', game: '3.3.0', slug: 'moon' };
assert.deepEqual(left(skin), []);
assert.deepEqual(left({ ...skin, version: '' }), ['version']);
assert.deepEqual(left({ ...skin, version: '1 0' }), ['version']);
assert.deepEqual(left({ ...skin, file: file('skin.rar') }), ['file']);
assert.match(troublesOf({ ...skin, file: file('skin.zip', 40 * MB) }, plain, true).file ?? '', /40 MB.*下载地址/u);
assert.equal(tooBig(file('a.zip', 32 * MB)), false);
assert.equal(tooBig(file('a.zip', 32 * MB + 1)), true);
assert.equal(pickTrouble(file('a.zip', 400 * MB), plain, true), '');
assert.notEqual(pickTrouble(file('a.rar', 400 * MB), plain, true), '');
assert.notEqual(pickTrouble(file('a.zip', 0), plain, true), '');
assert.equal(pickTrouble(file('a.xspkg'), plain, true), '');
// 从插件指南来的只收 .zip，不能说别的格式也行。
for (const name of ['a.xspkg', 'a.rar']) assert.match(pickTrouble(file(name), guide, true), /\.zip/u);
assert.doesNotMatch(pickTrouble(file('a.rar'), guide, true), /xspkg/u);
// 含代码的只收 .zip：那个接口不收 .apmm，.xspkg 里也不能有代码。
assert.match(troublesOf({ ...filled, file: file('a.xspkg') }, plain, true).file ?? '', /\.zip/u);
assert.notEqual(troublesOf({ ...skin }, guide, true).file, undefined);
// 含代码的不问版本号和网址：那个接口不收。
assert.equal(troublesOf({ ...filled, version: '', slug: '' }, plain, true).version, undefined);
assert.equal(troublesOf({ ...filled, version: '', slug: '' }, plain, true).slug, undefined);
// 插件 ID
{
  const id = (pluginId: string, name = 'a.zip', sdk = guide) => troublesOf({ ...blank(sdk), file: file(name), inside: null, pluginId }, sdk, true).pluginId;
  assert.equal(id('org.me.mapnote'), undefined);
  assert.ok(id(''));
  assert.ok(id('MapNote'));
  assert.ok(id('com.example.hello'));
  assert.ok(id('org.me.other', 'org.me.mapnote-1.2.0.zip'));
  assert.ok(id('org.me.mapnote', 'XingShu-SDK.zip'));
  // 读到了 plugin.json 就以它为准，文件叫什么都可以。
  const read = (value: string, name: string) => troublesOf({ ...filled, file: file(name), pluginId: value, inside: { ...inside!, id: value } }, plain, true).pluginId;
  assert.equal(read('org.me.mapnote', 'org.me.other-1.0.0.zip'), undefined);
  assert.match(read('MapNote', 'a.zip') ?? '', /重新打包/u);
  assert.ok(read('com.example.hello', 'a.zip'));
  // 普通的插件包没有 plugin.json 时，不强求 ID。
  assert.equal(troublesOf({ ...filled, inside: { ...inside!, plugin: false, id: '' }, pluginId: '' }, plain, true).pluginId, undefined);
}
assert.equal(isTucked('slug'), true);
assert.equal(isTucked('name'), false);

assert.equal(headline(3, 'file', true), '还差三项。');
assert.equal(headline(2, 'file', true), '还差两项。');
assert.equal(headline(12, 'file', true), '还差 12 项。');
assert.equal(headline(0, 'file', true), '可以投稿了。');
assert.equal(headline(0, 'later', true), '可以建立页面了。');
assert.equal(headline(1, 'file', false), '1 thing left.');

/* 文件那一条 */
assert.equal(insideWords(inside, true), '里面有 1 个代码文件，由管理员审核代码。');
assert.equal(insideWords({ ...inside!, code: 0, packs: 2 }, true), '里面有 2 个资源包。');
assert.equal(filledWords(filled, none, plain, true), '名称、简介和插件 ID 已经照文件里写的填好。');
assert.equal(filledWords({ ...skin, inside: { ...skin.inside!, name: '月下', version: '1.1' } }, none, plain, true), '名称和版本号已经照文件里写的填好。');
assert.equal(filledWords(filled, new Set<keyof Draft>(['name', 'text']), plain, true), '插件 ID 已经照文件里写的填好。');
assert.equal(filledWords(skin, none, plain, true), '');

/* 网址 */
assert.equal(slugFor(filled, 'mod-1'), 'mapnote');
assert.equal(slugFor({ inside: null, name: 'Moon Dress!', file: null }, 'mod-1'), 'moon-dress');
assert.equal(slugFor({ inside: null, name: '月下', file: file('Moon_v1.2.0.zip') }, 'mod-1'), 'moon');
assert.equal(slugFor({ inside: null, name: '月下', file: file('月下.zip') }, 'mod-1'), 'mod-1');
assert.equal(slugFor({ inside: null, name: 'a'.repeat(90), file: null }, 'mod-1').length, 42);

/* 名称最多 60 个字，和管理页里一样 */
assert.equal(troublesOf({ ...filled, name: '字'.repeat(60) }, plain, true).name, undefined);
assert.ok(troublesOf({ ...filled, name: '字'.repeat(61) }, plain, true).name);

/* 先动手填了插件 ID，再选文件：以文件里写的为准，那一格这时改不了 */
{
  const typed = { ...blank(guide), way: 'link' as const, pluginId: 'org.me.mapnot' };
  const picked = followed(withFile(typed, new Set(['pluginId'] as const), zip, inside, guide), new Set(['pluginId'] as const), guide, 'x');
  assert.equal(picked.pluginId, 'org.me.mapnote');
  assert.equal(toSubmit(picked, guide, '我', '').targetInfo, 'xingshu/plugins/org.me.mapnote/');
  assert.equal(followed(typed, new Set(['pluginId'] as const), guide, 'x').pluginId, 'org.me.mapnot', '没有文件时照填的');
}

/* 没有动手填过的，跟着别的变 */
{
  const linked: Draft = { ...blank(plain), way: 'link', name: 'Moon' };
  assert.equal(followed(linked, none, plain, 'mod-1').slug, 'moon');
  assert.equal(followed({ ...linked, slug: 'mine' }, new Set<keyof Draft>(['slug']), plain, 'mod-1').slug, 'mine');
  assert.equal(followed({ ...linked, type: 'skin' }, none, plain, 'mod-1').platforms.length, 4);
  assert.deepEqual(followed({ ...linked, type: 'tool' }, none, plain, 'mod-1').platforms, [], '含代码的，平台要自己勾');
  assert.deepEqual(followed({ ...linked, type: 'tool', platforms: ['TAPTAP'] }, new Set<keyof Draft>(['platforms']), plain, 'mod-1').platforms, ['TAPTAP']);
}

/* 交给服务器的 */
{
  const sent = toSubmit({ ...filled, platforms: ['STEAM_CN', 'TAPTAP'], game: '3.3.0' }, plain, '作者', 't');
  assert.equal(sent.category, 'optimization');
  assert.equal(sent.targetInfo, 'xingshu/plugins/org.me.mapnote/');
  assert.equal(sent.platforms, 'STEAM_CN,TAPTAP');
  assert.equal(sent.archiveFile, zip);
  assert.equal(sent.externalUrl, '');
  // 太大的文件改成下载地址以后，文件本身不能再发出去。
  const linked = toSubmit({ ...filled, way: 'link', link: 'https://example.com/a.zip' }, plain, '作者', 't');
  assert.equal(linked.archiveFile, null);
  assert.equal(linked.externalUrl, 'https://example.com/a.zip');
  const made = toCreate({ ...skin, slug: ' Moon ', visibility: 'private', tags: '皮肤，月亮，皮肤' });
  assert.equal(made.slug, 'moon');
  assert.equal(made.visibility, 'private');
  assert.equal(made.tags, '皮肤,月亮');
  assert.equal(made.category, 'skin');
  assert.equal(toCreate({ ...skin, way: 'later' }).archiveFile, null);
}

/* 服务器的话写到哪一格 */
const spots: Array<[string, boolean, Spot | null]> = [
  ['网址标识已被占用', false, 'slug'],
  ['网址标识已被占用', true, null],
  ['Mod 名称至少需要 2 个字符', true, 'name'],
  ['请填写有效的游戏版本', true, 'game'],
  ['预览图不能超过 2 MB', false, 'cover'],
  ['简介至少需要 4 个字', false, 'text'],
  ['上传文件体积过大，请选择较小的图片重试（HTTP 413）', false, null],
  ['服务器忙', false, null],
];
for (const [said, code, spot] of spots) assert.equal(spotOf(said, code), spot, said);

/* 正在审核的 */
const item = (part: Partial<WorkshopModItem>) => ({ status: 'approved', versions: [], ...part }) as WorkshopModItem;
const version = (reviewStatus: string, publishedAt: string, more = {}) => ({ version: '1.1', reviewStatus, publishedAt, ...more }) as NonNullable<WorkshopModItem['versions']>[number];
assert.equal(stageOf(item({ status: 'pending' })), 'review');
assert.equal(stageOf(item({ status: 'rejected' })), 'refused');
assert.equal(stageOf(item({})), null);
assert.equal(stageOf(item({ status: 'hidden' })), null);
assert.equal(stageOf(item({ versions: [version('approved', '2026-12-01T00:00:00Z'), version('pending', '2026-12-20T00:00:00Z')], pendingVersionCount: 1 })), 'update');
assert.equal(stageOf(item({ versions: [version('approved', '2026-12-01T00:00:00Z'), version('rejected', '2026-12-20T00:00:00Z')] })), 'updateRefused');
// 以前有一个没有通过，后来重新传的已经通过了：不用再提。
assert.equal(stageOf(item({ versions: [version('rejected', '2026-12-01T00:00:00Z'), version('approved', '2026-12-20T00:00:00Z')] })), null);
assert.equal(stageOf(item({ status: 'unpublished' })), 'down');
assert.deepEqual(stepsOf('review', true), { words: ['已投稿', '审核中', '上架'], at: 1 });
assert.deepEqual(stepsOf('update', true), { words: ['已上传', '新版本审核中', '更新'], at: 1 });
assert.deepEqual(stepsOf('down', true), { words: ['已投稿', '已上架', '已下架'], at: 2 });
assert.deepEqual((['review', 'update', 'refused', 'updateRefused', 'down'] as const).filter(isBad), ['refused', 'updateRefused', 'down']);
assert.equal(isRefused('down'), false, '下架的不是传个新版本就行');
assert.equal(lineOf(item({ reviewNote: '素材来源有争议。' }), 'down', true), '审核说明：素材来源有争议。');
assert.doesNotMatch(lineOf(item({}), 'down', true), /上传新版本/u);
assert.match(lineOf(item({}), 'review', true), /其他人才能看到/u);
assert.doesNotMatch(lineOf(item({ visibility: 'private' }), 'review', true), /其他人/u);
assert.equal(lineOf(item({ reviewNote: ' 请注明素材来源。 ' }), 'refused', true), '审核说明：请注明素材来源。');
assert.match(lineOf(item({}), 'refused', true), /重新审核/u);
assert.match(lineOf(item({ version: '1.0', versions: [version('pending', '2026-12-20T00:00:00Z')], pendingVersionCount: 1 }), 'update', true), /上传了 1\.1。玩家现在下载到的是 1\.0。/u);

console.log('web publish page: ok');
