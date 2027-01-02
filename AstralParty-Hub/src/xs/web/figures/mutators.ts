/** 地图畸变（词条）清单与格式化辅助：纯数据，无 React 依赖，便于单元测试与多处复用。 */

import manifest from './mutators.generated.json' with { type: 'json' };

/** 游戏 MutatorType 极性档位：2 强增益 / 3 轻增益 / 4 规则双刃 / 5 增压 / 6 高危。 */
export type MutatorTone = 2 | 3 | 4 | 5 | 6;

export interface MutatorMeta {
  id: number;
  name: string;
  desc: string;
  image: string;
  tone: MutatorTone;
  core: boolean;
  pools: number[];
}

export const EXTREME_ACADEMY_MAP_ID = 82012;
export const EXTREME_ACADEMY_TURN_LIMIT = 16;

const ITEMS = manifest.items as Record<string, MutatorMeta>;
const POOLS = manifest.pools as Record<string, number[]>;
const MAP_POOLS = manifest.mapPools as Record<string, Record<string, number[]>>;

export const ALL_MUTATORS: readonly MutatorMeta[] = Object.values(ITEMS).sort((a, b) => a.id - b.id);

export function mutatorOf(id: number): MutatorMeta | undefined {
  return ITEMS[String(id)];
}

export function mutatorName(id: number, zh = true): string {
  return mutatorOf(id)?.name ?? (zh ? `畸变 #${id}` : `Mutator #${id}`);
}

/** 清理游戏内富文本标记，保留段落换行。 */
export function mutatorLines(raw: string): string[] {
  return raw
    .replace(/\[color=[^\]]*\]|\[\/color\]/giu, '')
    .replace(/<[^>]*>/gu, '')
    .replace(/\{[A-Za-z]\w*=([^{}]+)\}/gu, '$1')
    .split(/\r?\n/u)
    .map((line) => line.trim())
    .filter(Boolean);
}

export function mutatorText(raw: string): string {
  return mutatorLines(raw).join('\n');
}

const TONE_META: Record<MutatorTone, { kind: 'buff' | 'twist' | 'hazard'; zh: string; en: string }> = {
  2: { kind: 'buff', zh: '增益', en: 'Buff' },
  3: { kind: 'buff', zh: '轻增益', en: 'Mild buff' },
  4: { kind: 'twist', zh: '规则变动', en: 'Rule twist' },
  5: { kind: 'hazard', zh: '增压', en: 'Pressure' },
  6: { kind: 'hazard', zh: '高危', en: 'High hazard' },
};

export type MutatorKind = 'buff' | 'twist' | 'hazard';

export const mutatorKind = (tone: MutatorTone): MutatorKind => TONE_META[tone]?.kind ?? 'twist';
export const mutatorToneLabel = (tone: MutatorTone, zh: boolean): string => (TONE_META[tone] ?? TONE_META[4])[zh ? 'zh' : 'en'];

/** 某张地图在某个难度下的官方畸变池（去重后核心词条在前、编号升序）。 */
export function poolMutatorsFor(arenaId: number, difficulty = 'extreme'): MutatorMeta[] {
  const byLevel = MAP_POOLS[String(arenaId)];
  if (!byLevel) return [];
  const poolIds = difficulty !== 'all' && byLevel[difficulty]
    ? byLevel[difficulty]
    : [...new Set(Object.values(byLevel).flat())];
  const ids = new Set<number>();
  for (const pid of poolIds) {
    for (const mid of POOLS[String(pid)] ?? []) ids.add(mid);
  }
  return [...ids]
    .map((id) => ITEMS[String(id)])
    .filter((item): item is MutatorMeta => item !== undefined)
    .sort((a, b) => Number(b.core) - Number(a.core) || a.id - b.id);
}

export function mapHasMutators(arenaId: number): boolean {
  return Boolean(MAP_POOLS[String(arenaId)]);
}

/** 魔法学院两个地图难度变体（8201201 / 8201202）。 */
export function variantName(mapDifficultyId: number, zh: boolean): string {
  if (mapDifficultyId === 8201201) return zh ? '路线 A（8201201）' : 'Route A (8201201)';
  if (mapDifficultyId === 8201202) return zh ? '路线 B（8201202）' : 'Route B (8201202)';
  return zh ? `配置 #${mapDifficultyId}` : `Variant #${mapDifficultyId}`;
}
