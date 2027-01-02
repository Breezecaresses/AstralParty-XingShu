import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import gameCatalog from '../shared/gameCatalog.generated.json' with { type: 'json' };
import manifest from '../xs/web/figures/mutators.generated.json' with { type: 'json' };
import {
  ALL_MUTATORS,
  EXTREME_ACADEMY_MAP_ID,
  mapHasMutators,
  mutatorKind,
  mutatorLines,
  mutatorName,
  mutatorOf,
  mutatorText,
  mutatorToneLabel,
  poolMutatorsFor,
  variantName,
} from '../xs/web/figures/mutators.ts';

// 40 条畸变与 gameCatalog 及 public/catalog/UT_Mutator_*.webp 完全一致
const files = new Set(readdirSync(new URL('../../public/catalog/', import.meta.url)));
assert.equal(ALL_MUTATORS.length, 40);
assert.equal(ALL_MUTATORS.length, gameCatalog.mutators.length);

for (const catalogItem of gameCatalog.mutators) {
  const m = mutatorOf(catalogItem.id);
  assert.ok(m, `missing mutator ${catalogItem.id}`);
  assert.equal(m.name, catalogItem.name);
  assert.equal(m.desc, catalogItem.description);
  assert.ok(files.has(`UT_Mutator_${m.image}.webp`), `missing icon UT_Mutator_${m.image}.webp`);
  assert.ok(m.tone >= 2 && m.tone <= 6, `tone in range for ${m.id}`);
}

// 魔法学院 (82012) 畸变池校验：极限池 1201 共 22 条（含 3 条极限核心畸变），常驻池 1202 共 19 条
assert.equal(mapHasMutators(EXTREME_ACADEMY_MAP_ID), true);
assert.equal(mapHasMutators(82017), false);

const extremePool = poolMutatorsFor(EXTREME_ACADEMY_MAP_ID, 'extreme');
const normalPool = poolMutatorsFor(EXTREME_ACADEMY_MAP_ID, 'crazy');
assert.equal(extremePool.length, 22, 'Pool 1201 has 22 mutators');
assert.equal(normalPool.length, 19, 'Pool 1202 has 19 mutators');
assert.deepEqual(
  extremePool.filter((m) => m.core).map((m) => m.id),
  [60201, 60202, 60203],
  'Extreme Magic Academy has exactly 3 core mutators sorted first',
);
assert.deepEqual(
  extremePool.slice(0, 3).map((m) => m.id),
  [60201, 60202, 60203],
  'poolMutatorsFor sorts core mutators ahead of modifiers',
);
assert.equal(manifest.pools['1201'].length, 22);
assert.equal(manifest.pools['1202'].length, 19);

// 极性与文本格式化
assert.equal(mutatorKind(2), 'buff');
assert.equal(mutatorKind(3), 'buff');
assert.equal(mutatorKind(4), 'twist');
assert.equal(mutatorKind(5), 'hazard');
assert.equal(mutatorKind(6), 'hazard');
assert.equal(mutatorToneLabel(6, true), '高危');
assert.equal(mutatorToneLabel(2, false), 'Buff');

assert.equal(mutatorName(60203, true), '竞选募款');
assert.equal(mutatorName(99999, true), '畸变 #99999');
assert.equal(mutatorName(99999, false), 'Mutator #99999');

const sample = mutatorOf(60155)!;
const lines = mutatorLines(sample.desc);
assert.equal(lines.length, 2, 'preserves multi-line mutator descriptions');
assert.doesNotMatch(mutatorText(sample.desc), /\[color=|\[\/color\]|<[^>]+>/u);
assert.equal(variantName(8201201, true), '路线 A（8201201）');
assert.equal(variantName(8201202, false), 'Route B (8201202)');

console.log('[OK] 地图畸变清单、极限魔法学院畸变池与格式化辅助验证通过');
