import type { ReplayAnalysisReport, ReplayPlayerReport, ReplayTransferEvent } from '../../../shared/webCloudClient.ts';
import { hasCompleteRoster } from '../../../shared/replayEvidence.ts';
import { isCooperativeReplay, isReplayPayment, replayActor } from './replayShared.ts';
import { recordedTransfers, replayEventTargets } from './replayNavigation.ts';
import { replayRoles, type ReplayRole } from './replayRoles.ts';
import { starPrices, transferEvidence, type TransferFacts } from './replayTransferEvidence.ts';

type Transfer = ReplayTransferEvent;
type Review = { title: string; reason: string; positive: boolean; short: string; value: number };
type Contribution = NonNullable<TransferFacts['funding']> & { play: Picked };
export interface FundingTimeline {
  paid: string;
  recipients: { player: ReplayPlayerReport; upgrades: { round: number; stars: number }[] }[];
}
interface Funding {
  items: Map<Transfer, Contribution>;
  detail: string;
  summary: string;
  timeline: FundingTimeline;
}
interface Picked {
  event: Transfer;
  evidence: TransferFacts;
  from: ReplayPlayerReport;
  to: ReplayPlayerReport;
  target: { position: number; precision: 'round' | 'step' };
  review: Review;
  priority: number;
  funding?: Funding;
}
interface Analysis {
  roles: Map<string, ReplayRole>;
  reviews: Map<Transfer, Review>;
  best?: Picked;
  incompletePayments?: boolean;
}

function neutral(title: string, reason: string, value = 1): Review {
  return { title, reason, positive: false, short: '', value };
}

function credit(title: string, short: string, reason: string, value: number): Review {
  return { title, reason, positive: true, short, value };
}

function assess(t: Transfer, sender: ReplayRole, recipient: ReplayRole, to: ReplayPlayerReport,
  exact: boolean, facts?: TransferFacts): Review {
  if (!exact) return neutral('仅能定位到本轮', '无法核实转账前后的余额，只记录金额。',
    sender.side === 'carry' && isReplayPayment(t.source) ? 0 : 1);
  if (!isReplayPayment(t.source)) return t.source.trim() === '角色技能转账'
    ? neutral('技能转账', '记录队友到账额，技能的实际消耗可能不同。')
    : neutral('队内转账', '未记录具体代付方式。');
  const toCarry = recipient.side === 'carry';
  const fromCarry = sender.side === 'carry';
  const reverse = fromCarry && recipient.side === 'support';
  if (!facts) return neutral('队友代付', '余额或星级记录不足或不一致，无法判断升星余量。', fromCarry ? 0 : 1);
  const { from, to: dest, upgrade, relay, ownUpgrade } = facts;
  const cost = starPrices[dest.stars];
  const before = dest.gold - t.amount;
  const reached = before < cost && dest.gold >= cost;
  const reserve = starPrices[from.stars];
  const balance = before + ' → ' + dest.gold + ' 星币';
  const saved = ownUpgrade ? '转后余 ' + from.gold + '，本次行动内又赚到星币并升到 ' + ownUpgrade + ' 星' :
    reserve == null ? '转出方已满星' : '转后余 ' + from.gold + '，仍够升 ' + (from.stars + 1) + ' 星';
  const earned = upgrade?.reward ? '结合轮次奖励' : '随后又获得星币';
  const result = upgrade ? '第 ' + upgrade.stars + ' 星' : '';
  const benefits = [
    upgrade?.refund && '实返 ' + upgrade.refund + ' 星币',
    upgrade?.hp && '生命上限 +' + upgrade.hp,
    upgrade?.chip && '已选筹码',
  ].filter(Boolean).join('、');
  const extra = benefits ? '，' + benefits : '';
  if (fromCarry && from.gold < reserve && !ownUpgrade) {
    const gap = reserve - from.gold;
    const caution = from.gold + t.amount >= reserve ? '转出后跌破升星所需余额' : '转出前也未攒够升星费用';
    return neutral('需留意升星预算', caution + '，还差 ' + gap + ' 星币升 ' + (from.stars + 1) +
      ' 星。' + (upgrade ? '收款方随后升到 ' + upgrade.stars + ' 星' + extra + '。' : ''), 0);
  }
  // The merchant may have an offensive build. Her observed shop actions
  // are more specific evidence of this play than her inferred role.
  if (fromCarry && to.heroId === 101 && relay) {
    return credit('接力开店', '帕露南次轮再代付 ' + relay.amount + ' 星币',
      saved + '。帕露南本轮已代付，收到这笔钱后，第 ' + relay.round + ' 轮又代付 ' + relay.amount +
      ' 星币。扣掉这笔支援，当时余额不够。', 6);
  }
  if (reverse) {
    if (dest.stars === 0 && upgrade) {
      return credit('辅助首星到手', (reached ? '补齐' : '助力') + '首星' +
        (upgrade.refund ? ' · 实返 10 星币' : ownUpgrade ? ' · 主力当场升星' : ' · 主力留足预算'),
        saved + '。辅助 ' + balance + (reached ? '，随后' : '，' + earned + '后') + '升到 1 星' + extra + '。',
        (reached ? 6 : 4.5) + (upgrade.refund ? 1 : 0));
    }
    if (dest.stars === 0 && reached && !facts.unconfirmed) {
      return credit('备足首星费用', '辅助已够升一星', saved + '。辅助 ' + balance +
        '，已够升一星，尚未核实后续升星' + (recipient.firstStarRebate ? '和返币' : '') + '。', 2);
    }
    return neutral('主力回援', saved + '。未确认这笔钱促成辅助首星或下一轮代付。', 0);
  }
  if (dest.stars === 3) return neutral('满星后支援', '收款方已满星，星币仍可用于购物或其他支出。', 0.6);
  if (sender.side === 'unknown' || recipient.side === 'unknown') {
    return neutral('队友代付', '角色分工待定。收款方 ' + balance + '。');
  }
  if (facts.funding && !upgrade) {
    const { round, stars, neededLaterPayment } = facts.funding;
    const benefit = '帮助主力在第 ' + round + ' 轮升到 ' + stars + ' 星。';
    return neededLaterPayment
      ? credit('共同支援升星', '多笔代付助力升星', '主力 ' + balance + '。这笔钱与后续代付一起，' + benefit, 5)
      : credit('支援主力升星', '助力第 ' + stars + ' 星', '主力 ' + balance + '。这笔钱' + benefit, 5);
  }
  if (upgrade) {
    const focus = toCarry && sender.side === 'support';
    return credit(focus ? '支援主力升星' : '队友升星支援', (reached ? '补齐' : '助力') + result,
      '收款方 ' + balance + '，' + (reached ? '补齐了升星费用' : earned) +
      '，升到 ' + upgrade.stars + ' 星' + extra + '。', (focus ? 5 : 3.5) + (reached ? 1.5 : 0));
  }
  if (toCarry && sender.side === 'support') {
    if (facts.unconfirmed && reached) return neutral('队友代付', '主力 ' + balance + '，当时已够升星，未能确认这笔钱用于升星。');
    return credit(reached ? '补齐主力预算' : '支援主力', sender.label + ' → ' + recipient.label,
      '主力 ' + balance + (reached ? '，已够升 ' + (dest.stars + 1) + ' 星。' :
        dest.gold < cost ? '，距下一星还差 ' + (cost - dest.gold) + ' 星币。' : '，转账前已够升星。'),
      reached ? 4.5 : dest.gold < cost ? 3 : 1.6);
  }
  return neutral('队友代付', '收款方 ' + balance + '。');
}

// Ranking heuristic, not a game reward. Three rounds halve the weight of an
// otherwise equal play. Cap the amount bonus so late large gifts cannot win
// just by size. Work in log space even for very long replays.
function priority(t: Transfer, review: Review) {
  const size = 0.8 + Math.min(t.amount, 10) * 0.04;
  return Math.log2(review.value * size) - (t.round - 1) / 3;
}

function prefer(a: Picked, b: Picked) {
  const difference = (a.funding?.items.size ?? 0) - (b.funding?.items.size ?? 0);
  if (difference) return difference > 0;
  return a.priority > b.priority || (a.priority === b.priority && a.target.position < b.target.position);
}

// Each verified payment counts, including top-ups toward the same star.
// Distinct stars describe the outcome only. Timing and the actual shortfall
// break ties between contributors with the same number of payments.
function summarize(contributions: Contribution[], players: ReplayPlayerReport[]): Picked {
  contributions.sort((a, b) => a.play.target.position - b.play.target.position);
  const first = contributions[0].play;
  const recipients = new Map<ReplayPlayerReport, Map<number, number>>();
  const items = new Map<Transfer, Contribution>();
  let total = 0, upgrades = 0, weighted = 0;
  for (const item of contributions) {
    const { event, to } = item.play;
    const stars = recipients.get(to) ?? new Map<number, number>();
    if (!stars.has(item.stars)) upgrades++;
    stars.set(item.stars, item.round);
    recipients.set(to, stars);
    total += event.amount;
    items.set(event, item);
    weighted += item.needed * 2 ** ((first.event.round - event.round) / 3);
  }
  const names = [...recipients.keys()].map(p => replayActor(p, players, ''));
  const targets = names.every(Boolean) && names.length <= 4 && new Set(names).size === names.length
    ? names.join('、') : '';
  const stars = [...recipients.get(first.to)!.keys()];
  const result = recipients.size === 1
    ? '帮助' + (targets || '主力') + (stars.length > 1 ? '先后' : '') + '升到 ' + stars.join('、') + ' 星'
    : '帮助' + (targets || recipients.size + ' 位主力') + '共升星 ' + upgrades + ' 次';
  const paid = items.size + ' 笔代付 ' + total + ' 星币';
  const timeline = {
    paid,
    recipients: [...recipients].map(([player, levels]) => ({
      player, upgrades: [...levels].map(([stars, round]) => ({ round, stars })),
    })),
  };
  const detail = paid + ' · ' + result;
  const summary = replayActor(first.from, players, '队友') + '分 ' + items.size + ' 笔代付了 ' + total + ' 星币，' + result + '。';
  return { ...first, priority: Math.log2(weighted) - (first.event.round - 1) / 3,
    funding: { items, detail, summary, timeline } };
}

const cached = new WeakMap<ReplayAnalysisReport, Analysis>();

// Both clients, the transfer list, the moment picker and the report share
// one analysis per immutable replay. Never mutate the raw JSON for export.
export function analyzeReplayTransfers(report: ReplayAnalysisReport): Analysis {
  if (!isCooperativeReplay(report.meta.modeId, report.players.length)) return { roles: new Map(), reviews: new Map() };
  const existing = cached.get(report);
  if (existing) return existing;
  const analysis: Analysis = { roles: replayRoles(report), reviews: new Map() };
  if (!report.transfers?.length || !report.steps?.length) return analysis;
  const players = new Map(report.players.map(p => [p.id, p]));
  const targets = replayEventTargets(report);
  const { rows, total } = recordedTransfers(report);
  const exact = new Map<number, Transfer>();
  for (const t of rows) {
    const target = targets.get(t);
    if (target?.precision === 'step' && players.has(t.fromPid) && players.has(t.toPid)) exact.set(target.position, t);
  }
  const facts = transferEvidence(report, exact, analysis.roles);
  // Missing detail rows can silently change which player appears to have
  // helped the most. Old summaries can omit counters or report default zeros.
  const expected = report.transferSummary?.count;
  const expectedGold = report.transferSummary?.totalGold;
  let lastPaymentRound = 0;
  analysis.incompletePayments = (Number.isSafeInteger(expected) && expected > rows.length) ||
    (Number.isSafeInteger(expectedGold) && total != null && expectedGold > total) ||
    rows.some(event => isReplayPayment(event.source) && (targets.get(event)?.precision !== 'step' ||
      (analysis.roles.get(event.toPid)?.side === 'carry' && !facts.has(event)))) ||
    report.steps.some((step, index) => {
      if (step.kind !== 'transfer' || !isReplayPayment(step.detail) ||
          step.round < 1 || step.round > report.meta.rounds) return false;
      if (step.round < lastPaymentRound || !exact.has(index)) return true;
      lastPaymentRound = step.round;
      return false;
    });
  const contributions = new Map<string, Contribution[]>();
  for (const event of rows) {
    const from = players.get(event.fromPid);
    const to = players.get(event.toPid);
    const target = targets.get(event);
    if (!from || !to || !target) continue;
    const sender = analysis.roles.get(from.id)!;
    const recipient = analysis.roles.get(to.id)!;
    const evidence = facts.get(event);
    const review = assess(event, sender, recipient, to, target.precision === 'step', evidence);
    analysis.reviews.set(event, review);
    if (!review.positive || !evidence) continue;
    const candidate = { event, from, to, target, review, evidence, priority: priority(event, review) };
    if (evidence.funding) {
      const group = contributions.get(from.id) ?? [];
      group.push({ play: candidate, ...evidence.funding });
      contributions.set(from.id, group);
    }
    // A verified tactical return from a carry can still stand alone.
    if (sender.side === 'carry' && (evidence.relay && to.heroId === 101 ||
        recipient.side === 'support' && evidence.upgrade?.stars === 1) &&
        (!analysis.best || prefer(candidate, analysis.best))) analysis.best = candidate;
  }
  // Evidence about an individual play is still useful with missing seats,
  // but comparing the whole team's contributions requires a full roster.
  if (contributions.size && !analysis.incompletePayments && hasCompleteRoster(report)) {
    for (const group of contributions.values()) {
      if (group.length < 2) continue;
      const candidate = summarize(group, report.players);
      if (!analysis.best || prefer(candidate, analysis.best)) analysis.best = candidate;
    }
  }
  cached.set(report, analysis);
  return analysis;
}
