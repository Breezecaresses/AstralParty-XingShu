import assert from 'node:assert/strict';
import {
  buildStandaloneHtmlReport, formatPre6Counts, formatPre6Rate, individualRank, posterPages, pre6Rate, renderChipPoster,
  reportObservations, rerollSummary,
} from '../pages/player/replay/replayExports.ts';
import {
  isIndividualContest, replayChampion, replayMode, replayOutcome, replayReportPerspective,
} from '../pages/player/replay/replayShared.ts';
import { upsertReplayHistory } from '../pages/player/replay/replayHistory.ts';
import type { ReplayAnalysisReport } from '../shared/webCloudClient.ts';

const sample = (length: number, seats = 4) => ({
  replayId: '0123456789012345', server: 'cn',
  meta: { modeId: 1, rounds: 8, win: false, version: 'test', mapName: '测试', difficultyName: '', durationSec: 270 },
  players: Array.from({ length: seats }, (_, i) => ({
    id: 'seat-' + i, slot: i + 1, label: 'P' + (i + 1), rank: i + 1, heroName: '角色', nick: '<玩家>', relics: [],
  })),
  highlights: [],
  chipEvents: Array.from({ length }, (_, i) => ({
    round: 1 + (i % 8), playerLabel: 'P1', playerName: '测试', chosen: { id: i + 1, name: '筹码' + i },
    chosenId: i + 1, rerollCount: 0, source: '测试',
  })),
} as unknown as ReplayAnalysisReport);

const game = sample(32);
assert.equal(replayOutcome(game).label, 'P1 夺冠');
const mode = (modeId: number, win: boolean) => ({ ...game, meta: { ...game.meta, modeId, win } });
assert.equal(replayOutcome(mode(4, true)).tone, 'win');
assert.equal(replayOutcome(mode(4, false)).label, '未能通关');
assert.equal(replayOutcome(mode(3, false)).label, 'P1 夺冠');
assert.equal(replayOutcome(mode(11, true)).label, '对局结束');
assert.equal(replayOutcome(mode(999, false)).tone, 'neutral');
assert.equal(replayChampion({ meta: game.meta, players: game.players }), game.players[0]);
assert.equal(replayReportPerspective(mode(9, true)), '合作练习');
assert.equal(replayReportPerspective(mode(13, true)), '角色试用');
for (const modeId of [1, 3, 7]) {
  const solo = { ...mode(modeId, true), players: game.players.slice(0, 1) };
  assert.equal(isIndividualContest(modeId, 1), false);
  assert.equal(replayMode(modeId, 1), 'unknown');
  assert.equal(replayChampion(solo), undefined);
  assert.equal(individualRank(solo, solo.players[0]), undefined);
  assert.equal(replayOutcome(solo).tone, 'neutral');
  assert.doesNotMatch(buildStandaloneHtmlReport(solo), /竞技对局|夺冠|第 \d 名|最高/);
  assert.equal(replayChampion(mode(modeId, false)), game.players[0]);
}
for (const [modeId, perspective] of [[2, '新手教学'], [5, '单人模式'], [8, '对战练习'], [11, '组队竞技']] as const) {
  const other = mode(modeId, true);
  assert.equal(isIndividualContest(modeId, 4), false);
  assert.equal(replayMode(modeId, 4), modeId === 11 ? 'pvp' : 'unknown');
  assert.equal(replayReportPerspective(other), perspective);
  assert.equal(replayOutcome(other).tone, 'neutral');
  assert.equal(individualRank(other, other.players[0]), undefined);
  assert.doesNotMatch(buildStandaloneHtmlReport(other), /第 \d 名|夺冠|通关胜利/);
}
for (const rank of [1, undefined]) {
  const players = game.players.map(p => ({ ...p, rank }));
  assert.equal(replayOutcome({ ...game, players }).tone, 'neutral');
}
const html = buildStandaloneHtmlReport(game);
assert.match(html, /name="viewport" content="width=device-width/);
assert.match(html, /aria-label="玩家汇总" tabindex="0"><table>/);
assert.match(html, /P1 夺冠/);
assert.doesNotMatch(html, /通关|失败|<玩家>/);
assert.match(html, /筹码31/);
assert.match(buildStandaloneHtmlReport(mode(4, false)), /未能通关/);
game.players[0].label = '<seat>';
assert.match(buildStandaloneHtmlReport(game), /&lt;seat&gt; 夺冠/);
game.players[0].label = 'P1';

// The same settlement can mean different things in different game modes.
// The server's free text is not a trusted source of mode-aware analysis.
const withStats = (modeId: number) => ({
  ...mode(modeId, false),
  highlights: ['某某昵称：P4 反超夺冠，队友全靠他！'],
  players: game.players.map((p, i) => ({
    ...p, totalDamage: [30, 30, 5, 0][i], netEconomy: [1, 3, 5, 4][i],
    treatmentScore: [0, 0, 8, 12][i], transferOut: [6, 2, 0, 0][i], transferIn: [0, 0, 8, 0][i],
    taskMonsterDamage: [3, 8, 0, 0][i], bossDamage: [10, 20, 1, 0][i],
    pre6PayCount: 1, pre6OppCount: 4, pre6Willingness: 25,
  })),
  missions: [2, 9, null].map((completedRound, id) => ({
    id, title: '任务', appearedRound: 1, completedRound, isMonsterMission: false, progress: completedRound ? 1 : 0, total: 1, damageByPlayer: {},
  })),
});
const coop = withStats(4);
const original = JSON.stringify(coop);
const notes = reportObservations(coop);
assert.deepEqual(notes, [
  '完成 1 项地图任务 · 第 2 轮完成。',
  '任务怪伤害合计 11 点 · 2 号位打出 8 点，1 号位打出 3 点。',
  'BOSS 伤害合计 31 点 · 2 号位打出 20 点，占全队的 64.5%。',
  '结算治疗量合计 20 点 · 4 号位贡献 12 点，3 号位贡献 8 点。',
  '全队合计转出 8 星币 · 1 号位转出 6 星币，2 号位转出 2 星币。',
]);
assert.deepEqual(reportObservations({ ...coop, players: [...coop.players].reverse() }), notes);
assert.deepEqual(reportObservations({ ...coop, missions: [...coop.missions, ...coop.missions] }), notes);
const unfinished = { ...coop, missions: [{ ...coop.missions[0], progress: 0 }] };
assert.deepEqual(reportObservations(unfinished), notes.slice(1));
const confirmed = { ...unfinished, steps: [{
  index: 0, round: 2, kind: 'mission', actorPid: '', targetPid: '', title: '任务完成：任务',
  detail: '', players: [], monsters: [],
}] };
assert.deepEqual(reportObservations(confirmed), notes);
const pastWindow = [{ ...confirmed.steps[0], round: 9, players: [{ pid: 'outside' }] }] as unknown as ReplayAnalysisReport['steps'];
assert.deepEqual(reportObservations({ ...coop, steps: pastWindow }), notes);
const conflict = {
  ...coop, missions: [2, 3].map(completedRound => ({ ...coop.missions[0], id: 10, completedRound })),
};
assert.deepEqual(reportObservations(conflict), notes.slice(1));
assert.deepEqual(reportObservations({ ...conflict, steps: confirmed.steps }), notes);
assert.doesNotMatch(buildStandaloneHtmlReport(conflict), /完成 \d+ 项地图任务/);
assert.match(buildStandaloneHtmlReport({ ...conflict, steps: confirmed.steps }), /完成 1 项地图任务/);
const noSeat = withStats(4);
noSeat.players[2].label = '临时别名';
assert.ok(reportObservations(noSeat).includes('结算治疗量合计 20 点'));
assert.doesNotMatch(reportObservations(noSeat).join(' '), /临时别名/);
const realNames = withStats(4);
realNames.players.forEach((p, i) => {
  p.heroId = [305, 308, 126, 307][i];
  p.heroName = '临时别名';
  p.finalKillBoss = i === 0;
});
const named = reportObservations(realNames).join('\n');
assert.match(named, /樱羽艾玛打出 20 点，占全队的 64.5%。远野汉娜完成最后一击/);
assert.match(named, /二阶堂希罗贡献 12 点，真梦梓贡献 8 点/);
assert.doesNotMatch(named, /P[1-4]|临时别名|昵称|玩家|seat-|角色 #/);
assert.ok(reportObservations(realNames).every(line => buildStandaloneHtmlReport(realNames).includes(line)));
const missingBossDamage = structuredClone(realNames);
Reflect.deleteProperty(missingBossDamage.players[2], 'bossDamage');
for (const text of [reportObservations(missingBossDamage).join(' '), buildStandaloneHtmlReport(missingBossDamage)]) {
  assert.match(text, /BOSS 最后一击 · 远野汉娜/);
  assert.doesNotMatch(text, /BOSS 伤害合计|占全队/);
}
missingBossDamage.players[1].finalKillBoss = true;
assert.doesNotMatch(reportObservations(missingBossDamage).join(' '), /最后一击/);
realNames.players[0].bossDamage = 20;
realNames.players[1].finalKillBoss = true;
assert.match(reportObservations(realNames).join(' '), /远野汉娜打出 20 点，樱羽艾玛打出 20 点/);
assert.doesNotMatch(reportObservations(realNames).join(' '), /最后一击|占全队/);
const teamTask = withStats(4);
teamTask.missions[0].isMonsterMission = true;
teamTask.missions[0].damageByPlayer = { 'seat-0': 3, 'seat-1': 8 };
teamTask.players[2].taskMonsterDamage = 1;
assert.match(reportObservations(teamTask)[0], /多名队员/);
assert.match(reportObservations(teamTask)[1], /两人合计占 91.7%/);
teamTask.missions[0].damageByPlayer = { 'seat-0': 3, 'seat-1': 0, anonymous: 8 };
assert.doesNotMatch(reportObservations(teamTask)[0], /多名队员/);
const coopHtml = buildStandaloneHtmlReport(coop);
const conflictChip = structuredClone(coop);
conflictChip.chipEvents[0].chosenId = 99;
assert.match(buildStandaloneHtmlReport(conflictChip), /选择记录不一致/);
assert.doesNotMatch(buildStandaloneHtmlReport(conflictChip), /<strong>筹码0<\/strong>/);
assert.match(coopHtml, /3 \/ 10（32\.3%）/);
assert.match(coopHtml, /0 \/ 0（0\.0%）/);
const corruptBoss = structuredClone(coop);
corruptBoss.players[0].bossDamage = -7;
corruptBoss.players[1].bossDamage = 3.7;
const badHtml = buildStandaloneHtmlReport(corruptBoss);
assert.ok(badHtml.includes('3 / —') && badHtml.includes('8 / —'));
assert.doesNotMatch(badHtml, /Boss 伤害合计|（[\d.]+%）/i);
assert.equal(corruptBoss.players[0].bossDamage, -7, 'preserve the raw report');
const tinyShare = structuredClone(coop);
tinyShare.players[0].bossDamage = 10000;
assert.ok(buildStandaloneHtmlReport(tinyShare).includes('1（&lt;0.1%）'));
assert.ok(notes.every(note => coopHtml.includes(note)));
assert.match(coopHtml, /合作通关.*未能通关/);
assert.doesNotMatch(coopHtml, /第 \d 名|夺冠|最高|某某昵称|代付意愿/);
assert.equal(JSON.stringify(coop), original, 'the raw JSON still contains the original data');
for (const modeId of [6, 10, 13]) {
  assert.doesNotMatch(buildStandaloneHtmlReport(withStats(modeId)), /合作通关|合计转出|队友|夺冠/);
  assert.doesNotMatch(reportObservations(withStats(modeId)).join(' '), /P[1-4]/);
}
assert.doesNotMatch(buildStandaloneHtmlReport({ ...coop, players: coop.players.slice(0, 1) }),
  /合作通关|合计转出|队友/);
const pvp = withStats(1);
const steps = [{ players: [{ pid: 'absent' }] }] as ReplayAnalysisReport['steps'];
const missingSeat = { ...pvp, steps };
assert.equal(replayChampion(missingSeat), undefined);
assert.equal(individualRank(missingSeat, pvp.players[0]), undefined);
assert.equal(replayOutcome(missingSeat).tone, 'neutral');
assert.deepEqual(reportObservations(missingSeat), []);
assert.match(buildStandaloneHtmlReport(missingSeat), /仅含已记录成员/);
assert.doesNotMatch(buildStandaloneHtmlReport(missingSeat), /竞技对局|夺冠|第 \d 名|最高/);
assert.deepEqual(reportObservations({ ...coop, steps }), ['完成 1 项地图任务']);
assert.doesNotMatch(buildStandaloneHtmlReport({ ...coop, steps }), /合作通关|合计转出|治疗量合计/);
assert.doesNotMatch(buildStandaloneHtmlReport({ ...coop, steps }), /（32\.3%）/);
assert.doesNotMatch(buildStandaloneHtmlReport(pvp), /（32\.3%）/);
for (const modeId of [2, 5, 8, 11]) assert.deepEqual(reportObservations(withStats(modeId)), []);
assert.deepEqual(reportObservations(pvp), ['3 号位 个人净经济最高，5 星币', '1 号位、2 号位 输出伤害并列最高，30 点']);
assert.match(buildStandaloneHtmlReport(pvp), /竞技对局.*P1 夺冠/);
assert.match(buildStandaloneHtmlReport(pvp), /第 3 名/);
assert.doesNotMatch(buildStandaloneHtmlReport(pvp), /队友|通关|合计转出|代付意愿|某某昵称/);
assert.doesNotMatch(buildStandaloneHtmlReport(withStats(11)), /第 \d 名|夺冠/);
assert.deepEqual(reportObservations(withStats(999)), []);
const sparse = withStats(4);
Reflect.deleteProperty(sparse.players[0], 'treatmentScore');
assert.ok(!reportObservations(sparse).some(note => note.includes('治疗')), 'omit partial team totals');
const incomplete = withStats(1);
Reflect.deleteProperty(incomplete.players[3], 'totalDamage');
assert.ok(!reportObservations(incomplete).some(note => note.includes('输出伤害')), 'omit incomplete rankings');
incomplete.players[2].rank = 1;
assert.equal(individualRank(incomplete, incomplete.players[0]), undefined);
for (const rank of [0, -1, 5, 1.5, undefined]) {
  assert.equal(individualRank(game, { ...game.players[0], rank }), undefined);
}
const payer = coop.players[0];
assert.equal(pre6Rate(payer), 25);
assert.equal(formatPre6Rate({ ...payer, pre6PayCount: 0 }), '0%');
assert.equal(formatPre6Rate({ ...payer, pre6PayCount: 0, pre6OppCount: 0, pre6Willingness: null }), '无机会');
assert.equal(formatPre6Rate({ ...payer, pre6OppCount: 0 }), '—');
assert.equal(formatPre6Rate({ ...payer, pre6PayCount: 5 }), '—');
assert.equal(formatPre6Rate(game.players[0]), '—');
assert.equal(formatPre6Rate({ ...game.players[0], pre6Willingness: 33.3 }), '33%');
// The display, round counts, sort value and HTML export use the same window.
for (const [paid, chances, rounds] of [[7, 9, 3], [1, 5, 3], [7, 7, 10], [1, 7, 8], [1, 1, 0],
  [2, 1, 6], [1, 2.5, 6], [-1, 2, 6]]) {
  const bad = { ...payer, pre6PayCount: paid, pre6OppCount: chances, pre6Willingness: 78 };
  assert.equal(pre6Rate(bad, rounds), undefined);
  assert.equal(formatPre6Rate(bad, rounds), '—');
  assert.equal(formatPre6Counts(bad, rounds), '代付轮次无法核实');
}
assert.equal(formatPre6Rate(payer, 4), '25%');
assert.equal(formatPre6Counts(payer, 4), '1 轮代付 / 4 轮机会');
assert.equal(formatPre6Rate({ ...payer, pre6PayCount: 6, pre6OppCount: 6 }, 8), '100%');
assert.equal(formatPre6Rate({ ...game.players[0], pre6Willingness: 50, pre6PayCount: 4 }, 3), '—');
assert.equal(formatPre6Rate({ ...game.players[0], pre6Willingness: 50 }, 2), '50%');
assert.equal(formatPre6Counts(game.players[0], 3), '未记录完整轮次');
assert.match(buildStandaloneHtmlReport(coop), /6 \/ 25%/);
const shortGame = buildStandaloneHtmlReport({ ...coop, meta: { ...coop.meta, rounds: 3 } });
assert.doesNotMatch(shortGame, /25%/);
assert.match(shortGame, /6 \/ —/);

let stored: string | null = null;
Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
  getItem: () => stored, setItem: (_: string, value: string) => { stored = value; },
} });
assert.equal(upsertReplayHistory(game, 'id')[0].outcomeLabel, 'P1 夺冠');
assert.equal(upsertReplayHistory(missingSeat, 'id')[0].outcomeLabel, '对局结束');
assert.equal(upsertReplayHistory(mode(4, false), 'upload')[0].outcomeLabel, '未能通关');

// Record actual draw calls, including the final chip on each page.
const lines: string[] = [];
let fail = false;
Object.defineProperty(globalThis, 'document', { configurable: true, value: {
  createElement(tag: string) {
    assert.equal(tag, 'canvas');
    const canvas = {
      width: 0, height: 0,
      getContext: () => ({
        fillRect() {},
        fillText(text: string, _x: number, y: number) {
          assert.ok(y > 0 && y + 8 < canvas.height, 'every row fits inside its canvas');
          lines.push(text);
        },
      }),
      toBlob(done: (value: Blob | null) => void, type: string) {
        assert.equal(canvas.width, 1080);
        assert.ok(canvas.height <= 4000);
        done(fail ? null : new Blob(['test'], { type }));
      },
    };
    return canvas;
  },
} });

for (const count of [0, 1, 24, 25, 32, 81, 82, 200, 500]) {
  const report = sample(count, count === 500 ? 64 : 4);
  const pages = posterPages(report);
  if (count <= 32) assert.equal(pages.length, 1);
  if (count >= 200) assert.ok(pages.length > 1);
  lines.length = 0;
  for (let i = 0; i < pages.length; i++) {
    assert.equal((await renderChipPoster(report, i + 1)).type, 'image/png');
  }
  assert.deepEqual(lines.filter(line => line.startsWith('选择：')),
    report.chipEvents.map(e => '选择：' + e.chosen.name));
  assert.equal(lines.filter(line => line.startsWith('输出伤害')).length, report.players.length);
  assert.equal(lines.filter(line => line.includes('P1 夺冠')).length, pages.length);
}
lines.length = 0;
await renderChipPoster(coop, 1);
assert.match(lines.join('\n'), /合作通关.*未能通关/);
assert.ok(lines.some(line => line.includes('治疗量 12')));
assert.ok(lines.some(line => line.includes('转出 6 星币')));
assert.ok(lines.some(line => line.includes('Boss 伤害 10（32.3%）')));
assert.ok(lines.some(line => line.includes('Boss 伤害 0（0.0%）')));
lines.length = 0;
await renderChipPoster(corruptBoss, 1);
assert.doesNotMatch(lines.join('\n'), /Boss 伤害 (-7|4)|（[\d.]+%）/);
assert.doesNotMatch(lines.join('\n'), /夺冠|第 \d 名|某某昵称/);
lines.length = 0;
await renderChipPoster(pvp, 1);
assert.ok(lines.some(line => line.includes('第 4 名')));
assert.doesNotMatch(lines.join('\n'), /合作通关|治疗量|转出/);
for (const other of [missingSeat, withStats(2), withStats(5), withStats(8), withStats(11)]) {
  lines.length = 0;
  await renderChipPoster(other, 1);
  if (other === missingSeat) assert.match(lines.join('\n'), /仅含已记录成员/);
  assert.doesNotMatch(lines.join('\n'), /夺冠|第 \d 名|通关胜利/);
}
const legacy = sample(2);
assert.equal(rerollSummary(legacy.chipEvents), '刷新 0 次');
legacy.chipEvents[0].rerollCount = 2;
assert.equal(rerollSummary(legacy.chipEvents), '刷新 2 次');
Reflect.deleteProperty(legacy.chipEvents[0], 'chosenId');
Reflect.deleteProperty(legacy.chipEvents[0], 'rerollCount');
assert.equal(rerollSummary(legacy.chipEvents), '部分刷新次数未记录');
const legacyHtml = buildStandaloneHtmlReport(legacy);
assert.match(legacyHtml, /刷新次数未知/);
assert.match(legacyHtml, /刷新 0 次/);
assert.doesNotMatch(legacyHtml, /undefined|null/);
lines.length = 0;
await renderChipPoster(legacy, 1);
assert.ok(lines.some(line => line.includes('刷新次数未知')));
assert.ok(lines.some(line => line.includes('刷新 0 次')));
assert.ok(lines.some(line => line.includes('选择：筹码0')));

// Settlement holdings need not be the same as the choices made earlier.
// Older parsers can supply only an ID. Keep duplicates and escape custom names.
const unnamed = sample(1, 1);
unnamed.players[0].relics = [
  { id: 50026, name: '' }, { id: 987654, name: ' ' }, { id: 50026, name: '' }, { id: 987655, name: '<新筹码>' },
];
const rawUnnamed = JSON.stringify(unnamed);
const unnamedHtml = buildStandaloneHtmlReport(unnamed);
assert.match(unnamedHtml, /结算持有筹码/);
assert.match(unnamedHtml, /会员推荐信 · 筹码 #987654 · 会员推荐信 · &lt;新筹码&gt;/);
assert.doesNotMatch(unnamedHtml, /<新筹码>/);
assert.match(unnamedHtml, /<strong>筹码0<\/strong>/);
lines.length = 0;
await renderChipPoster(unnamed, 1);
assert.ok(lines.some(line => line.includes('会员推荐信 · 筹码 #987654 · 会员推荐信 · <新筹码>')));
assert.ok(lines.includes('选择：筹码0'));
assert.equal(JSON.stringify(unnamed), rawUnnamed);

await assert.rejects(renderChipPoster(game, 0), /页码/);
fail = true;
await assert.rejects(renderChipPoster(game, 1), /生成海报/);
console.log('PASS replay outcomes, history, HTML, complete PNG rendering and pagination');
