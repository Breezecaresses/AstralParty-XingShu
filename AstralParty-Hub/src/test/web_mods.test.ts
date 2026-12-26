/** 首页模组清单背后的计算：名字怎么拆、搜索怎么排、地址里的筛选怎么读写。 */
import assert from 'node:assert/strict';
import type { WorkshopModItem } from '../shared/workshopClient.ts';
import { formatName, isNarrowed, ORDERS, passes, readFilters, updatedOf, writeFilters } from '../xs/web/mods/filters.ts';
import { cardName, firstSentence, headAndSub, plainText, splitName, tidyName } from '../xs/web/mods/names.ts';
import { asPinyin, readingsOf, spotPinyin } from '../xs/web/mods/pinyin.ts';
import { coreOf, findAll, searchMods, type Searchable } from '../xs/web/mods/search.ts';
import { soundItems } from '../xs/web/mods/soundItems.ts';
import { around, paintOf, TYPES, typeOf } from '../xs/web/mods/types.ts';

// 1. 名字
assert.deepEqual(splitName('黑旗袍（失控凤凰）· 姬梦枫原皮与赛季皮全量整合包'), { title: '黑旗袍（失控凤凰）', sub: '姬梦枫原皮与赛季皮全量整合包' });
assert.deepEqual(splitName('手牌监视'), { title: '手牌监视', sub: '' });
assert.deepEqual(splitName('A · 只有一个字母的开头'), { title: 'A · 只有一个字母的开头', sub: '' });
assert.equal(plainText('原作者：Foxe（狐e）。已完整移植至 3.3.0。'), '已完整移植至 3.3.0。');
assert.equal(plainText('原作者：某某'), '原作者：某某');
assert.equal(plainText('原作者：Foxe（狐e）（CC BY-NC-SA 4.0），星枢全量重制：立绘。', 'Foxe（狐e）'), '星枢全量重制：立绘。');
assert.equal(plainText('原作者：花环飞鸟 包含 6 个原版 Bundle 替换文件（约 15.6 MB），支持一键安装。', '花环飞鸟'), '包含 6 个原版 Bundle 替换文件（约 15.6 MB），支持一键安装。');
assert.equal(firstSentence('原作者：某某，替换全部卡图。第二句。'), '替换全部卡图');
assert.equal(firstSentence('没有句号的一句'), '没有句号的一句');
assert.equal(firstSentence('第一行\n第二行。'), '第一行');
// 整行只有小标题的不算一句；列成一条条的，不带前面的编号。版本号不是编号
assert.equal(firstSentence('功能：\n1. 自动钓鱼，自动收杆。\n2. 别的'), '自动钓鱼，自动收杆');
assert.equal(firstSentence('- 换掉背景\n- 别的'), '换掉背景');
assert.equal(firstSentence('3.3.0 可以用。'), '3.3.0 可以用');
assert.equal(firstSentence('功能：自动钓鱼。'), '功能：自动钓鱼');
assert.equal(firstSentence('介绍：'), '');
assert.equal(firstSentence(''), '');
// 线上真实的名字：清单里写的，牌上写的
for (const [name, tidy, card] of [
  ['NunNan 系列卡牌替换汉化 Mod v1.6.1', 'NunNan 系列卡牌替换汉化', 'NunNan 系列卡牌替换汉化'],
  ['游戏王妹卡卡图 Mod（by 阿底）', '游戏王妹卡卡图', '游戏王妹卡卡图'],
  ['梅加斯魔枪改色mod（立绘简修版）-by花环飞鸟（立绘/界面部分）', '梅加斯魔枪改色（立绘简修版）', '梅加斯魔枪改色（立绘简修版）'],
  ['黑旗袍（失控凤凰）· 姬梦枫原皮与赛季皮全量整合包', '黑旗袍（失控凤凰）· 姬梦枫原皮与赛季皮全量整合包', '黑旗袍（失控凤凰）'],
  ['魔女审判 · 橘雪梨替换侦探整合包', '魔女审判 · 橘雪梨替换侦探整合包', '橘雪梨替换侦探'],
  ['魔法少女的魔女审判 · 夏目安安 替换 邦妮（毒苹果）', '魔法少女的魔女审判 · 夏目安安 替换 邦妮（毒苹果）', '夏目安安 替换 邦妮（毒苹果）'],
  ['犹格索托斯庭院  小叶子  替换  多萝西（只有立绘）', '犹格索托斯庭院 小叶子 替换 多萝西（只有立绘）', '犹格索托斯庭院 小叶子 替换 多萝西（只有立绘）'],
  ['修女 日服联动皮 · 修女原皮整合包', '修女 日服联动皮 · 修女原皮整合包', '修女 日服联动皮'],
  ['大乔泳装模组', '大乔泳装', '大乔泳装'],
  ['大乔泳装的模组（夜间）', '大乔泳装（夜间）', '大乔泳装（夜间）'],
  ['Modern Party', 'Modern Party', 'Modern Party'],
  ['Mod', 'Mod', 'Mod'],
]) {
  assert.equal(tidyName(name), tidy);
  assert.equal(cardName(name), card);
}
assert.deepEqual(headAndSub('魔女审判 · 橘雪梨替换侦探整合包'), { head: '橘雪梨替换侦探', sub: '魔女审判' });
assert.deepEqual(headAndSub('黑旗袍（失控凤凰）· 姬梦枫原皮与赛季皮全量整合包'), { head: '黑旗袍（失控凤凰）', sub: '姬梦枫原皮与赛季皮全量整合包' });
assert.deepEqual(headAndSub('大乔泳装'), { head: '大乔泳装', sub: '' });

// 2. 搜索：名字优先，几个词都要符合
const mod = (name: string, more: Partial<Searchable> = {}): Searchable => ({ name, brief: '', author: '', tags: [], kindName: '', description: '', ids: [], downloads: 0, ...more });
const list = [
  mod('怪物状态', { downloads: 5 }),
  mod('怪物索敌路线', { downloads: 9 }),
  mod('落点受击预警', { brief: '标出每个落点会被几只怪物打到', downloads: 99 }),
  mod('黑旗袍', { author: 'Foxe（狐e）', tags: ['姬梦枫'], description: '怪物也会看到', downloads: 50 }),
];
assert.deepEqual(searchMods(list, '怪物').map((item) => item.name), ['怪物索敌路线', '怪物状态', '落点受击预警', '黑旗袍']);
assert.deepEqual(searchMods(list, 'FOXE').map((item) => item.name), ['黑旗袍']);
assert.deepEqual(searchMods(list, '怪物 路线').map((item) => item.name), ['怪物索敌路线']);
assert.deepEqual(searchMods(list, '  '), []);

// 拼音：整个读音、只打一半、只打首字母，和输入法里还没选字的样子
const spell = (text: string) => Array.from(text).map((char) => readingsOf(char)[0]).join(' ');
assert.equal(spell('手牌监视对局伤害统计黑旗袍怪物索敌路线'), 'shou pai jian shi dui ju shang hai tong ji hei qi pao guai wu suo di lu xian');
assert.equal(spell('绿女战略信誉额度二阿'), 'lv nv zhan lve xin yu e du er a');
assert.equal(asPinyin("shou'pai"), 'shoupai');
assert.equal(asPinyin('手牌'), '');
assert.equal(asPinyin('s'), '');
assert.deepEqual(['shoupai', 'shoup', 'sp', 'spjs', 'paijian', 'shoubai', 'spx', 'jp'].map((letters) => spotPinyin('手牌监视', letters)), [
  [0, 2], [0, 2], [0, 2], [0, 4], [1, 3], null, null, null,
]);
assert.deepEqual(spotPinyin('角色Buff显示', 'jiaosebuff'), [0, 6]);
assert.ok(spotPinyin('长夜', 'changye') && spotPinyin('长夜', 'zhangye'));
assert.deepEqual(searchMods(list, 'guaiwu').map((item) => item.name), ['怪物索敌路线', '怪物状态', '落点受击预警']);
assert.deepEqual(searchMods(list, 'hqp').map((item) => item.name), ['黑旗袍']);
assert.deepEqual(searchMods(list, 'foxe').map((item) => item.name), ['黑旗袍']);

// 说法：少打“的”、打整句话也找得到
const said = [
  mod('手牌监视', { say: '队友的手牌', alt: ['看牌', '透视'], brief: '查看合作局队友的手牌', downloads: 9 }),
  mod('筹码选择追踪', { say: '队友的筹码', brief: '显示全员的筹码三选一和刷新历史', downloads: 8 }),
  mod('怪物索敌路线', { say: '怪物往哪走', alt: ['仇恨'], brief: '推演怪物的追击目标和行走路线', downloads: 7 }),
  mod('自动快捷致谢', { say: '手动道谢', alt: ['感谢'], downloads: 6 }),
];
const named = (query: string, all: readonly Searchable[] = said) => findAll(all, query).map((found) => found.item.name).join('、');
assert.deepEqual(['手牌', '队友手牌', '透视', 'duiyou', '队友'].map((query) => named(query)), ['手牌监视', '手牌监视', '手牌监视', '手牌监视、筹码选择追踪', '手牌监视、筹码选择追踪']);
assert.deepEqual(searchMods(said, '我想看清队友的手牌').map((item) => item.name), ['手牌监视']);
assert.deepEqual(searchMods(said, '怎么知道怪物会往哪走').map((item) => item.name), ['怪物索敌路线']);
assert.deepEqual(searchMods(said, '帮我自动道谢').map((item) => item.name), ['自动快捷致谢']);
assert.deepEqual(searchMods(said, '自动钓鱼'), []);
// 意思相近的：名字里就有的排在只有说明里提到的前面，不看下载量
assert.deepEqual(searchMods([mod('行动辅助', { brief: '标出怪物的追击目标和行走路线', downloads: 99 }), mod('怪物索敌路线', { downloads: 1 })], '怪物路线').map((item) => item.name), ['怪物索敌路线', '行动辅助']);
// 输入法里前半句选好了字、后半句还是拼音
assert.deepEqual(searchMods(list, '怪物l').map((item) => item.name), searchMods(list, '怪物').map((item) => item.name));
assert.equal(searchMods(list, '怪物lu')[0].name, '怪物索敌路线');
for (const half of ["怪物lu'xian", '怪物luxian', '怪物lx']) assert.deepEqual(searchMods(list, half).map((item) => item.name), ['怪物索敌路线'], half);
assert.equal(findAll(said, "队友shou'pai")[0].item.name, '手牌监视');
assert.deepEqual(searchMods(said, "我想看清队友的shou'pai").map((item) => item.name), ['手牌监视']);
// 没有的英文词就是没有，不拿两个字母去凑
const english = [mod('Hand Monitor', { say: "my teammates' hands", brief: 'Shows the cards your co-op teammates are holding' }), mod('Game Speed', { brief: 'Adjust match speed and thinking time' })];
for (const word of ['weather', 'cheat', 'hello', 'translation']) assert.deepEqual(searchMods(english, word), [], word);
assert.deepEqual(searchMods(english, 'teammate').map((item) => item.name), ['Hand Monitor']);
assert.equal(coreOf('我想换掉赛克斯的皮肤！'), '赛克斯的皮肤');
assert.equal(coreOf('有没有看血量的模组吗'), '血量');

// 带上“模组”“mod”，和不带找到的一样多；只打“模组”的，每一个都是
const shop = [
  mod('立绘替换', { say: '换上自己的立绘', alt: ['自定义', '皮肤'], downloads: 9 }),
  mod('自定义大厅背景', { say: '换掉大厅的背景', alt: ['自定义背景'], downloads: 8 }),
  mod('半血换音乐', { say: '半血时换一首歌', brief: '生命值不超过一半时自动换背景音乐', downloads: 7 }),
  mod('梅加斯魔枪改色mod（立绘简修版）', { say: '给梅加斯换个颜色', alt: ['皮肤', '换装'], brief: '给梅加斯的皮肤改色', kindName: '角色皮肤', downloads: 6 }),
  mod('汉娜替换凛', { say: '让凛变成汉娜', alt: ['皮肤', '换装'], kindName: '角色皮肤', ids: ['local.1', 'witch-trial-hanna-rin'], downloads: 5 }),
  mod('游戏王卡图', { say: '换上游戏王的卡图', brief: '手牌和事件卡可以分别安装', description: '一键安装，拖入即可', downloads: 99 }),
];
const inShop = (query: string) => named(query, shop);
for (const word of ['皮肤', '立绘', '卡图']) for (const tail of ['mod', ' mods', '模组', '的模组', '插件']) assert.equal(inShop(word + tail), inShop(word), word + tail);
assert.equal(findAll(shop, '模组').length, shop.length);
assert.equal(inShop('automod'), '');
// 只在说明里沾了边的，不能把真正要找的挤没了
assert.equal(inShop('换背景'), '自定义大厅背景、半血换音乐');
assert.ok(inShop('换立绘').startsWith('立绘替换'));
// 问的是怎么用工坊，不去对说明里碰巧有的“安装”；换装找的是皮肤
assert.deepEqual(['怎么安装', '怎么装', '如何下载', '我'].map(inShop), ['', '', '', '']);
assert.equal(inShop('换装'), '梅加斯魔枪改色mod（立绘简修版）、汉娜替换凛');
// 指明了是哪个角色的：有就只给那一个，没有就是没有，不拿别的角色的来凑
assert.deepEqual(['凛的皮肤', '赛克斯的皮肤', '我想要赛克斯的皮肤', 'Z3000的皮肤'].map(inShop), ['汉娜替换凛', '', '', '']);
// 地址里的短名，照其中一段也找得到
assert.deepEqual(['rin', 'witch-trial-hanna-rin', 'witch\u2011trial\u2011hanna\u2011rin', 'ri'].map(inShop), ['汉娜替换凛', '汉娜替换凛', '汉娜替换凛', '']);

// 服务器给的一条数据缺了东西，也不能让整页打不开
assert.deepEqual(soundItems(undefined), []);
assert.deepEqual(
  soundItems([null, { id: 'a' }, { id: 'b', name: '有名字', description: null, author: null, category: null, tags: ['皮肤', 3, null] }, { id: 'c', name: '标签不是一列', tags: '皮肤' }] as never).map(({ id, name, description, author, category, tags }) => ({ id, name, description, author, category, tags })),
  [
    { id: 'b', name: '有名字', description: '', author: '', category: '', tags: ['皮肤'] },
    { id: 'c', name: '标签不是一列', description: '', author: '', category: '', tags: [] },
  ],
);

// 3. 地址里的筛选
const at = (query: string) => readFilters(new URLSearchParams(query));
assert.deepEqual(at(''), { q: '', category: '', tag: '', channel: '', sort: 'kind', format: '' });
assert.equal(at('category=skin').category, 'skin');
assert.equal(at('category=nope').category, '');
assert.equal(at('channel=android_cn').channel, 'ANDROID_CN');
assert.equal(at('channel=ALL').channel, '');
assert.deepEqual(['updated', 'heat', 'nope'].map((sort) => at(`sort=${sort}`).sort), ['updated', 'heat', 'kind']);
// 旧网页的搜索框打不出“all”：它把 all 当成了清除。
assert.equal(at('q=all').q, 'all');
assert.equal(writeFilters(new URLSearchParams('x=1&q=旧'), { q: 'all', sort: 'kind' }).toString(), 'x=1&q=all');
assert.equal(writeFilters(new URLSearchParams('q=a&category=skin'), { q: '' }).toString(), 'category=skin');
assert.equal(isNarrowed(at('sort=size&q=手牌')), false);
assert.equal(isNarrowed(at('tag=a')), true);
// 从旧链接带来的文件格式，页面上写的是名字，不是内部代号
for (const format of ['xspkg', 'native_config', 'bundle_mod', 'external_archive']) {
  assert.equal(at(`format=${format}`).format, format);
  for (const zh of [true, false]) assert.notEqual(formatName(format, zh), format);
}

const item = (id: string, more: Partial<WorkshopModItem>) => ({ id, name: id, category: 'optimization', categoryLabel: '', tags: [], platforms: ['STEAM_CN'], sizeBytes: 1, installKind: 'xspkg', ...more }) as unknown as WorkshopModItem;
const items = [
  item('a', { downloads: 3, sizeBytes: 30, platforms: ['STEAM_CN', 'ANDROID_CN'], tags: ['魔女审判联动'] }),
  item('b', { downloads: 9, sizeBytes: 10, category: 'card', secondaryCategories: ['skin'], submittedAt: '2026-12-01T00:00:00Z' }),
  item('c', { downloads: 5, sizeBytes: 20, platforms: ['ANDROID_CN'], submittedAt: '2026-12-09T00:00:00Z' }),
];
// 更新过的写更新那天，没有更新过的写投稿那天；官方模组两样都没有记，照下载次数排在后面
const dates = [
  item('g1', { downloads: 3, updatedAt: null, submittedAt: null }),
  item('s1', { downloads: 1, updatedAt: '2026-12-13T14:48:00Z', submittedAt: '2026-11-20T00:00:00Z' }),
  item('g2', { downloads: 9 }),
  item('s2', { downloads: 2, updatedAt: '不是日期', submittedAt: '2026-12-20T00:00:00Z' }),
];
assert.deepEqual([...dates].sort(ORDERS.updated).map((entry) => `${entry.id} ${updatedOf(entry).slice(0, 10)}`.trim()), ['s2 2026-12-20', 's1 2026-12-13', 'g2', 'g1']);
const kept = (query: string) => items.filter((entry) => passes(entry, at(query))).map((entry) => entry.id).join('');
assert.deepEqual(['', 'category=skin', 'tag=魔女审判', 'channel=ANDROID_CN', 'channel=PC', 'format=bundle_mod'].map(kept), ['abc', 'b', 'a', 'ac', 'ab', '']);
const sorted = (sort: keyof typeof ORDERS) => [...items].sort(ORDERS[sort]).map((entry) => entry.id).join('');
assert.deepEqual((['kind', 'downloads', 'created', 'size'] as const).map(sorted), ['bca', 'bca', 'cba', 'bca']);

// 4. 四个类别，和首页那一圈上谁挨着谁
assert.deepEqual(TYPES.map((type) => at(`category=${type.category}`).category), TYPES.map((type) => type.category));
assert.equal(typeOf('voice_vfx')?.zh, '声音');
assert.equal(typeOf(''), undefined);
assert.deepEqual((['info', 'combat', 'utility', 'media', 'skin', 'card', 'voice'] as const).map(paintOf), ['tool', 'tool', 'tool', 'tool', 'skin', 'card', 'voice']);

const square = (id: string, official: boolean, downloads: number) => ({ id, name: id, official, downloads });
const ringOf = (own: number, others: number) => [
  ...Array.from({ length: own }, (_, i) => square(`g${i}`, true, 100 - i)),
  ...Array.from({ length: others }, (_, i) => square(`s${i}`, false, 50 - i)),
];
for (const [own, others] of [[34, 14], [3, 9], [12, 1], [5, 0], [0, 4], [0, 0], [1, 1]]) {
  const mods = ringOf(own, others);
  const ring = around(mods);
  // 一个不多，一个不少；各自还是下载多的在前
  assert.deepEqual(ring.map((mod) => mod.id).sort(), mods.map((mod) => mod.id).sort());
  for (const official of [true, false]) assert.deepEqual(ring.filter((mod) => mod.official === official).map((mod) => mod.downloads), mods.filter((mod) => mod.official === official).map((mod) => mod.downloads));
}
// 社区的散开放，转到哪一段都看得见别的颜色
const mixed = around(ringOf(34, 14));
const spots = mixed.flatMap((mod, i) => (mod.official ? [] : [i]));
const gaps = spots.map((spot, i) => (spots[(i + 1) % spots.length] - spot + mixed.length) % mixed.length);
assert.ok(Math.min(...gaps) >= 2 && Math.max(...gaps) <= 5, `社区模组之间隔了 ${gaps.join('、')} 格`);
// 下载次数变了、清单的先后变了，圈上的位置不变；多了一个才重排
const before = mixed.map((mod) => mod.id);
const later = [...mixed].reverse().map((mod, i) => ({ ...mod, downloads: i }));
assert.deepEqual(around(later, before).map((mod) => mod.id), before);
assert.equal(around(later, before)[0].downloads, 47);
assert.equal(around([...later, square('new', true, 999)], before)[0].id, 'new');
assert.equal(around([...later.slice(1), square('new', true, 999)], before)[0].id, 'new');

console.log('web mods: ok');
