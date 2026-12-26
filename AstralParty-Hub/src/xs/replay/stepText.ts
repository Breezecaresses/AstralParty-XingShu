import { gameCatalog, plainGameText } from '../../shared/gameLibrary.ts';
import type { ReplayStep } from '../../shared/webCloudClient.ts';
import { lookupCard } from '../../pages/player/replay/replayShared.ts';

/**
 * 回放解析把“放技能”也记成了“使用卡牌”，而且只给了一个编号，页面上就成了
 * “使用「卡牌 12902」”。这个编号其实是角色技能（12902 是赛克斯的“魔域转化”）。
 * 这里把编号换回名字，并带上技能说明。解析本身在服务器上，没改。
 */
const skills = new Map<number, { name: string; description?: string }>();
const skillsByName = new Map<string, string>();
(function collect(value: unknown, key: string) {
  if (Array.isArray(value)) {
    for (const item of value) collect(item, key);
    return;
  }
  if (!value || typeof value !== 'object') return;
  const entry = value as { id?: unknown; name?: unknown; description?: unknown };
  // 角色的普通技能、合作模式技能、突破后的技能，字段名都以 skills 结尾。
  if (/skills$/i.test(key) && typeof entry.id === 'number' && typeof entry.name === 'string' && !skills.has(entry.id)) {
    const desc = typeof entry.description === 'string' ? entry.description : undefined;
    skills.set(entry.id, { name: entry.name, description: desc });
    if (desc && !skillsByName.has(entry.name)) skillsByName.set(entry.name, desc);
  }
  for (const [childKey, child] of Object.entries(value)) collect(child, childKey);
})(gameCatalog.characters, 'characters');

const cardsByName = new Map<string, string>();
for (const card of gameCatalog.cards || []) {
  if (card.name && card.description && !cardsByName.has(card.name)) {
    cardsByName.set(card.name, card.description);
  }
}

const UNNAMED = /卡牌\s*#?\s*(\d{3,})/g;
const QUOTED_NAME = /「([^」]+)」/;

export interface StepText {
  /** 显示用的类型：解析记成“出牌”、实际是技能的，这里是 skill。 */
  kind: string;
  title: string;
  /** 这一步用到的技能或卡牌的说明，没有就是空。 */
  about?: string;
}

const cache = new WeakMap<ReplayStep, StepText>();

/** 一步的标题，编号换成名字以后的样子。 */
export function stepText(step: ReplayStep): StepText {
  const known = cache.get(step);
  if (known) return known;
  let kind = step.kind;
  let about: string | undefined;
  const title = step.title.replace(UNNAMED, (whole, digits: string) => {
    const id = Number(digits);
    const skill = skills.get(id);
    if (skill) {
      if (kind === 'card') kind = 'skill';
      about ??= skill.description ? plainGameText(skill.description) : undefined;
      return skill.name;
    }
    const card = lookupCard(id);
    if (card.name.startsWith('卡牌 #')) return whole;
    about ??= card.description ? plainGameText(card.description) : undefined;
    return card.name;
  });
  if (!about && (kind === 'skill' || kind === 'card')) {
    const quoted = QUOTED_NAME.exec(title)?.[1];
    if (quoted) {
      const first = quoted.split('、')[0]?.replace(/×\d+$/, '').trim();
      const raw = kind === 'skill' ? skillsByName.get(first) : cardsByName.get(first);
      if (raw) about = plainGameText(raw);
    }
  }
  const text = { kind, title, about };
  cache.set(step, text);
  return text;
}

/** “升星支援”的说明末尾带着“ · P1 → P2”，前面已经写了是谁帮谁，不再说一遍。 */
export const withoutSeats = (text: string) => text.replace(/ · P\d+ → P\d+$/u, '');

/** 算数的那些文件把几段话用“·”和“→”连着，导出的文件里也在用。界面上换成标点和字。 */
export function plain(text: string) {
  return text
    .replace(/(点) · ([+-][\d,]+ 星币)/g, '$1（$2）')
    .replace(/(任务伤害|最后一击) · /g, '$1：')
    .replace(/ · /g, '，')
    .replace(/ ?(-?[\d,]+) → ([\d,]+) 星币/g, '从 $1 增至 $2 星币')
    .replace(/ → /g, ' 转给 ')
    .replace(/BOSS/g, 'Boss');
}
