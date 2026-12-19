import assert from 'node:assert/strict';
import { presetChanges, type PresetItem } from '../pages/launcher/modPresets.ts';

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

console.log('PASS ModPresetBar presetChanges diffing and missing-mod tolerance');
