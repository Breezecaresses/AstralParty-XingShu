import type { ReplayAnalysisReport, ReplayPlayerReport } from '../../../shared/webCloudClient.ts';
import { gameCatalog } from '../../../shared/gameLibrary.ts';
import { hasCompleteRoster } from '../../../shared/replayEvidence.ts';
import roleData from './replayRoleData.generated.json' with { type: 'json' };

const profiles = new Map(roleData.characters.map(c => [c.id, c]));
const heroes = new Map(gameCatalog.characters.map(c => [c.id, c]));
const chipTags = new Map(gameCatalog.chips.map(c => [c.id, c.tags]));
const wireTags = new Map([
  ['attack', '攻击'], ['card', '卡牌'], ['support', '支援'], ['tank', '防御'], ['defense', '防御'], ['generic', '通用'],
]);
// 标记喷罐、贯穿之铳、忍术飞镖、书签 all reward dealing damage with effect
// cards. Other Card chips can provide discounts, income or extra draws.
const spellChips = new Set([50032, 50039, 50045, 50081]);

function buildEvidence(relics: ReplayPlayerReport['relics']) {
  const distinct = new Map<number, string[] | null>();
  for (const { id, tag } of relics) {
    const tags = chipTags.get(id);
    if (!tags || distinct.get(id) === null) continue;
    const hint = tag?.trim();
    // Unknown or contradictory tags cannot override the catalog. Invalidate
    // *all* copies of a conflicting id, independent of their wire order.
    distinct.set(id, hint && !tags.includes(wireTags.get(hint.toLowerCase()) ?? hint) ? null : tags);
  }
  let attacks = 0, cards = 0, supports = 0;
  for (const [id, tags] of distinct) {
    if (!tags) continue;
    // A card/support or attack/support chip alone proves neither role.
    if (tags.includes('支援') && (tags.includes('卡牌') || tags.includes('攻击'))) continue;
    if (tags.includes('支援')) supports++;
    else if (tags.includes('攻击')) attacks++;
    else if (tags.includes('卡牌') && spellChips.has(id)) cards++;
  }
  return { attacks, cards, supports };
}

export interface ReplayRole {
  side: 'carry' | 'support' | 'unknown';
  label: string;
  reason: string;
  weights?: Pick<typeof roleData.characters[number], 'attack' | 'card' | 'support' | 'tank'>;
  firstStarRebate: boolean;
}

// AttackPt is a relic preference, not the starting ATK stat. CardPt by
// itself cannot separate spell damage, shop access and giving allies cards.
const spellDamage = new Map([
  [104, '每使用 3 张效果牌，复制最后一张'], [121, '强化书页伤害和效果牌射程'],
  [122, '弃牌发动轨道轰炸'], [129, '布置触须持续造成伤害'],
]);
const economy = new Map([
  [101, '远程开店，进店得币'], [102, '触发事件获得星币'], [108, '弃战斗牌换星币'],
  [114, '骰点为 6 时得币，还能给怪物挂易伤'], [301, '通过粉丝获得星币'], [305, '移动产币，能给队友转账'],
]);
const utility = new Map([
  [107, '给队友护盾和手牌'], [110, '使用食物为队友回血'], [112, '治疗队友'],
  [118, '给队友发牌并获得星币'], [123, '治疗和强化队友'], [303, '调制饮料增益队友，兼有产币能力'],
  [308, '给队友发牌、增伤或回血'],
]);

function inferRole(p: ReplayPlayerReport, teamDamage: number, teammates: number, metric: 'totalDamage' | 'realDamage'): ReplayRole {
  const profile = profiles.get(p.heroId);
  const hero = heroes.get(p.heroId);
  if (!profile || !hero || hero.preview) {
    return { side: 'unknown', label: '定位待定', reason: '缺少对应角色的配置', firstStarRebate: false };
  }

  const { attack, card, support, tank, tag } = profile;
  const spell = spellDamage.get(p.heroId);
  const coins = economy.get(p.heroId);
  const help = utility.get(p.heroId);
  // Only a possible unlock. The level in the replay is an account level.
  const firstStarRebate = !!hero.pveProgression?.some(x => /达到1星时立刻获得10星币/.test(x.description));
  const result = (side: ReplayRole['side'], label: string, reason: string): ReplayRole => ({
    side, label, weights: { attack, card, support, tank }, firstStarRebate,
    reason: reason + (firstStarRebate ? '。解锁对应成长后，首星可返 10 星币。' : '。'),
  });

  // For a hybrid, require independent signs of an offensive build and
  // sustained damage. Neither receiving coins nor a last hit is evidence.
  const { attacks, cards, supports } = buildEvidence(p.relics ?? []);
  const damageShare = teamDamage > 0 ? p[metric] / teamDamage : 0;
  const carries = p[metric] >= 40 && damageShare >= Math.max(0.3, 1 / teammates) &&
    attacks !== cards && Math.max(attacks, cards) >= 2 && Math.max(attacks, cards) > supports;
  const build = (metric === 'realDamage' ? '有效伤害占全队 ' : '输出伤害占全队 ') + Math.round(100 * damageShare) + '%';
  if ((help || coins) && carries) {
    return result('carry', cards > attacks ? '法 C' : '物理 C',
      (cards > attacks ? '效果牌输出筹码 ' + cards : '攻击筹码 ' + attacks) + ' 枚，' + build);
  }
  if ((p.heroId === 122 || p.heroId === 304) && supports >= 2 && supports > cards + attacks &&
      teamDamage >= 100 && damageShare < 0.5 / teammates) {
    return result('support', '功能辅', '本局偏辅助筹码，' + build);
  }
  if (spell) return result('carry', '法 C', spell);
  if (coins) return result('support', '钱辅', coins);
  if (help) return result('support', '功能辅', help);
  if (attack >= 80 || tag === 2 || (attack >= 60 && attack >= Math.max(card, support, tank))) {
    const style = p.heroId === 116 ? '手牌转化为攻击力' : p.heroId === 304 ? '传送支援并强化攻击' :
      p.heroId === 124 ? '跟随队友追击' : '';
    return result('carry', '物理 C', style || '攻击类筹码倾向最高，偏向战斗输出');
  }
  return result('unknown', '定位待定', '角色有多种打法，暂不判断转账方向');
}

export function replayRoles(report: ReplayAnalysisReport) {
  const { players } = report;
  // Older reports can omit effective damage entirely. Never mix damage
  // metrics across seats or let overkill inflate an available effective share.
  const metric = players.every(p => p.realDamage == null) ? 'totalDamage' : 'realDamage';
  const complete = hasCompleteRoster(report) && players.every(p => Number.isSafeInteger(p.totalDamage) &&
    Number.isSafeInteger(p[metric]) && p[metric] >= 0 && p[metric] <= p.totalDamage);
  const total = complete ? players.reduce((sum, p) => sum + p[metric], 0) : 0;
  const teamDamage = Number.isSafeInteger(total) ? total : 0;
  return new Map(players.map(p => [p.id, inferRole(p, teamDamage, players.length, metric)]));
}
