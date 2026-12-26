import { useCallback, useEffect, useLayoutEffect, useRef, useState, type RefObject } from 'react';
import {
  deleteBotFeedback, toggleBotFeedbackVote, usePlatformAccount,
  type BotFeedbackItem, type BotFeedbackListResponse, type BotFeedbackStatus,
} from '../../../../shared/platformAccountClient';
import { handFocus, useHandOver } from '../../focus';
import { useZh } from '../../shell';
import { useKept } from '../../stats/useKept';
import { tell } from '../../tell';
import { whyNot } from '../../whyNot';
import { pagesOf, swapped } from './facts';
import { readFeedback } from './readFeedback';

type Filter = '' | BotFeedbackStatus;

/** 看过的清单。退回来时一开始就在，页面和离开时一样高，才停得回原处；读到新的再换上。 */
const seen = new Map<string, BotFeedbackListResponse>();
const keyOf = (user: string, filter: Filter, page: number) => `${user}|${filter}|${page}`;
const seenAt = (key: string) => {
  const list = seen.get(key);
  return list ? { key, list } : null;
};

/** 反馈的清单：读、换一步看、翻页、加一、删除。top 是清单开头，翻页和删除以后焦点放到那里。 */
export function useBoard(top: RefObject<HTMLElement | null>) {
  const zh = useZh();
  const { user, loaded } = usePlatformAccount();
  const who = String(user?.id ?? '');
  const [filter, setFilter] = useKept<Filter>('bot:filter', '');
  const [page, setPage] = useKept('bot:page', 1);
  /** 画着的清单，和它是谁看的、哪一步的第几页：换了一步还没有读到时，画着的还是上一步的。 */
  const asked = keyOf(who, filter, page);
  const [shown, setShown] = useState(() => seenAt(asked));
  // 退出登录、换了账号以后，上一个人看到的不再画着：管理员看到的带着联系方式。
  const list = shown?.key.startsWith(`${who}|`) ? shown.list : null;
  const [trouble, setTrouble] = useState('');
  const [reading, setReading] = useState(true);
  /** 正在加一或者删除的是哪几条；没有成功的是哪一条、为什么。 */
  const [busy, setBusy] = useState<readonly string[]>([]);
  const [failed, setFailed] = useState<{ id: string; text: string } | null>(null);
  // 只认最后一次读取的结果：点得快、换了账号，晚到的都不要。
  const turn = useRef(0);
  /** 加过几次一。 */
  const votes = useRef(0);
  /** 新的清单画出来以后做什么：翻了页的回到开头，删掉一条的给焦点找个去处。 */
  const after = useRef<'' | 'turned' | 'deleted'>('');
  const hand = useHandOver();

  const load = useCallback(async (status: Filter, to: number) => {
    turn.current += 1;
    const now = turn.current;
    setReading(true);
    setTrouble('');
    try {
      const before = votes.current;
      let next = await readFeedback(status, to);
      // 读的途中加了一，读到的可能还是原来的数。
      if (before !== votes.current) next = await readFeedback(status, to);
      // 这一页的都没有了，看最后一页。
      if (!next.items.length && to > 1) next = await readFeedback(status, Math.min(to - 1, pagesOf(next)));
      if (now !== turn.current) return;
      const key = keyOf(who, status, next.page);
      seen.set(key, next);
      setShown({ key, list: next });
      setPage(next.page);
    } catch (reason) {
      if (now !== turn.current) return;
      after.current = '';
      setTrouble(whyNot(reason, zh, zh ? '反馈没有读到，请重试。' : 'The feedback did not load. Please try again.'));
    } finally {
      if (now === turn.current) setReading(false);
    }
    // setPage 每次画都是新的，做的事一样。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [who, zh]);

  // 换了账号，能删的、加过一的都不一样，要重新读。换一步看、翻页由 look 去读。
  useEffect(() => {
    if (loaded) void load(filter, page);
    return () => {
      turn.current += 1;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loaded, load]);

  /** 重新读现在看的这一步、这一页。删除要等服务器答复，等的时候可能换了一步、翻了页、换了账号。 */
  const latest = useRef(() => load(filter, page));
  useLayoutEffect(() => {
    latest.current = () => load(filter, page);
  });

  useLayoutEffect(() => {
    const what = after.current;
    after.current = '';
    if (what === 'deleted') handFocus(top.current);
    if (what !== 'turned') return;
    top.current?.scrollIntoView({ block: 'start' });
    top.current?.focus({ preventScroll: true });
  }, [list, top]);

  const look = (status: Filter, to = 1) => {
    if (status === filter && to !== page) after.current = 'turned';
    setFilter(status);
    setPage(to);
    setFailed(null);
    // 看过的先画出来，同时去读新的。
    const old = seenAt(keyOf(who, status, to));
    if (old) setShown(old);
    // 翻页没有读到时，翻页的那一排就没有了，焦点要有去处。
    void load(status, to).then(() => hand(() => top.current));
  };

  const act = async (id: string, job: () => Promise<void>, otherwise: string) => {
    if (busy.includes(id)) return;
    setBusy((now) => [...now, id]);
    setFailed(null);
    try {
      await job();
    } catch (reason) {
      setFailed({ id, text: whyNot(reason, zh, otherwise) });
    } finally {
      setBusy((now) => now.filter((one) => one !== id));
    }
  };

  /** 同一条可能在好几份看过的清单里，一起改。 */
  const change = (id: string, next: Partial<BotFeedbackItem>) => {
    for (const [key, old] of seen) seen.set(key, swapped(old, id, next));
    setShown((now) => now && { ...now, list: swapped(now.list, id, next) });
  };

  return {
    list, old: list !== null && shown?.key !== asked, filter, page, trouble, reading, busy, failed, look,
    // 正在读就不从头再读一遍。
    again: () => {
      if (!reading) void load(filter, page);
    },
    vote: (item: BotFeedbackItem) => void act(item.id, async () => {
      const { upvotes, viewerVoted } = await toggleBotFeedbackVote(item.id);
      votes.current += 1;
      change(item.id, { upvotes, viewerVoted });
    }, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.'),
    /** 管理员处理好了一条：各步的个数变了，重新读。 */
    handled: (id: string, next: Partial<BotFeedbackItem>) => {
      change(id, next);
      seen.clear();
      // 改到别的一步的，会从这一类里消失，右边的按钮也跟着没了。
      void load(filter, page).then(() => hand(() => top.current));
    },
    remove: (item: BotFeedbackItem) => void act(item.id, async () => {
      await deleteBotFeedback(item.id);
      seen.clear();
      tell(zh ? '已删除。' : 'Deleted.');
      after.current = 'deleted';
      await latest.current();
      // 清单没有重新读到的，也不再画着它。
      setShown((now) => now && { ...now, list: { ...now.list, items: now.list.items.filter(({ id }) => id !== item.id) } });
    }, zh ? '没有删除，请稍后重试。' : 'It was not deleted. Please try again later.'),
    /** 新写了一条：回到全部的第一页，重新读。 */
    fresh: () => {
      seen.clear();
      look('');
      after.current = '';
    },
  };
}
