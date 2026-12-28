import type { MatchParticipant } from './gameLibrary';
import type { ReplayPlayerRating, ReplayPlayerReport } from './webCloudClient';

export const RATING_VERSION = 3;

export const ratingMethod =
  '星枢评分 v3：仅比较同一局玩家，取综合分、输出分、辅助分三项中的最高分作为定分赛道，再除以（1＋死亡次数 × 0.15），满分 10 分。各项比例均为本人数据 ÷ 本局最高值。' +
  '输出分：有有效伤害时有效输出占 60%、总输出占 15%、击杀占 25%（无有效伤害时总输出 75%、击杀 25%）。' +
  '辅助分：将转账、治疗与「队友增益辅助分」（友情徽章/炖肉×美工刀等效攻击、喂牌触发队友 A 药、鼓舞/狂暴/技能加攻、喂牌、护盾控场、加速、团队标记易伤与星光经济）合并为辅助工作量＝转账＋0.6×治疗＋队友增益分，' +
  '得分＝min（工作量÷24，1）× min（10，5＋3×加权辅助比例＋2×min（工作量÷48，1）），权重为队友增益 40%、转账 35%、治疗 25%（全零项自动移除重归一化）。' +
  '综合分：输出 28%、队友增益 20%、转账 20%、治疗 15%、击杀 12%、累计星币 5%（全零项自动移除，并对极低辅助量设基准分母防刷分）。' +
  '这是星枢计算的参考分，不是游戏官方评分。';

export const ratingMethodEn =
  'XingShu rating v3 compares only the players of one match. It takes the highest of the overall, damage and support tracks, then divides by (1 + deaths × 0.15), out of 10. Every share is a player’s own figure ÷ the match high. ' +
  'Damage: 75% output (60% effective + 15% total when available) and 25% kills. ' +
  'Support combines transfer, healing and teammate buff synergy points (Friendship Badge/Stew × Utility Knife equiv. ATK, card-feeding A-Potion, ATK/move/shield buffs, team marks/debuffs, starlight): workload = transfer + 0.6×healing + buffPoints; score = min(workload/24, 1) × min(10, 5 + 3×weightedSupportShare + 2×min(workload/48, 1)) with 40% buff synergy, 35% transfer, 25% healing (zero-max items omitted). ' +
  'Overall: 28% output, 20% buff synergy, 20% transfer, 15% healing, 12% kills, 5% coins. ' +
  'It is a reference worked out by XingShu, not an official score.';

export type RatingTrack = 'offense' | 'support' | 'balanced';

export interface MatchRatingInput {
  kills?: number | null;
  deaths?: number | null;
  damage?: number | null;
  realDamage?: number | null;
  healing?: number | null;
  coins?: number | null;
  transfer?: number | null;
  buffPoints?: number | null;
}

export interface MatchRatingDetail {
  version: number;
  score: number;
  balanced: number;
  offense: number;
  support: number;
  track: RatingTrack;
  trackLabel: string;
  supportWork: number;
  buffPoints: number;
  deathPenalty: number;
  mvp: boolean;
}

const TRACK_LABELS: Record<RatingTrack, [zh: string, en: string]> = {
  offense: ['输出定分', 'Damage'],
  support: ['辅助定分', 'Support'],
  balanced: ['综合定分', 'Overall'],
};

const TRACK_SHORT: Record<RatingTrack, [zh: string, en: string]> = {
  offense: ['输出', 'DMG'],
  support: ['辅助', 'SUP'],
  balanced: ['综合', 'ALL'],
};

export function ratingTrackName(track: string | undefined, zh = true, short = false): string {
  const key: RatingTrack = track === 'offense' || track === 'support' || track === 'balanced' ? track : 'balanced';
  const table = short ? TRACK_SHORT : TRACK_LABELS;
  return table[key][zh ? 0 : 1];
}

export function formatRatingBreakdown(detail: Pick<MatchRatingDetail, 'balanced' | 'offense' | 'support' | 'track' | 'supportWork' | 'buffPoints' | 'deathPenalty'>, zh = true): string {
  const parts = zh
    ? [
        `${ratingTrackName(detail.track, true)}`,
        `输出 ${detail.offense.toFixed(2)}`,
        `辅助 ${detail.support.toFixed(2)}`,
        `综合 ${detail.balanced.toFixed(2)}`,
        detail.buffPoints > 0 ? `队友增益 ${detail.buffPoints.toFixed(1)}` : '',
        detail.deathPenalty < 0.995 ? `死亡系数 ×${detail.deathPenalty.toFixed(2)}` : '',
      ]
    : [
        `${ratingTrackName(detail.track, false)}`,
        `DMG ${detail.offense.toFixed(2)}`,
        `SUP ${detail.support.toFixed(2)}`,
        `ALL ${detail.balanced.toFixed(2)}`,
        detail.buffPoints > 0 ? `Buff +${detail.buffPoints.toFixed(1)}` : '',
        detail.deathPenalty < 0.995 ? `Death ×${detail.deathPenalty.toFixed(2)}` : '',
      ];
  return parts.filter(Boolean).join(' · ');
}

function round2(v: number): number {
  if (!Number.isFinite(v) || v <= 0) return 0;
  return Math.floor(v * 100 + 0.5) / 100;
}

function validNum(v: number | null | undefined): number | null {
  return typeof v === 'number' && Number.isFinite(v) && v >= 0 ? v : null;
}

/** Keep strictly in sync with XingShu-Server/xingshu_server/match_rating.py & XingShu.Runtime/MatchRating.cs (v3). */
export function rateMatchDetailed(players: readonly MatchRatingInput[]): (MatchRatingDetail | null)[] {
  const n = players.length;
  if (!n) return [];

  const parsed: Array<{
    kills: number;
    deaths: number;
    damage: number;
    realDamage: number | null;
    healing: number;
    coins: number;
    transfer: number;
    buffPoints: number;
  }> = [];

  for (const p of players) {
    const kills = validNum(p?.kills);
    const deaths = validNum(p?.deaths);
    const damage = validNum(p?.damage);
    const healing = validNum(p?.healing);
    const coins = validNum(p?.coins);
    const transfer = validNum(p?.transfer);
    if (kills === null || deaths === null || damage === null || healing === null || coins === null || transfer === null) {
      return players.map(() => null);
    }
    const realDamage = validNum(p?.realDamage);
    const buffPoints = validNum(p?.buffPoints) ?? 0;
    parsed.push({ kills, deaths, damage, realDamage, healing, coins, transfer, buffPoints });
  }

  const maxDmg = Math.max(...parsed.map((r) => r.damage));
  const allHaveReal = parsed.every((r) => r.realDamage !== null);
  const maxRealDmg = allHaveReal ? Math.max(...parsed.map((r) => r.realDamage!)) : 0;
  const useRealDmg = allHaveReal && maxRealDmg > 0;
  const maxHeal = Math.max(...parsed.map((r) => r.healing));
  const maxKills = Math.max(...parsed.map((r) => r.kills));
  const maxTransfer = Math.max(...parsed.map((r) => r.transfer));
  const maxCoins = Math.max(...parsed.map((r) => r.coins));
  const maxBuff = Math.max(...parsed.map((r) => r.buffPoints));

  const balActive =
    (maxDmg > 0 ? 0.28 : 0) +
    (maxBuff > 0 ? 0.2 : 0) +
    (maxTransfer > 0 ? 0.2 : 0) +
    (maxHeal > 0 ? 0.15 : 0) +
    (maxKills > 0 ? 0.12 : 0) +
    (maxCoins > 0 ? 0.05 : 0);
  if (balActive <= 0) return players.map(() => null);

  const offActive = (maxDmg > 0 ? 0.75 : 0) + (maxKills > 0 ? 0.25 : 0);
  const supActive = (maxBuff > 0 ? 0.4 : 0) + (maxTransfer > 0 ? 0.35 : 0) + (maxHeal > 0 ? 0.25 : 0);

  let bestScore = 0;
  const out: MatchRatingDetail[] = parsed.map((r) => {
    const rDmg = maxDmg > 0 ? r.damage / maxDmg : 0;
    const rReal = useRealDmg ? r.realDamage! / maxRealDmg : rDmg;
    const rEffDmg = useRealDmg ? 0.8 * rReal + 0.2 * rDmg : rDmg;
    const rHeal = maxHeal > 0 ? r.healing / maxHeal : 0;
    const rKills = maxKills > 0 ? r.kills / maxKills : 0;
    const rTransfer = maxTransfer > 0 ? r.transfer / maxTransfer : 0;
    const rCoins = maxCoins > 0 ? r.coins / maxCoins : 0;
    const rBuff = maxBuff > 0 ? r.buffPoints / maxBuff : 0;

    const rHealBal = maxHeal > 0 ? r.healing / Math.max(maxHeal, 15) : 0;
    const rTransferBal = maxTransfer > 0 ? r.transfer / Math.max(maxTransfer, 20) : 0;
    const rBuffBal = maxBuff > 0 ? r.buffPoints / Math.max(maxBuff, 15) : 0;

    const balanced =
      (10 *
        (0.28 * rEffDmg +
          0.2 * rBuffBal +
          0.2 * rTransferBal +
          0.15 * rHealBal +
          0.12 * rKills +
          0.05 * rCoins)) /
      balActive;

    const offense = offActive > 0 ? (10 * (0.75 * rEffDmg + 0.25 * rKills)) / offActive : 0;

    const supportWork = r.transfer + 0.6 * r.healing + r.buffPoints;
    const workFactor = Math.min(supportWork / 24, 1);
    const rSup = supActive > 0 ? (0.4 * rBuff + 0.35 * rTransfer + 0.25 * rHeal) / supActive : 0;
    const fullness = Math.min(supportWork / 48, 1);
    const support = workFactor * Math.min(10, 5 + 3 * rSup + 2 * fullness);

    let track: RatingTrack = 'balanced';
    let rawBest = balanced;
    if (offense >= balanced && offense >= support) {
      track = 'offense';
      rawBest = offense;
    } else if (support >= balanced && support >= offense) {
      track = 'support';
      rawBest = support;
    }

    const deathDivisor = 1 + r.deaths * 0.15;
    const score = round2(rawBest / deathDivisor);
    if (score > bestScore) bestScore = score;

    return {
      version: RATING_VERSION,
      score,
      balanced: round2(balanced),
      offense: round2(offense),
      support: round2(support),
      track,
      trackLabel: TRACK_LABELS[track][0],
      supportWork: round2(supportWork),
      buffPoints: round2(r.buffPoints),
      deathPenalty: round2(1 / deathDivisor),
      mvp: false,
    };
  });

  if (n > 1 && bestScore > 0) {
    for (const row of out) {
      if (row.score === bestScore) row.mvp = true;
    }
  }
  return out;
}

/** Missing replay metrics remain unknown; a profile-only record never gets a fabricated score. */
export function rateMatch(players: readonly (MatchParticipant | MatchRatingInput)[]): (number | null)[] {
  return rateMatchDetailed(players).map((d) => (d ? d.score : null));
}

/** Prefer server-computed v3 ratings on ReplayPlayerReport, falling back to local v3 calculation. */
export function rateReplayPlayers(players: readonly ReplayPlayerReport[]): (MatchRatingDetail | null)[] {
  if (players.length > 0 && players.every((p) => p.rating && typeof p.rating.score === 'number')) {
    return players.map((p) => {
      const r = p.rating as ReplayPlayerRating;
      const track: RatingTrack = r.track === 'offense' || r.track === 'support' || r.track === 'balanced' ? r.track : 'balanced';
      return {
        version: r.version ?? RATING_VERSION,
        score: r.score,
        balanced: r.balanced,
        offense: r.offense,
        support: r.support,
        track,
        trackLabel: r.trackLabel || TRACK_LABELS[track][0],
        supportWork: r.supportWork ?? 0,
        buffPoints: r.buffPoints ?? p.supportSynergy?.points ?? 0,
        deathPenalty: r.deathPenalty ?? 1,
        mvp: Boolean(r.mvp),
      };
    });
  }
  return rateMatchDetailed(
    players.map((p) => ({
      kills: p.killCount,
      deaths: p.totalDie,
      damage: p.totalDamage,
      realDamage: p.realDamage,
      healing: p.treatmentScore,
      coins: p.totalGold,
      transfer: p.transferOut,
      buffPoints: p.supportSynergy?.points ?? 0,
    })),
  );
}

export function matchModeName(id: number, modes: { id: number; name: string }[]) {
  return modes.find((m) => m.id === id)?.name || `模式 #${id}`;
}
