import { useCallback, useEffect, useRef, useState } from 'react';
import { readStats, statsQuery } from '../../../pages/workshop-atelier/statsRequests';
import { webApiBaseUrl } from '../../../shared/runtime';
import type { Wire } from './address';
import { troubleOf, type Trouble } from './trouble';
import type { Stats } from './types';

/** 读到的一份，和它说的是哪些条件下的对局。两样总是一起用，数字才不会安到别的条件头上。 */
export interface Read {
  wire: Wire;
  stats: Stats;
  /** 什么时候读到的，毫秒。 */
  at: number;
}

/** 放了这么久的，先画旧的，同时再读一份。 */
const FRESH = 120_000;
const MOST = 8;
/** 看过的几份。换格、看完一个角色再回来，都不用再等。 */
const kept = new Map<string, Read>();

function keep(key: string, read: Read) {
  kept.delete(key);
  kept.set(key, read);
  for (const old of kept.keys()) {
    if (kept.size <= MOST) break;
    kept.delete(old);
  }
}

const isFresh = (read: Read | undefined) => read !== undefined && Date.now() - read.at < FRESH;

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
  const key = `${webApiBaseUrl()}/api/stats/matches?${statsQuery(wire)}`;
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
    if (!refresh && isFresh(kept.get(key))) {
      setState({ key, busy: false, trouble: null });
      return undefined;
    }
    // 重试的时候还写着刚才的原因：那个按钮留在原处，改说“正在重试”。
    setState((before) => ({ key, busy: true, trouble: refresh && before.key === key ? before.trouble : null }));
    const stop = new AbortController();
    const timer = window.setTimeout(() => {
      readStats<Stats>(key, stop.signal, refresh).then(
        (stats) => {
          if (stop.signal.aborted) return;
          keep(key, { wire, stats, at: Date.now() });
          setState({ key, busy: false, trouble: null });
        },
        (error: unknown) => {
          if (!stop.signal.aborted) setState({ key, busy: false, trouble: troubleOf(error) });
        },
      );
    }, quick ? PAUSE : 0);
    return () => {
      window.clearTimeout(timer);
      stop.abort();
    };
    // key 就是照着 wire 写的。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, turn]);

  // 刚换了条件、上面还没有跑到的那一刻，state 说的是上一份。
  const now = kept.get(key);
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
