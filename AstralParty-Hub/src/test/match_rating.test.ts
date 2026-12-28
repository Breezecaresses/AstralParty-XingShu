import assert from 'node:assert/strict';
import { rateMatch, rateMatchDetailed } from '../shared/matchRating.ts';
import type { MatchParticipant } from '../shared/gameLibrary.ts';

const p: MatchParticipant = {
  playerId: 1, name: '测试', heroId: 101, rank: 1, level: 5, gold: 10, slot: 0, giveUp: false, playerLevel: 20,
  kills: 2, deaths: 0, damage: 100, taken: 30, healing: 20, coins: 50, transfer: 5, turns: 10,
};

assert.deepEqual(rateMatch([{ ...p, damage: null }, p]), [null, null]);
assert.deepEqual(rateMatch([{ ...p, kills: 0, damage: 0, healing: 0, coins: 0, transfer: 0 }]), [null]);
assert.deepEqual(rateMatch([p, p]), [10, 10]);

const scores = rateMatch([p, { ...p, deaths: 3 }]);
assert.ok(scores[0]! > scores[1]! && scores[1]! > 0);

// Cross-platform v3 golden fixture (matches XingShu-Server & XingShu.Runtime C# & QQBot).
const golden = [
  { kills: 8, deaths: 0, damage: 224, realDamage: 187, healing: 0, coins: 127, transfer: 20, buffPoints: 6.0 },
  { kills: 2, deaths: 0, damage: 40, realDamage: 40, healing: 68, coins: 73, transfer: 25, buffPoints: 33.6 },
  { kills: 0, deaths: 0, damage: 40, realDamage: 40, healing: 17, coins: 55, transfer: 20, buffPoints: 32.5 },
  { kills: 5, deaths: 0, damage: 122, realDamage: 111, healing: 3, coins: 110, transfer: 10, buffPoints: 1.2 },
];
const goldenDetails = rateMatchDetailed(golden);
assert.deepEqual(goldenDetails.map((d) => d?.score), [10, 10, 9.19, 5.94]);
assert.deepEqual(goldenDetails.map((d) => d?.track), ['offense', 'support', 'support', 'offense']);
assert.deepEqual(goldenDetails.map((d) => d?.mvp), [true, true, false, false]);

// Real cooperative settlement without buff telemetry (backward-compatible degradation).
const real = [
  { ...p, kills: 0, damage: 11, healing: 3, coins: 73, transfer: 50, gold: 17 },
  { ...p, kills: 0, damage: 26, healing: 13, coins: 70, transfer: 30, gold: 4 },
  { ...p, kills: 10, deaths: 1, damage: 314, healing: 30, coins: 153, transfer: 0, gold: 12 },
  { ...p, kills: 4, damage: 57, healing: 0, coins: 104, transfer: 5, gold: 16 },
];
const realScores = rateMatch(real);
assert.ok(realScores.every((v) => v != null && v >= 0 && v <= 10));
assert.ok(realScores[0]! >= 8 && realScores[1]! >= 7 && realScores[2]! >= 8.5 && realScores[3]! < 4);
assert.deepEqual(realScores, rateMatch(real.map((x) => ({ ...x, gold: 999999 }))));

// Zero-transfer pure buff/heal support earns fair score (no longer zeroed by transfer gate).
const pureBuff = rateMatchDetailed([
  { ...p, kills: 8, damage: 240, healing: 0, coins: 100, transfer: 10, buffPoints: 0 },
  { ...p, kills: 0, damage: 30, healing: 15, coins: 60, transfer: 0, buffPoints: 22 },
]);
assert.equal(pureBuff[1]?.track, 'support');
assert.ok(pureBuff[1]!.score >= 8.0);

// AFK player transferring 3 coins in a low-transfer game cannot farm inflated balanced score.
const afk = rateMatchDetailed([
  { ...p, kills: 8, damage: 200, healing: 0, coins: 100, transfer: 0, buffPoints: 0 },
  { ...p, kills: 0, damage: 0, healing: 0, coins: 50, transfer: 3, buffPoints: 0 },
]);
assert.ok(afk[1]!.score < 2.0);

// Transfer=20 floor, death penalty, continuity, and missing field guard.
const funding = { ...p, kills: 0, damage: 0, healing: 0, coins: 0, transfer: 20 };
assert.ok(rateMatch([funding, real[2]])[0]! >= 6);
assert.ok(rateMatch([{ ...funding, deaths: 2 }, real[2]])[0]! < rateMatch([funding, real[2]])[0]!);
assert.ok(rateMatch([{ ...funding, transfer: 19.9 }, real[2]])[0]! <= rateMatch([funding, real[2]])[0]!);
assert.deepEqual(rateMatch([{ ...p, transfer: null }, p]), [null, null]);

console.log('Match ratings v3: golden synergy fixture, pure buff support, AFK guard, bounds, missing stats and death penalty passed.');
