import { useCallback, useLayoutEffect, useRef, type RefObject } from 'react';
import { BallLive, type BallWant } from './paint';

/** 等着的时候隔多久跳一下。 */
const HOP_MS = 950;
/** 定时器最久等这么久，再长的也分几次等。 */
const LONGEST_MS = 60_000;

export interface Moment {
  want: BallWant;
  /** 一格几个实际的点。 */
  part: number;
  /** 球的左上角，按 CSS 像素。 */
  x: number;
  y: number;
  /** 在叫人：一直隔一会儿跳一下。 */
  calls?: boolean;
}

/**
 * 在 host 里放一个会动的球。look 每一步问一次现在的情况；on 是假的时候什么都不做。
 * 没有动作时不画也不算，到了该自己动一下的时候再醒。情况变了要叫一声返回的 wake。
 */
export function useLiveBall(host: RefObject<HTMLElement | null>, on: boolean, look: (now: number) => Moment | null): () => void {
  const latest = useRef(look);
  useLayoutEffect(() => {
    latest.current = look;
  });
  const run = useRef<(() => void) | null>(null);
  useLayoutEffect(() => {
    if (!on || !host.current) return;
    const ball = new BallLive(host.current);
    let frame = 0;
    let timer = 0;
    let hopAt = 0;
    const step = () => {
      cancelAnimationFrame(frame);
      clearTimeout(timer);
      const now = performance.now();
      const moment = latest.current(now);
      if (!moment) return;
      if (moment.calls && now >= hopAt) {
        ball.hop(now);
        hopAt = now + HOP_MS;
      }
      ball.step(now, moment.want, moment.part, moment.x, moment.y);
      const rest = Math.min(ball.quietFor(now), moment.calls ? hopAt - now : Infinity);
      if (rest <= 0) frame = requestAnimationFrame(step);
      else if (rest < Infinity) timer = window.setTimeout(step, Math.min(rest, LONGEST_MS));
    };
    run.current = step;
    // 露出来的那一刻就要有东西，不等下一帧。
    step();
    return () => {
      run.current = null;
      cancelAnimationFrame(frame);
      clearTimeout(timer);
      ball.destroy();
    };
  }, [host, on]);
  return useCallback(() => run.current?.(), []);
}
