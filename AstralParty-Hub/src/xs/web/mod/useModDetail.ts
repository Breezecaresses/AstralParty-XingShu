import { useCallback, useEffect, useMemo, useState } from 'react';
import { platformSessionGeneration, usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { useCatalog } from '../mods/catalog';
import { isApproved } from './packages';
import { readDetail } from './readDetail';

/** 只改其中几项。要看着现在的内容才知道怎么改的，给一个函数。 */
export type Patch = (next: Partial<WorkshopModItem> | ((item: WorkshopModItem) => Partial<WorkshopModItem>)) => void;

export interface ModDetail {
  /** 读到的模组。清单里有的先拿来用，完整的到了再换上。 */
  item: WorkshopModItem | null;
  /** 完整的到了。清单里没有正文、文件和更新记录。 */
  full: boolean;
  /** 已经按现在的账号问过一次，没读到也算。没有问过之前，看不出是不是作者。 */
  asked: boolean;
  /** 完整的这一份就是按现在的账号读到的。刚换了账号时，先接着显示原来那一份，这时是 false。 */
  current: boolean;
  /** missing 是没有这个模组，failed 是网络或服务器的问题。已经按现在的账号读到过的，再读一次没读到不算。 */
  problem: '' | 'missing' | 'failed';
  reload: () => void;
  /** 下载完的次数、刚贴的表情。 */
  patch: Patch;
  /** 保存以后服务器给的一整份新数据。 */
  remember: (next: WorkshopModItem) => void;
}

interface Read {
  key: string;
  ref: string;
  /** 用哪个登录凭据读的。还没有读完时是 null。 */
  token: string | null;
  item: WorkshopModItem | null;
  problem: ModDetail['problem'];
}

interface Kept {
  item: WorkshopModItem;
  /** 第几个开始读的。 */
  at: number;
  token: string;
}

/** 看过的记着，返回时不用重新等。换了账号就是另外一份：作者看到的和别人不一样。 */
const seen = new Map<string, Kept>();
let clock = 0;

/** 改过网址名的，旧名字对应的编号：从浏览器退回旧地址时还找得到。 */
const renamed = new Map<string, string>();

/** 先开始读、却晚到的，不能盖掉后来读的和刚保存的。返回该用的那一份。 */
function keep(key: string, next: Kept): WorkshopModItem {
  const old = seen.get(key);
  if (old && old.at > next.at) return old.item;
  seen.set(key, next);
  return next.item;
}

/**
 * 刚登录、刚换了账号，新的还没有到：同一个模组接着显示刚才那一份，正在看的地方、写到一半的留言都不动。
 * 没有上架的和不公开的不行，换了账号就不该看得到。是不是作者，等新的到了才知道。
 */
function carry(last: Read, ref: string): WorkshopModItem | null {
  const { item } = last;
  if (last.ref !== ref || !item || !isApproved(item.status) || item.visibility === 'private') return null;
  return { ...item, viewerState: undefined, ownerUserId: undefined };
}

/** 地址里的编号或短名对应的模组。换了模组、换了账号，晚到的旧结果一律不用。 */
export function useModDetail(ref: string): ModDetail {
  const { token } = usePlatformAccount();
  const catalog = useCatalog();
  const session = platformSessionGeneration();
  const key = `${session}|${ref}`;
  const [read, setRead] = useState<Read>({ key, ref, token: null, item: null, problem: '' });
  const [again, setAgain] = useState(0);

  useEffect(() => {
    let on = true;
    const at = ++clock;
    void readDetail(renamed.get(ref) ?? ref, token).then(({ item: found, problem }) => {
      // 人已经走了的也记下，回来时不用再等。
      const item = found && keep(key, { item: found, at, token });
      if (!on) return;
      if (problem === 'missing') seen.delete(key);
      setRead((last) => ({ key, ref, token, item: item ?? seen.get(key)?.item ?? (last.key === key ? last.item : carry(last, ref)), problem }));
    });
    return () => {
      on = false;
    };
  }, [key, ref, token, again]);

  const now = useMemo<Read>(() => (read.key === key ? read : { key, ref, token: null, item: carry(read, ref), problem: '' }), [read, key, ref]);
  const listed = useMemo(() => catalog.items.find((item) => item.id === ref || item.slug === ref) ?? null, [catalog.items, ref]);
  const patch = useCallback<Patch>((next) => {
    const old = seen.get(key);
    if (!old) return;
    const item = { ...old.item, ...(typeof next === 'function' ? next(old.item) : next) };
    seen.set(key, { ...old, item });
    setRead((last) => (last.key === key ? { ...last, item } : last));
  }, [key]);
  const remember = useCallback((next: WorkshopModItem) => {
    const old = seen.get(key)?.item;
    // 是不是作者、关注没关注，保存不会改变，沿用已经知道的：返回的数据里没有写时，也不会忽然变成外人。
    const item = { ...next, viewerState: old?.viewerState ?? next.viewerState, ownerUserId: next.ownerUserId ?? old?.ownerUserId };
    const kept: Kept = { item, at: ++clock, token };
    const names = [item.id, item.slug].filter((name): name is string => Boolean(name));
    // 网址名可能刚改过，新旧两个地址和编号都记下。
    for (const name of [ref, ...names]) seen.set(`${session}|${name}`, kept);
    // 它现在用的名字，以前可能是别的模组用过又改掉的：不能再带到那个模组去。
    for (const name of names) renamed.delete(name);
    if (!names.includes(ref)) renamed.set(ref, item.id);
    setRead({ key, ref, token, item, problem: '' });
  }, [key, ref, session, token]);
  const reload = useCallback(() => {
    // “没有读到”先拿掉，点了“重新读取”马上看得到正在读。
    setRead((last) => (last.problem ? { ...last, problem: '' } : last));
    setAgain((n) => n + 1);
  }, []);
  const missing = now.problem === 'missing';
  const mine = seen.get(key);
  // 先看记着的那一份：离开以后才传完的，新数据只写在那里，画面上的这一份还是旧的。
  const full = missing ? null : (mine?.item ?? now.item ?? null);
  return {
    item: missing ? null : (full ?? listed),
    full: Boolean(full),
    asked: now.token === token || mine?.token === token,
    current: Boolean(mine),
    problem: mine ? '' : now.problem,
    reload,
    patch,
    remember,
  };
}
