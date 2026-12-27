import { useCallback, useEffect, useRef, useState } from 'react';
import type { Wire } from './address';
import { isFresh, keptStats, statsKey, watchStats, type Read } from './prefetch';
import type { Trouble } from './trouble';
import type { Stats } from './types';

export type { Read } from './prefetch';

/** 连着换条件的，等停下来再问服务器：合着的下拉框按住方向键，会一项一项地换过去。 */
const SOON = 800;
const PAUSE = 400;

export interface Found {
  /** 画哪一份。还没有读到的，先给同一处上一份。 */
  read?: Read;
  /** read 说的不是现在的条件。 */
  old: boolean;
  busy: boolean;
  trouble: Trouble | null;
  /** 重试、刷新：越过存着的，重新问一次。 */
  again: () => void;
  /** 地图和月份有哪些。换条件的时候也要有，用最近读到的一份。 */
  known?: Stats;
}

/** 读一份统计。spot 是现在看的是哪一处：换了地方就不留上一份，那边的数字和这边对不上。 */
export function useStats(wire: Wire, spot: string): Found {
  const key = statsKey(wire);
  const [state, setState] = useState<{ key: string; busy: boolean; trouble: Trouble | null }>({ key: '', busy: true, trouble: null });
  const [turn, setTurn] = useState(0);
  /** 自己点了重试或刷新。 */
  const asked = useRef(false);
  const last = useRef({ key: '', at: 0 });

  useEffect(() => {
    const refresh = asked.current;
    asked.current = false;
    const quick = last.current.key !== key && Date.now() - last.current.at < SOON;
    last.current = { key, at: Date.now() };
    return watchStats({ key, wire, refresh, delay: quick ? PAUSE : 0 }, (busy, trouble) => {
      // 重试的时候还写着刚才的原因：那个按钮留在原处，改说“正在重试”。
      setState((before) => ({ key, busy, trouble: busy && refresh && before.key === key ? before.trouble : trouble }));
    });
    // key 就是照着 wire 写的。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, turn]);

  // 刚换了条件、上面还没有跑到的那一刻，state 说的是上一份。
  const now = keptStats(key);
  const mine = state.key === key ? state : { busy: !isFresh(now), trouble: null };
  const shown = useRef<{ spot: string; read: Read }>(undefined);
  if (now) shown.current = { spot, read: now };
  const before = shown.current?.spot === spot ? shown.current.read : undefined;
  const read = now ?? (mine.trouble ? undefined : before);
  const again = useCallback(() => {
    asked.current = true;
    setTurn((n) => n + 1);
  }, []);
  return { read, old: read !== now, busy: mine.busy, trouble: mine.trouble, again, known: now?.stats ?? shown.current?.read.stats };
}
