import type {
  ReplayAnalysisReport, ReplayEconomyEvent, ReplayStepPlayerState, ReplayTransferEvent,
} from '../../../shared/webCloudClient.ts';
import { isReplayPayment } from './replayShared.ts';
import type { ReplayRole } from './replayRoles.ts';

// PVE Upgrade.Datas (UpgradeId 4/5). Never use competitive star prices.
export const starPrices = [15, 20, 25] as const;
type State = ReplayStepPlayerState;
type Transfer = ReplayTransferEvent;
type Entry = ReplayEconomyEvent;
type Cursor = { entries: Entry[]; index: number; stars?: number; balanced: boolean };
type Receipt = { debit: Cursor; credit: Cursor };
export interface TransferFacts {
  from: State;
  to: State;
  upgrade?: { stars: number; refund: number; hp: number; chip: boolean; reward: boolean };
  // Only the part of this payment needed for a verified carry upgrade.
  funding?: { stars: number; needed: number; round: number; neededLaterPayment: boolean };
  ownUpgrade?: number;
  relay?: Transfer;
  // A later spend or contradictory result rules out promoting a provisional budget.
  unconfirmed?: boolean;
}

const money = (n: number) => Number.isSafeInteger(n) && n >= 0;
const valid = (p?: State): p is State => !!p && money(p.gold) && money(p.stars) && p.stars <= starPrices.length;
const key = (round: number, from: string, to: string, amount: number, out: number, incoming: number) =>
  JSON.stringify([round, from, to, amount, out, incoming]);

// Join actual shop payments using both wallets. Skill gifts can cost 2 while
// granting 3 and their recipient's board state can still be one event behind.
function receipts(report: ReplayAnalysisReport) {
  const events = report.economyEvents;
  if (events == null || (Array.isArray(events) && !events.length)) return;
  const byKey = new Map<string, Receipt | null>();
  const entries = new Map<string, Entry[]>();
  const stars = new Map<string, number>();
  if (!Array.isArray(events)) return byKey;
  let previous: Entry | undefined;
  let debit: Cursor | undefined;
  for (const e of events) {
    if (Number.isSafeInteger(e?.round) && (e.round < 0 || e.round > report.meta.rounds)) continue;
    if (!e || !money(e.round) || e.round < (previous?.round ?? 0) ||
        typeof e.pid !== 'string' || typeof e.kind !== 'string' || !money(e.gold) ||
        !Number.isSafeInteger(e.delta) || !money(e.gold - e.delta)) return new Map<string, Receipt | null>();
    const timeline = entries.get(e.pid) ?? [];
    if (!timeline.length) entries.set(e.pid, timeline);
    if (e.kind === 'star' && e.stars != null) stars.set(e.pid, e.stars);
    const cursor: Cursor = {
      entries: timeline, index: timeline.length, stars: stars.get(e.pid),
      balanced: !timeline.length || timeline[timeline.length - 1].gold === e.gold - e.delta,
    };
    if (e.kind === 'transfer_in' && e.delta > 0 && debit && previous &&
        previous.peerPid === e.pid && e.peerPid === previous.pid && previous.round === e.round &&
        previous.delta === -e.delta) {
      const id = key(e.round, previous.pid, e.pid, e.delta, previous.gold, e.gold);
      byKey.set(id, byKey.has(id) || !debit.balanced || !cursor.balanced ? null : { debit, credit: cursor });
    }
    timeline.push(e);
    debit = e.kind === 'transfer_out' ? cursor : undefined;
    previous = e;
  }
  return byKey;
}

// Follow each wallet only as far as its next use. The beneficiary must have
// needed this payment even after ordinary earnings and round rewards.
function nextUse({ entries, index }: Cursor, stars: number, carry = false) {
  const start = entries[index];
  const donor = start.delta < 0;
  let balance = start.gold;
  let reward = false;
  for (let i = index + 1; i < entries.length; i++) {
    const e = entries[i];
    if (!carry && e.round > start.round + (donor ? 0 : 1)) break;
    if (e.gold - e.delta !== balance) return { interrupted: true };
    if (e.kind === 'star') {
      if (e.stars !== stars + 1 || -e.delta !== starPrices[stars] ||
          (!donor && !carry && e.gold >= start.delta)) return { interrupted: true };
      const bonus = entries[i + 1];
      const refund = e.stars === 1 && bonus?.round === e.round && bonus.kind === 'star_bonus' &&
        bonus.delta === 10 && bonus.gold === e.gold + 10 ? 10 : 0;
      return { starRound: e.round, gold: e.gold + refund, surplus: e.gold, refund, reward, available: balance };
    }
    if (carry && e.kind === 'transfer_in') return { topUp: e, interrupted: true, available: balance };
    if (!donor && e.kind === 'transfer_out' && e.round === start.round + 1 && e.gold < start.delta) {
      return { payout: e, interrupted: true, available: balance };
    }
    if (e.kind === 'reward' && !donor) reward = true;
    else if (!['tile', 'kill', 'skill', 'chip', 'monster_drop'].includes(e.kind)) return { interrupted: true };
    if (e.delta < 0) return { interrupted: true };
    balance = e.gold;
  }
}

interface Pending {
  event: Transfer;
  facts: TransferFacts;
  follow?: ReturnType<typeof nextUse>;
  hadPaid: boolean;
  credit?: Entry;
  payments?: Transfer[];
}

// Remove the receiver's own earnings (including round rewards) before
// allocating the remaining price in payment order. One coin cannot support
// two different upgrades. Excess paid after the price is covered gets no credit.
function fundUpgrade(payments: Transfer[], facts: Map<Transfer, TransferFacts>, surplus: number,
  stars: number, round: number) {
  let gap = payments.reduce((sum, t) => sum + t.amount, 0) - surplus;
  if (!money(gap) || gap > starPrices[stars - 1]) return;
  for (const payment of payments) {
    if (gap <= 0) break;
    const needed = Math.min(gap, payment.amount);
    gap -= needed;
    facts.get(payment)!.funding = { stars, needed, round, neededLaterPayment: gap > 0 };
  }
}

// One pass through board frames. Some earnings happen between two visible
// steps, so match the ledger balances at the payment, not one frame earlier.
export function transferEvidence(report: ReplayAnalysisReport, exact: Map<number, Transfer>, roles: Map<string, ReplayRole>) {
  const ledger = receipts(report);
  const merchants = new Set(report.players.filter(p => p.heroId === 101).map(p => p.id));
  const settled = new Map(report.players.map(p => [p.id, p.stars]));
  // Repeated board segments must not credit the same player's star twice.
  const confirmedStars = new Map<string, number>();
  const pending = new Map<string, Pending>();
  const paid = new Map<string, number>();
  const facts = new Map<Transfer, TransferFacts>();
  let previous = new Map<string, State>();
  let lastRound = 0;
  let own: { pid: string; facts: TransferFacts; balance: number; available: number } | undefined;

  // Earnings may appear between frames. Until the next verified use, the
  // wallet cannot go backwards or exceed its balance just before that use.
  function accumulating(p: State, available?: number) {
    return p.gold >= (previous.get(p.pid)?.gold ?? 0) && (available == null || p.gold <= available);
  }

  function consistent(p: State, cursor?: Cursor) {
    const before = previous.get(p.pid);
    const final = settled.get(p.pid);
    if (p.stars < (confirmedStars.get(p.pid) ?? 0)) return false;
    if ((cursor?.stars != null && cursor.stars !== p.stars) || (final != null && p.stars > final)) return false;
    return !before || (valid(before) && (before.stars === p.stars ||
      (p.stars === before.stars + 1 && cursor?.stars === p.stars)));
  }

  for (const [position, step] of report.steps.entries()) {
    if (step.round < 1 || step.round > report.meta.rounds) continue;
    if (step.round < lastRound) {
      // Only a new chronological segment can establish subsequent payments.
      pending.clear();
      paid.clear();
      previous.clear();
      own = undefined;
    }
    const states = new Map(step.players.map(p => [p.pid, p]));
    const event = exact.get(position);
    const out = event && states.get(event.fromPid);
    const incoming = event && states.get(event.toPid);
    // A donor initially short on coins may still earn enough on this very
    // action. Do not infer this across another turn, payment or round.
    if (own) {
      const state = states.get(own.pid);
      const otherRoll = step.kind === 'roll' && step.actorPid !== own.pid;
      if (step.kind === 'turn' || step.kind === 'round' || otherRoll || step.kind === 'transfer' ||
          step.round !== lastRound || !valid(state)) own = undefined;
      else if (state.stars !== own.facts.from.stars) {
        const final = settled.get(own.pid);
        if (state.stars === own.facts.from.stars + 1 && state.gold === own.balance &&
            (final == null || state.stars <= final) && step.actorPid === own.pid &&
            (step.kind === 'star' || step.kind === 'chip')) own.facts.ownUpgrade = state.stars;
        own = undefined;
      } else if (!accumulating(state, own.available)) own = undefined;
    }

    let next: Pending | undefined;
    if (event && step.round >= lastRound && isReplayPayment(event.source) && valid(out) && valid(incoming) &&
        incoming.gold >= event.amount && money(out.gold + event.amount)) {
      const before = previous.get(event.fromPid);
      const recipient = previous.get(event.toPid);
      const receipt = ledger?.get(key(event.round, event.fromPid, event.toPid, event.amount, out.gold, incoming.gold));
      // Without a ledger, require both visible deltas. A merchant can also
      // receive her +1 shop entry bonus inside the payment frame.
      const aligned = receipt || (!ledger && valid(before) && valid(recipient) &&
        (before.gold - out.gold === event.amount ||
          (merchants.has(event.fromPid) && before.gold + 1 - out.gold === event.amount)) &&
        incoming.gold - recipient.gold === event.amount);
      if (aligned && consistent(out, receipt?.debit) && consistent(incoming, receipt?.credit)) {
        const carry = roles.get(event.toPid)?.side === 'carry' && incoming.stars < starPrices.length;
        const follow = receipt ? nextUse(receipt.credit, incoming.stars, carry) : undefined;
        const pair: TransferFacts = { from: out, to: incoming, unconfirmed: follow?.interrupted || settled.get(incoming.pid) === 0 };
        facts.set(event, pair);
        next = { event, facts: pair, follow, hadPaid: paid.get(event.toPid) === event.round,
          credit: receipt?.credit.entries[receipt.credit.index], payments: carry ? [event] : undefined };
        paid.set(event.fromPid, event.round);
        if (receipt && out.gold < starPrices[out.stars]) {
          const use = nextUse(receipt.debit, out.stars);
          if (use?.gold != null) own = { pid: out.pid, facts: pair, balance: use.gold, available: use.available };
        }
      }
    }

    for (const [pid, prior] of pending) {
      const state = states.get(pid);
      const { event: gift, facts: trace, follow } = prior;
      const start = trace.to;
      if (!valid(state) || ((!ledger || !prior.payments) && step.round > gift.round + 1)) {
        pending.delete(pid);
        continue;
      }
      if (step.kind === 'transfer' && (step.actorPid === pid || step.targetPid === pid)) {
        // Continue a pooled upgrade only when the very next receipt is
        // accounted for, with no shopping, theft or outgoing payment between.
        if (next?.payments && prior.payments && next.event.toPid === pid && state.stars === start.stars &&
            (ledger ? follow?.topUp === next.credit : start.gold === state.gold - next.event.amount)) {
          prior.payments.push(next.event);
          next.payments = prior.payments;
        }
        const payout = follow?.payout;
        if (next && event && valid(out) && event.fromPid === pid && prior.hadPaid && step.round === gift.round + 1 &&
            state.stars === start.stars && start.gold - gift.amount < event.amount && out.gold < gift.amount &&
            (ledger ? payout?.peerPid === event.toPid && payout?.gold === out.gold && -payout.delta === event.amount
              : start.gold === out.gold + event.amount ||
                (merchants.has(pid) && start.gold + 1 === out.gold + event.amount))) {
          trace.relay = event;
        }
        trace.unconfirmed = true;
        pending.delete(pid);
      } else if (state.stars !== start.stars) {
        const cost = starPrices[start.stars];
        const chip = step.kind === 'chip' && step.actorPid === pid &&
          Number(/升\s*(\d+)\s*星/.exec(step.detail ?? '')?.[1]) === state.stars;
        // A matching net balance can confirm a legacy upgrade. Only the
        // accompanying star_bonus entry confirms the exact refund.
        const legacyBonus = state.stars === 1 && roles.get(pid)?.firstStarRebate && chip &&
          state.gold === start.gold - cost + 10;
        const final = settled.get(pid);
        if (state.stars === start.stars + 1 && (final == null || state.stars <= final) &&
            (ledger ? follow?.starRound === step.round && follow.gold === state.gold :
              start.gold >= cost && (state.gold === start.gold - cost || legacyBonus))) {
          confirmedStars.set(pid, state.stars);
          const surplus = follow?.surplus ?? start.gold - cost;
          if (prior.payments) fundUpgrade(prior.payments, facts, surplus, state.stars, step.round);
          if (surplus < gift.amount && start.gold - gift.amount < cost) {
            trace.upgrade = { stars: state.stars, refund: follow?.refund ?? 0, reward: !!follow?.reward, chip,
              hp: state.maxHp === start.maxHp + 2 ? 2 : 0 };
          } else trace.unconfirmed = true;
        } else trace.unconfirmed = true;
        pending.delete(pid);
      } else if (!accumulating(state, follow?.available) || (!ledger && state.gold !== start.gold &&
          !(merchants.has(pid) && state.gold === start.gold + 1 && step.round === gift.round + 1 &&
            ((step.kind === 'shop' && step.actorPid === pid) || previous.get(pid)?.gold === state.gold)))) {
        trace.unconfirmed = true;
        pending.delete(pid);
      }
    }
    if (next) pending.set(next.event.toPid, next);
    previous = states;
    lastRound = step.round;
  }
  return facts;
}
