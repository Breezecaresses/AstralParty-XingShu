import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { useZh } from '../shell';
import { whyNot } from '../whyNot';
import { forgetDesks } from './desk';

/** 看过的几份。退回来时一开始就在，页面和离开时一样高，才停得回原处；读到新的再换上。 */
const seen = new Map<string, unknown>();
const MOST = 30;
let owner = '';

/** 这里面有别人的邮箱、谁举报了谁：不是同一次登录的，全部忘掉。 */
export function keepFor(who: string) {
  if (owner !== who) {
    seen.clear();
    forgetDesks();
  }
  owner = who;
}

const kindOf = (key: string) => key.split('|')[0];
/** 画面上开着的几份清单。处理一件的请求没回来就换过一格的，新开的这一份也要跟着重新读。 */
const readers = new Set<(kind: string, from: object) => void>();

export interface Reading<T> {
  data?: T;
  /** data 说的不是现在问的这一份：换了筛选、翻了页，新的还没有读到。 */
  old: boolean;
  busy: boolean;
  trouble: string;
  /** 什么时候读到的，毫秒。 */
  at: number;
  again: () => void;
  /** 处理完一件，直接改画着的这一份。同一类里别的筛选看过的都不算数了。 */
  change: (next: (data: T) => T) => void;
}

/**
 * 读一份清单。key 是问的什么，第一个 | 前面是哪一类；空的就先不读。round 变了就重新读一次。
 * 只认最后一次读取的结果：点得快、换了筛选，晚到的都不要。读的途中又处理了一件的，读到的可能还是原来的样子，再读一次，直到途中没有动过。
 */
export function useRead<T>(key: string, job: () => Promise<T>, round = 0): Reading<T> {
  const zh = useZh();
  const [shown, setShown] = useState<{ key: string; data: T; at: number } | null>(() => (key && seen.has(key) ? (seen.get(key) as { key: string; data: T; at: number }) : null));
  const [state, setState] = useState({ key, busy: Boolean(key), trouble: '' });
  const turn = useRef(0);
  const edits = useRef(0);
  const latest = useRef({ key, job, shown });
  useLayoutEffect(() => {
    latest.current = { key, job, shown };
  });

  const load = useCallback(async () => {
    const { key: asked, job: read } = latest.current;
    turn.current += 1;
    const mine = turn.current;
    if (!asked) return;
    // 重试的时候还写着刚才的原因：那个按钮留在原处，改说“正在读取”。
    setState((last) => ({ key: asked, busy: true, trouble: last.key === asked ? last.trouble : '' }));
    try {
      let before: number;
      let data: T;
      do {
        before = edits.current;
        data = await read();
      } while (before !== edits.current && mine === turn.current);
      if (mine !== turn.current) return;
      const next = { key: asked, data, at: Date.now() };
      seen.delete(asked);
      seen.set(asked, next);
      for (const old of seen.keys()) {
        if (seen.size <= MOST) break;
        seen.delete(old);
      }
      setShown(next);
      setState({ key: asked, busy: false, trouble: '' });
    } catch (reason) {
      if (mine === turn.current) setState({ key: asked, busy: false, trouble: whyNot(reason, zh, zh ? '没有读到，请重试。' : 'This did not load. Please try again.', { keep: true }) });
    }
  }, [zh]);

  useEffect(() => {
    const old = seen.get(key) as { key: string; data: T; at: number } | undefined;
    if (old) setShown(old);
    void load();
    return () => {
      turn.current += 1;
    };
    // 语言换了不用重新读。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, round]);

  useEffect(() => {
    const hear = (kind: string, from: object) => {
      if (from !== edits && kind === kindOf(latest.current.key)) void load();
    };
    readers.add(hear);
    return () => {
      readers.delete(hear);
    };
  }, [load]);

  const change = useCallback((next: (data: T) => T) => {
    const now = latest.current.shown;
    edits.current += 1;
    if (!now) return;
    const kind = kindOf(now.key);
    for (const old of [...seen.keys()]) if (kindOf(old) === kind) seen.delete(old);
    for (const hear of readers) hear(kind, edits);
    const fresh = { ...now, data: next(now.data) };
    seen.set(now.key, fresh);
    latest.current = { ...latest.current, shown: fresh };
    setShown(fresh);
  }, []);

  const mine = state.key === key ? state : { busy: Boolean(key), trouble: '' };
  const drawn = key ? shown : null;
  return { data: drawn?.data, old: drawn !== null && drawn.key !== key, busy: mine.busy, trouble: mine.trouble, at: drawn?.at ?? 0, again: load, change };
}
