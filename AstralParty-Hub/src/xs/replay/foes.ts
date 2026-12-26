import monsterPortraits from '../../pages/player/replay/replayMonsterPortraits.generated.json' with { type: 'json' };

const byId = new Map(monsterPortraits.map((one) => [one.id, one.image]));
const byName = new Map(monsterPortraits.map((one) => [one.name, one.image]));

/**
 * 一种怪物用的是哪张头像。先按 heroId 找，老回放没有它，再按名字找。
 * 回放里的 id 是这一只的编号，每次出现都不一样，不能用。
 */
export function foeImage(foe: { heroId?: number | string; name: string }): string | undefined {
  const id = typeof foe.heroId === 'string' && /^\d+$/.test(foe.heroId) ? Number(foe.heroId) : foe.heroId;
  return (typeof id === 'number' ? byId.get(id) : undefined) ?? byName.get(foe.name.trim());
}
