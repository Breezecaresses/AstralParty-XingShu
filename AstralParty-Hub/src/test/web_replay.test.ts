import assert from 'node:assert/strict';
import { MAX_RECENT, type ReplayHistoryRecord } from '../pages/player/replay/replayHistory.ts';
import { playerSummaryLine } from '../pages/player/replay/replayShared.ts';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { nameOf, withNames } from '../xs/replay/names.ts';
import { hitsOf, placesOf, type Lay } from '../xs/replay/plan.ts';
import { sayer } from '../xs/replay/say.ts';
import { endingOf, rosterLine, rosterOf, shelvesOf } from '../xs/replay/shelves.ts';
import { stepText, withoutSeats } from '../xs/replay/stepText.ts';
import type { ReplayPlayerReport, ReplayStep } from '../shared/webCloudClient.ts';
import { fileIssue, fileMarkOf, isAt, replayAt, targetOf } from '../xs/web/replay/rules.ts';

const at = (search: string) => targetOf(new URLSearchParams(search));

// 看哪一局、从哪一步看起：history 变了还是同一处，别的变了就要重新定位。
assert.equal(at('mid=1797253652230683&server=cn'), at('server=cn&mid=1797253652230683&history=off'));
assert.equal(at('mid=1&step=4&at=2.3.a'), at('at=2.3.a&mid=1&step=4&from=qq'));
for (const other of ['mid=2', 'mid=1&server=us', 'mid=1&step=4', 'mid=1&at=2.3.a', 'mid=1&moment=support', 'mid=1&support=1.a', 'mid=1&mid=1']) {
  assert.notEqual(at('mid=1'), at(other), other);
}

// 打开着的这一局，跟着地址走。
const mid = '1797253652230683';
const byId = { source: 'id' as const, replayId: mid, time: 5 };
const byFile = { source: 'upload' as const, replayId: mid, time: 5 };
const here = { mid: '', invalid: false, fileMark: undefined };
assert.equal(isAt(byId, { ...here, mid }), true);
assert.equal(isAt(byId, here), false, '后退到填编号的那一页');
assert.equal(isAt(byId, { ...here, mid: '1794507512315356' }), false, '换了一局');
assert.equal(isAt(byId, { ...here, invalid: true }), false);
assert.equal(isAt(byFile, { ...here, fileMark: 5 }), true);
assert.equal(isAt(byFile, here), false, '从文件打开的，后退也回到填编号的那一页');
assert.equal(isAt(byFile, { ...here, fileMark: 4 }), false, '上一个文件留下的那一条历史');
assert.equal(isAt(byFile, { ...here, mid, fileMark: 5 }), false, '编号相同，也不能拿文件冒充线上的那一局');

assert.equal(fileMarkOf({ replayFile: 7 }), 7);
for (const state of [null, undefined, {}, { replayFile: '7' }, 'x']) assert.equal(fileMarkOf(state), undefined);

// 换了一局是换了一屏；同一局换到另一步、只是不再记下来，都不算。
assert.equal(replayAt(`?mid=${mid}&server=cn`, null), replayAt(`?server=cn&mid=${mid}&step=40&history=off`, { fromProfile: true }));
assert.equal(new Set([replayAt('', null), replayAt(`?mid=${mid}`, null), replayAt('?mid=1', null), replayAt('', { replayFile: 5 }), replayAt('', { replayFile: 6 })]).size, 5);

// 三格记录：最近的只留这么多，收藏和有备注的不受限。
const record = (index: number, more: Partial<ReplayHistoryRecord> = {}): ReplayHistoryRecord => ({
  key: `cn:${index}`,
  replayId: String(index),
  server: 'cn',
  source: 'id',
  mapName: '森秋幻境',
  difficultyName: '噩梦',
  rounds: 14,
  win: true,
  savedAt: index,
  favorite: false,
  note: '',
  playersSummary: '',
  ...more,
});
const many = Array.from({ length: MAX_RECENT + 2 }, (_, index) => record(index, index > MAX_RECENT - 1 ? { favorite: true, note: index % 2 ? '翻盘' : '  ' } : {}));
const shelves = shelvesOf(many);
assert.deepEqual([shelves.recent.length, shelves.favorite.length, shelves.notes.length], [MAX_RECENT, 2, 1]);

// 四个人：名字里可以有间隔号和斜线。
const line = playerSummaryLine([
  { label: 'P1', heroName: '帕露南', nick: '凌晨三点 / 还在·打' },
  { label: 'P2', heroName: '', nick: '风水大师' },
] as unknown as Parameters<typeof playerSummaryLine>[0]);
assert.deepEqual(rosterOf(line), [
  { hero: '帕露南', name: '凌晨三点 / 还在·打' },
  { hero: '', name: '风水大师' },
]);
assert.deepEqual(rosterOf(''), []);
assert.equal(rosterLine(line), '帕露南（凌晨三点 / 还在·打）、风水大师');
assert.equal(rosterLine('P1 芬妮·<color=#ff0000>红</color>名 / P2 帕露南·<b></b>'), '芬妮（红名）、帕露南', '昵称里变颜色的标记不写出来');
assert.equal(rosterLine('甲、乙、丙'), '甲、乙、丙', '早先的写法照原样');
assert.equal(rosterLine(undefined), '');

// 夺冠的写角色名，不写 P1。
const four = 'P1 帕露南·甲 / P2 芬妮·乙 / P3 帕露南·丙 / P4 ·丁';
assert.equal(endingOf({ outcomeLabel: 'P2 夺冠', playersSummary: four }), '芬妮夺冠');
assert.equal(endingOf({ outcomeLabel: 'P3 夺冠', playersSummary: four }), '帕露南（3 号位）夺冠');
assert.equal(endingOf({ outcomeLabel: 'P4 夺冠', playersSummary: four }), '4 号位夺冠');
assert.equal(endingOf({ outcomeLabel: 'P1 夺冠' }), '1 号位夺冠');
assert.equal(endingOf({ outcomeLabel: '通关胜利', playersSummary: four }), '通关胜利');
assert.equal(endingOf({}), '对局结束');

// 角色名里自己带间隔号的，不从中间切断。昵称里再有间隔号也不受影响。
const dotted = gameCatalog.characters.map(({ name }) => name.trim()).filter((name) => name.includes('·'));
assert.ok(dotted.length >= 2, '资料里应当有带间隔号的角色');
for (const hero of dotted) {
  const playersSummary = `P1 芬妮·甲 / P2 ${hero}·玩家·乙 / P3 ${hero}·`;
  assert.deepEqual(rosterOf(playersSummary), [{ hero: '芬妮', name: '甲' }, { hero, name: '玩家·乙' }, { hero, name: '' }]);
  assert.equal(endingOf({ outcomeLabel: 'P2 夺冠', playersSummary }), `${hero}（2 号位）夺冠`);
  assert.equal(endingOf({ outcomeLabel: 'P2 夺冠', playersSummary: `P2 ${hero}·乙` }), `${hero}夺冠`);
}

// 资料里还没有的新角色：写好的句子里是“3 号位”，换成回放里写的名字。
const seat = (label: string, heroId: number, heroName: string) => ({ id: label, label, heroId, heroName, slot: Number(label.slice(1)) }) as unknown as ReplayPlayerReport;
const fresh = [seat('P1', 101, '帕露南'), seat('P2', 101, '帕露南'), seat('P3', 999901, '新来的'), seat('P4', 999902, '')];
assert.equal(nameOf(fresh[2], fresh), '新来的');
assert.equal(withNames('3 号位 1,200 点、4 号位 30 点', fresh), '新来的 1,200 点、4 号位 30 点');
assert.equal(withNames('帕露南（2 号位）、帕露南（3 号位）', fresh), '帕露南（2 号位）、帕露南（3 号位）', '写在括号里的是第几个，不换');
assert.equal(withNames('9 号位', fresh), '9 号位');
const twins = [seat('P1', 999901, '新来的'), seat('P2', 999901, '新来的')];
assert.equal(withNames('1 号位、2 号位', twins), '新来的（1 号位）、新来的（2 号位）', '两个人用同一个新角色');

// 前面写了谁帮谁，末尾的座位号不再说一遍。别处的“·”和“→”不动。
assert.equal(withoutSeats('升到 4 星 · P1 → P2'), '升到 4 星');
assert.equal(withoutSeats('造成 1200 点 · P1 → P2 之后'), '造成 1200 点 · P1 → P2 之后');

// 没有人动、只是回放里写的先后换了：小人和怪都不换位置，露在前面的还是同一只怪。
const lay = { spots: new Map([[7, [100, 100]]]) } as unknown as Lay;
const men = [{ pid: 'a', node: 7 }, { pid: 'b', node: 7 }, { pid: 'c', node: 7 }];
const foes = [
  { id: 11, name: '果冻', node: 7, isBoss: false, hp: 14 },
  { id: 12, name: '茶壶', node: 7, isBoss: false, hp: 30 },
  { id: 13, name: '首领', node: 7, isBoss: true, hp: 90 },
];
const stand = (players: unknown[], monsters: unknown[]) => {
  const { men: at, foes: herd } = placesOf(lay, { actorPid: '', players, monsters } as unknown as ReplayStep, ['c', 'a', 'b']);
  return [...[...at].map(([pid, { x }]) => `${pid}${x}`).sort(), ...herd.map(({ foe, many }) => `${foe.name}${many}`)].join(' ');
};
assert.equal(stand(men, foes), stand([...men].reverse(), [...foes].reverse()));
assert.match(stand(men, foes), /首领3$/u);
assert.match(stand(men, foes.slice(0, 2).reverse()), /果冻2$/u);
const [atC, atA, atB] = ['c', 'a', 'b'].map((pid) => Number(new RegExp(`${pid}(\\d+)`, 'u').exec(stand(men, []))![1]));
assert.ok(atC < atA && atA < atB, '从左到右按座位');

// 掉了多少血。没有编号的老回放里，怪走开不算被打倒；真的少了一只才算。
const field = { spots: new Map([[1, [0, 0]], [2, [100, 0]], [3, [200, 0]]]) } as unknown as Lay;
const beast = (name: string, node: number, hp: number, id?: number) => ({ name, node, hp, id, isBoss: false });
const hurt = (was: unknown[], now: unknown[]) =>
  hitsOf(field, { players: [], monsters: now } as unknown as ReplayStep, { players: [], monsters: was } as unknown as ReplayStep, new Map())
    .map(({ x, change }) => `${x}:${change}`)
    .join(' ');
assert.equal(hurt([beast('果冻', 1, 35)], [beast('果冻', 2, 35)]), '', '只是走开');
assert.equal(hurt([beast('果冻', 1, 35)], [beast('果冻', 1, 20)]), '0:-15');
assert.equal(hurt([beast('果冻', 1, 35)], []), '0:-35');
assert.equal(hurt([beast('果冻', 1, 35), beast('果冻', 2, 35)], [beast('果冻', 2, 35)]), '0:-35', '留在原地的先对上');
assert.equal(hurt([beast('果冻', 1, 10), beast('果冻', 1, 35)], [beast('果冻', 1, 35)]), '0:-10', '同一格的先对血量一样的');
assert.equal(hurt([beast('果冻', 1, 35, 7), beast('果冻', 2, 35, 8)], [beast('果冻', 3, 35, 8)]), '0:-35', '有编号的只按编号认');

// 文件能不能读：两种语言都说得出是哪里不对。
const files = [
  { name: '对局.zip', size: 10 },
  { name: '对局.rep', size: 0 },
  { name: '对局.REP', size: 17 * 1024 * 1024 },
];
for (const zh of [true, false]) {
  const said = files.map((file) => fileIssue(file, zh));
  assert.equal(new Set(said).size, 3);
  for (const words of said) assert.equal(/\p{Script=Han}/u.test(words), zh, words);
  assert.equal(fileIssue({ name: '对局.REP', size: 1024 }, zh), '');
}

// sayer: 后端标题带“P1 芬妮”时，不拼出“芬妮芬妮”，且不误伤“HP1”。
{
  const makeActor = (id: string, label: string, name: string, hero: string) => ({
    id,
    name,
    hero,
    nick: '',
    sign: hero.slice(0, 2),
    mark: '',
    player: { id, label, heroName: hero } as unknown as ReplayPlayerReport,
  });
  const cast = new Map([
    ['u1', makeActor('u1', 'P1', '芬妮', '芬妮')],
    ['u2', makeActor('u2', 'P2', '赛克斯', '赛克斯')],
    ['u3', makeActor('u3', 'P3', '美咲', '美咲')],
  ]);
  const say = sayer(cast);
  const mkStep = (kind: string, title: string, detail = '', actorPid = 'u1', targetPid = '') =>
    ({ index: 0, round: 1, kind, actorPid, targetPid, title, detail, players: [], monsters: [] }) as ReplayStep;

  assert.equal(say.title(mkStep('move', 'P1 芬妮 移动至 33 格')), '芬妮移动至 33 格');
  assert.equal(say.title(mkStep('roll', 'P1 芬妮 掷出 14 点')), '芬妮投出 14 点');
  assert.equal(say.title(mkStep('roll', 'P1 掷出 5 点')), '芬妮投出 5 点');
  assert.equal(say.title(mkStep('turn', 'P1 芬妮 行动')), '轮到芬妮');
  assert.equal(say.title(mkStep('turn', 'P1 的回合')), '轮到芬妮');
  assert.equal(say.title(mkStep('shop', 'P1 芬妮 远程商店')), '芬妮打开远程商店');
  assert.equal(say.title(mkStep('transfer', 'P1 芬妮 → P3 美咲 5 星币', '', 'u1', 'u3')), '芬妮给美咲转了 5 星币');
  assert.equal(say.title(mkStep('battle', 'P1 芬妮 攻击 魔法茶壶（−1 HP）')), '芬妮攻击魔法茶壶（−1 HP）');
  assert.equal(say.title(mkStep('battle', '典狱长 攻击 P1 芬妮（−5 HP）', '', '', 'u1')), '典狱长攻击芬妮（−5 HP）');
  assert.equal(say.title(mkStep('card', 'P2 赛克斯 战斗出牌「攻击(中)×2」', '', 'u2')), '赛克斯战斗出牌“攻击(中)×2”');
  assert.equal(say.detail(mkStep('card', '', '效果牌 · 目标：P1 芬妮、P2 赛克斯')), '效果牌，目标：芬妮、赛克斯');
  assert.equal(say.detail(mkStep('event', '', 'P1 芬妮→未解的形态 · P2 赛克斯→缓冲盾牌', '')), '芬妮→未解的形态，赛克斯→缓冲盾牌');
  assert.equal(say.words('P1 夺冠'), '芬妮夺冠');
  assert.equal(say.words('造成 HP1 伤害'), '造成 HP1 伤害');

  // 同名双角色时，替换为带座位号的称呼，不重复角色名。
  const twinCast = new Map([
    ['u1', makeActor('u1', 'P1', '芬妮（1 号位）', '芬妮')],
    ['u3', makeActor('u3', 'P3', '芬妮（3 号位）', '芬妮')],
  ]);
  const sayTwins = sayer(twinCast);
  assert.equal(sayTwins.title(mkStep('move', 'P1 芬妮 移动至 33 格')), '芬妮（1 号位）移动至 33 格');
  assert.equal(sayTwins.title(mkStep('transfer', 'P1 芬妮 → P3 芬妮 5 星币', '', 'u1', 'u3')), '芬妮（1 号位）给芬妮（3 号位）转了 5 星币');

  // stepText 对已带名字的卡牌/技能也能补全说明。
  const namedCard = gameCatalog.cards.find((c) => c.name && c.description);
  if (namedCard) {
    const parsed = stepText(mkStep('card', `P1 芬妮 使用「${namedCard.name}」`));
    assert.equal(parsed.kind, 'card');
    assert.ok(parsed.about && parsed.about.length > 0);
  }
}

console.log('[PASS] web replay rules');
