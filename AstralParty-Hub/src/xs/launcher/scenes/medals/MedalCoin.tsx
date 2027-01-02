import { type RefObject, useEffect, useLayoutEffect, useRef } from 'react';
import type { Medal } from './books';
import { coinSide } from './coin';
import { putCoin, putLocked } from './draw';
import { HOP_MERGED, hopPose, type Move, rockPose, rockTurn, standAt } from './parade';

/** 一格想要 wish 个像素宽，取整到屏幕上的点，每一格才一样宽。dot 是一个点有多宽。 */
export const cellOf = (wish: number, dot: number) => Math.max(1, Math.floor(wish / dot + 0.01)) * dot;

/** 把 page 里的奖章挪到屏幕上整个的点上。停在半个点上时，会有一格比别的宽，或者窄。 */
export function alignCoins(page: HTMLElement, dot: number) {
  // 挪的是外面那一层：新拿到的自己正在滚，量不准。用 left 和 top，用 transform 会画到半个点上。
  const faces = [...page.querySelectorAll<HTMLElement>('.xs-medal-coin')].flatMap((coin) => (coin.parentElement ? [{ face: coin.parentElement, wide: parseFloat(coin.style.width) }] : []));
  for (const { face } of faces) Object.assign(face.style, { left: '', top: '' });
  // 刚换到这一页时，整页正往上滑，还差的这一段不算。
  const slides = new DOMMatrix(getComputedStyle(page).transform).f;
  const off = (at: number) => (Math.round(at / dot) - at / dot) * dot;
  const moves = faces.map(({ face, wide }) => {
    const { left, width, bottom } = face.getBoundingClientRect();
    return { left: `${off(left + (width - wide) / 2)}px`, top: `${off(bottom - slides)}px` };
  });
  faces.forEach(({ face }, i) => Object.assign(face.style, moves[i]));
}

/** 把画布上的奖章摆成某个姿势。歪、跳、压扁只挪动整张图，转身和扫光才重画格子；和上一次一样的不重写。 */
function poser(box: HTMLCanvasElement, medal: Medal) {
  let [drawn, moved] = ['', ''];
  return (move: Move = {}) => {
    const { spin = 0, sheen, tilt, up, squash } = move;
    const draws = `${spin} ${sheen}`;
    if (draws !== drawn) putCoin(box, medal, { spin, sheen });
    drawn = draws;
    let moves = '';
    // 站着不动时不留 transform，格子才对得齐屏幕上的点。
    if (tilt || up || squash) {
      const { x, y, wide, high } = standAt(move, box.width);
      moves = `translate(${(x / box.width) * 100}%, ${(y / box.width) * 100}%) rotate(${tilt ?? 0}rad) scale(${wide}, ${high})`;
    }
    if (moves !== moved) box.style.transform = moves;
    moved = moves;
  };
}

/** 每一帧叫一次 step，t 从 from 走起，毫秒。卡住了最多算 100 毫秒；窗口藏起来就停掉帧循环并回到 0，等看得见了再走。返回的是停下。 */
function play(step: (t: number) => void, from: number) {
  let t = from;
  let last: number | undefined;
  let frame = 0;
  const next = (now: number) => {
    frame = 0;
    if (document.hidden) return;
    t += Math.min(100, now - (last ?? now));
    last = now;
    step(t);
    frame = requestAnimationFrame(next);
  };
  const kick = () => {
    if (!document.hidden && !frame) frame = requestAnimationFrame(next);
  };
  kick();
  const hide = () => {
    if (document.hidden) {
      cancelAnimationFrame(frame);
      frame = 0;
      [t, last] = [0, undefined];
      step(t);
    } else {
      kick();
    }
  };
  document.addEventListener('visibilitychange', hide);
  return () => {
    cancelAnimationFrame(frame);
    frame = 0;
    document.removeEventListener('visibilitychange', hide);
  };
}

/** 架子上拿到了的，轮到它晃时从这里找，t 是走了多久。没有 t 就站好。 */
export type Coins = Map<string, (t?: number) => void>;

/** 架子上的一枚，平时站着不动。没有 medal 的是空位子；cell 是一格几个像素。 */
export function ShelfCoin({ medal, lit = false, cell, coins }: { medal?: Medal; lit?: boolean; cell: number; coins?: RefObject<Coins> }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const side = coinSide(medal?.art);
  useLayoutEffect(() => {
    const box = canvas.current;
    if (!box) return undefined;
    if (!medal || !lit) {
      putLocked(box, medal);
      return undefined;
    }
    const pose = poser(box, medal);
    pose();
    const all = coins?.current;
    all?.set(medal.id, (t = 0) => pose(rockPose(t, side)));
    return () => {
      all?.delete(medal.id);
      box.style.transform = '';
    };
  }, [medal, lit, side, coins]);
  return <canvas ref={canvas} className="xs-medal-coin" data-coin={medal?.id} width={side} height={side} style={{ width: side * cell, height: side * cell }} aria-hidden="true" />;
}

/** 右边大的一枚，拿到了就隔一会儿跳一次。still 是不许动，merging 是正在合成它，先换成剪影。 */
export function LiveCoin({ medal, lit, still, merging, cell }: { medal: Medal; lit: boolean; still: boolean; merging: boolean; cell: number }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const from = useRef(0);
  const side = coinSide(medal.art);
  useLayoutEffect(() => {
    const box = canvas.current;
    if (!box) return undefined;
    if (merging) from.current = HOP_MERGED;
    if (!lit || merging) {
      putLocked(box, medal);
      return undefined;
    }
    const pose = poser(box, medal);
    pose();
    if (still) return undefined;
    const stop = play((t) => pose(hopPose(t, side)), from.current);
    return () => {
      stop();
      box.style.transform = '';
    };
  }, [medal, lit, still, merging, side]);
  return <canvas ref={canvas} className="xs-medal-coin" width={side} height={side} style={{ width: side * cell, height: side * cell }} aria-hidden="true" />;
}

/** 新拿到的先滚下来，等它站好了再开始，毫秒。 */
const DROPS = 600;

/** 架子上拿到了的奖章，一枚接一枚地晃。 */
export function useTurns(coins: RefObject<Coins>, off: boolean) {
  useEffect(() => {
    if (off) return undefined;
    const all = coins.current;
    let last: string | undefined;
    const stop = play((t) => {
      if (t < 0) return;
      const ids = [...all.keys()];
      const id = ids[rockTurn(t, ids.length)];
      if (last && last !== id) all.get(last)?.();
      last = id;
      if (id) all.get(id)?.(t);
    }, -DROPS);
    return () => {
      stop();
      // 正晃到一半时被要求别动，也要站好。
      if (last) all.get(last)?.();
    };
  }, [coins, off]);
}
