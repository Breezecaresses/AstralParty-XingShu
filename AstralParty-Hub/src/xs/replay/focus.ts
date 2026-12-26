import type { ReplayAnalysisReport, ReplayStep } from '../../shared/webCloudClient.ts';
import { momentParticipants, type ReplayMoment } from '../../pages/player/replay/replayMoments.ts';
import { analyzeReplayTransfers } from '../../pages/player/replay/replayTransfers.ts';
import { withNames } from './names.ts';
import { plain, withoutSeats } from './stepText.ts';

/**
 * 从别处跳到“一步一步看”时带过来的一段：标题、从第几步到第几步、其中哪几步是关键。
 * 回放里的名场面、转账、筹码只记了一个位置，这里把它扩成看得懂的一段。
 */
export interface ReplayFocus {
  title: string;
  detail?: string;
  /** 这一段的第一步和最后一步，都是 steps 里的下标，两头都算。 */
  start: number;
  end: number;
  /** 这一段里最要紧的那几步。按整轮统计的没有。 */
  keys: number[];
  /** 这一段正好是一整轮时，是第几轮。 */
  round?: number;
}

/** “对局开始”和“第 N 轮开始”，不属于谁的回合。 */
const ROUND_STARTS = new Set(['round', 'init']);
const TURN_STARTS = new Set(['turn', ...ROUND_STARTS]);

/** 某一步所在的那个回合：从上一个“某人开始行动”到下一个之前。回放里没有这种标记时就是整轮。 */
function turnAround(steps: readonly ReplayStep[], position: number): [number, number] {
  const round = steps[position].round;
  let start = position;
  while (start > 0 && steps[start - 1].round === round && !TURN_STARTS.has(steps[start].kind)) start--;
  if (ROUND_STARTS.has(steps[start].kind) && start < position) start++;
  let end = position;
  while (end + 1 < steps.length && steps[end + 1].round === round && !TURN_STARTS.has(steps[end + 1].kind)) end++;
  return [start, end];
}

function wholeRound(steps: readonly ReplayStep[], position: number): [number, number] {
  const round = steps[position].round;
  let start = position;
  while (start > 0 && steps[start - 1].round === round) start--;
  let end = position;
  while (end + 1 < steps.length && steps[end + 1].round === round) end++;
  return [start, end];
}

/**
 * @param precise 位置是精确到某一步（true），还是只知道在哪一轮（false）
 * @param more    同一件事里的其他关键步，比如连着几笔代付
 */
export function focusAround(
  steps: readonly ReplayStep[],
  position: number,
  precise: boolean,
  title: string,
  detail?: string,
  more: readonly number[] = [],
): ReplayFocus | null {
  if (!steps.length) return null;
  const at = Math.max(0, Math.min(steps.length - 1, position));
  if (!precise) {
    const [start, end] = wholeRound(steps, at);
    return { title, detail, start, end, keys: [], round: steps[at].round };
  }
  const keys = [...new Set([at, ...more.filter((value) => value >= 0 && value < steps.length)])].sort((a, b) => a - b);
  const start = turnAround(steps, keys[0])[0];
  const end = turnAround(steps, keys[keys.length - 1])[1];
  return { title, detail, start, end, keys };
}

/** “第 4 轮整轮，第 40 到 52 步”这样的说法。标题已经写了是第几轮的，只说“整轮”。 */
export function focusRange(focus: ReplayFocus) {
  const steps = focus.start === focus.end ? `第 ${focus.start + 1} 步` : `第 ${focus.start + 1} 到 ${focus.end + 1} 步，共 ${focus.end - focus.start + 1} 步`;
  if (focus.round == null) return steps;
  const round = `第 ${focus.round} 轮`;
  return `${focus.title === round ? '' : round}整轮，${steps}`;
}

/** 一个名场面对应的那一段。连着几笔代付的“升星支援”，把每一笔都标成关键步。 */
export function momentFocus(report: ReplayAnalysisReport, moment: ReplayMoment): ReplayFocus | null {
  const who = momentParticipants(moment, report.players);
  const what = withoutSeats(moment.detail);
  const detail = plain(withNames((moment.breakdown ? [what, who] : [who, what]).filter(Boolean).join('，'), report.players));
  const more: number[] = [];
  if (moment.funding) {
    const funding = analyzeReplayTransfers(report).best?.funding;
    for (const { play } of funding?.items.values() ?? []) {
      if (play.target.precision === 'step') more.push(play.target.position);
    }
  }
  return focusAround(report.steps, moment.stepIndex, moment.precision === 'step', moment.title, detail, more);
}
