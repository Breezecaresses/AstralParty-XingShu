import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { chipPoolLabel, chosenChip, replayChipIcon, replayChipIcons } from '../pages/player/replay/replayChipIcons.ts';
import { chipQualityTone } from '../pages/player/replay/replayShared.ts';

assert.deepEqual(replayChipIcons([]), []);
const repeated = { id: 50052, name: '' };
assert.equal(chipPoolLabel({ pools: [[repeated]], rerollCount: 0 }, 0), '初始候选 · 1 枚');
assert.equal(chipPoolLabel({ pools: [[repeated]], rerollCount: 1 }, 0), '候选记录 1 · 1 枚');
assert.equal(chipPoolLabel({ pools: [[], [repeated]], rerollCount: 1 }, 1), '第 1 次刷新 · 1 枚');
const held = [repeated, { id: 50044, name: '' }, ...gameCatalog.chips.slice(0, 7), repeated];
const original = structuredClone(held);
const icons = replayChipIcons(held);
assert.deepEqual(held, original);
assert.equal(icons.length, 10);
assert.equal(new Set(icons.map(icon => icon.key)).size, held.length);
assert.equal(icons[0].label, icons[9].label);
assert.equal(icons[0].asset, icons[1].asset, 'two grades use the same artwork');
assert.equal(icons[0].label, '普通瞄具 · 紫色');
assert.equal(icons[1].label, '鹰眼瞄具 · 金色');
assert.notEqual(icons[0].tone, icons[1].tone);
assert.ok(icons[0].text && !/<img|\[color/.test(icons[0].text));
assert.equal(icons[0].text, '攻击力+2，攻击时施加1层【标记】。');
assert.equal(replayChipIcon({ id: 50052, name: '', desc: "施加1层<img src='ui://xuaw6o8jkva0b1'/>。" }).text, '施加1层【标记】。');
assert.equal(chosenChip({ chosenId: 50052, chosen: repeated }).name, '普通瞄具');
assert.equal(chosenChip({ chosenId: 50044, chosen: repeated }).id, undefined);
assert.equal((icons[1].text.match(/【标记】/g) ?? []).length, 2);
const descriptions = replayChipIcons(gameCatalog.chips).map(icon => icon.text).join('');
for (const name of ['治愈', '标记', '星光', '充能']) assert.ok(descriptions.includes('【' + name + '】'));
assert.ok(!descriptions.includes('◆'));

const [unknown, unnamed] = replayChipIcons([
  { id: -1, name: '新筹码', quality: '蓝', desc: '[color=#fff]效果[/color]', image: 'https://example.invalid/icon.png' },
  { id: -2, name: ' ' },
]);
assert.equal(unknown.asset, undefined);
assert.equal(unknown.name, '新筹码');
assert.equal(unknown.label, '新筹码 · 蓝色');
assert.equal(unknown.text, '效果');
assert.equal(unnamed.label, '筹码 #-2');

for (const value of [1, '1', '蓝', '蓝色', 'Blue', 'R']) assert.equal(chipQualityTone(value), 'info');
for (const value of [2, '2', '紫色', 'Purple', 'SR', 'Rare']) assert.equal(chipQualityTone(value), 'accent');
for (const value of [3, '3', '金色', '橙', 'Orange', 'Gold', 'SSR', 'Legendary']) assert.equal(chipQualityTone(value), 'gold');
for (const value of ['UnknownRarity', '13', 1.3, undefined]) assert.equal(chipQualityTone(value), 'neutral');
const incompleteGrades = replayChipIcons([
  { ...repeated, qualityName: '   ', quality: 2 },
  { ...repeated, quality: 'unknown' },
  { id: -3, name: '新筹码', quality: 'None', qualityName: 'Orange' },
]);
assert.deepEqual(incompleteGrades.map(chip => chip.tone), ['accent', 'accent', 'gold']);

for (const icon of replayChipIcons(gameCatalog.chips)) {
  assert.ok(icon.asset && gameCatalog.assets[icon.asset], icon.label);
  assert.ok(existsSync(new URL('../../public' + gameCatalog.assets[icon.asset], import.meta.url)), icon.label);
}

const source = (file: string) => readFileSync(new URL('../pages/player/replay/' + file, import.meta.url), 'utf8');
const exportsPage = source('ReplayChipsAndExports.tsx');
assert.match(exportsPage, /heldChipNames\(p\.relics\)/);
assert.match(exportsPage, /导出完整结构化 JSON[\s\S]*?玩家 UID[^<]*?手牌[\s\S]*?导出 \.json/);
assert.match(source('ReplayOverviewTabs.tsx'), /<ReplayHeldChips\b[^>]*relics=\{p\.relics\}/);
assert.match(source('ReplayHeldChips.tsx'), /chips\.map\(chip =>/);
assert.match(source('ReplayHeldChips.tsx'), /replay-relic-fallback[^>]*>\{chip\.name\}/);
assert.match(source('replay.css'), /\.replay-relic \.library-image-missing,\s*\.replay-relic img \+ \.replay-relic-fallback\s*\{\s*display: none/);
assert.match(source('replay.css'), /\.replay-relics-icons\s*\{[^}]*flex-wrap:\s*wrap/);
console.log('Replay held chip icon tests passed.');
