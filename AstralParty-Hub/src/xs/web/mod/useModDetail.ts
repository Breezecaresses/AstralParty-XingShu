import { useCallback, useEffect, useMemo, useState } from 'react';
import { getPlatformAccountSnapshot, platformSessionGeneration, subscribePlatformAccount, usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { useCatalogItems } from '../mods/catalog';
import { isApproved } from './packages';
import { clearDetails, keptDetail, reloadDetail, saveDetail, updateDetail, watchDetail, type Change } from './detailCache';

/** 只改其中几项。要看着现在的内容才知道怎么改的，给一个函数。 */
export type Patch = (next: Change) => void;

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

/** 改过网址名的，旧名字对应的编号：从浏览器退回旧地址时还找得到。 */
const renamed = new Map<string, string>();
const sameAccount = (session: number, token: string) =>
  session === platformSessionGeneration() && token === getPlatformAccountSnapshot().token;

// 详情缓存跨页面保留。即使在别处退出登录，也要释放旧账号的数据，并撤掉这一次监听。
let checkAccount: (() => void) | undefined;
function watchAccount(session: number, token: string) {
  checkAccount?.();
  if (checkAccount) return;
  const check = () => {
    if (checkAccount !== check || sameAccount(session, token)) return;
    leave();
    checkAccount = undefined;
    renamed.clear();
    clearDetails();
  };
  const leave = subscribePlatformAccount(check);
  checkAccount = check;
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
  const items = useCatalogItems();
  const session = platformSessionGeneration();
  const key = `${session}|${ref}`;
  const [read, setRead] = useState<Read>({ key, ref, token: null, item: null, problem: '' });

  useEffect(() => {
    if (!sameAccount(session, token)) return;
    watchAccount(session, token);
    return watchDetail(key, {
      token,
      target: () => renamed.get(ref) ?? ref,
      receive(answer) {
        if (!sameAccount(session, token)) return;
        if (!answer) {
          // 点了“重新读取”就撤下旧错误，清单和上一次的正文仍然可见。
          setRead((last) => (last.key === key && last.problem ? { ...last, problem: '' } : last));
          return;
        }
        const { item, problem } = answer;
        setRead((last) => ({
          key, ref, token, problem,
          item: problem === 'missing' ? null : item ?? keptDetail(key)?.item ?? (last.key === key && last.token === token ? last.item : carry(last, ref)),
        }));
      },
    });
  }, [key, ref, session, token]);

  const now = useMemo<Read>(() => (read.key === key && (read.token === null || read.token === token)
    ? read : { key, ref, token: null, item: carry(read, ref), problem: '' }), [read, key, ref, token]);
  const listed = useMemo(() => items.find((item) => item.id === ref || item.slug === ref) ?? null, [items, ref]);
  const missing = now.problem === 'missing';
  const stored = keptDetail(key);
  const mine = stored?.token === token ? stored : undefined;
  // 先看记着的那一份：离开以后才传完的，新数据只写在那里，画面上的这一份还是旧的。
  const full = missing ? null : (mine?.item ?? now.item ?? null);
  const shown = missing ? null : (full ?? listed);
  const id = shown?.id;
  const slug = shown?.slug;
  const patch = useCallback<Patch>((next) => {
    if (!sameAccount(session, token) || !id || keptDetail(key)?.item.id !== id) return;
    updateDetail(key, next);
  }, [id, key, session, token]);
  const remember = useCallback((next: WorkshopModItem) => {
    if (!sameAccount(session, token)) return;
    // 上传时用的短名可能已被另一件模组接手。只继承同一编号的作者及查看者信息。
    const here = keptDetail(key)?.item;
    const candidate = here?.id === next.id ? here : keptDetail(`${session}|${next.id}`)?.item;
    const old = candidate?.id === next.id ? candidate : undefined;
    // 是不是作者、关注没关注，保存不会改变，沿用已经知道的：返回的数据里没有写时，也不会忽然变成外人。
    const item = { ...next, viewerState: old?.viewerState ?? next.viewerState, ownerUserId: next.ownerUserId ?? old?.ownerUserId };
    const kept = { item, token };
    // 网址名可能刚改过，新旧两个地址和编号都记下。
    for (const name of new Set([ref, item.id, item.slug])) {
      if (!name) continue;
      const address = `${session}|${name}`;
      const current = keptDetail(address)?.item;
      if (name !== item.id && current && current.id !== item.id) {
        // 回执中的短名和当前记录冲突时，也可能是刚改名成功。正在看的页面按短名核实一次。
        if (name === item.slug) {
          renamed.delete(name);
          reloadDetail(address, token);
        }
        continue;
      }
      if (name === item.id || name === item.slug) renamed.delete(name);
      else renamed.set(name, item.id);
      saveDetail(address, kept);
    }
  }, [key, ref, session, token]);
  const reload = useCallback(() => {
    if (!sameAccount(session, token)) return;
    // 离开后从编号或短名回到同一个模组，审核回执也要让当前地址重读。
    const old = keptDetail(key)?.item;
    const keys = new Set([key]);
    if (id || old?.id) keys.add(`${session}|${id ?? old?.id}`);
    // 审核期间旧地址可能已经被淘汰，保留发起时的短名，同时核对后来改过的新名字。
    if (slug) keys.add(`${session}|${slug}`);
    if (old?.slug && (!id || old.id === id)) keys.add(`${session}|${old.slug}`);
    for (const address of keys) {
      const current = keptDetail(address)?.item;
      if (!id || !current || current.id === id) reloadDetail(address, token);
    }
  }, [id, key, session, slug, token]);
  return {
    item: shown,
    full: Boolean(full),
    asked: now.token === token || mine?.token === token,
    current: Boolean(mine),
    problem: mine ? '' : now.problem,
    reload,
    patch,
    remember,
  };
}
