import { useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import type { ReplayMoment } from '../../pages/player/replay/replayMoments';
import type { ReplayStep } from '../../shared/webCloudClient';
import { useCast } from './cast';
import { Face } from './Face';
import type { ReplayFocus } from './focus.ts';
import type { Sayer } from './say.ts';

/**
 * 进度分两行：上面一轮一格，下面是这一轮的每一步。两行都可以按住左右拖。
 * 整局几百步放在一根滑杆上，拖一点就过去好几步；分成两行，想看哪一步就停在哪一步。
 */
export function Track({
  steps, rounds, starts, moments, stepIndex, focus, say, onSelect,
}: {
  steps: readonly ReplayStep[];
  rounds: readonly number[];
  starts: ReadonlyMap<number, number>;
  moments: readonly ReplayMoment[];
  stepIndex: number;
  focus: ReplayFocus | null;
  say: Sayer;
  onSelect: (position: number | undefined) => void;
}) {
  const cast = useCast();
  const { round } = steps[stepIndex];
  const strip = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(600);
  useLayoutEffect(() => {
    const box = strip.current;
    if (!box) return;
    const measure = () => setWidth(box.clientWidth);
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(box);
    return () => observer.disconnect();
  }, []);

  const marked = useMemo(() => {
    const found = new Map<number, string[]>();
    for (const one of moments) found.set(one.round, [...(found.get(one.round) ?? []), one.title]);
    return found;
  }, [moments]);

  const first = starts.get(round) ?? 0;
  const next = rounds[rounds.indexOf(round) + 1];
  const end = (next === undefined ? steps.length : starts.get(next)!) - 1;
  const count = end - first + 1;
  const spanned = focus && ([steps[focus.start].round, steps[focus.end].round] as const);

  /** 每个人这一轮从哪一步开始行动，把小人放在那里。挤在一起时后面的不放。 */
  const turns = useMemo(() => {
    const each = width / count;
    const list: { at: number; pid: string }[] = [];
    let last = '';
    let drawn = -Infinity;
    for (let at = first; at <= end; at += 1) {
      const pid = steps[at].actorPid;
      if (!pid || pid === last) continue;
      last = pid;
      if ((at - drawn) * each < 26) continue;
      drawn = at;
      list.push({ at, pid });
    }
    return list;
  }, [steps, first, end, count, width]);

  /** 手指按下的地方。还不知道是要左右拖，还是要上下滚动页面，先不动。 */
  const press = useRef<{ x: number; y: number } | null>(null);
  const pointing = (to: (part: number) => void) => ({
    onPointerDown(event: PointerEvent<HTMLElement>) {
      if (event.button || !event.isPrimary) return;
      if (event.pointerType === 'touch') {
        press.current = { x: event.clientX, y: event.clientY };
        return;
      }
      event.currentTarget.setPointerCapture(event.pointerId);
      move(event, to);
    },
    onPointerMove(event: PointerEvent<HTMLElement>) {
      if (!event.isPrimary) return;
      if (press.current) {
        const across = Math.abs(event.clientX - press.current.x);
        if (across < 8 || across <= Math.abs(event.clientY - press.current.y)) return;
        press.current = null;
        event.currentTarget.setPointerCapture(event.pointerId);
      }
      if (event.currentTarget.hasPointerCapture(event.pointerId)) move(event, to);
    },
    onPointerUp(event: PointerEvent<HTMLElement>) {
      // 没有拖，就是点了一下。
      if (press.current && event.isPrimary) move(event, to);
      press.current = null;
    },
    onPointerCancel() {
      press.current = null;
    },
  });
  const move = (event: PointerEvent<HTMLElement>, to: (part: number) => void) => {
    const box = event.currentTarget.getBoundingClientRect();
    to(Math.max(0, Math.min(0.9999, (event.clientX - box.left) / box.width)));
  };
  const toRound = (part: number) => {
    const to = rounds[Math.floor(part * rounds.length)];
    if (to !== round) onSelect(starts.get(to));
  };
  const toStep = (part: number) => {
    const to = first + Math.floor(part * count);
    if (to !== stepIndex) onSelect(to);
  };
  const keys = (small: (by: number) => number | undefined) => (event: KeyboardEvent<HTMLElement>) => {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const to = { ArrowRight: small(1), ArrowUp: small(1), ArrowLeft: small(-1), ArrowDown: small(-1), Home: 0, End: steps.length - 1 }[event.key];
    if (to === undefined) return;
    event.preventDefault();
    event.stopPropagation();
    onSelect(to);
  };

  return (
    <div className="xs-replay-track">
      <div
        className="xs-replay-rounds"
        role="slider"
        tabIndex={0}
        aria-label="第几轮"
        aria-valuemin={rounds[0]}
        aria-valuemax={rounds[rounds.length - 1]}
        aria-valuenow={round}
        aria-valuetext={round ? `第 ${round} 轮` : '开局'}
        data-many={rounds.length > 18 || undefined}
        onKeyDown={keys((by) => starts.get(rounds[rounds.indexOf(round) + by]))}
        {...pointing(toRound)}
      >
        {rounds.map((one) => (
          <span
            key={one}
            title={`${one ? `第 ${one} 轮` : '开局'}${marked.has(one) ? `，名场面：${marked.get(one)!.join('、')}` : ''}`}
            data-on={one === round || undefined}
            data-in={(spanned && one >= spanned[0] && one <= spanned[1]) || undefined}
            data-marked={marked.has(one) || undefined}
            data-five={one % 5 === 0 || undefined}
          >
            {one || '始'}
          </span>
        ))}
      </div>
      <div
        className="xs-replay-ticks"
        ref={strip}
        role="slider"
        tabIndex={0}
        aria-label="第几步"
        aria-valuemin={1}
        aria-valuemax={steps.length}
        aria-valuenow={stepIndex + 1}
        aria-valuetext={`第 ${stepIndex + 1} 步，${say.title(steps[stepIndex])}`}
        onKeyDown={keys((by) => Math.max(0, Math.min(steps.length - 1, stepIndex + by)))}
        {...pointing(toStep)}
      >
        {turns.map(({ at, pid }) => (
          <span key={at} className="xs-replay-turn" style={{ left: `${((at - first) / count) * 100}%` }}>
            <Face of={cast(pid)} />
          </span>
        ))}
        <span className="xs-replay-tick-row" aria-hidden="true">
          {Array.from({ length: count }, (_, i) => {
            const at = first + i;
            return (
              <i
                key={at}
                title={say.title(steps[at])}
                data-is={at === stepIndex ? 'on' : at < stepIndex ? 'done' : undefined}
                data-in={(focus && at >= focus.start && at <= focus.end) || undefined}
                data-key={focus?.keys.includes(at) || undefined}
              />
            );
          })}
        </span>
      </div>
    </div>
  );
}
