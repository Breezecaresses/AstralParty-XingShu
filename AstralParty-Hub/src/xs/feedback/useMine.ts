import { useCallback, useEffect, useRef, useState } from 'react';
import { fetchPluginFeedback, type PluginFeedbackItem } from '../../shared/platformAccountClient.ts';
import { freshItem, keptMine, mergedMine, seenMine, settled, withMine, type Mine } from './facts.ts';

/**
 * 自己写过的反馈，只记在这台设备上：服务器没有“我写的”这个接口，只能自己记住编号。
 * 后面接账号编号，没有登录的写 guest：换了账号就是另一份，不会看到上一个人写的。
 */
const KEY = 'xingshu.web.myFeedback.v1';

/** 浏览器不让存的时候先放在这里，这次打开网页期间还看得到。 */
const unsaved = new Map<string, readonly Mine[]>();

export function readMine(who: string): readonly Mine[] {
  const left = unsaved.get(who);
  if (left) return left;
  try {
    return keptMine(localStorage.getItem(`${KEY}.${who}`));
  } catch {
    return [];
  }
}

function keepMine(who: string, mine: readonly Mine[]): void {
  try {
    localStorage.setItem(`${KEY}.${who}`, JSON.stringify(mine));
    unsaved.delete(who);
  } catch {
    unsaved.set(who, mine);
  }
}

type Hearer = (who: string, mine: readonly Mine[], items: readonly PluginFeedbackItem[]) => void;

/** 开着的清单。启动器在后台读到了新的，它们也要跟着换。 */
const hearers = new Set<Hearer>();

/** 改存着的那一份，再告诉开着的清单。items 是这次读到的完整内容。 */
function change(who: string, next: (mine: readonly Mine[]) => readonly Mine[], items: readonly PluginFeedbackItem[] = []): readonly Mine[] {
  // 每次都从存着的那一份改起：别的标签页、别的窗口可能也写了。
  const old = readMine(who);
  const mine = next(old);
  if (mine !== old) keepMine(who, mine);
  hearers.forEach((tell) => tell(who, mine, items));
  return mine;
}

/** 存着的那一份换上新读到的，里面不是自己写的不管。 */
export const takeMine = (who: string, items: readonly PluginFeedbackItem[]): readonly Mine[] => change(who, (mine) => mergedMine(mine, items), items);

/** 登录了、账号还没有读到时写的，不知道该记在谁名下。连同是哪一次登录写的先放着，只放在内存里。 */
const waiting: Array<{ login: number; item: PluginFeedbackItem }> = [];

/** 刚写好一条。who 还不知道是谁时写 null，login 是用哪一次登录写的。 */
export function addMine(who: string | null, login: number, item: PluginFeedbackItem): void {
  if (who === null) waiting.push({ login, item });
  else change(who, (mine) => withMine(mine, item), [item]);
}

/** 账号读到了：这次登录写的记到他名下。别的登录写的不知道是谁的，不能归给他，去掉。 */
export function claimMine(who: string, login: number): void {
  for (const one of waiting.splice(0)) if (one.login === login) addMine(who, login, one.item);
}

/** 读一条自己写的。没有按编号读取的接口：用标题去找，再按编号对上。多半已经删除的，返回空的。 */
export const askMine = async ({ id, title }: Mine): Promise<PluginFeedbackItem | undefined> =>
  (await fetchPluginFeedback({ q: title, limit: 10 })).items.find((item) => item.id === id);

/** 没有完整内容的原因：请求没有成功；读到了但里面没有它（多半已经删除）；已经了结、看过了，等点开再读。 */
export type Lost = 'failed' | 'gone' | 'later';

/** 一条自己写的。item 是最新的完整内容，还没有读到、手上的已经旧了时是空的，只有本机记着的标题和进度。 */
export interface MineRow {
  mine: Mine;
  item: PluginFeedbackItem | null;
  lost?: Lost;
}

interface Held {
  who: string | null;
  mine: readonly Mine[];
  items: Readonly<Record<string, PluginFeedbackItem>>;
  lost: Readonly<Record<string, Lost>>;
  /** 了结了的里面，点开过、要读全文的。 */
  wanted: readonly string[];
}

const startOf = (who: string | null): Held => ({ who, mine: who === null ? [] : readMine(who), items: {}, lost: {}, wanted: [] });

const without = <T,>(all: Readonly<Record<string, T>>, drop: (id: string, one: T) => boolean) =>
  Object.fromEntries(Object.entries(all).filter(([id, one]) => !drop(id, one)));

/** 同时最多读几条。 */
const HANDS = 3;

/**
 * 自己写过的反馈和它们的最新进度。who 是账号编号，还不知道是谁时写 null；login 是第几次登录。
 * read 是清单刚读到时的样子，里面有的不再单独去读；没有读到时是空的，也不去一条一条问。failed 是清单没有读到。
 */
export function useMine(who: string | null, login: number, read: readonly PluginFeedbackItem[] | undefined, failed: boolean) {
  const [held, setHeld] = useState(() => startOf(who));
  // 换了账号：在画出来以前就换成那个人的，上一个人写的一下都不露出来。
  if (held.who !== who) setHeld(startOf(who));

  useEffect(() => {
    const hear: Hearer = (whose, mine, items) => {
      const own = items.filter(({ id }) => mine.some((one) => one.id === id));
      setHeld((cur) => (cur.who === whose ? {
        ...cur,
        mine,
        items: { ...cur.items, ...Object.fromEntries(own.map((item) => [item.id, item])) },
        lost: without(cur.lost, (id) => own.some((item) => item.id === id)),
      } : cur));
    };
    hearers.add(hear);
    return () => { hearers.delete(hear); };
  }, []);
  // 别的标签页读到了新的、看过了，这边也跟着换。
  useEffect(() => {
    if (who === null) return undefined;
    const elsewhere = ({ key }: StorageEvent) => {
      if (key === `${KEY}.${who}`) change(who, (mine) => mine);
    };
    window.addEventListener('storage', elsewhere);
    return () => window.removeEventListener('storage', elsewhere);
  }, [who]);

  useEffect(() => {
    if (who !== null) claimMine(who, login);
  }, [who, login]);

  useEffect(() => {
    if (who !== null && read) takeMine(who, read);
  }, [who, read]);

  const now = held.who === who ? held : startOf(who);
  const rows = now.mine.map((mine): MineRow => {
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
    const ask = async (one: Mine) => {
      let item: PluginFeedbackItem | undefined;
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
  const edit = (next: (mine: readonly Mine[]) => readonly Mine[]) => {
    if (who !== null) change(who, next);
  };
  return {
    rows,
    /** 看过了。item 是画着的那一份。 */
    see: (item: PluginFeedbackItem) => edit((mine) => seenMine(mine, item)),
    /** 删除了，或者不想再看到它。 */
    forget: (id: string) => edit((mine) => mine.filter((one) => one.id !== id)),
    /** 投了票、写了回复：这一份也跟着变。进度是服务器刚答复的，记着的也一起换，不然会当成旧的。 */
    patch: (id: string, next: Partial<PluginFeedbackItem>) => {
      const { status, repliedAt = 0 } = next;
      edit((mine) => (status ? mine.map((one) => (one.id === id ? { ...one, status, repliedAt } : one)) : mine));
      setHeld((cur) => (cur.items[id] ? { ...cur, items: { ...cur.items, [id]: { ...cur.items[id], ...next } } } : cur));
    },
    /** 点开了一条已经了结的：这时才去读全文。 */
    want: useCallback((id: string) => setHeld((cur) => (cur.wanted.includes(id) ? cur : { ...cur, wanted: [...cur.wanted, id] })), []),
    /** 没有读到的再读一次。网断了一下，别的多半也没有读到，一起再读。 */
    again: (id: string) =>
      setHeld((cur) => ({ ...cur, wanted: [...cur.wanted, id], lost: without(cur.lost, (one, lost) => one === id || lost === 'failed') })),
  };
}
