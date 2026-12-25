import type { ReplayAnalysisReport, ReplayPlayerReport } from '../../../shared/webCloudClient.ts';
import { hasCompleteRoster, replayMissions, validMissionCompletion } from '../../../shared/replayEvidence.ts';
import { bossFinisher, damageContribution } from './replayOverview.ts';
import {
  formatInt, isCooperativeReplay, isIndividualContest, replayActor, replayMode,
} from './replayShared.ts';
import { analyzeReplayTransfers } from './replayTransfers.ts';

type Counter = 'treatmentScore' | 'bossDamage' | 'taskMonsterDamage' | 'transferOut';
type ReviewItem = {
  kind: Counter | 'mission' | 'support' | 'contest';
  heading: string;
  detail?: string;
};

function ordered(a: ReplayPlayerReport, b: ReplayPlayerReport) {
  return a.slot - b.slot || a.id.localeCompare(b.id);
}

// A missing counter is not a zero. Keep the whole party in the denominator
// and only use named examples when their identities are unambiguous.
function contribution(players: ReplayPlayerReport[], key: Counter) {
  let total = 0;
  for (const p of players) {
    if (!Number.isSafeInteger(p[key]) || p[key] < 0) return;
    total += p[key];
  }
  if (!Number.isSafeInteger(total) || total <= 0) return;
  const active = players.filter(p => p[key] > 0).sort((a, b) => b[key] - a[key] || ordered(a, b));
  const names = active.map(p => replayActor(p, players, ''));
  const examples = names.every(Boolean) && new Set(names).size === names.length
    ? active.map((p, i) => ({ name: names[i], value: p[key] })) : [];
  return { total, examples };
}

// On-screen review and exports use the same sentences, never the server's
// free-text highlights, which may contain nicknames or a different game mode.
export function replayReview(report: ReplayAnalysisReport): ReviewItem[] {
  const { meta, players } = report;
  const notes: ReviewItem[] = [];
  const complete = hasCompleteRoster(report);
  if (replayMode(meta.modeId, players.length) !== 'pve') {
    if (!complete || !isIndividualContest(meta.modeId, players.length)) return notes;
    const peak = (key: 'totalDamage' | 'netEconomy', label: string, unit: string) => {
      const values = players.map(p => p[key]);
      if (!values.every(v => Number.isSafeInteger(v) && (key === 'netEconomy' || v >= 0))) return;
      const best = Math.max(...values);
      const leaders = players.filter(p => p[key] === best).sort(ordered);
      if (best <= 0 || leaders.length === players.length) return;
      const names = leaders.map(p => replayActor(p, players, ''));
      const who = names.length <= 6 && names.every(Boolean) && new Set(names).size === names.length
        ? names.join('、') : names.length + ' 名角色';
      notes.push({ kind: 'contest', heading: who + ' ' + label + (leaders.length > 1 ? '并列' : '') +
        '最高，' + formatInt(best) + ' ' + unit });
    };
    peak('netEconomy', '个人净经济', '星币');
    peak('totalDamage', '输出伤害', '点');
    return notes;
  }

  const coop = isCooperativeReplay(meta.modeId, players.length);
  const completed = replayMissions(report).filter(m => validMissionCompletion(m, meta.rounds));
  if (completed.length) {
    const facts: string[] = [];
    if (coop && complete) {
      const rounds = [...new Set(completed.map(m => m.completedRound!))].sort((a, b) => a - b);
      if (rounds.length <= 6) {
        const each = rounds.length === completed.length && rounds.length > 1;
        facts.push('第 ' + rounds.join('、') + ' 轮' + (each ? '各完成 1 项' : '完成'));
      }
      const joint = completed.filter(m => m.isMonsterMission && players.filter(p => {
        const damage = m.damageByPlayer?.[p.id];
        return damage != null && Number.isSafeInteger(damage) && damage > 0;
      }).length >= 2).length;
      if (joint) facts.push((joint === completed.length ? (joint > 1 ? '每项都' : '') : '其中 ' + joint + ' 项') +
        '有多名队员对任务怪造成伤害');
    }
    notes.push({ kind: 'mission', heading: '完成 ' + completed.length + ' 项地图任务',
      detail: facts.length ? facts.join('，') + '。' : undefined });
  }
  if (!complete) return notes;

  const add = (kind: Counter, label: string, action: string) => {
    const stats = contribution(players, kind);
    const finisher = coop && kind === 'bossDamage' ? bossFinisher(report) : undefined;
    if (!stats) {
      // The settlement marks the last hit independently of the damage counters.
      if (finisher) notes.push({ kind, heading: 'BOSS 最后一击', detail: replayActor(finisher, players) });
      return;
    }
    const { total, examples } = stats;
    const unit = kind === 'transferOut' ? ' 星币' : ' 点';
    const heading = label + ' ' + formatInt(total) + unit;
    if (!coop) {
      notes.push({ kind, heading });
      return;
    }
    const [first, second] = examples;
    const sentences: string[] = [];
    if (kind === 'bossDamage' && first && first.value !== second?.value) {
      const share = damageContribution(first.value, total)!;
      sentences.push(first.name + '打出 ' + formatInt(first.value) + ' 点，占全队的 ' + share.label + '。');
    } else if (first) {
      // Don't split a tie at the edge of a two-person summary.
      const shown = examples.filter(p => kind === 'treatmentScore' || p.value >= (second?.value ?? first.value));
      if (shown.length <= 4) {
        let line = shown.map(p => p.name + action + ' ' + formatInt(p.value) + unit).join('，');
        if (shown.length < examples.length) {
          if (kind === 'taskMonsterDamage' && shown.length === 2) {
            line += '，两人合计占 ' + damageContribution(first.value + second.value, total)!.label;
          } else {
            line = '其中' + line;
          }
        }
        sentences.push(line + '。');
      }
    }
    if (finisher) sentences.push(replayActor(finisher, players) + '完成最后一击。');
    notes.push({ kind, heading, detail: sentences.join('') || undefined });
  };
  add('taskMonsterDamage', '任务怪伤害合计', '打出');
  add('bossDamage', 'BOSS 伤害合计', '打出');
  add('treatmentScore', '结算治疗量合计', '贡献');
  if (coop) {
    // The total includes skill effects as well as shop payments. It does not
    // identify a beneficiary or prove that any upgrade happened.
    add('transferOut', '全队合计转出', '转出');
    const play = analyzeReplayTransfers(report).best;
    if (play?.funding) {
      notes.push({ kind: 'support', heading: '全局升星支援', detail: play.funding.summary });
    } else if (play?.review.positive) {
      const { event, review } = play;
      const route = replayActor(play.from, players) + '为' + replayActor(play.to, players);
      notes.push({ kind: 'support', heading: review.title,
        detail: '第 ' + event.round + ' 轮，' + route + '代付 ' + event.amount + ' 星币。' + review.reason });
    }
  }
  return notes;
}

export function reviewText(item: ReviewItem) {
  return item.detail ? item.heading + ' · ' + item.detail : item.heading;
}

export function reportObservations(report: ReplayAnalysisReport) {
  return replayReview(report).map(reviewText);
}
