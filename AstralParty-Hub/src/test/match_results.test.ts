import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { matchHistorySummary, matchOwner, matchResult, matchResultIssue, matchReviewKey, reviewedMatches } from '../shared/matchResults.ts';
import { personalStats } from '../shared/personalStats.ts';
import { calendarDay, profilePeriod } from '../shared/playerProfile.ts';

const modes = gameCatalog.modes;
for (const mode of modes) {
  if (mode.group === 1) {
    assert.equal(matchResult(1, mode.id, modes).label, '胜利');
    assert.equal(matchResult(2, mode.id, modes).label, '失败');
    assert.equal(matchResult(2, mode.id, modes).kind, 'pve');
  } else if ([1, 3, 7].includes(mode.id)) {
    assert.equal(matchResult(1, mode.id, modes).label, '#1');
    assert.equal(matchResult(3, mode.id, modes).label, '#3');
    assert.equal(matchResult(3, mode.id, modes).kind, 'pvp');
  }
}
const mixed = [{mapId:4,rank:1},{mapId:4,rank:2},{mapId:1,rank:1},{mapId:1,rank:3},{mapId:999,rank:1},{mapId:1,rank:0}];
assert.deepEqual(matchHistorySummary(mixed,modes), {wins:2,decidedMatches:4,pvpMatches:2,winRate:50,averagePvpRank:2});
assert.deepEqual(matchHistorySummary([{mapId:4,rank:1},{mapId:4,rank:1}],modes), {wins:2,decidedMatches:2,pvpMatches:0,winRate:100,averagePvpRank:null});
assert.deepEqual(matchHistorySummary([],modes), {wins:0,decidedMatches:0,pvpMatches:0,winRate:null,averagePvpRank:null});
assert.equal(matchResult(1,999,modes).outcome,'unknown');
for (const rank of [0,-1,NaN,Infinity,1.5]) assert.equal(matchResult(rank,4,modes).outcome,'unknown');
for (const [mode, label] of [[2, '新手'], [5, '单人'], [8, '练习'], [11, '组队']] as const) {
  for (const rank of [1, 2]) {
    const result = matchResult(rank, mode, modes);
    assert.equal(result.outcome, 'unknown');
    assert.equal(result.label, label);
    assert.equal(result.kind, mode === 11 ? 'pvp' : 'unknown');
  }
}
assert.equal(matchResult(1, 999, [{ id: 999, group: 2 }]).outcome, 'unknown');
assert.equal(matchResult(1, 11, modes).labelEn, 'Team PvP');
assert.equal(matchResult(1, 4, modes).labelEn, 'Win');
assert.equal(matchResult(2, 1, modes).labelEn, '#2');
assert.equal(matchResult(1, 1, modes, [{ rank: 1 }]).outcome, 'unknown');
assert.equal(matchResult(1, 1, modes, [{ rank: 1 }, { rank: 1 }]).outcome, 'unknown');
assert.equal(matchResult(4, 1, modes, [{ rank: 1 }, { rank: 4 }]).outcome, 'unknown');
assert.equal(matchResult(1, 4, modes, [{ rank: 1 }, { rank: 1 }]).outcome, 'win');

for (const mapId of [1, 3, 4, 7, 9]) {
  for (const rank of [65, 999, Number.MAX_SAFE_INTEGER]) {
    assert.equal(matchResult(rank, mapId, modes).outcome, 'unknown');
    assert.equal(matchHistorySummary([{ rank, mapId }], modes).decidedMatches, 0);
  }
}
assert.equal(matchResult(64, 1, modes).label, '#64');

// A unique place elsewhere in the settlement does not belong to this UID.
const personal = { rank: 1, mapId: 1, time: 1, heroId: 101 };
const opponents = [{ pid: '111111', rank: 2 }, { pid: 222, rank: 1 }];
const mismatch = matchResultIssue(personal, modes, 111111, { players: opponents })!;
assert.match(mismatch, /本人结算名次不一致/);
assert.equal(matchOwner(opponents, '00111111'), opponents[0]);
assert.equal(matchOwner(opponents, ''), undefined);
assert.equal(matchOwner([...opponents, opponents[0]], 111111), undefined);
assert.equal(matchResultIssue(personal, modes, '222', { players: opponents }), undefined);
assert.equal(matchResultIssue(personal, modes, 111111, { players: [...opponents].reverse() }), mismatch);
assert.equal(matchResultIssue(personal, modes, '111111', {
  players: opponents.map(({ pid, rank }) => ({ playerId: pid, rank })),
}), mismatch);
const longIds = [{ pid: '999999999999999998', rank: 2 }, { pid: '999999999999999999', rank: 1 }];
assert.equal(matchOwner(longIds, longIds[1].pid), longIds[1]);
assert.equal(matchOwner(longIds, Number(longIds[1].pid)), undefined);
assert.equal(matchResultIssue(personal, modes, longIds[0].pid, { players: longIds }), mismatch);
assert.match(matchResultIssue(personal, modes, '456', { players: opponents })!, /未找到本人/);
assert.match(matchResultIssue(personal, modes, '222', { players: [...opponents, opponents[1]] })!, /多个本人/);
assert.match(matchResultIssue(personal, modes, '222', { players: opponents.map(p => ({ ...p, rank: 1 })) })!, /重复名次/);
assert.match(matchResultIssue(personal, modes, '222', { players: [opponents[1]] })!, /席位不足/);
assert.match(matchResultIssue(personal, modes, '222', { players: opponents, modeId: 11 })!, /模式不一致/);
for (const players of [[], [{}, {}], [{ rank: 1 }, { rank: 2 }], [{ pid: '222' }, { pid: '111111' }]]) {
  assert.equal(matchResultIssue(personal, modes, '222', { players }), undefined, 'legacy rows do not prove a conflict');
}
assert.equal(matchResultIssue(personal, modes, '222', { players: opponents, win: false }), undefined);
assert.equal(matchResultIssue({ ...personal, mapId: 11 }, modes, '111111', { players: opponents }), undefined);
assert.equal(matchResultIssue({ ...personal, mapId: 4 }, modes, '111111', { players: opponents, win: true }), undefined);
assert.match(matchResultIssue({ ...personal, mapId: 4 }, modes, '111111', { players: opponents, win: 0 })!, /通关结果/);
const otherAccount = { ...personal };
const issues = new Map([[personal, mismatch]]);
const checked = reviewedMatches([{ ...personal, time: 3 }, { ...personal, time: 2 }, personal], issues);
assert.equal(matchHistorySummary(checked, modes).decidedMatches, 2);
assert.equal(personalStats(checked, modes).total, 3);
assert.equal(personalStats(checked, modes).wins, 2);
assert.equal(personal.rank, 1);
assert.equal(reviewedMatches([otherAccount], issues)[0], otherAccount);
const originalKey = matchReviewKey('STEAM_CN', 111111, personal);
assert.equal(matchReviewKey('STEAM_CN', 111111, { ...personal }), originalKey, 'preserve across inventory polls');
assert.notEqual(matchReviewKey('STEAM_CN', 222, personal), originalKey);
assert.notEqual(matchReviewKey('STEAM_GLOBAL', 111111, personal), originalKey);
for (const correction of [{ rank: 2 }, { mapId: 11 }, { heroId: 140 }, { time: 2 }, { replayId: '0123456789012345' }]) {
  assert.notEqual(matchReviewKey('STEAM_CN', 111111, { ...personal, ...correction }), originalKey);
}
const all = [...mixed, ...[2, 5, 8, 11].map(mapId => ({ mapId, rank: 1 }))];
const summary = matchHistorySummary(all, modes);
assert.deepEqual(summary, matchHistorySummary(mixed, modes));
const stats = personalStats(all.map((m, i) => ({ ...m, time: i + 1, heroId: 129 })), modes);
assert.equal(stats.total, all.length);
assert.equal(stats.decided, summary.decidedMatches);
assert.equal(stats.winRate, summary.winRate);
assert.equal(stats.averagePvpRank, summary.averagePvpRank);
assert.equal(stats.byHero[0].averagePvpRank, summary.averagePvpRank);
assert.equal(stats.byMode.find(m => m.id === 11)?.averagePvpRank, null);
assert.deepEqual(stats.pvpRankCounts, { 1: 1, 3: 1 });
const t = new Date(2026, 2, 1, 12);
const day = calendarDay(t);
const period = profilePeriod(all.map((m, i) => ({ ...m, time: t.getTime() + i, heroId: 129 })), modes, day, day);
assert.deepEqual(period.days, [{ count: all.length, wins: summary.wins, decided: summary.decidedMatches }]);
assert.equal(period.stats.averagePvpRank, summary.averagePvpRank);
console.log('Match results: cooperative victories/defeats, competitive ranks, mixed win rate and PVP-only average passed.');
