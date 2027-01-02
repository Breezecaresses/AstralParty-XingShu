import { useCallback, useEffect, useRef, useState } from 'react';
import { platformSessionGeneration, usePlatformAccount } from '../../shared/platformAccountClient';
import { useZh } from '../web/shell';
import { whyNot } from '../web/whyNot';
import { fits, freshItem, hasNews, pagesOf, whoOf, type Told } from './facts';
import type { MineBook, MineRow } from './useMine';

/** 列着的一条。自己写的、最新进度没有读到的，item 是空的，只有本机记着的标题：手上的旧了也算没有读到。 */
export interface ItemRow<T extends Told> {
  id: string;
  item: T | null;
  own?: MineRow<T>;
}

/** 按哪一步看。mine 是自己写的。 */
export type Look<T extends Told> = 'all' | 'mine' | T['status'];

/** 服务器给的一页。 */
interface Listed<T> {
  items: T[];
  total: number;
  pageSize: number;
  counts: Record<string, number>;
}

/**
 * 反馈和许愿的清单里一样的部分：读、按进度看、搜索、翻页、投票、删除、自己写过的。
 * read 按条件读一页，条件变了它也要跟着变。each 把一处改动用到清单里的每一条上，清单里不止一处放着条目的要自己写。
 */
export function useItems<T extends Told, L extends Listed<T>>({ book, read, vote, remove, each, early = false, startMine = false, lost }: {
  book: MineBook<T>;
  read: (options: { status: 'all' | T['status']; q: string; page: number }) => Promise<L>;
  vote: (id: string) => Promise<{ upvotes: number; viewerVoted: boolean }>;
  remove: (id: string) => Promise<unknown>;
  each?: (list: L, change: (item: T) => T) => L;
  /** 不等账号读完就去读清单。清单里有只给管理员看的内容时不要用。 */
  early?: boolean;
  /** 一打开就看自己写的。 */
  startMine?: boolean;
  /** 清单没有读到时怎么说。 */
  lost: string;
}) {
  const zh = useZh();
  const account = usePlatformAccount();
  const { loaded } = account;
  /** 第几次登录。换一次就变，账号没有读到时也分得清是不是同一个人。 */
  const login = platformSessionGeneration();

  /** read 是刚读到时的样子，投票、处理以后改的是 list。 */
  const [shown, setShown] = useState<{ login: number; list: L; read: readonly T[] } | null>(null);
  // 退出登录、换了账号以后，上一个人看到的不再画着：管理员看到的带着联系方式。
  const fresh = shown?.login === login ? shown : null;
  const data = fresh?.list ?? null;
  const [status, setStatus] = useState<'all' | T['status']>('all');
  const [q, setQ] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  /** 出了什么问题。at 是清单没有读到，还是投票、删除没有成功。 */
  const [trouble, setTrouble] = useState<{ at: 'load' | 'act'; text: string } | null>(null);
  const [busyIds, setBusyIds] = useState<readonly string[]>([]);
  const [onlyMine, setOnlyMine] = useState(startMine);
  const [reloadTick, setReloadTick] = useState(0);
  const reqSeq = useRef(0);

  const load = useCallback(async () => {
    const seq = ++reqSeq.current;
    setLoading(true);
    setTrouble(null);
    try {
      const list = await read({ status, q, page });
      if (seq !== reqSeq.current) return;
      setShown({ login, list, read: list.items });
    } catch (err) {
      if (seq !== reqSeq.current) return;
      setTrouble({ at: 'load', text: whyNot(err, zh, lost) });
    } finally {
      if (seq === reqSeq.current) setLoading(false);
    }
  }, [read, status, q, page, zh, login, lost]);

  useEffect(() => {
    if (!loaded && !early) return undefined;
    const timer = window.setTimeout(() => void load(), q ? 220 : 0);
    return () => window.clearTimeout(timer);
  }, [load, loaded, early, q, reloadTick]);

  const failed = !data && Boolean(trouble);
  const mine = book.useMine(whoOf(account), account.user?.uid ?? null, login, fresh?.read, failed);
  const showMine = onlyMine && mine.rows.length > 0;
  const rows: ItemRow<T>[] = showMine
    ? mine.rows.map((own) => ({ id: own.mine.id, item: own.item, own }))
    : (data?.items ?? []).map((item) => {
      const own = mine.rows.find((one) => one.mine.id === item.id);
      return { id: item.id, item: own ? freshItem(own.mine, item, own.item) : item, own };
    });

  /** 换一步看。正在看的再点一下就退出来。 */
  const look = (next: Look<T>) => {
    const again = next === 'mine' ? showMine : !showMine && status === next;
    setOnlyMine(next === 'mine' && !again);
    if (next === 'mine') return;
    setStatus(again ? 'all' : next);
    setPage(1);
  };

  /** 换了筛选的条件，从第一页看起。 */
  const fromFirst = <V,>(set: (next: V) => void) => (next: V) => {
    set(next);
    setPage(1);
  };

  /** 同一条可能在清单里，也在自己写的里，一起改。 */
  const patch = (id: string, next: Partial<T>) => {
    const change = (item: T) => (item.id === id ? { ...item, ...next } : item);
    setShown((cur) => cur && { ...cur, list: each ? each(cur.list, change) : { ...cur.list, items: cur.list.items.map(change) } });
    mine.patch(id, next);
  };

  const markBusy = (id: string, on: boolean) =>
    setBusyIds((cur) => (on ? (cur.includes(id) ? cur : [...cur, id]) : cur.filter((x) => x !== id)));

  /** 做成了返回 true；没有成功的原因写在 trouble 里。 */
  const act = async (id: string, job: () => Promise<void>, otherwise: string) => {
    if (busyIds.includes(id)) return false;
    markBusy(id, true);
    try {
      await job();
      return true;
    } catch (err) {
      setTrouble({ at: 'act', text: whyNot(err, zh, otherwise) });
      return false;
    } finally {
      markBusy(id, false);
    }
  };

  return {
    data,
    rows,
    mine: {
      ...mine,
      again: (id: string) => {
        mine.again(id);
        // 清单也没有读到的，先读清单，读到了才去问剩下的。
        if (failed) void load();
      },
    },
    mineNews: mine.rows.some((row) => hasNews(row.mine)),
    showMine,
    status,
    look,
    q,
    setQ: fromFirst(setQ),
    page,
    setPage,
    pages: data ? pagesOf(data.total, data.pageSize) : 1,
    loading,
    trouble,
    load,
    patch,
    fromFirst,
    isBusy: (id: string) => busyIds.includes(id),
    /** also：这一条已经不在清单里、还单独画着时，让画着它的地方也换上。 */
    vote: (item: T, also?: (next: Partial<T>) => void) =>
      act(item.id, async () => {
        const { upvotes, viewerVoted } = await vote(item.id);
        const next = { upvotes, viewerVoted } as Partial<T>;
        patch(item.id, next);
        also?.(next);
      }, zh ? '操作失败，请稍后重试。' : 'Vote failed.'),
    remove: (item: T) =>
      act(item.id, async () => {
        await remove(item.id);
        mine.forget(item.id);
        await load();
      }, zh ? '删除失败，请稍后重试。' : 'Delete failed.'),
    /** 刚写好一条：回到全部，让它出现在最前面。 */
    sent: () => {
      setOnlyMine(false);
      setStatus('all');
      setPage(1);
      setReloadTick((tick) => tick + 1);
    },
  };
}

/** reading 是正在看的那一条：自己写的、有新进展、最新的完整内容已经画出来了，过 wait 毫秒就算看过。 */
export function useSeen<T extends Told>(reading: ItemRow<T> | undefined, see: (item: T) => void, wait: number) {
  const { item, own } = reading ?? {};
  const unread = item && own && hasNews(own.mine) && fits(item, own.mine) ? item : null;
  const now = useRef({ see, unread });
  useEffect(() => {
    now.current = { see, unread };
  });
  // 看着的时候又来了新回复，从头算起。
  const which = unread ? `${unread.id} ${unread.status} ${unread.repliedAt}` : '';
  useEffect(() => {
    if (!which) return undefined;
    const timer = window.setTimeout(() => {
      if (now.current.unread) now.current.see(now.current.unread);
    }, wait);
    return () => window.clearTimeout(timer);
  }, [which, wait]);
}

/** showing 是正画着的那一条：已经了结、没有去问过的，画着 wait 毫秒以后才去读全文。一扫而过的不读。 */
export function useFull<T extends Told>(showing: ItemRow<T> | undefined, want: (id: string) => void, wait: number) {
  const id = showing && !showing.item && showing.own?.lost === 'later' ? showing.id : '';
  useEffect(() => {
    if (!id) return undefined;
    const timer = window.setTimeout(() => want(id), wait);
    return () => window.clearTimeout(timer);
  }, [id, want, wait]);
}
