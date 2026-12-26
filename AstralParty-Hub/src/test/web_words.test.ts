/** 每个模组怎么说：大字、格子里的名字、一句话说明；还没写好说法的新模组怎么自动拼。 */
import assert from 'node:assert/strict';
import { modWords, NAMED_EN, officialEn, sentence, straight, TILE_LINE, tileLines, widthOf, WORDED } from '../xs/web/mods/words.ts';

// 1. 写好的说法：接得上“吉星派对里，”，大字排得下，不和别的重复
const seen = new Map<string, string>();
for (const [id, words] of WORDED) {
  const official = /^[a-z-]+$/u.test(id);
  assert.ok(!/[。！？.!?，,]$/u.test(words.zh) && !/[。！？.!?，,]$/u.test(words.en), `${id} 的说法不带标点`);
  assert.ok(widthOf(sentence(words.zh, true)) <= (official ? 8.05 : 10.5), `${id}：“${words.zh}”太长`);
  assert.ok(widthOf(words.en) <= 18, `${id}：“${words.en}”太长（${widthOf(words.en)}）`);
  assert.ok(!seen.has(words.zh), `${id} 和 ${seen.get(words.zh)} 的说法一样：${words.zh}`);
  seen.set(words.zh, id);
  // 社区的模组没有写好的说明可以用，要自己写
  if (!official) assert.ok(words.brief && words.tile, id);
  for (const text of words.brief ?? []) assert.ok(!/[。.]$/u.test(text), `${id} 的说明不带句号`);
  for (const line of words.tile?.split('|') ?? []) assert.ok(widthOf(line) <= TILE_LINE, `${id}：格子里放不下“${line}”`);
}
// 官方模组都有英文名字和说明
assert.deepEqual([...NAMED_EN].sort(), WORDED.map(([id]) => id).filter((id) => /^[a-z-]+$/u.test(id)).sort());

// 2. 官方模组：断行用启动器给的，中英文互相搜得到
const hand = { id: 'xingshu.launcher.hand-monitor', name: '手牌监视', kind: 'info', tags: [], brief: '查看合作局队友的手牌' };
assert.equal(officialEn(hand.id), 'Hand Monitor');
assert.equal(officialEn('local.hand-monitor'), undefined);
assert.deepEqual([modWords(hand, true).say, modWords(hand, true).brief], ['看清队友的手牌', '查看合作局队友的手牌']);
assert.ok(modWords(hand, true).alt.includes('Hand Monitor'));
assert.ok(modWords(hand, false).alt.includes('手牌监视') && modWords(hand, false).alt.includes('看清队友的手牌'));
assert.ok(!/[\u4e00-\u9fff]/u.test(modWords(hand, false).brief + modWords(hand, false).say));
assert.deepEqual(modWords(hand, true).tile, ['手牌监视']);
assert.deepEqual(modWords(hand, false).tile, ['Hand', 'Monitor']);
const route = { ...hand, id: 'xingshu.launcher.monster-route', name: '怪物索敌路线' };
assert.deepEqual(modWords(route, true, ['怪物', '索敌路线']).tile, ['怪物', '索敌路线']);
assert.ok(!/’/u.test(modWords(hand, false).say) && straight('a’b') === "a'b");
assert.equal(sentence('看清队友的手牌', true), '看清队友的手牌。');
// 作者自己写了结尾的，不再加句号
for (const text of ['好玩！', '好玩～', 'Fun.', '等等…', '真的吗？']) assert.deepEqual([sentence(text, true), sentence(text, false)], [text, text]);

// 3. 没有写好说法的新模组
const fresh = (more: Partial<Parameters<typeof modWords>[0]>) => modWords({ id: 'local.new', name: '新模组', kind: 'utility', tags: [], brief: '介绍', ...more }, true);
assert.equal(fresh({}).brief, '介绍');
for (const [name, say] of [
  ['赛克斯 泳装皮肤 v2', '给赛克斯换一身皮肤'],
  // “A 替换 B”换掉的是 B；“A 替换为什么”换掉的是 A
  ['橘雪莉替换侦探', '给侦探换一身皮肤'],
  ['汉娜替换凛', '给凛换一身皮肤'],
  ['樱羽艾玛 替换 邦妮', '给邦妮换一身皮肤'],
  ['赛克斯替换为泳装', '给赛克斯换一身皮肤'],
  ['侦探替换为橘雪莉', '给侦探换一身皮肤'],
  ['把侦探换成橘雪莉', '给侦探换一身皮肤'],
  ['凛变成汉娜', '给凛换一身皮肤'],
  ['邦妮替换成艾玛', '给邦妮换一身皮肤'],
  ['魔女审判 · 汉娜替换凛整合包', '给凛换一身皮肤'],
  ['百变赛克斯', '给赛克斯换一身皮肤'],
  ['夏日特辑', '换一身皮肤'],
]) assert.equal(fresh({ kind: 'skin', name }).say, say, name);
assert.equal(fresh({ kind: 'skin', name: '夏日特辑', tags: ['凛'] }).say, '给凛换一身皮肤');
assert.equal(fresh({ kind: 'card', name: '某某卡图' }).say, '换一副卡面');
assert.equal(fresh({ kind: 'voice', name: '修女日语' }).say, '给修女换一种声音');
// 工坊里语音和特效是一个类别：只换特效的，不能说成换声音
assert.equal(fresh({ kind: 'voice', name: '大招特效替换' }).say, '换一套特效');
assert.equal(fresh({ kind: 'voice', name: '赛克斯大招', tags: ['特效'] }).say, '给赛克斯换一套特效');
assert.equal(fresh({ kind: 'voice', name: '赛克斯语音特效' }).say, '给赛克斯换一种声音');
// 皮肤都能用“换装”找到，别的不行
assert.ok(fresh({ kind: 'skin' }).alt.includes('换装') && !fresh({}).alt.includes('换装'));
// 有功能的：“吉星派对里，用上自动钓鱼。”
for (const [name, say] of [
  ['自动钓鱼（测试版）· 一键安装', '用上自动钓鱼'],
  ['【特别】掷骰提示', '用上掷骰提示'],
  ['掷骰提示 v2.1', '用上掷骰提示 v2.1'],
  ['掷骰提示：一直显示到回合结束', '用上掷骰提示'],
  ['Auto Fish', '用上 Auto Fish'],
  ['（）', '用上（）'],
  ['吉星派对帧率解锁', '用上帧率解锁'],
  // 放不下的按词留，不从词中间断开；一个词都放不下，就不带名字
  ['Auto Skip Intro Animation', '用上 Auto Skip'],
  ['显示全部玩家剩余血量与冷却', '多一个新功能'],
]) assert.equal(fresh({ name }).say, say, name);
for (const name of ['一个名字特别长特别长的模组', 'Very Long English Mod Name', '【特别】版本', '😀😀😀😀😀😀😀😀😀😀']) {
  const { say, tile } = fresh({ name });
  assert.ok(widthOf(sentence(say, true)) <= 11.5, `${name} → ${say}`);
  assert.ok(tile.length >= 1 && tile.length <= 2 && tile.every((line) => line && widthOf(line) <= TILE_LINE), `${name} → ${tile.join('／')}`);
}

// 4. 格子里的名字怎么分行
for (const [name, ...lines] of [
  ['手牌整理', '手牌整理'],
  ['手牌监视器', '手牌监视器'],
  ['橘雪梨替换侦探', '橘雪梨', '替换侦探'],
  ['夏目安安 替换 邦妮（毒苹果）', '夏目安安', '替换邦妮'],
  ['大乔泳装 Mod v1.2', '大乔泳装'],
  ['Modern Party', 'Modern', 'Party'],
  ['自动保存对局截图', '自动保存', '对局截图'],
  ['结算自动截图', '结算自', '动截图'],
  ['赛克斯大招特效', '赛克斯', '大招特效'],
]) assert.deepEqual(tileLines(name), lines, name);

console.log('web_words ok');
