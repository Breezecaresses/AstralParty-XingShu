import { useEffect, useRef, useSyncExternalStore } from 'react';
import { createModWish, getPlatformAccountSnapshot, platformSessionGeneration, type ModWishItem } from '../../../shared/platformAccountClient.ts';
import { whoOf } from '../../feedback/facts.ts';
import { wishBook } from '../../feedback/useMine.ts';

/** 许愿提交到哪一步了。放在画面外面：提交的途中离开，回来还看得到结果，也不会再交一次。 */
export interface WishSending {
  at: 'none' | 'busy' | 'sent' | 'failed';
  /** 谁交的。没有登录时交的是空的，之后登录的人也算。 */
  by: string;
  /** 为什么没有成功。 */
  reason?: unknown;
}

const NONE: WishSending = { at: 'none', by: '' };
let now = NONE;
/** 只认最后交的那一次。 */
let turn = 0;
const listeners = new Set<() => void>();
const set = (next: WishSending) => {
  now = next;
  listeners.forEach((tell) => tell());
};
const subscribe = (tell: () => void) => {
  listeners.add(tell);
  return () => { listeners.delete(tell); };
};

/** who 看得到的：别人交得怎么样和他没有关系。 */
export const wishSendingOf = (who: string) => (!now.by || now.by === who ? now : NONE);

/** 结果看过了，不再写着。 */
export const hushWish = () => { if (now.at === 'sent' || now.at === 'failed') set(NONE); };

/**
 * 交上去。同一个人还有一条没有交完时不会再交。
 * whose 是记到谁名下，账号还没有读到时是空的。
 */
export async function sendWish(wish: Parameters<typeof createModWish>[0], by: string, whose: string | null, onSent: () => void): Promise<void> {
  if (wishSendingOf(by).at === 'busy') return;
  turn += 1;
  const mine = turn;
  const login = platformSessionGeneration();
  set({ at: 'busy', by });
  let item: ModWishItem | undefined;
  try {
    ({ item } = await createModWish(wish));
  } catch (reason) {
    if (mine === turn) set({ at: 'failed', by, reason });
    return;
  }
  if (item?.id) {
    // 途中账号刚读完或刚登录时，优先记到当前活跃账号名下，避免落入过期的未登录归属。
    const liveWho = whoOf(getPlatformAccountSnapshot());
    const owner = liveWho && (!by || liveWho === by) ? liveWho : whose;
    const ownerLogin = owner === liveWho && liveWho ? platformSessionGeneration() : login;
    wishBook.addMine(owner, ownerLogin, item);
  }
  try {
    onSent();
  } finally {
    if (mine === turn) set({ at: 'sent', by });
  }
}

/** 提交到哪一步了。onDone：开着的时候等到了结果，叫一次。 */
export function useWishSending(who: string, onDone?: (done: WishSending) => void): WishSending {
  const read = () => wishSendingOf(who);
  const sending = useSyncExternalStore(subscribe, read, read);
  const done = useRef(onDone);
  useEffect(() => {
    done.current = onDone;
  });
  const last = useRef(sending.at);
  useEffect(() => {
    const before = last.current;
    last.current = sending.at;
    if (before === 'busy' && (sending.at === 'sent' || sending.at === 'failed')) done.current?.(sending);
  }, [sending]);
  return sending;
}
