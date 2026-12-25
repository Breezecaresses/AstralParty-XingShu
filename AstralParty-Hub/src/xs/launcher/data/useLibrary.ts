import { useEffect, useState } from 'react';
import { accountKey, defaultLibraryKey, sessionKey } from '../../../shared/gameLibrary';
import { nativeLoginIssue } from '../../../shared/profileLibrary';
import { isTauriRuntime } from '../../../shared/runtime';
import { useGameLibrary, type LibraryState } from '../../../pages/player/LibraryUI';

const SAVED_KEY = 'library.account';

/** 点同步时后端说登录已过期。这时只有 notice 里这一句，要等下一次读云端（最多五分钟后），nativeLoginIssue 才知道。 */
export const saysExpired = (notice: string) => notice.includes('登录已过期');
/** 游戏账号的登录过期了：刷新多少次也读不到云端，要先重新登录。 */
export const loginExpired = (notice: string) => saysExpired(notice) || nativeLoginIssue() === 'expired';

/**
 * 现在就重读一遍账号资料。后台正好在读时，refresh 什么都不做、当场返回，那就等那一次读完再读，
 * 不然刚点下去就说“仍未成功”，或者点了没有反应。云端一次最长读 22 秒，最多等到那时。
 */
export async function readNow(refresh: LibraryState['refresh']): Promise<void> {
  if (!isTauriRuntime()) return;
  const started = performance.now();
  for (;;) {
    let skipped = false;
    const reading = refresh(true).then(() => {
      skipped = true;
    });
    // 被跳过的当场就完成；真的去读，至少要等后端回一次话。
    await Promise.resolve();
    await Promise.resolve();
    if (!skipped || performance.now() - started > 25_000) return reading;
    await new Promise((next) => setTimeout(next, 250));
  }
}

/**
 * 玩家自己的游戏账号资料读到哪一步了，数据页各处说法一致，都从这里取：
 *   reading  第一次还没读完，先别说“没有”
 *   failed   没读到，原因在 error，或者是登录过期了
 *   none     读完了，没有任何账号可看，也没有能同步的
 *   sync     选中的账号现在就能同步（云端登录着，或者游戏正开着），只是还没同步过
 *   pick     有账号可看或可同步，但还没选，或者原来选的那个现在找不到了
 *   ready    有资料可看
 */
export type LibraryPhase = 'reading' | 'failed' | 'none' | 'sync' | 'pick' | 'ready';

/** hold：这会儿不要替玩家换账号，比如正开着一局的详情。 */
export function useLibrary(hold = false) {
  const state = useGameLibrary();
  const { accounts, account, sessions, cloud, cloudKey, isCloud, key, busy, error, select, refresh } = state;

  // useGameLibrary 不说第一次读完没有。它每读完一次就换一份新的清单，本机和云端是一起读完的，
  // 所以清单换过，或者有了报错，就是读完了。
  const [untouched] = useState(accounts);
  const settled = accounts !== untouched || Boolean(error);

  const keys = new Set(accounts.map(accountKey));
  if (cloud.identity) keys.add(cloudKey);
  for (const session of sessions) if (session.livePlayerId && session.connectionState === 'CONNECTED') keys.add(sessionKey(session));

  // 同步的结果，useGameLibrary 自己不会收起。请人刷新的，登录的账号或者资料换成新的以后就不再说；
  // 别的原因、进度，资料换成新的以后也过时了。做成了的（“账号数据已更新”）照常留着；登录过期的要等重新登录。
  // “暂未读取成功”那句，再读到一次云端就收起；每读到一次，cloud.identity 都是新的一份。
  // 云端说还在同步时，改说它做到哪一步了（cloudStage）。刚点同步没被接受、问进度时没读到的，原因先留着，下次读到云端再换：
  // 这时 cloud.sync 还是上一次问到的“正在同步”，照它说的话，“刷新”就没地方点了。
  // 没在同步了还写着“正在请求”的，是同步途中又重读了资料、没有下文的那一次。
  // 收起过的不再放回来，直到又点了一次同步：云端做完以后“正在同步”就不成立了，光照上面几条看，旧的那句又会冒出来。
  const { identity } = cloud;
  const at = account?.observedAt;
  const seen = `${identity?.uid} ${at}`;
  const [told, setTold] = useState({ notice: state.notice, seen, at, identity, over: false });
  const asks = state.notice.includes('刷新');
  const keeps = state.notice.includes('已更新') || saysExpired(state.notice);
  const reread = Boolean(identity) && told.identity !== identity;
  const running = isCloud && cloud.sync?.status === 'running';
  const over =
    !busy &&
    (told.over ||
      state.notice.startsWith('正在请求') ||
      (asks && told.seen !== seen) ||
      (Boolean(at) && told.at !== at && !keeps) ||
      (reread && state.notice.includes('暂未读取成功')) ||
      (running && (reread || state.notice === cloud.sync?.stage)));
  if (told.notice !== state.notice) setTold({ notice: state.notice, seen, at, identity, over: false });
  else if (over && !told.over) setTold({ ...told, over });
  const notice = over ? '' : state.notice;
  const expired = loginExpired(notice);

  // 只有一个账号时替玩家选上。不记下来：以后登录了主账号，还按原来的先后来选。
  // 玩家选过的那个这会儿不在，多半是云端没读到，一回来就会换回去；刚点了同步没成、登录过期了，也要先说原因。
  // 这几种都不能替他换成别的账号。
  const saved = localStorage.getItem(SAVED_KEY);
  const missing = saved ? !keys.has(saved) : false;
  const only = !key && keys.size === 1 && !missing && !notice && !expired ? [...keys][0] : '';
  /** 现在看的这个是替玩家选上的，不是他自己选的。 */
  const [auto, setAuto] = useState(false);
  // 更该先看的账号（比如主账号）读到资料了，就放掉替他选的那个，和离开再进来看到的一样。
  // 按原来的先后选不出更该看的，就还看这个，不突然变成“请选择账号”。
  const first = auto ? defaultLibraryKey(accounts, sessions, null) : '';
  const yields = first !== key && accounts.some((entry) => accountKey(entry) === first) && !busy && !state.notice && !hold;
  useEffect(() => {
    if (!only && !yields) return;
    select(only);
    setAuto(Boolean(only));
    if (saved === null) localStorage.removeItem(SAVED_KEY);
    else localStorage.setItem(SAVED_KEY, saved);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [only, yields]);
  /** 玩家自己选的，从这以后不再替他换。 */
  const choose = (next: string) => {
    setAuto(false);
    select(next);
  };

  const [retrying, setRetrying] = useState(false);
  /** 点过重试，而且已经有了结果。 */
  const [retried, setRetried] = useState(false);
  const retry = async () => {
    if (retrying) return;
    setRetrying(true);
    await readNow(refresh).finally(() => setRetrying(false));
    setRetried(true);
  };

  const phase: LibraryPhase = !isTauriRuntime()
    ? 'none'
    : account
      ? 'ready'
      : !settled || only
        ? 'reading'
        : keys.size > 0
          ? keys.has(key)
            ? 'sync'
            : 'pick'
          : error || expired
            ? 'failed'
            : 'none';

  /** 又点一次同步，说的可能还是同一句（比如仍然太频繁）：从头算起，不然点了没有反应。 */
  const sync = () => {
    setTold((last) => ({ ...last, notice: '' }));
    return state.sync();
  };

  return { ...state, sync, select: choose, notice, phase, retry, retrying, retried };
}
export type Library = ReturnType<typeof useLibrary>;
