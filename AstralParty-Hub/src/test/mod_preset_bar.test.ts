import assert from 'node:assert/strict';
import { capturePreset, carryPresets, presetChanges, presetCurrentKey, presetModState, presetStatus, presetStorageKey, readCurrentPresetName, readPresets, resolveCurrentPreset, type PresetItem } from '../pages/launcher/modPresets.ts';

const items: PresetItem[] = [
  { key: 'official:hand-monitor', name: '手牌监视', enabled: true },
  { key: 'official:battle-stats', name: '对局伤害统计', enabled: false },
  { key: 'official:game-speed', name: '游戏变速', enabled: true },
  { key: 'workshop:skin-a', name: '皮肤A', enabled: false },
];

// 1. Exact match yields zero changes.
assert.deepEqual(presetChanges(items, ['official:hand-monitor', 'official:game-speed']), []);

// 2. Switching preset computes only toggled diffs and ignores missing/uninstalled keys.
assert.deepEqual(
  presetChanges(items, ['official:hand-monitor', 'official:battle-stats', 'official:uninstalled-mod']),
  [
    { key: 'official:battle-stats', name: '对局伤害统计', enabled: true },
    { key: 'official:game-speed', name: '游戏变速', enabled: false },
  ],
);

// 3. Empty preset disables all currently enabled mods.
assert.deepEqual(presetChanges(items, []), [
  { key: 'official:hand-monitor', name: '手牌监视', enabled: false },
  { key: 'official:game-speed', name: '游戏变速', enabled: false },
]);

// 4. A preset that knows which mods existed when it was saved leaves later installs alone.
assert.deepEqual(
  presetChanges(items, ['official:hand-monitor'], ['official:hand-monitor', 'official:battle-stats', 'workshop:skin-a']),
  [],
  'game-speed was installed after the preset was saved, so switching must not turn it off',
);

// 5. capturePreset records both what is on and what it has seen.
const captured = capturePreset('日常', items, 1700000000000);
assert.deepEqual(captured.enabledKeys, ['official:hand-monitor', 'official:game-speed']);
assert.deepEqual(captured.knownKeys, items.map((item) => item.key));
assert.equal(presetStatus(items, captured).changes.length, 0);

// 6. Status separates switches to flip, mods that are gone, and mods the preset has never seen.
const status = presetStatus(items, {
  name: '直播',
  enabledKeys: ['official:battle-stats', 'official:gone'],
  knownKeys: ['official:hand-monitor', 'official:battle-stats', 'official:gone'],
});
assert.deepEqual(status.changes, [
  { key: 'official:hand-monitor', name: '手牌监视', enabled: false },
  { key: 'official:battle-stats', name: '对局伤害统计', enabled: true },
]);
assert.deepEqual(status.missingKeys, ['official:gone']);
assert.deepEqual(status.extra.map((item) => item.key), ['official:game-speed', 'workshop:skin-a']);
assert.equal(status.enabledCount, 1);

// 7. Presets saved by older versions (no knownKeys) keep the old meaning: unlisted means off, nothing is "extra".
const legacy = presetStatus(items, { name: '旧', enabledKeys: ['official:hand-monitor'] });
assert.deepEqual(legacy.changes, [{ key: 'official:game-speed', name: '游戏变速', enabled: false }]);
assert.deepEqual(legacy.extra, []);

// 8. The remembered preset stays current even after switches drift; with nothing remembered an exact match is adopted.
const presets = [
  { name: '直播', enabledKeys: ['official:battle-stats'] },
  captured,
];
assert.equal(resolveCurrentPreset(presets, '直播', items)?.name, '直播');
assert.equal(resolveCurrentPreset(presets, '', items)?.name, '日常');
assert.equal(resolveCurrentPreset(presets, '删掉了的', items)?.name, '日常');
assert.equal(resolveCurrentPreset([presets[0]], '', items), null);
assert.equal(resolveCurrentPreset(presets, '直播', []), null);

// 9. A mod is on, off, or untouched in a preset; older presets have no "untouched".
assert.equal(presetModState(captured, 'official:hand-monitor'), 'on');
assert.equal(presetModState(captured, 'official:battle-stats'), 'off');
assert.equal(presetModState({ name: 'x', enabledKeys: [], knownKeys: ['a'] }, 'b'), 'untouched');
assert.equal(presetModState({ name: 'x', enabledKeys: [] }, 'b'), 'off');

// 6. A game update that moves to a new folder brings the presets along, but never over ones that are already there.
const stored = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', {
  configurable: true,
  value: {
    getItem: (key: string) => stored.get(key) ?? null,
    setItem: (key: string, value: string) => void stored.set(key, value),
    removeItem: (key: string) => void stored.delete(key),
  },
});
carryPresets('old', 'new');
assert.equal(stored.size, 0, 'nothing saved, nothing to bring');
stored.set(presetStorageKey('old'), JSON.stringify([captured]));
stored.set(presetCurrentKey('old'), '日常');
carryPresets('old', 'old');
carryPresets('old', 'new');
assert.deepEqual([readPresets('new'), readCurrentPresetName('new')], [[captured], '日常']);
assert.deepEqual([readPresets('old'), readCurrentPresetName('old')], [[captured], '日常'], 'the old folder keeps its own');
stored.set(presetStorageKey('new'), '[]');
stored.delete(presetCurrentKey('new'));
carryPresets('old', 'new');
assert.deepEqual([readPresets('new'), readCurrentPresetName('new')], [[], ''], 'presets deleted there stay deleted');

console.log('PASS ModPresetBar presetChanges diffing and missing-mod tolerance');
