import { useCallback, useEffect, useRef, useState } from 'react';
import {
  deletePluginFeedback,
  fetchPluginFeedback,
  platformSessionGeneration,
  togglePluginFeedbackVote,
  usePlatformAccount,
  type PluginFeedbackItem,
  type PluginFeedbackKind,
  type PluginFeedbackListResponse,
  type PluginFeedbackPlatform,
  type PluginFeedbackStatus,
} from '../../shared/platformAccountClient';
import { useZh } from '../web/shell';
import { whyNot } from '../web/whyNot';
import { fits, freshItem, hasNews, pagesOf, whoOf } from './facts';
import { useMine, type MineRow } from './useMine';

const PAGE_SIZE = 15;

/** 列着的一条。自己写的、最新进度没有读到的，item 是空的，只有本机记着的标题：手上的旧了也算没有读到。 */
export interface FeedbackRow {
  id: string;
  item: PluginFeedbackItem | null;
  own?: MineRow;
}

/** 按哪一步看。mine 是“我提交的”。 */
export type Look = 'all' | 'mine' | PluginFeedbackStatus;

/**
 * 问题反馈的清单：读、筛、翻页、投票、删除、自己写过的，网页和启动器共用。
 * 怎么画、点了以后显示在哪，由两边自己定。startMod 是一打开就按它筛的模组。
 */
export function useFeedbackBoard(startMod = '') {
  const zh = useZh();
  const account = usePlatformAccount();
  const { loaded } = account;
  /** 第几次登录。换一次就变，账号没有读到时也分得清是不是同一个人。 */
  const login = platformSessionGeneration();

  /** read 是刚读到时的样子，投票、处理以后改的是 list。 */
  const [shown, setShown] = useState<{ login: number; list: PluginFeedbackListResponse; read: readonly PluginFeedbackItem[] } | null>(null);
  // 退出登录、换了账号以后，上一个人看到的不再画着：管理员看到的带着联系方式。
  const fresh = shown?.login === login ? shown : null;
  const data = fresh?.list ?? null;
  const [status, setStatus] = useState<'all' | PluginFeedbackStatus>('all');
  const [kind, setKind] = useState<'all' | PluginFeedbackKind>('all');
  const [platform, setPlatform] = useState<'all' | PluginFeedbackPlatform>('all');
  const [modFilter, setModFilter] = useState(startMod);
  const [q, setQ] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  /** 出了什么问题。at 是清单没有读到，还是投票、删除没有成功。 */
  const [trouble, setTrouble] = useState<{ at: 'load' | 'act'; text: string } | null>(null);
  const [busyIds, setBusyIds] = useState<readonly string[]>([]);
  const [onlyMine, setOnlyMine] = useState(false);
  const reqSeq = useRef(0);

  const load = useCallback(async () => {
    const seq = ++reqSeq.current;
    setLoading(true);
    setTrouble(null);
    try {
      const res = await fetchPluginFeedback({
        status,
        kind,
        platform,
        mod: modFilter,
        q,
        page,
        limit: PAGE_SIZE,
      });
      if (seq !== reqSeq.current) return;
      setShown({ login, list: res, read: res.items });
    } catch (err) {
      if (seq !== reqSeq.current) return;
      setTrouble({ at: 'load', text: whyNot(err, zh, zh ? '反馈没有读到，请稍后重试。' : 'The feedback did not load. Please try again later.') });
    } finally {
      if (seq === reqSeq.current) setLoading(false);
    }
  }, [status, kind, platform, modFilter, q, page, zh, login]);

  useEffect(() => {
    if (!loaded) return undefined;
    const timer = window.setTimeout(() => void load(), q ? 220 : 0);
    return () => window.clearTimeout(timer);
  }, [load, loaded, q]);

  const failed = !data && Boolean(trouble);
  const mine = useMine(whoOf(account), login, fresh?.read, failed);
  const showMine = onlyMine && mine.rows.length > 0;
  const items = data?.items ?? [];
  const rows: FeedbackRow[] = showMine
    ? mine.rows.map((own) => ({ id: own.mine.id, item: own.item, own }))
    : items.map((item) => {
      const own = mine.rows.find((one) => one.mine.id === item.id);
      return { id: item.id, item: own ? freshItem(own.mine, item, own.item) : item, own };
    });

  /** 换一步看。正在看的再点一下就退出来。 */
  const look = (next: Look) => {
    const again = next === 'mine' ? showMine : !showMine && status === next;
    setOnlyMine(next === 'mine' && !again);
    if (next === 'mine') return;
    setStatus(again ? 'all' : next);
    setPage(1);
  };

  /** 换了筛选的条件，从第一页看起。 */
  const fromFirst = <T,>(set: (next: T) => void) => (next: T) => {
    set(next);
    setPage(1);
  };

  /** 同一条可能在清单里，也在“我提交的”里，一起改。 */
  const patch = (id: string, next: Partial<PluginFeedbackItem>) => {
    setShown((cur) => cur && { ...cur, list: { ...cur.list, items: cur.list.items.map((it) => (it.id === id ? { ...it, ...next } : it)) } });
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
    kind,
    setKind: fromFirst(setKind),
    platform,
    setPlatform: fromFirst(setPlatform),
    modFilter,
    setModFilter: fromFirst(setModFilter),
    q,
    setQ: fromFirst(setQ),
    /** 有没有加条件。没有找到和本来就没有，说法不一样。 */
    filtered: Boolean(q || status !== 'all' || kind !== 'all' || platform !== 'all' || modFilter),
    page,
    setPage,
    pages: data ? pagesOf(data.total, data.pageSize) : 1,
    loading,
    trouble,
    load,
    patch,
    isBusy: (id: string) => busyIds.includes(id),
    /** also：这一条已经不在清单里、还单独画着时，让画着它的地方也换上。 */
    vote: (item: PluginFeedbackItem, also?: (next: Partial<PluginFeedbackItem>) => void) =>
      act(item.id, async () => {
        const res = await togglePluginFeedbackVote(item.id);
        const next = { upvotes: res.upvotes, viewerVoted: res.viewerVoted };
        patch(item.id, next);
        also?.(next);
      }, zh ? '操作失败，请稍后重试。' : 'Vote failed.'),
    remove: (item: PluginFeedbackItem) =>
      act(item.id, async () => {
        await deletePluginFeedback(item.id);
        mine.forget(item.id);
        await load();
      }, zh ? '删除失败，请稍后重试。' : 'Delete failed.'),
    /** 刚写好一条：回到全部，让它出现在最前面。 */
    sent: () => {
      setOnlyMine(false);
      setStatus('all');
      setPage(1);
      void load();
    },
  };
}

export type FeedbackBoard = ReturnType<typeof useFeedbackBoard>;

/** reading 是正在看的那一条：自己写的、有新进展、最新的完整内容已经画出来了，过 wait 毫秒就算看过。 */
export function useSeen(reading: FeedbackRow | undefined, see: (item: PluginFeedbackItem) => void, wait: number) {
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
export function useFull(showing: FeedbackRow | undefined, want: (id: string) => void, wait: number) {
  const id = showing && !showing.item && showing.own?.lost === 'later' ? showing.id : '';
  useEffect(() => {
    if (!id) return undefined;
    const timer = window.setTimeout(() => want(id), wait);
    return () => window.clearTimeout(timer);
  }, [id, want, wait]);
}
