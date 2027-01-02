import { useCallback, useEffect, useRef, useState } from 'react';
import { fetchModWishes, fetchPluginFeedback, type ModWishItem, type PluginFeedbackItem } from '../../shared/platformAccountClient.ts';
import { foundMine, freshItem, keptMine, mergedMine, seenMine, settled, withMine, type Mine, type Told } from './facts.ts';

type Hearer<T extends Told> = (who: string, mine: readonly Mine<T>[], items: readonly T[]) => void;

/** 没有完整内容的原因：请求没有成功；读到了但里面没有它（多半已经删除）；已经了结、看过了，等点开再读。 */
export type Lost = 'failed' | 'gone' | 'later';

/** 一条自己写的。item 是最新的完整内容，还没有读到、手上的已经旧了时是空的，只有本机记着的标题和进度。 */
export interface MineRow<T extends Told = PluginFeedbackItem> {
  mine: Mine<T>;
  item: T | null;
  lost?: Lost;
}

interface Held<T extends Told> {
  who: string | null;
  mine: readonly Mine<T>[];
  items: Readonly<Record<string, T>>;
  lost: Readonly<Record<string, Lost>>;
  /** 了结了的里面，点开过、要读全文的。 */
  wanted: readonly string[];
}

const without = <T,>(all: Readonly<Record<string, T>>, drop: (id: string, one: T) => boolean) =>
  Object.fromEntries(Object.entries(all).filter(([id, one]) => !drop(id, one)));

/** 同时最多读几条。 */
const HANDS = 3;

/**
 * 自己写过的，记在这台设备上：服务器没有“我写的”这个接口，只能自己记住编号。登录以后写的带着 UID，
 * 在网页、别的设备上写的也认得出来；没有登录时写的，只有写的那台设备知道。
 * key 后面接账号编号，没有登录的写 guest：换了账号就是另一份，不会看到上一个人写的。find 按标题去找。
 */
function mineBook<T extends Told>(key: string, find: (title: string) => Promise<readonly T[]>) {
  /** 浏览器不让存的时候先放在这里，这次打开网页期间还看得到。 */
  const unsaved = new Map<string, readonly Mine<T>[]>();

  function readMine(who: string): readonly Mine<T>[] {
    const left = unsaved.get(who);
    if (left) return left;
    try {
      return keptMine<T>(localStorage.getItem(`${key}.${who}`));
    } catch {
      return [];
    }
  }

  function keepMine(who: string, mine: readonly Mine<T>[]): void {
    try {
      localStorage.setItem(`${key}.${who}`, JSON.stringify(mine));
      unsaved.delete(who);
    } catch {
      unsaved.set(who, mine);
    }
  }

  /** 开着的清单、亮着的提醒。别处读到了新的、看过了，它们也要跟着换。 */
  const hearers = new Set<Hearer<T>>();

  /** 有变化时告诉 tell，别的标签页、别的窗口里的变化也算。返回的是不再听。 */
  function listen(tell: Hearer<T>): () => void {
    const elsewhere = ({ key: changed }: StorageEvent) => {
      if (!changed?.startsWith(`${key}.`)) return;
      const who = changed.slice(key.length + 1);
      tell(who, readMine(who), []);
    };
    hearers.add(tell);
    window.addEventListener('storage', elsewhere);
    return () => {
      hearers.delete(tell);
      window.removeEventListener('storage', elsewhere);
    };
  }

  /** 改存着的那一份，再告诉开着的清单。items 是这次读到的完整内容。 */
  function change(who: string, next: (mine: readonly Mine<T>[]) => readonly Mine<T>[], items: readonly T[] = []): readonly Mine<T>[] {
    // 每次都从存着的那一份改起：别的标签页、别的窗口可能也写了。
    const old = readMine(who);
    const mine = next(old);
    if (mine !== old) keepMine(who, mine);
    hearers.forEach((tell) => tell(who, mine, items));
    return mine;
  }

  /** 存着的那一份换上新读到的。uid 是这个账号的 UID：他在网页、别的设备上写的也认出来，不是自己写的不管。 */
  const takeMine = (who: string, items: readonly T[], uid: number | null = null): readonly Mine<T>[] =>
    change(who, (mine) => foundMine(mergedMine(mine, items), items, uid), items);

  /** 登录了、账号还没有读到时写的，不知道该记在谁名下。连同是哪一次登录写的先放着，只放在内存里。 */
  const waiting: Array<{ login: number; item: T }> = [];

  /** 刚写好一条。who 还不知道是谁时写 null，login 是用哪一次登录写的。 */
  function addMine(who: string | null, login: number, item: T): void {
    if (who === null) waiting.push({ login, item });
    else change(who, (mine) => withMine(mine, item), [item]);
  }

  /** 账号读到了：这次登录写的记到他名下。别的登录写的不知道是谁的，不能归给他，去掉。 */
  function claimMine(who: string, login: number): void {
    for (const one of waiting.splice(0)) if (one.login === login) addMine(who, login, one.item);
  }

  /** 读一条自己写的。没有按编号读取的接口：用标题去找，再按编号对上。多半已经删除的，返回空的。 */
  const askMine = async ({ id, title }: Mine<T>): Promise<T | undefined> => (await find(title)).find((item) => item.id === id);

  const startOf = (who: string | null): Held<T> => ({ who, mine: who === null ? [] : readMine(who), items: {}, lost: {}, wanted: [] });

  /**
   * 自己写过的和它们的最新进度。who 是账号编号，还不知道是谁时写 null；uid 是他的 UID；login 是第几次登录。
   * read 是清单刚读到时的样子，里面有的不再单独去读；没有读到时是空的，也不去一条一条问。failed 是清单没有读到。
   */
  function useMine(who: string | null, uid: number | null, login: number, read: readonly T[] | undefined, failed: boolean) {
    const [held, setHeld] = useState(() => startOf(who));
    // 换了账号：在画出来以前就换成那个人的，上一个人写的一下都不露出来。
    if (held.who !== who) setHeld(startOf(who));

    useEffect(() => listen((whose, mine, items) => {
      const own = items.filter(({ id }) => mine.some((one) => one.id === id));
      setHeld((cur) => (cur.who === whose ? {
        ...cur,
        mine,
        items: { ...cur.items, ...Object.fromEntries(own.map((item) => [item.id, item])) },
        lost: without(cur.lost, (id) => own.some((item) => item.id === id)),
      } : cur));
    }), []);

    useEffect(() => {
      if (who !== null) claimMine(who, login);
    }, [who, login]);

    useEffect(() => {
      if (who !== null && read) takeMine(who, read, uid);
    }, [who, uid, read]);

    const now = held.who === who ? held : startOf(who);
    const rows = now.mine.map((mine): MineRow<T> => {
      const { id } = mine;
      const item = freshItem(mine, now.items[id]);
      if (item) return { mine, item };
      const later = !now.items[id] && settled(mine) && !now.wanted.includes(id);
      return { mine, item, lost: now.lost[id] ?? (failed ? 'failed' : later ? 'later' : undefined) };
    });

    /** 要单独去问的。手上的旧了也要再问，不然红点一直亮着，看到的还是旧的。 */
    const need = !read ? '' : rows
      .filter(({ mine: { id }, item, lost }) => !item && !lost && (now.items[id] || !read.some((one) => one.id === id)))
      .map(({ mine }) => mine.id)
      .join('\n');
    /** 正在问的。换了账号、离开了这一页就换一个新的，晚到的不要。 */
    const flight = useRef(new Set<string>());
    useEffect(() => () => {
      flight.current = new Set();
    }, [who]);
    useEffect(() => {
      if (who === null || !need) return;
      const asking = flight.current;
      const ask = async (one: Mine<T>) => {
        let item: T | undefined;
        let lost: Lost = 'gone';
        try {
          item = await askMine(one);
        } catch {
          lost = 'failed';
        }
        if (flight.current !== asking) return;
        asking.delete(one.id);
        if (item) takeMine(who, [item]);
        else setHeld((cur) => (cur.who === who ? { ...cur, lost: { ...cur.lost, [one.id]: lost } } : cur));
      };
      for (const id of need.split('\n')) {
        if (asking.size >= HANDS) break;
        const one = held.mine.find((mine) => mine.id === id);
        if (!one || asking.has(id)) continue;
        asking.add(id);
        void ask(one);
      }
      // 问完一条 held 就会变，接着问下一条。
    }, [who, need, held]);

    /** 改自己这一份。还不知道是谁时没有可改的。 */
    const edit = (next: (mine: readonly Mine<T>[]) => readonly Mine<T>[]) => {
      if (who !== null) change(who, next);
    };
    return {
      rows,
      /** 看过了。item 是画着的那一份。 */
      see: (item: T) => edit((mine) => seenMine(mine, item)),
      /** 删除了，或者不想再看到它。 */
      forget: (id: string) => edit((mine) => mine.filter((one) => one.id !== id)),
      /** 投了票、写了回复：这一份也跟着变。进度是服务器刚答复的，记着的也一起换，不然会当成旧的。 */
      patch: (id: string, next: Partial<T>) => {
        const { status, repliedAt } = next;
        if (status !== undefined || repliedAt !== undefined) {
          edit((mine) => mine.map((one) => (
            one.id === id
              ? { ...one, ...(status !== undefined ? { status } : {}), ...(repliedAt !== undefined ? { repliedAt } : {}) }
              : one
          )));
        }
        setHeld((cur) => (cur.items[id] ? { ...cur, items: { ...cur.items, [id]: { ...cur.items[id], ...next } } } : cur));
      },
      /** 点开了一条已经了结的：这时才去读全文。 */
      want: useCallback((id: string) => setHeld((cur) => (cur.wanted.includes(id) ? cur : { ...cur, wanted: [...cur.wanted, id] })), []),
      /** 没有读到的再读一次。网断了一下，别的多半也没有读到，一起再读。 */
      again: (id: string) =>
        setHeld((cur) => ({ ...cur, wanted: [...cur.wanted, id], lost: without(cur.lost, (one, lost) => one === id || lost === 'failed') })),
    };
  }

  return { readMine, takeMine, addMine, claimMine, askMine, listen, useMine };
}

/** 问题反馈里自己写的。 */
export const feedbackBook = mineBook<PluginFeedbackItem>(
  'xingshu.web.myFeedback.v1',
  async (q) => (await fetchPluginFeedback({ q, limit: 10, sort: 'latest' })).items,
);
/** 许愿台上自己写的。 */
export const wishBook = mineBook<ModWishItem>('xingshu.web.myWishes.v1', async (q) => (await fetchModWishes({ q, limit: 10, sort: 'latest' })).items);

export type MineBook<T extends Told> = ReturnType<typeof mineBook<T>>;
export const { readMine, takeMine, addMine, claimMine } = feedbackBook;
