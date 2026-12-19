import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { careerWinRate, personalStats } from '../shared/personalStats.ts';

const modes = gameCatalog.modes;
// 模式 1 = 标准模式（PVP），模式 4 = 合作挑战（PVE），999 = 未知模式
const PVP = 1, PVE = 4, UNKNOWN = 999;
const SAIKESI = 129, FENNI = 102;

// 空数据
const empty = personalStats([], modes);
assert.equal(empty.total, 0);
assert.equal(empty.winRate, null);
assert.equal(empty.currentStreak, null);
assert.equal(empty.longestWinStreak, 0);
assert.deepEqual(empty.recentForm, []);
assert.deepEqual(empty.recentHeroIds, []);
assert.deepEqual(empty.byHero, []);
assert.equal(empty.firstTime, null);

// 故意打乱顺序，time 越大越新
const records = [
  { time: 105, rank: 1, heroId: SAIKESI, mapId: PVP },   // 最新：胜
  { time: 101, rank: 3, heroId: FENNI, mapId: PVP },     // 负
  { time: 104, rank: 1, heroId: SAIKESI, mapId: PVE },   // 胜（PVE 胜利）
  { time: 102, rank: 1, heroId: SAIKESI, mapId: PVP },   // 胜
  { time: 103, rank: 1, heroId: SAIKESI, mapId: PVP },   // 胜
  { time: 100, rank: 2, heroId: FENNI, mapId: PVE },     // 负（PVE 失败）
  { time: 106, rank: 1, heroId: FENNI, mapId: UNKNOWN }, // 结果未知，不计入胜负
];
const s = personalStats(records, modes);

assert.equal(s.total, 7);
assert.equal(s.decided, 6);
assert.equal(s.wins, 4);
assert.ok(Math.abs(s.winRate! - 66.6667) < 0.01);
// PVP 名次：1,3,1,1 → 平均 1.5
assert.equal(s.averagePvpRank, 1.5);
assert.deepEqual(s.pvpRankCounts, { 1: 3, 3: 1 });

// 从新到旧：105胜 104胜 103胜 102胜 101负 100负 → 当前 4 连胜，最长 4
assert.deepEqual(s.currentStreak, { outcome: 'win', length: 4 });
assert.equal(s.longestWinStreak, 4);
// 走势从旧到新
assert.deepEqual(s.recentForm, ['loss', 'loss', 'win', 'win', 'win', 'win']);
assert.deepEqual(s.recentHeroIds, [FENNI, FENNI, SAIKESI, SAIKESI, SAIKESI, SAIKESI]);
const shortForm = personalStats([...records,
  { time: 108, rank: 2, heroId: FENNI, mapId: PVP },
  { time: 107, rank: 1, heroId: 0, mapId: PVP },
], modes, 3);
assert.deepEqual(shortForm.recentForm, ['win', 'win', 'loss']);
assert.deepEqual(shortForm.recentHeroIds, [SAIKESI, null, FENNI]);
assert.deepEqual(personalStats(records, modes, 0).recentHeroIds, []);

// 角色：赛克斯 4 场全胜排第一；芬妮 3 场（含 1 场未知）
assert.equal(s.byHero[0].id, SAIKESI);
assert.equal(s.byHero[0].matches, 4);
assert.equal(s.byHero[0].winRate, 100);
assert.equal(s.byHero[0].averagePvpRank, 1);
assert.equal(s.byHero[1].id, FENNI);
assert.equal(s.byHero[1].matches, 3);
assert.equal(s.byHero[1].decided, 2);
assert.equal(s.byHero[1].winRate, 0);
assert.equal(s.byHero[1].lastPlayed, 106);

// 模式：PVP 4 场排第一
assert.equal(s.byMode[0].id, PVP);
assert.equal(s.byMode[0].matches, 4);
assert.equal(s.byMode[0].winRate, 75);

assert.equal(s.firstTime, 100);
assert.equal(s.lastTime, 106);

// 连败 + 最长连胜出现在中间 + 最近 N 场截断
const mixed = [
  { time: 1, rank: 1, heroId: SAIKESI, mapId: PVP },
  { time: 2, rank: 1, heroId: SAIKESI, mapId: PVP },
  { time: 3, rank: 1, heroId: SAIKESI, mapId: PVP },
  { time: 4, rank: 2, heroId: SAIKESI, mapId: PVP },
  { time: 5, rank: 4, heroId: SAIKESI, mapId: PVP },
];
const m = personalStats(mixed, modes, 3);
assert.deepEqual(m.currentStreak, { outcome: 'loss', length: 2 });
assert.equal(m.longestWinStreak, 3);
assert.deepEqual(m.recentForm, ['win', 'loss', 'loss']);
assert.ok(Math.abs(m.recentWinRate! - 33.333) < 0.01);

// 官方生涯胜率
assert.equal(careerWinRate({ matches: 200, wins: 150 }), 75);
assert.equal(careerWinRate({ matches: 10 }), 0);
assert.equal(careerWinRate({ matches: 0, wins: 0 }), null);
assert.equal(careerWinRate({ matches: 5, wins: 9 }), null);
assert.equal(careerWinRate(undefined), null);
assert.equal(careerWinRate({}), null);

console.log('Personal stats: career win rate, sorting, win rate, streaks, recent form, per-hero/per-mode groups and PVP rank distribution passed.');
