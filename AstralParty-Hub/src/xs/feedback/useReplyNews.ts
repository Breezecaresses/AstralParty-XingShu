import { useCallback, useEffect, useRef, useSyncExternalStore } from 'react';
import { fetchModWishes, fetchPluginFeedback, platformSessionGeneration, usePlatformAccount } from '../../shared/platformAccountClient';
import { useWindowReturn } from '../launcher/useWindowReturn';
import { newsOf, whoOf, type News, type Told } from './facts';
import { leftToAsk } from './news';
import { feedbackBook, wishBook, type MineBook } from './useMine';

/** 自己写的反馈、许的愿，官方有没有新回复、进度变没变，还没有看过的。 */
export interface ReplyNews {
  feedback: News;
  wishes: News;
}

let now: ReplyNews = { feedback: '', wishes: '' };
const listeners = new Set<() => void>();
const set = (next: Partial<ReplyNews>) => {
  if ((Object.keys(next) as Array<keyof ReplyNews>).every((name) => next[name] === now[name])) return;
  now = { ...now, ...next };
  listeners.forEach((tell) => tell());
};
const subscribe = (tell: () => void) => {
  listeners.add(tell);
  return () => { listeners.delete(tell); };
};

export const useReplyNews = () => useSyncExternalStore(subscribe, () => now, () => now);

/** 打开这么久以后才去读：刚打开时要读的东西多，不跟它们抢。 */
const SETTLE = 6000;
/** 窗口回到前面时，离上次读过这么久才再读一次。 */
const GAP = 30 * 60_000;
/** 服务器一次最多给这么多。 */
const MOST = 50;

/** 去读一遍自己写的。没有登录、这台设备上也没有写过的，一次请求都不发。 */
async function ask<T extends Told>(book: MineBook<T>, latest: () => Promise<{ items: T[] }>, who: string, uid: number | null, still: () => boolean) {
  if (uid === null && !book.readMine(who).length) return;
  let items: T[];
  try {
    // 多半就在最新的一页里，先一次读完，剩下的再一条一条问。
    ({ items } = await latest());
  } catch {
    // 没有读到就等下一次，不打扰人。
    return;
  }
  if (!still()) return;
  for (const one of leftToAsk(book.takeMine(who, items, uid), items)) {
    if (!still()) return;
    try {
      const item = await book.askMine(one);
      if (!still()) return;
      if (item) book.takeMine(who, [item], uid);
    } catch {
      // 单条瞬时失败不中断其余条目的查询。
    }
  }
}

/** 看自己写的有没有新进展，结果从 useReplyNews 读。放在一直开着的外壳里，一处就够。 */
export function useAskReplies() {
  const account = usePlatformAccount();
  const who = whoOf(account);
  const uid = account.user?.uid ?? null;
  const login = platformSessionGeneration();
  const current = useRef(who);
  const reading = useRef('');

  const check = useCallback(async () => {
    if (who === null || reading.current === who) return;
    reading.current = who;
    const still = () => current.current === who;
    await ask(feedbackBook, () => fetchPluginFeedback({ limit: MOST, sort: 'latest' }), who, uid, still);
    if (still()) await ask(wishBook, () => fetchModWishes({ limit: MOST, sort: 'latest' }), who, uid, still);
    if (reading.current === who) reading.current = '';
  }, [who, uid]);

  useEffect(() => {
    current.current = who;
    if (who === null) {
      set({ feedback: '', wishes: '' });
      return undefined;
    }
    // 账号没有读到时写的，这时才知道是谁的。面板可能已经关掉了，所以在这里也认一次。
    feedbackBook.claimMine(who, login);
    wishBook.claimMine(who, login);
    // 上次读到、还没有看过的，不用等。
    set({ feedback: newsOf(feedbackBook.readMine(who)), wishes: newsOf(wishBook.readMine(who)) });
    const deaf = [
      feedbackBook.listen((whose, mine) => { if (whose === who) set({ feedback: newsOf(mine) }); }),
      wishBook.listen((whose, mine) => { if (whose === who) set({ wishes: newsOf(mine) }); }),
    ];
    const timer = window.setTimeout(() => void check(), SETTLE);
    return () => {
      window.clearTimeout(timer);
      deaf.forEach((stop) => stop());
    };
  }, [who, login, check]);

  useWindowReturn(() => void check(), GAP);
}
