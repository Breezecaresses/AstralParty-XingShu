import assert from 'node:assert/strict';
import { replayRoles } from '../pages/player/replay/replayRoles.ts';
import { gameCatalog } from '../shared/gameLibrary.ts';
import type { ReplayAnalysisReport, ReplayChipInfo } from '../shared/webCloudClient.ts';

const chip = (id: number, tag?: string): ReplayChipInfo =>
  ({ id, name: gameCatalog.chips.find(c => c.id === id)?.name ?? '', tag });
const attack = [chip(50001, 'Attack'), chip(50052)];
const spells = [chip(50039, 'Card'), chip(50081)];
const support = [chip(50042), chip(50017, 'Support')];
const economy = [chip(50026, 'Card'), chip(50035, 'Card')];
function report(relics: ReplayChipInfo[], heroId = 308, damage = 90) {
  const players = [heroId, 307, 126, 104].map((id, i) => ({
    id: 'p' + i, heroId: id, relics: i ? [] : relics,
    totalDamage: i ? 50 : damage, realDamage: i ? 50 : damage,
  }));
  return { players } as unknown as ReplayAnalysisReport;
}
const role = (r: ReplayAnalysisReport) => replayRoles(r).get('p0')!;

// Missing tags are recoverable by id, but an unknown id or a contradictory
// copy must not flip a support into a carry, even with high team damage.
assert.equal(role(report(attack)).label, '物理 C');
assert.equal(role(report(spells)).label, '法 C');
assert.match(role(report(spells)).reason, /有效伤害占全队 38%/);
assert.equal(role(report(economy, 101)).label, '钱辅');
for (const relics of [
  [chip(50026), chip(50031)], [chip(50081), chip(50081, 'Card')],
  [chip(50001, 'Attack'), chip(50001)], [chip(50081), chip(999999, 'Card')],
  [...spells, chip(50081, 'Support')], [chip(50081, 'Support'), ...spells],
  [chip(50042, 'Card'), chip(50015, 'Card')], [...attack, ...spells], [...attack, ...support],
]) {
  assert.equal(role(report(relics)).label, '功能辅', JSON.stringify(relics));
}

for (const id of [122, 304]) {
  assert.equal(role(report(support, id, 0)).label, '功能辅');
  assert.equal(role(report(support, id, 90)).side, 'carry');
  assert.equal(role(report([chip(50043), chip(50028)], id, 0)).side, 'carry');
}
const old = report(spells);
for (const p of old.players) Reflect.deleteProperty(p, 'realDamage');
assert.match(role(old).reason, /输出伤害占全队/);
const partial = report(spells);
Reflect.deleteProperty(partial.players[2], 'realDamage');
assert.equal(role(partial).side, 'support');
for (const value of [1, 39, 91, -1, 40.1]) {
  const r = report(attack);
  r.players[0].realDamage = value;
  assert.equal(role(r).side, 'support');
}
const incomplete = report(spells);
incomplete.steps = [{ round: 1, players: [{ pid: 'outside' }] }] as ReplayAnalysisReport['steps'];
assert.equal(role(incomplete).side, 'support');
console.log('PASS replay roles: catalog chips, evidence conflicts, effective damage and hybrid roles');
