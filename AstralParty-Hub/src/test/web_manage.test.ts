import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { LICENSE_PRESET_OPTIONS } from '../shared/licenseCatalog.ts';
import { WORKSHOP_UPLOAD_CHANNEL_PRESETS } from '../shared/workshopClient.ts';
import { changesOf, lengthOf, pictureTrouble, settle, textTrouble } from '../xs/web/form/edits.ts';
import { inTurn } from '../xs/web/inTurn.ts';
import {
  addUpdate, archiveTrouble, bump, canManage, COVER_LIMIT, dateOf, hasPlatform, homeOf, isAuthor, leaveWords, licenseIn, linkTrouble, MOST_UPDATES, mostTags, nextVersion, platformWords, presetFor, presetOf, PRESETS,
  removeUpdate, replaceUpdate, SHOT_LIMIT, slugTrouble, stateOf, stays, tagsText, tagsToSave, tagsTrouble, tidyTags, tidyVideo, togglePlatform, updateKeys, updateRows, versionRows, versionToTell, versionTrouble, videoTrouble, waitingOf,
} from '../xs/web/mod/manage/rules.ts';

const PC4 = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'];
const MB = 1024 * 1024;
const item = (more: Record<string, unknown>) => ({ status: 'approved', visibility: 'public', version: null, versions: [], platforms: [], changelog: [], ...more }) as never;
const file = (version: string, more: Record<string, unknown> = {}) => ({ id: version, version, platforms: PC4, reviewStatus: 'approved', ...more });

/* -- 草稿：只记改动过的几项 -- */
{
  interface Draft { name: string; tags: string; platforms: string[] }
  const base: Draft = { name: '旧名字', tags: '皮肤', platforms: ['STEAM_CN'] };
  assert.deepEqual(changesOf(base, { name: '新名字' }), { name: '新名字' });
  assert.deepEqual(changesOf(base, { name: '旧名字', platforms: ['STEAM_CN'] }), {}, '改回原样不算改动，数组看内容');
  assert.deepEqual(changesOf(base, { platforms: ['STEAM_CN', 'TAPTAP'] }), { platforms: ['STEAM_CN', 'TAPTAP'] });

  // 别的节保存以后带回新数据：没改过的跟着变新，改过没保存的还在。
  const fresher: Draft = { ...base, tags: '皮肤，立绘' };
  const edits = changesOf(base, { name: '新名字' });
  assert.deepEqual({ ...fresher, ...changesOf(fresher, edits) }, { name: '新名字', tags: '皮肤，立绘', platforms: ['STEAM_CN'] });

  // 保存时服务器把写法改了一点（比如去掉空格），也算保存好了；等待时又改过的留着。
  assert.deepEqual(settle({ name: ' 新名字 ' }, { name: ' 新名字 ' }), {});
  assert.deepEqual(settle({ name: '又改了', tags: '卡面' }, { name: '新名字', tags: '卡面' }), { name: '又改了' });
  assert.deepEqual(settle<Draft>({ platforms: ['TAPTAP'] }, { platforms: ['TAPTAP'] }), {});
}

/* -- 现状那句话 -- */
const say = (more: Record<string, unknown>, name = '帧率解锁', zh = true) => stateOf(item(more), name, zh).title;
assert.equal(say({}), '帧率解锁已经上架。');
assert.equal(say({ versions: [file('1.0'), file('1.1', { reviewStatus: 'pending' })] }), '帧率解锁已经上架，1 个新版本正在等待审核。');
assert.equal(say({ pendingVersionCount: 2 }), '帧率解锁已经上架，2 个新版本正在等待审核。');
assert.equal(say({ status: undefined }), '帧率解锁已经上架。', '没有写状态的是早就上架的');
assert.equal(say({ status: 'pending', versions: [file('1.0', { reviewStatus: 'pending' })] }), '帧率解锁正在等待审核。', '整个模组都在等，不另外数版本');
assert.equal(say({ status: 'rejected' }), '帧率解锁没有通过审核。');
// 管理员看别人的：不能写“只有你能看到”“改好以后上传”。
const theirs = (more: Record<string, unknown>, zh = true) => Object.values(stateOf(item(more), '帧率解锁', zh, false)).join('');
assert.equal(theirs({ status: 'unpublished' }), '帧率解锁已经下架。现在只有作者和管理员看得到。');
assert.equal(theirs({ status: 'rejected' }), '帧率解锁没有通过审核。作者改好以后，上传新版本就会重新审核。');
assert.equal(theirs({ status: 'rejected', reviewNote: '缺少源码' }), '帧率解锁没有通过审核。作者按审核说明改好以后，上传新版本就会重新审核。');
assert.equal(theirs({ visibility: 'private' }), '帧率解锁目前只有作者和管理员能看到。');
for (const more of [{ status: 'unpublished' }, { status: 'rejected' }, { visibility: 'private' }]) assert.ok(!/\b(?:you|your)\b/iu.test(theirs(more, false)), theirs(more, false));
assert.equal(say({ status: '以后多出来的' }), '帧率解锁还没有上架。', '不认识的状态，不说成已经上架');

/* -- 谁能管理，管理完回哪里 -- */
const mod = (more: Record<string, unknown> = {}) => ({ ownerUserId: 'u.1', ...more }) as never;
assert.deepEqual([isAuthor(mod(), { id: 'u.1' }), isAuthor(mod(), { id: 'u.2' }), isAuthor(mod(), null)], [true, false, false]);
assert.equal(isAuthor(mod({ viewerState: { isOwner: true } }), null), true, '服务器说是就是');
assert.equal(isAuthor({} as never, { id: 'u.1' }), false);
assert.deepEqual([canManage(mod(), { id: 'u.1' }, false), canManage(mod(), { id: 'u.2' }, false), canManage(mod(), { id: 'u.2' }, true), canManage(mod(), null, true)], [true, false, true, false], '管理员能替别人管理；没有登录的都不能');
const stay = { from: 'list', home: 0 } as const;
assert.deepEqual(homeOf({ ...stay, look: 3 }, stay, '/mod/x'), { to: '/mod/x', state: stay, spot: 3 });
assert.deepEqual(homeOf({}, {}, '/mod/x'), { to: '/mod/x', state: {}, spot: undefined }, '直接打开的，没有可以退回去的那一页');
assert.deepEqual(homeOf({ mine: 0, look: 3 }, stay, '/mod/x'), { to: '/account?tab=projects', spot: 0 }, '从“我的模组”来的回那里去，第 0 条也算');
assert.equal(stateOf(item({ status: 'rejected' }), '帧率解锁', true).text, '改好以后，上传新版本就会重新审核。', '没有写审核说明的，不能叫人去看审核说明');
assert.equal(stateOf(item({ status: 'rejected', reviewNote: '缺少源码' }), '帧率解锁', true).text, '按审核说明改好以后，上传新版本就会重新审核。');
assert.equal(say({ status: 'unpublished' }), '帧率解锁已经下架。');
assert.equal(say({ visibility: 'private' }), '帧率解锁目前只有你和管理员能看到。');
assert.equal(say({ visibility: 'unlisted', pendingVersionCount: 1 }), '帧率解锁已经上架，凭链接访问，1 个新版本正在等待审核。');
assert.equal(say({}, 'FPS Unlock'), 'FPS Unlock 已经上架。', '英文名字和中文之间留一个空格');
assert.equal(say({ pendingVersionCount: 1 }, 'FPS Unlock', false), 'FPS Unlock is live, and 1 new version is waiting for review.');
assert.equal(say({ pendingVersionCount: 3 }, 'FPS Unlock', false), 'FPS Unlock is live, and 3 new versions are waiting for review.');
assert.equal(waitingOf(item({ versions: [file('1.1', { reviewStatus: 'pending', id: undefined })] })), 0);

/* -- 下一个版本号 -- */
assert.equal(bump('1.6.1'), '1.6.2');
assert.equal(bump('1.6.9'), '1.6.10');
assert.equal(bump('3.3.0-r3'), '3.3.0-r4');
assert.equal(bump('2.0.0-beta1'), '2.0.0-beta2');
assert.equal(bump('2026.09'), '2026.10', '前面的零留着');
assert.equal(bump('1.0.0-beta'), '', '结尾不是数字的不猜');
assert.equal(bump(''), '');
assert.equal(nextVersion(item({ version: '1.6.1', versions: [file('1.6.1'), file('1.5.0')] })), '1.6.2');
assert.equal(nextVersion(item({ version: '1.6.1', versions: [file('1.7.0', { reviewStatus: 'pending' }), file('1.6.1')] })), '1.7.1', '等着审核的也算用过');
assert.equal(nextVersion(item({ version: '1.0.0' })), '1.0.0', '还没有传过文件，现在的版本号就能用');
assert.equal(nextVersion(item({ version: '1.0.0', downloadUrl: '/api/x' })), '1.0.1', '旧的投稿没有分版本，文件在模组上');
assert.equal(nextVersion(item({})), '', '什么都没有时留空，不写死 1.0.1');
assert.equal(versionTrouble('3.3.0-r4', true), '');
assert.ok(versionTrouble('', true));
assert.ok(versionTrouble('1.0 测试', true));
assert.ok(versionTrouble('1..0', true));
assert.deepEqual(versionRows(item({ versions: [file('1.0'), file('0.9'), file('1.1', { reviewStatus: 'pending' })] })).map((entry) => entry.version), ['1.1', '1.0', '0.9']);

/* -- 适用平台 -- */
assert.deepEqual(PRESETS.map((preset) => preset.value), WORKSHOP_UPLOAD_CHANNEL_PRESETS.map((preset) => preset.value), '发给服务器的写法和共用的清单一致');
assert.equal(presetOf(PC4), PRESETS[0].value);
assert.equal(presetOf([...PC4].reverse()), PRESETS[0].value);
assert.equal(presetOf([...PC4, 'ANDROID_CN']), PRESETS[1].value);
assert.equal(presetOf(['ANDROID_CN']), PRESETS[2].value);
assert.equal(presetOf(['STEAM_CN']), PRESETS[3].value);
assert.equal(presetOf(['TAPTAP']), '');
assert.equal(presetFor(item({ versions: [file('1.0'), file('0.9')] })), PRESETS[0].value);
assert.equal(presetFor(item({ platforms: [...PC4, 'ANDROID_CN'], versions: [file('1.0'), file('1.0', { platforms: ['ANDROID_CN'] })] })), '', '电脑和手机分开传的，不替作者选成通用');
assert.equal(presetFor(item({ platforms: ['STEAM_CN'] })), PRESETS[3].value);
assert.deepEqual(togglePlatform(['STEAM_CN'], 'TAPTAP'), ['STEAM_CN', 'TAPTAP']);
assert.deepEqual(togglePlatform(['STEAM_CN', 'PE', 'ANDROID_CN', 'XBOX'], 'ANDROID_CN'), ['STEAM_CN', 'XBOX'], '安卓的几种写法一起去掉，不认识的留着');
{
  const base = ['STEAM_CN', 'PE', 'ANDROID_CN', 'TAPTAP'];
  assert.deepEqual(togglePlatform(togglePlatform(base, 'ANDROID_CN', base), 'ANDROID_CN', base), base, '取消又勾上，写法和顺序都和原来一样');
  assert.deepEqual(togglePlatform(togglePlatform(base, 'STEAM_CN', base), 'STEAM_CN', base), base);
  assert.deepEqual(togglePlatform(base, 'WEGAME', base), [...base, 'WEGAME']);
}
assert.ok(hasPlatform(['PE'], 'ANDROID_CN'));
assert.equal(platformWords(PC4, true), '电脑');
assert.equal(platformWords([...PC4, 'ANDROID_CN'], true), '电脑和安卓手机');
assert.equal(platformWords(['STEAM_CN', 'TAPTAP'], true), 'Steam、TapTap');
assert.equal(platformWords(['PE', 'ANDROID_CN'], true), '安卓手机');
assert.equal(platformWords([], true), '');

/* -- 文件 -- */
assert.equal(archiveTrouble({ name: 'a.zip', size: 32 * MB }, true), '');
assert.equal(archiveTrouble({ name: 'A.XSPKG', size: 1 }, true), '');
assert.equal(archiveTrouble({ name: 'a.zip', size: 32 * MB + 1 }, true), '这个文件有 32.1 MB，最大只能上传 32 MB。');
assert.equal(archiveTrouble({ name: 'a.zip', size: 0 }, true), '这个文件是空的，请重新选择。');
assert.ok(archiveTrouble({ name: 'a.rar', size: 1 }, true));
assert.ok(archiveTrouble({ name: 'zip', size: 1 }, true));
assert.equal(pictureTrouble({ name: 'a.png', size: 1, type: 'image/png' }, COVER_LIMIT, true), '');
assert.equal(pictureTrouble({ name: 'a.JPG', size: 1, type: '' }, COVER_LIMIT, true), '', '系统没说类型时看扩展名');
assert.ok(pictureTrouble({ name: 'a.png', size: 1, type: 'image/gif' }, COVER_LIMIT, true));
assert.ok(pictureTrouble({ name: 'a.heic', size: 1 }, SHOT_LIMIT, true));
assert.equal(pictureTrouble({ name: 'a.png', size: 5 * MB, type: 'image/png' }, SHOT_LIMIT, true), '这个文件有 5 MB，最大只能上传 4 MB。');
assert.equal(pictureTrouble({ name: 'a.png', size: 3 * MB, type: 'image/png' }, COVER_LIMIT, true), '这个文件有 3 MB，最大只能上传 2 MB。');

/* -- 文字、网址名和链接 -- */
assert.equal(lengthOf('  四个字啊 '), 4);
assert.equal(textTrouble('四个字啊', { least: 4, most: 240 }, true), '');
assert.equal(textTrouble('三个字', { least: 4, most: 240 }, true), '至少需要 4 个字。');
assert.equal(textTrouble('', { least: 4, most: 240 }, true), '这一项不能留空。');
assert.equal(textTrouble('', { most: 90 }, true), '');
assert.equal(textTrouble('一'.repeat(92), { most: 90 }, true), '最多 90 个字，超出了 2 个。');
assert.equal(textTrouble('一'.repeat(9999), { least: 1 }, true), '');
assert.equal(slugTrouble(' Nunnan-Cards ', true), '', '大写的保存时换成小写');
assert.equal(slugTrouble('local-7129524130e4982a', true), '');
for (const bad of ['', 'a', '-abc', '_abc', '卡面', 'a b', 'a.b', 'a'.repeat(50)]) assert.ok(slugTrouble(bad, true), bad);
assert.equal(slugTrouble('a'.repeat(49), true), '');
assert.equal(linkTrouble('', true), '');
assert.equal(linkTrouble('https://example.com', true), '');
assert.equal(linkTrouble('https://pan.example.com/s/1?pwd=a#b', true), '');
for (const bad of ['http://example.com', 'example.com', 'https://example', 'https://example.com/a b', 'javascript:alert(1)', 'https://github.com:user/repo', 'https://example.com:99999/x']) assert.ok(linkTrouble(bad, true), bad);
assert.ok(linkTrouble(`https://example.com/${'a'.repeat(500)}`, true));
assert.equal(tidyVideo('【演示】 https://www.bilibili.com/video/BV1xx411c7mD?share_source=copy_web'), 'https://www.bilibili.com/video/BV1xx411c7mD?share_source=copy_web');
assert.equal(videoTrouble('', true), '');
assert.equal(videoTrouble('www.bilibili.com/video/BV1xx411c7mD', true), '');
assert.ok(videoTrouble('没有网址', true));

/* -- 标签 -- */
assert.deepEqual(tidyTags(' #皮肤，皮肤、立绘,, 卡 面;UI\nui '), ['皮肤', '立绘', '卡 面', 'UI']);
assert.equal(tagsText(['.xspkg', '官方', '卡牌'], true), '官方，卡牌');
assert.deepEqual(tidyTags(tagsText(['官方', '卡牌'], false)), ['官方', '卡牌']);
assert.deepEqual(tagsToSave('官方', ['.xspkg', '旧的']), ['官方', '.xspkg'], '服务器自己加的带回去');
assert.equal(mostTags(['.xspkg', '官方']), 7);
assert.equal(tagsTrouble('一，二，三，四，五，六，七，八', [], true), '');
assert.equal(tagsTrouble('一，二，三，四，五，六，七，八', ['.xspkg'], true), '最多 7 个标签，现在有 8 个。');

/* -- 许可证 -- */
assert.equal(licenseIn('CC BY-NC-SA 4.0', LICENSE_PRESET_OPTIONS), 'CC BY-NC-SA 4.0');
assert.equal(licenseIn('cc-by-nc-sa-4.0', LICENSE_PRESET_OPTIONS), 'CC BY-NC-SA 4.0');
assert.equal(licenseIn('转载请注明出处', LICENSE_PRESET_OPTIONS), '');
assert.equal(licenseIn('', LICENSE_PRESET_OPTIONS), '', '没有填过就是没有，不当成 MIT');

/* -- 更新记录 -- */
{
  const entry = (version: string, notes = '说明') => ({ version, date: '2026-12-23', title: `${version} 的标题`, notes });
  const list = [entry('1.2'), entry('1.1'), entry('1.0')];
  assert.deepEqual(addUpdate(list, entry('1.3')).list.map((one) => one.version), ['1.3', '1.2', '1.1', '1.0']);
  assert.deepEqual(addUpdate(list, entry('1.3')).dropped, []);
  const full = Array.from({ length: MOST_UPDATES }, (_, i) => entry(`1.${MOST_UPDATES - i}`));
  const more = addUpdate(full, entry('2.0'));
  assert.equal(more.list.length, MOST_UPDATES);
  assert.deepEqual(more.dropped.map((one) => one.version), ['1.1'], '去掉的是最早的一条，要能说出是哪一条');

  // 另一个网页里刚加了一条：按内容找，改到的还是原来那条。
  const elsewhere = [entry('1.3'), ...list];
  assert.deepEqual(replaceUpdate(elsewhere, entry('1.1'), entry('1.1', '改过'))?.map((one) => one.notes), ['说明', '说明', '改过', '说明']);
  assert.deepEqual(removeUpdate(elsewhere, entry('1.1'))?.map((one) => one.version), ['1.3', '1.2', '1.0']);
  assert.equal(replaceUpdate(list, entry('1.1', '早就改掉了'), entry('1.1')), null);
  assert.equal(removeUpdate(list, entry('9.9')), null);
  assert.equal(removeUpdate([entry('1.0'), entry('1.0')], entry('1.0'))?.length, 1, '两条一样的只删一条');
  assert.equal(list.length, 3, '原来的那份不动');
  assert.equal(new Set(updateKeys([entry('1.0'), entry('1.0'), entry('1.1')])).size, 3, '一样的两条也分得开');
  assert.deepEqual(updateKeys(elsewhere).slice(1), updateKeys(list), '前面多了一条，原来几条的键不变，写到一半的内容不会跑到别的条目上');

  assert.equal(versionToTell(item({ version: '1.3', changelog: list })), '1.3');
  assert.equal(versionToTell(item({ version: '1.2', changelog: list })), '', '最新的已经写过了，留空');
  assert.equal(versionToTell(item({ version: '1.2', versions: [file('1.4', { reviewStatus: 'pending' })], changelog: list })), '1.4');
  assert.equal(versionToTell(item({})), '');
}
assert.equal(dateOf(new Date(2026, 0, 5, 1, 30)), '2026-01-05', '按本地时间，不按标准时间');

/* -- 正在修改的那条，在别处被改掉或者删掉了 -- */
{
  const entry = (version: string, notes = '说明') => ({ version, date: '2026-12-23', title: `${version} 的标题`, notes });
  const list = [entry('1.2'), entry('1.1'), entry('1.0')];
  const [, middle] = updateKeys(list);
  const editing = new Map([[middle, { entry: list[1], at: 1 }]]);
  const brief = (rows: ReturnType<typeof updateRows>) => rows.map((row) => `${row.entry.version}${row.open ? ' 正在改' : ''}${row.gone ? ' 不在了' : ''}`);
  assert.deepEqual(brief(updateRows(list, new Map())), ['1.2', '1.1', '1.0']);
  assert.deepEqual(brief(updateRows(list, editing)), ['1.2', '1.1 正在改', '1.0']);
  assert.deepEqual(brief(updateRows([list[0], entry('1.1', '在别处改过'), list[2]], editing)), ['1.2', '1.1 正在改 不在了', '1.1', '1.0'], '写到一半的留在原来的位置');
  assert.deepEqual(brief(updateRows([list[0]], editing)), ['1.2', '1.1 正在改 不在了']);
  assert.deepEqual(brief(updateRows([], editing)), ['1.1 正在改 不在了']);
  const keys = updateRows([entry('1.3'), ...list], editing).map((row) => row.key);
  assert.equal(new Set(keys).size, keys.length);
  assert.ok(keys.includes(middle), '前面多了一条，正在改的还是同一条');
}

/* -- 连着保存两次：后一次等前一次做完再开始，不会互相盖掉 -- */
{
  const log: string[] = [];
  const wait = (ms: number) => new Promise<void>((done) => setTimeout(done, ms));
  const job = (name: string, ms: number, fails = false) => async () => {
    log.push(`${name} 开始`);
    await wait(ms);
    log.push(`${name} 结束`);
    if (fails) throw new Error(name);
    return name;
  };
  const results = await Promise.allSettled([inTurn('a', job('甲', 30, true)), inTurn('a', job('乙', 5)), inTurn('b', job('别的模组', 10))]);
  assert.deepEqual(log, ['甲 开始', '别的模组 开始', '别的模组 结束', '甲 结束', '乙 开始', '乙 结束']);
  assert.deepEqual(results.map((one) => (one.status === 'fulfilled' ? one.value : `没有成功：${(one.reason as Error).message}`)), ['没有成功：甲', '乙', '别的模组'], '前一次没有成功，后一次照做');
  assert.equal(await inTurn('a', job('丙', 1)), '丙', '都做完以后再来的，马上开始');
}

/* -- 离开以前问的话 -- */
{
  const words = (busy: string[], drafts: string[], zh = true) => {
    const { title, lead, stay, go } = leaveWords(busy, drafts, zh);
    return [title, lead, stay, go];
  };
  assert.deepEqual(words([], ['介绍', '资料']), ['还有内容没有保存。', '离开以后，“介绍”“资料”里没有保存的内容会丢失。', '继续编辑', '不保存，离开']);
  assert.deepEqual(words(['新版本'], []), ['还有内容没有提交完。', '“新版本”正在提交。离开以后仍会继续，没有成功时不会另外提醒，请过一会儿回到这一页核对。', '留在这一页', '离开'], '停不下来的，不能说成“不保存”');
  assert.equal(words(['新版本'], ['介绍'])[1], '“新版本”正在提交。离开以后仍会继续，没有成功时不会另外提醒，请过一会儿回到这一页核对。离开以后，“介绍”里没有保存的内容会丢失。');
  assert.equal(words(['New version'], [], false)[1], 'This goes on after you leave: New version. You will not be told if it fails, so check this page again later.');
}

/* -- 离开这一页要不要提醒 -- */
{
  const names = new Set(['xingshu.community.a', 'old-name', 'new-name']);
  const to = (path: string) => {
    const [pathname, search = ''] = path.split('?');
    return stays({ pathname, search: search && `?${search}` }, names);
  };
  assert.ok(to('/mod/new-name?tab=settings'), '换网址名那一次不拦');
  assert.ok(to('/mod/xingshu.community.a?tab=settings'));
  assert.ok(!to('/mod/new-name'), '回到模组页会丢，要提醒');
  assert.ok(!to('/mod/other?tab=settings'));
  assert.ok(!to('/dashboard?tab=settings'));
  assert.ok(!to('/mod/%E0%A4%A?tab=settings'));
}

/* -- 用线上的真实模组过一遍：没有动过的都不该算有错，也不该算有改动。XS_REAL 写存着介绍页答复的文件夹，没有写就跳过 -- */
const real = process.env.XS_REAL;
if (real) {
  for (const name of readdirSync(real).filter((one) => one.endsWith('.json') && !one.includes('.comments'))) {
    const mod = JSON.parse(readFileSync(`${real}/${name}`, 'utf8')).item;
    assert.equal(slugTrouble(mod.slug, true), '', mod.slug);
    assert.equal(textTrouble(mod.name, { least: 2, most: 60 }, true), '', mod.name);
    assert.equal(textTrouble(mod.description, { least: 4, most: 240 }, true), '', mod.name);
    assert.equal(tagsTrouble(tagsText(mod.tags, true), mod.tags, true), '', mod.name);
    assert.deepEqual([...tagsToSave(tagsText(mod.tags, true), mod.tags)].sort(), [...mod.tags].sort(), `${mod.name} 的标签存一次不能少`);
    for (const entry of mod.versions ?? []) assert.equal(versionTrouble(entry.version, true), '', `${mod.name} ${entry.version}`);
    if (mod.versions?.length) assert.ok(nextVersion(mod), mod.name);
    console.log(`${stateOf(mod, mod.name, true).title}  下一个 ${nextVersion(mod)}  平台 ${presetFor(mod) || '自己选'}  记录 ${versionToTell(mod) || '留空'}`);
  }
}

console.log('web_manage: ok');
