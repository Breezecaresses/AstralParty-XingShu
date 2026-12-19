import { gameCatalog, plainGameText } from '../../../shared/gameLibrary.ts';
import type { ReplayChipEvent, ReplayChipInfo, ReplayPlayerReport } from '../../../shared/webCloudClient.ts';
import { chipQualityTone, heroDisplayName, validChipChoice } from './replayShared.ts';

const catalog = new Map<number, ReplayChipInfo>(gameCatalog.chips.map(c => [c.id, c]));

// GameData_CN 3.3.0, Relic.Keywords and STRRelic 200–203. Render the
// embedded status tokens as text, without loading markup from a replay.
const statusNames = new Map([
  ['xuaw6o8jkva0b0', '治愈'], ['xuaw6o8jkva0b1', '标记'],
  ['xuaw6o8jkva0b2', '星光'], ['xuaw6o8jy4hks8r', '充能'],
]);

function descriptionText(description: string) {
  return plainGameText(description.replace(/<img\b[^>]*>/gi, tag => {
    const key = /\bsrc\s*=\s*['"]ui:\/\/(\w+)['"]/i.exec(tag)?.[1];
    const name = key && statusNames.get(key);
    return name ? '【' + name + '】' : '◆';
  }));
}

// Settlement holdings can differ from the pick history. Preserve order and
// copies, including different grades that share the same artwork.
export function replayChipIcons(relics: readonly ReplayChipInfo[]) {
  return relics.map(replayChipIcon);
}

function chipName(relic: ReplayChipInfo) {
  return relic.name.trim() || catalog.get(relic.id)?.name || `筹码 #${relic.id}`;
}

export function heldChipNames(relics: readonly ReplayChipInfo[]) {
  return relics.map(chipName).join(' · ');
}

export function replayChipIcon(relic: ReplayChipInfo, position = 0) {
  const known = catalog.get(relic.id);
  const name = chipName(relic);
  const tone = [relic.quality, relic.qualityName, known?.quality]
    .map(chipQualityTone).find(value => value !== 'neutral') ?? 'neutral';
  const grade = tone === 'gold' ? '金色' : tone === 'accent' ? '紫色' : tone === 'info' ? '蓝色' : '';
  const description = relic.desc?.trim() || relic.description?.trim() || known?.description || '';
  return {
    key: `${relic.id}-${position}`,
    // Only a catalog key can resolve artwork, never a URL from a replay.
    asset: known?.image,
    name,
    tone,
    label: grade ? `${name} · ${grade}` : name,
    text: descriptionText(description),
  };
}

export function chosenChip(event: Pick<ReplayChipEvent, 'chosen' | 'chosenId'>) {
  if (!validChipChoice(event)) return { id: undefined, name: '选择记录不一致', tone: 'neutral' };
  return { id: event.chosen.id, ...replayChipIcon(event.chosen) };
}

export function chipPlayerName(event: ReplayChipEvent, player?: ReplayPlayerReport) {
  if (player) return player.label + ' ' + heroDisplayName(player);
  return [event.playerLabel, event.playerName].filter(Boolean).join(' ') || '未列名玩家';
}

// Some rewards produce a single recorded option. A missing pool also
// prevents us from telling which reroll a particular list came from.
export function chipPoolLabel(event: Pick<ReplayChipEvent, 'pools' | 'rerollCount'>, index: number) {
  const count = event.pools[index]?.length ?? 0;
  const complete = Number.isSafeInteger(event.rerollCount) && event.pools.length === event.rerollCount + 1;
  const label = !complete ? '候选记录 ' + (index + 1) : index ? '第 ' + index + ' 次刷新' : '初始候选';
  return label + (count ? ' · ' + count + ' 枚' : ' · 未记录');
}
