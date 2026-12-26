import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { hop, lineOf } from '../xs/web/mod/line.ts';
import { awayOf, channelName, codeFilesOf, compareVersions, inHouse, isApproved, nameOf, onlyFile, packsOf, planOf, updatesOf } from '../xs/web/mod/packages.ts';
import { placesOf } from '../xs/web/mod/places.ts';
import { parseProse, spansOf, type Block, type List, type Span } from '../xs/web/mod/prose.ts';
import { readDetail } from '../xs/web/mod/readDetail.ts';
import { linkOf, siteOf } from '../xs/web/mod/site.ts';
import { siteName, videoOf } from '../xs/web/mod/video.ts';
import { dayOf } from '../xs/web/mod/when.ts';
import { isPlain, notYet, oncePerPress, pacer } from '../xs/web/twice.ts';
import { Told, whyNot } from '../xs/web/whyNot.ts';

const PC4 = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'];
const file = (version: string, title: string, platforms: string[], more: Record<string, unknown> = {}) => ({
  id: `${title}|${version}`, version, title, channel: 'release', fileName: 'a.zip', sizeBytes: 1024, sha256: 'x', gameVersion: '3.3.0', platforms,
  installKind: 'bundle_mod', downloadUrl: '/api/x', publishedAt: '2026-12-13T00:00:00Z', reviewStatus: 'approved', ...more,
});
const item = (name: string, versions: ReturnType<typeof file>[], more: Record<string, unknown> = {}) => ({ name, versions, description: '', changelog: [], ...more }) as never;
const rows = (packs: ReturnType<typeof packsOf>['now']) => packs.map((pack) => `${pack.device}:${pack.name}:${pack.version}:${pack.files.map((one) => one.channels.map((code) => channelName(code, true)).join('+')).join('/')}`);

/* -- 版本号 -- */
assert.ok(compareVersions('1.6.1', '1.5.0') > 0);
assert.ok(compareVersions('3.3.0-r3', '3.3.0-r2') > 0);
assert.ok(compareVersions('3.3.0-r1', '3.3.0') > 0);
assert.ok(compareVersions('1.10', '1.9.9') > 0);
assert.ok(compareVersions('2.0.0-beta1', '2.0.0') < 0);
assert.equal(compareVersions('v1.0', '1.0.0'), 0);

/* -- 标题里去掉渠道、平台和版本号，剩下的才是“里面是什么” -- */
const named = (title: string, mod = '某模组') => nameOf(title, mod).short;
assert.equal(named('原皮 · Steam 国服全量版（立绘 + 小人）'), '原皮，全量版');
assert.equal(named('原皮 · TapTap PC 全量版（11 Bundle）'), '原皮，全量版');
assert.equal(named('赛季皮 · B站 PC 全量版（18 Bundle 含战斗演出）'), '赛季皮，全量版');
assert.equal(named('PC 全渠道通用 · 轻量仅立绘/界面版（1.54 MB）'), '轻量仅立绘/界面版');
assert.equal(named('PC 端（v1.5 历史版本）'), '');
assert.equal(named('手机端 / PE 版（安卓星枢 modimg 贴图包）'), '');
assert.equal(named('手机端 / PE 版 · 万圣节静态名片'), '万圣节静态名片');
assert.equal(named('PC 3.3.0 全渠道适配版（星枢 Hub 拖入/一键安装）'), '');
assert.equal(named('PC 3.3.0 全渠道三皮合集版（原皮 + 龙宫皮）'), '三皮合集版');
assert.equal(named('汉娜替换凛 · 3.3.0 完整版', '魔女审判 · 汉娜替换凛整合包'), '完整版');
assert.equal(named('原皮 · 全量版', '姬梦枫原皮与赛季皮整合包'), '原皮，全量版', '两三个字的重复不去掉，那是用来分辨的');
assert.equal(named('PC 端 v2'), '');
assert.equal(named('v2 全量版'), '全量版');
assert.equal(named('完整版【v1.2】'), '完整版', '版本号拿掉以后，空括号也拿掉');
assert.equal(nameOf('仅立绘版（2.23 MB）', '').note, '');
assert.equal(nameOf('全量版（立绘 + 小人）', '').note, '立绘 + 小人');

/* -- 只是渠道不同的放一行 -- */
{
  const packs = packsOf(item('某皮肤', [
    file('3', 'Steam 国服完整版（立绘 + 模型 + 动画）', ['STEAM_CN']), file('3', 'PC 全渠道仅立绘版', PC4), file('3', 'WeGame 完整版（13 个）', ['WEGAME']),
    file('3', 'TapTap PC 完整版（13 个）', ['TAPTAP']), file('3', 'B站 PC 完整版（13 个）', ['BILIBILI']), file('3', '安卓 PE 全量版', ['ANDROID_CN']),
  ]));
  assert.deepEqual(rows(packs.now), ['pc:完整版:3:Steam/TapTap/B 站/WeGame', 'pc:仅立绘版:3:Steam+TapTap+B 站+WeGame', 'phone:全量版:3:']);
  assert.equal(packs.now[0].note, '立绘 + 模型 + 动画');
  assert.equal(packs.older.length, 0);
  assert.equal(onlyFile(packs, false), null, '电脑上有好几个，要自己挑');
  assert.ok(onlyFile(packs, true));
}

/* -- 旧版本收到最后 -- */
{
  const packs = packsOf(item('卡面', [
    file('1.5.0', 'PC 端（历史版本）', PC4), file('1.6.1', 'PC 端（一键安装）', PC4), file('1.6.1', '手机端 / PE 版', ['ANDROID_CN']), file('1.5.0', '手机端 / PE 版（历史版本）', ['ANDROID_CN']), file('1.4.0', 'PC 端', PC4),
  ]));
  assert.deepEqual(rows(packs.now), ['pc::1.6.1:Steam+TapTap+B 站+WeGame', 'phone::1.6.1:']);
  assert.deepEqual(packs.older.map((pack) => `${pack.device} ${pack.version}`), ['pc 1.5.0', 'phone 1.5.0', 'pc 1.4.0']);
  assert.equal(onlyFile(packs, false)?.entry.version, '1.6.1');
}

/* -- 新版本只出了一部分渠道，没出的那些还是现在该用的 -- */
{
  const packs = packsOf(item('修女', [
    file('3-r3', 'Steam 完整版', ['STEAM_CN']), file('3-r2', 'Steam 完整版', ['STEAM_CN']), file('3-r2', 'TapTap 完整版', ['TAPTAP']), file('3-r2', '全渠道仅立绘版', PC4),
  ]));
  assert.ok(rows(packs.now).includes('pc:完整版:3-r3:Steam'));
  assert.ok(packs.now.some((pack) => pack.files.some((one) => one.channels.includes('TAPTAP') && one.channels.length === 1)), 'TapTap 的没有新版，不能收起来');
  assert.ok(rows(packs.now).includes('pc:仅立绘版:3-r2:Steam+TapTap+B 站+WeGame'));
}

/* -- 可选的、测试的、没过审的 -- */
{
  const packs = packsOf(item('雪莉', [
    file('2', '完整版', PC4), file('2', '仅立绘版', PC4, { channel: 'optional' }), file('3-beta', '完整版', PC4, { channel: 'beta' }), file('4', '完整版', PC4, { reviewStatus: 'pending' }), file('4', '没有文件', PC4, { downloadUrl: null }),
  ]));
  assert.deepEqual(packs.now.map((pack) => `${pack.kind} ${pack.name} ${pack.version}`), ['release 完整版 2', 'optional 仅立绘版 2', 'beta 完整版 3-beta']);
  assert.equal(packs.older.length, 0, '测试版不能把正式版顶掉');
  assert.equal(onlyFile(packs, false)?.entry.version, '2');
}

/* -- 哪些算“有新的了” -- */
{
  const brief = (packs: ReturnType<typeof packsOf>['now']) => packs.map((pack) => `${pack.device} ${pack.kind} ${pack.version}`);
  const optional = packsOf(item('雪莉', [file('1', '完整版', PC4), file('2', '完整版', PC4, { channel: 'optional' })]));
  assert.deepEqual([brief(optional.now), brief(optional.older)], [['pc release 1', 'pc optional 2'], []], '备选的版本号再大，也不能把正式版收起来');
  const formal = packsOf(item('雪莉', [file('3.0', '完整版', PC4), file('3.0-beta', '完整版', PC4, { channel: 'beta' })]));
  // 只有括号里的字不同、在同一个版本里并排放着的，是两样东西：蓝色版出了新的，红色版照样留着。
  const colours = packsOf(item('雪莉', [file('1.0.0', '完整版（红色）', PC4), file('1.0.0', '完整版（蓝色）', PC4), file('1.1.0', '完整版（蓝色）', PC4)]));
  assert.deepEqual(colours.now.map((pack) => `${pack.note} ${pack.version}`).sort(), ['红色 1.0.0', '蓝色 1.1.0']);
  assert.deepEqual(colours.older.map((pack) => `${pack.note} ${pack.version}`), ['蓝色 1.0.0']);
  assert.equal(onlyFile(colours, false), null, '两样都在，要自己挑');
  // 没有并排放过的，括号里写的只是补充说明，照旧是新旧关系。
  const noted = packsOf(item('雪莉', [file('1', '全量版（10 Bundle）', PC4), file('2', '全量版（11 Bundle）', PC4), file('3', '全量版（11 Bundle 修复）', PC4)]));
  assert.deepEqual([noted.now.map((pack) => pack.version), noted.older.length], [['3'], 2]);
  assert.deepEqual([brief(formal.now), brief(formal.older)], [['pc release 3.0'], ['pc beta 3.0-beta']], '测试版转正以后，旧的测试版也收起来');

  // 1.0 是电脑和手机通用的一个文件，2.0 只出了其中一边：另一边还要用 1.0，只摆在那一边。
  const all = [...PC4, 'ANDROID_CN'];
  const forPc = packsOf(item('雪莉', [file('1.0', '完整版', all), file('2.0', '完整版', PC4)]));
  assert.deepEqual([brief(forPc.now), brief(forPc.older)], [['phone release 1.0', 'pc release 2.0'], []]);
  assert.deepEqual([onlyFile(forPc, true)?.entry.version, onlyFile(forPc, false)?.entry.version], ['1.0', '2.0']);
  const forPhone = packsOf(item('雪莉', [file('1.0', '完整版', all), file('2.0', '完整版', ['ANDROID_CN'])]));
  assert.deepEqual([brief(forPhone.now), brief(forPhone.older)], [['pc release 1.0', 'phone release 2.0'], []]);

  // 作者前后两次写平台的办法不一样，也认得出是同一批渠道。
  const reworded = packsOf(item('雪莉', [file('1.0', '完整版', ['PC']), file('2.0', '完整版', PC4)]));
  assert.deepEqual([brief(reworded.now), brief(reworded.older)], [['pc release 2.0'], ['pc release 1.0']]);
}

/* -- 每一行的名字都分得开 -- */
{
  const names = (...files: ReturnType<typeof file>[]) => packsOf(item('雪莉', files)).now.map((pack) => pack.name);
  assert.deepEqual(names(file('1', 'PC 端', PC4, { platformLabel: '标准画质' }), file('1', '高清版', PC4)), ['标准画质', '高清版'], '标题没有说里面是什么，看作者另外写的那句');
  assert.deepEqual(names(file('1', 'PC 端', PC4, { platformLabel: '标准画质' })), [''], '只有一个就不用分');
  assert.deepEqual(names(file('1', '完整版（红）', PC4), file('1', '完整版（蓝）', PC4)), ['完整版（红）', '完整版（蓝）']);
  assert.deepEqual(names(file('1', '完整版', PC4, { fileName: 'red.zip' }), file('1', '完整版', PC4, { fileName: 'blue.zip' })), ['red', 'blue'], '标题也一样，就写文件名');
}

/* -- 整个模组还没有上架：等着审的文件，作者和管理员要看得到 -- */
{
  const waiting = [file('1', '完整版', PC4, { reviewStatus: 'pending' }), file('1', '仅立绘版', PC4, { reviewStatus: 'rejected' })];
  assert.deepEqual(packsOf(item('新投稿', waiting, { status: 'pending' })).now.map((pack) => pack.name), ['完整版']);
  assert.equal(packsOf(item('新投稿', waiting, { status: 'approved' })).now.length, 0, '已经上架的，等着审的新版本不摆出来');
  assert.equal(packsOf(item('旧投稿', waiting)).now.length, 0, '没有写状态的，是以前通过了的');
  assert.deepEqual([undefined, null, '', 'approved', 'pending', 'rejected', 'disabled'].map(isApproved), [true, true, true, true, false, false, false]);
}

/* -- 文件放在别的网站、网址写坏了的 -- */
{
  assert.deepEqual([siteOf('https://space.bilibili.com/1'), siteOf('https://github.com:user/repo'), siteOf('')], ['space.bilibili.com', '', '']);
  assert.equal(linkOf('pan.example.com/x'), 'https://pan.example.com/x');
  for (const bad of ['https://github.com:user/repo', 'https://example.com:99999/x', 'javascript:alert(1)', '', null, undefined]) assert.equal(linkOf(bad), '', String(bad));
  const away = file('1', '', PC4, { downloadUrl: 'https://pan.example.com/y' });
  const broken = file('1', '', PC4, { downloadUrl: 'https://github.com:user/repo' });
  assert.deepEqual([away, broken, file('1', '', PC4)].map((one) => [inHouse(one), awayOf(one)]), [[false, 'https://pan.example.com/y'], [false, ''], [true, '']]);
  assert.equal(packsOf(item('雪莉', [broken])).now.length, 0, '打不开的不摆出来');
  assert.equal(videoOf('https://youtu.be:abc/x'), null);
  assert.equal(videoOf('https://www.bilibili.com/video/BV1xx411c7mD')?.play.includes('bvid=BV1xx411c7mD'), true);
  assert.deepEqual([siteName('B站', true), siteName('B站', false), siteName('YouTube', true)], ['B 站', 'Bilibili', 'YouTube']);
}

/* -- 双击“删除”、按住回车不放，都只算一下 -- */
{
  const soon = pacer();
  assert.deepEqual([1000, 1120, 1300, 1799, 2299, 2799].map(soon), [false, true, true, true, false, false], '紧跟着上一下的都不算');
  const stopped = (key: string, repeat: boolean) => {
    let count = 0;
    oncePerPress({ key, repeat, preventDefault: () => { count += 1; } });
    return count;
  };
  assert.deepEqual([stopped('Enter', false), stopped('Enter', true)], [0, 1]);
  assert.deepEqual(['Tab', 'ArrowDown', 'PageDown', ' '].map((key) => stopped(key, true)), [0, 0, 0, 0], '按住别的键是在走动、翻页，不能拦');

  // 弹窗刚打开，双击的第二下落在它上面。
  const caught = (detail: number, timeStamp: number) => {
    let count = 0;
    notYet({ detail, timeStamp, preventDefault: () => { count += 1; }, stopPropagation: () => { count += 1; } }, 1000);
    return count;
  };
  assert.deepEqual([caught(2, 1120), caught(1, 1400), caught(1, 1600), caught(0, 1010)], [2, 2, 0, 0], '过了半秒的、键盘按的都算');
}

/* -- 没有成功，是为什么：英文界面里不露出中文 -- */
{
  const why = (message: string, zh: boolean, more: Record<string, unknown> = {}, keep = false) => whyNot(Object.assign(new Error(message), more), zh, zh ? '没有成功。' : 'That did not work.', { keep });
  assert.equal(why('留言太长', true), '留言太长');
  assert.equal(why('', true), '没有成功。');
  assert.equal(whyNot('不是 Error', true, '没有成功。'), '没有成功。');
  assert.equal(why('Too long', false), 'Too long');
  // 浏览器自己报的英文，中文界面里不照抄。
  assert.equal(why('signal timed out', true, { name: 'TimeoutError' }, true), '没有成功。');
  assert.equal(why('signal timed out', false, { name: 'TimeoutError' }, true), 'That did not work.');
  assert.equal(why('Unexpected token', true), '没有成功。');
  assert.equal(why('Unexpected token', true, {}, true), '没有成功。（Unexpected token）');
  // 原因就在后面，不用再叫人稍后重试。
  assert.equal(whyNot(new Error('简介太长'), false, 'That did not work. Please try again later.', { keep: true }), 'That did not work. (简介太长)');
  assert.equal(whyNot(new Error('图片太长'), false, 'Please try again later.', { keep: true }), '(图片太长)');
  // 常见的原因写得出英文；共用代码里“在下方”“游戏云端”这些说法，在网页上换成看得懂的。
  assert.equal(why('当前密码不正确。', false, { status: 400 }), 'The current password is not correct.');
  assert.equal(why('用户名或密码错误', false, { status: 401 }), 'The username or password is not correct.', '密码不对时答的也是 401，不是登录过期');
  assert.equal(why('这个名称已经有人用了。', false, { status: 409 }), 'That name is already taken.');
  assert.equal(why('这个游戏账号已经绑定过了。', false, { status: 409 }, true), 'This game account is already linked.');
  assert.equal(why('正在更新游戏绑定，请稍后再试', false), 'Your linked accounts are still being updated. Try again in a moment.');
  assert.equal(why('请先在下方登录游戏云端后再进行核验绑定。', true), '请先登录游戏账号，再核验。');
  assert.equal(why('游戏云端授权已过期，请重新扫码登录后再核验绑定。', true), '游戏账号的登录已失效，请重新登录后再核验。');
  assert.equal(why('云端登录状态已过期，请重新扫码登录', false, { code: 'ACCOUNT_LOGIN_EXPIRED' }), 'The game sign-in has expired. Please sign in again.');
  assert.equal(why('扫码授权请求过于频繁，请稍后重试。', true), '请求过于频繁，请稍后重试。');
  assert.equal(why('云端账号已切换，请重新确认。', true), '游戏账号已经切换，请重新操作。', '不能和换星枢账号的那句混了');
  assert.equal(why('账号已切换，已忽略过期请求。', true), '账号已经切换，请重新操作。');
  for (const message of ['当前密码不正确。', '这个名称已经有人用了。', '平台登录已过期，请重新登录。']) assert.equal(why(message, true), message, '说得清楚的照原样写');
  assert.equal(why('留言太长', false), 'That did not work.');
  assert.equal(why('留言太长', false, {}, true), 'That did not work. (留言太长)', '审核和管理时，原因附在后面');
  assert.equal(why('平台登录已过期，请重新登录。', false, { status: 401 }), 'Your sign-in has expired. Please sign in again.');
  assert.equal(why('请稍后', false, { status: 429 }), 'Too many requests. Wait a moment, then try again.');
  assert.equal(why('暂时无法连接星枢平台服务，请检查网络后重试。', false), 'XingShu could not be reached. Check your connection, then try again.');
  assert.equal(whyNot(new Told('“截图 1.png” was not uploaded.'), false, 'Not saved.', { keep: true }), '“截图 1.png” was not uploaded.', '文件名是中文的，照原样写');
}

/* -- 更新记录里只有年月日：写哪天就是哪天 -- */
{
  const zone = process.env.TZ;
  process.env.TZ = 'America/Los_Angeles';
  assert.equal(new Date('2024-03-05').getDate(), 4, '照字面交给 Date，在美洲会早一天');
  assert.equal(dayOf('2024-03-05', true), '2024 年 3 月 5 日');
  assert.equal(dayOf('2024-3-5', false), 'Mar 5, 2024');
  if (zone === undefined) delete process.env.TZ;
  else process.env.TZ = zone;
  assert.equal(dayOf('没有写', true), '');
}

/* -- 在哪里能用，写成一句 -- */
{
  const zh = (...codes: string[]) => placesOf(codes, true);
  assert.equal(zh(...PC4, 'ANDROID_CN'), '电脑和安卓');
  assert.equal(zh(...PC4), '电脑');
  assert.equal(zh('PC'), '电脑');
  assert.equal(zh('ANDROID_CN'), '安卓');
  assert.equal(zh('STEAM_CN', 'ANDROID_CN'), 'Steam 和安卓', '只有一个渠道的，照实写，不说成“电脑”');
  assert.equal(zh('STEAM_CN', 'TAPTAP', 'ANDROID_CN'), 'Steam、TapTap 和安卓');
  assert.equal(zh('STEAM_CN', 'BILIBILI'), 'Steam 和 B 站');
  assert.equal(zh(), '');
  assert.equal(placesOf([...PC4, 'ANDROID_CN'], false), 'PC and Android');
  assert.equal(placesOf(['STEAM_CN', 'TAPTAP', 'ANDROID_CN'], false), 'Steam, TapTap and Android');
}

/* -- 认不出来的也不能丢 -- */
{
  const packs = packsOf(item('A 替换 B 和 C 替换 D', [file('1', 'A 替换 B · 完整版', PC4), file('1', 'C 替换 D · 完整版', PC4), file('1', '', PC4), file('1', '', PC4)]));
  assert.equal(packs.now.length, 4);
  assert.equal(new Set(packs.now.slice(0, 2).map((pack) => pack.name)).size, 2, '撞名时写全');
  assert.deepEqual(packsOf(item('空', [])), { now: [], older: [] });
}

/* -- 牌上放哪几个按钮 -- */
{
  const both = packsOf(item('某皮肤', [file('1', '完整版', PC4), file('1', '安卓版', ['ANDROID_CN'])]));
  const many = packsOf(item('某皮肤', [file('1', '完整版', PC4), file('1', '仅立绘版', PC4)]));
  const phoneOnly = packsOf(item('某皮肤', [file('1', '安卓版', ['ANDROID_CN'])]));
  const plan = (packs: ReturnType<typeof packsOf>, phone: boolean, more: Record<string, unknown> = {}) => planOf({ downloadUrl: '/api/x', externalUrl: null, ...more } as never, packs, { official: false, installable: true, phone });
  assert.deepEqual([plan(both, false).install, Boolean(plan(both, false).file), plan(both, false).pick], [true, true, false]);
  assert.deepEqual([plan(both, true).install, Boolean(plan(both, true).file)], [false, true], '手机上不请启动器安装');
  assert.deepEqual([plan(many, false).install, plan(many, false).file, plan(many, false).pick], [true, null, true]);
  assert.equal(plan(many, true).note, 'only-pc');
  assert.equal(plan(phoneOnly, false).note, 'only-phone');
  assert.equal(plan(phoneOnly, false).install, false, '只有安卓版的，电脑上装不了');
  const empty = packsOf(item('空', []));
  assert.equal(plan(empty, false).note, 'nothing');
  assert.equal(plan(empty, false, { downloadUrl: null, externalUrl: 'https://pan.example.com/x' }).away, 'https://pan.example.com/x');
  assert.equal(plan(packsOf(item('外面', [file('1', '', PC4, { downloadUrl: 'https://pan.example.com/y' })])), false).away, 'https://pan.example.com/y');
  assert.equal(planOf({} as never, empty, { official: true, installable: true, phone: false }).install, true);
  assert.equal(planOf({} as never, empty, { official: true, installable: true, phone: true }).note, 'official');
  // 没有分版本的旧投稿：模组自己带的那个文件也要下得到。
  const old = packsOf({ name: '旧投稿', versions: [], version: '1.0', downloadUrl: '/api/old', packageFile: 'old.zip', sizeBytes: 9, sha256: 'x', platforms: PC4, installKind: 'bundle_mod' } as never);
  assert.equal(onlyFile(old, false)?.entry.fileName, 'old.zip');
}

/* -- 更新记录 -- */
assert.deepEqual(updatesOf(item('x', [], { changelog: [{ version: 'v1.6.1', date: '2026-12-20', title: 'v1.6.1 纯血修正版：补齐', notes: '改了' }, { version: '1.0.0', date: '2026-11-20', title: 'v1.0.0 初始收录发布', notes: '第一版' }] })).map((one) => `${one.version}|${one.title}`), ['1.6.1|纯血修正版：补齐', '1.0.0|初始收录发布']);
assert.deepEqual(updatesOf(item('x', [], { description: '显示手牌，支持展开。', changelog: [{ version: '1', date: '', title: 'v1.0.0 初始收录发布', notes: '显示手牌，支持展开' }] })), [], '只有一条、写的就是说明，等于没有');
assert.equal(updatesOf(item('x', [], { changelog: [{ version: '3', date: '', title: '3.3.0 完整清理', notes: '改了' }] }))[0].title, '完整清理');
assert.equal(updatesOf(item('x', [], { changelog: [{ version: '3', date: '', title: '40 帧大招', notes: '改了' }] }))[0].title, '40 帧大招', '开头的数字不一定是版本号');

/* -- 正文 -- */
const plain = (spans: readonly Span[]): string => spans.map((span) => (typeof span === 'string' ? span : span.type === 'code' ? `\`${span.text}\`` : span.type === 'bold' ? `<b>${plain(span.spans)}</b>` : `<a ${span.href}>${plain(span.spans)}</a>`)).join('');
const show = (block: Block): string =>
  block.type === 'heading' ? `# ${plain(block.spans)}` : block.type === 'list' ? list(block) : block.type === 'code' ? `code:${block.text}` : `${block.type}:${block.lines.map(plain).join('↵')}`;
const list = (one: List): string => `${one.ordered ? `ol${one.start}` : 'ul'}[${one.items.map((entry) => entry.lines.map(plain).join('↵') + entry.lists.map(list).join('')).join('|')}]`;
const prose = (text: string) => parseProse(text).map(show);

assert.deepEqual(prose('### 标题\n正文一\n正文二\n\n另一段'), ['# 标题', 'text:正文一↵正文二', 'text:另一段']);
assert.deepEqual(prose('1. 甲\n   - 甲一\n   - 甲二\n2. 乙\n\n3. 丙'), ['ol1[甲ul[甲一|甲二]|乙|丙]']);
assert.deepEqual(prose('1. 甲\n- 旁注\n2. 乙'), ['ol1[甲]', 'ul[旁注]', 'ol2[乙]'], '编号接着数');
assert.deepEqual(prose('- 甲\n  还没说完\n- 乙'), ['ul[甲↵还没说完|乙]']);
assert.deepEqual(prose('- 甲\n    - 深\n  - 浅一点\n- 乙'), ['ul[甲ul[深]ul[浅一点]|乙]']);
assert.deepEqual(prose('> 引用\n> 第二行\n\n---\n\n正文'), ['quote:引用↵第二行', 'text:正文']);
assert.deepEqual(prose('```\n<b>不是粗体</b>\n```'), ['code:<b>不是粗体</b>']);
assert.equal(plain(spansOf('**手牌`x`** 和 `路径/**`')), '<b>手牌`x`</b> 和 `路径/**`');
assert.equal(plain(spansOf('看[这里](https://a.b/c)。')), '看<a https://a.b/c>这里</a>。');
assert.equal(plain(spansOf('见 https://a.b/c，谢谢')), '见 <a https://a.b/c>https://a.b/c</a>，谢谢');
assert.equal(plain(spansOf('[点我](javascript:alert(1))')), '[点我](javascript:alert(1))');
assert.equal(plain(spansOf('<img src=x onerror=1>')), '<img src=x onerror=1>');
assert.equal(plain(spansOf('2 ** 3 ** 4')), '2 ** 3 ** 4');
assert.equal(plain(spansOf('见https://a.b/c的说明')), '见<a https://a.b/c>https://a.b/c</a>的说明', '网址到汉字为止');
assert.equal(plain(spansOf('See https://a.b/c. Then https://a.b/d?x=1, ok')), 'See <a https://a.b/c>https://a.b/c</a>. Then <a https://a.b/d?x=1>https://a.b/d?x=1</a>, ok', '句子的标点不算进网址');
assert.equal(plain(spansOf('**看 https://a.b/c**，谢谢')), '<b>看 <a https://a.b/c>https://a.b/c</a></b>，谢谢');
assert.equal(plain(spansOf('坏的 https://github.com:user/repo 照原样写')), '坏的 https://github.com:user/repo 照原样写');
assert.deepEqual(prose('```npm i```\n后面照常'), ['code:npm i', 'text:后面照常'], '一行里就写完的代码，不能把后面的都吞进去');
assert.deepEqual(prose('```js\nlet a = 1; ```\n```\n后面照常'), ['code:let a = 1; ```', 'text:后面照常'], '结尾那一行只有反引号');
assert.deepEqual(prose('1) 甲；2) 乙；3) 丙'), ['text:1) 甲；2) 乙；3) 丙'], '写在一行里的，照原样当一段话');
assert.deepEqual(prose('1. 支持 2.0 版本\n2. 乙'), ['ol1[支持 2.0 版本|乙]'], '版本号不是下一条');

/* -- 最上面那一行格子：首页那一圈拉直了 -- */
{
  const ring = (n: number) => Array.from({ length: n }, (_, i) => ({ id: `m${i}` }));
  const chances = Array.from({ length: 200 }, (_, i) => i / 200);
  for (const n of [2, 3, 5, 47, 48, 60, 77, 100]) {
    const all = ring(n);
    for (const at of [0, 1, n - 1]) {
      const { on, left, right, side, roll } = lineOf(all, all[at]);
      const cells = Array.from({ length: left + right + 1 }, (_, i) => on(i - left)?.id);
      assert.deepEqual([cells.length, new Set(cells).size], [n, n], `${n} 个：一圈里每个正好一次`);
      assert.deepEqual([on(0), on(1), on(-1)], [all[at], all[(at + 1) % n], all[(at + n - 1) % n]], '两边挨着的和首页一样');
      assert.ok(side >= right + 12 && side >= 38, `${n} 个：掷到最远的那一格，外面还有格子`);
      const thrown = chances.map(roll);
      assert.ok(thrown.every((k) => k !== 0 && k >= -left && k <= right));
      assert.equal(new Set(thrown.map((k) => on(k)?.id)).size, Math.min(n - 1, 200), '别的都掷得到，掷不到自己');
    }
    // 没有上架的不在圈上：排在圈的末尾，别的先后不变，也掷不到自己
    const mine = { id: 'mine' };
    const line = lineOf(all, mine);
    assert.deepEqual([line.on(0)?.id, line.on(1)?.id, line.on(-1)?.id], ['mine', 'm0', `m${n - 1}`]);
    assert.equal(line.left + line.right + 1, n + 1);
    assert.equal(new Set(chances.map((one) => line.on(line.roll(one))?.id)).size, Math.min(n, 200));
    assert.ok(chances.every((one) => line.on(line.roll(one)) !== mine));
  }
  // 正在看的还没有读到：中间空着，两边照常
  const early = lineOf(ring(5), null);
  assert.deepEqual([early.on(0), early.on(1)?.id, early.on(-1)?.id], [undefined, 'm0', 'm4']);
  assert.ok(chances.every((one) => early.on(early.roll(one))));
  // 清单还没有读到；圈上只有它自己
  const alone = lineOf([], { id: 'a' });
  assert.deepEqual([alone.on(0)?.id, alone.on(1), alone.on(-7), alone.roll(0.9), alone.left + alone.right], ['a', undefined, undefined, 0, 0]);
  const one = ring(1);
  assert.deepEqual([lineOf(one, one[0]).roll(0.9), lineOf(one, one[0]).left + lineOf(one, one[0]).right], [0, 0]);
  // 从一个换到另一个，走近的那一边
  const all = ring(10);
  assert.deepEqual([hop(all, 'm1', 'm3'), hop(all, 'm3', 'm1'), hop(all, 'm9', 'm1'), hop(all, 'm1', 'm9'), hop(all, 'm0', 'm5')], [2, -2, 2, -2, 5]);
  assert.deepEqual([hop(all, 'mine', 'm1'), hop(all, 'm1', 'mine'), hop([], 'a', 'b')], [0, 0, 0]);
}

/* -- 读一个模组：没有这个模组、没有读到，是两回事；一直不回应的也有个头 -- */
{
  const real = globalThis.fetch;
  const asked: Array<[string, unknown]> = [];
  const reply = (make: () => Response) => {
    globalThis.fetch = (async (url: string, more: RequestInit) => {
      asked.push([url, more.headers]);
      return make();
    }) as typeof fetch;
  };
  const json = (body: unknown, status = 200) => () => new Response(JSON.stringify(body), { status });
  reply(json({ item: { id: 'x', name: '甲' } }));
  assert.deepEqual(await readDetail(' 甲/乙 ', 'TOKEN'), { item: { id: 'x', name: '甲' }, problem: '' });
  assert.ok(asked[0][0].endsWith(`/api/workshop/mods/${encodeURIComponent('甲/乙')}`));
  assert.deepEqual(asked[0][1], { Authorization: 'Bearer TOKEN' });
  await readDetail('x', '');
  assert.deepEqual(asked[1][1], {}, '没有登录就不带');
  for (const [make, problem] of [
    [json({ error: '未找到该模组' }, 404), 'missing'],
    [json({}, 410), 'missing'],
    [json({}), 'missing'],
    [json({ error: '未找到数据库' }, 500), 'failed'],
    [() => new Response('', { status: 500 }), 'failed'],
    [() => new Response('<html>', { status: 200 }), 'failed'],
    [json({ error: '登录已过期' }, 401), 'failed'],
    [() => { throw new TypeError('Failed to fetch'); }, 'failed'],
  ] as const) {
    reply(make as () => Response);
    assert.deepEqual(await readDetail('x', ''), { item: null, problem });
  }
  // 一直不回应，或者开了头就不往下传：到时间就断开
  let cut = 0;
  globalThis.fetch = ((_: string, { signal }: RequestInit) => new Promise((_done, fail) => {
    signal!.addEventListener('abort', () => { cut++; fail(signal!.reason); });
  })) as typeof fetch;
  assert.deepEqual(await readDetail('x', '', 30), { item: null, problem: 'failed' });
  globalThis.fetch = (async (_: string, { signal }: RequestInit) => new Response(new ReadableStream({
    start(out) { signal!.addEventListener('abort', () => { cut++; out.error(signal!.reason); }); },
  }))) as typeof fetch;
  assert.deepEqual(await readDetail('x', '', 30), { item: null, problem: 'failed' });
  assert.equal(cut, 2);
  globalThis.fetch = real;
}

/* -- 平常的一下左键，才算离开了这一页 -- */
{
  const click = { defaultPrevented: false, button: 0, metaKey: false, ctrlKey: false, shiftKey: false, altKey: false };
  assert.equal(isPlain(click), true);
  for (const more of [{ button: 1 }, { ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { altKey: true }, { defaultPrevented: true }]) assert.equal(isPlain({ ...click, ...more }), false);
}

/* -- 用线上的真实模组整份过一遍：一个文件都不能丢。XS_REAL 写存着介绍页答复的文件夹，没有写就跳过 -- */
const real = process.env.XS_REAL;
if (real) {
  for (const name of readdirSync(real).filter((one) => one.endsWith('.json') && !one.includes('.comments'))) {
    const mod = JSON.parse(readFileSync(`${real}/${name}`, 'utf8')).item;
    const packs = packsOf(mod);
    const total = [...packs.now, ...packs.older].reduce((sum, pack) => sum + pack.files.length, 0);
    assert.equal(total, (mod.versions ?? []).filter((one: { downloadUrl?: string }) => one.downloadUrl).length, name);
    if (!mod.id.startsWith('xingshu.launcher.')) console.log(`${mod.name}\n  ${[...rows(packs.now).map((row, i) => `${row}  〔${packs.now[i].note}〕`), ...rows(packs.older).map((row) => `旧 ${row}`)].join('\n  ')}\n  更新：${updatesOf(mod).map((one) => `${one.version} ${one.title}`).join(' / ')}`);
  }
}

/* ---- 包里的代码文件 ---- */
{
  const dll = { name: 'plugins/A.dll', sizeBytes: 10, sha256: '' };
  assert.deepEqual(codeFilesOf({ dllFiles: [dll] }), [dll]);
  assert.deepEqual(codeFilesOf({ dllFiles: [], archiveFiles: [{ ...dll, isDll: true }, { name: 'plugin.json', sizeBytes: 2, sha256: '' }] }).map(({ name }) => name), ['plugins/A.dll'], '只有全部清单的，从里面挑出代码文件');
  assert.deepEqual(codeFilesOf({}), []);
}

console.log('web_mod_page: ok');
