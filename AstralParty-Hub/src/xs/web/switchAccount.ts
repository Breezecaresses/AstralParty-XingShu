import { useSyncExternalStore } from 'react';
import { getPlatformAccountSnapshot, logoutPlatformAccount, platformSessionGeneration, subscribePlatformAccount, switchSavedPlatformAccount } from '../../shared/platformAccountClient.ts';
import { mind } from './account/draft.ts';

/* -- 换成这个浏览器里保存的另一个账号 ------------------------------------------------------
   换的那一刻页面会按新账号重来，所以没换成时的说明不放在页面里，由顶栏一直留着的那一处来写。 */

/** 没有切换过去：那个账号的登录过期了，或者正好断了网。 */
export type SwitchTrouble = 'expired' | 'offline';

let trouble: SwitchTrouble | null = null;
const listeners = new Set<() => void>();

export function setSwitchTrouble(next: SwitchTrouble | null) {
  if (trouble === next) return;
  trouble = next;
  for (const listener of listeners) listener();
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
};
const snapshot = () => trouble;

export const useSwitchTrouble = () => useSyncExternalStore(subscribe, snapshot, snapshot);

/* -- 登录是自己退出的，还是失效了 ---------------------------------------------------------- */

/** 刚才登录着的是谁。凭据还在、没有读回来是谁的，是空的；没有登录是 null。 */
let last: string | null = null;
/** 登录没有了的那一次：原来是谁的，是第几次登录状态。 */
let gone: { user: string; at: number } | null = null;
/** 最近一次自己点“退出登录”以后，是第几次登录状态。 */
let left = -1;
/** 正在切换账号。没切换成有另外的说明，不算登录失效。 */
let switching = 0;

/**
 * 现在没有登录，不是自己退出的：登录过期了，或者在别的标签页里退出了。user 是原来登录的人，不知道是谁时是空的。
 * 在哪一页上失效的都算，之后打开账号页，说得出为什么要重新登录。
 */
export const lostLogin = () => (gone && gone.at !== left ? gone : null);

function look() {
  const { user, token } = getPlatformAccountSnapshot();
  if (user) {
    gone = null;
    mind(user.id);
  } else if (!token && last !== null) {
    gone = switching ? null : { user: last, at: platformSessionGeneration() };
    mind(gone?.user ?? '');
  }
  last = user ? user.id : token ? (switching ? '' : (last ?? '')) : null;
}
subscribePlatformAccount(look);
look();

export function signOut(): void {
  void logoutPlatformAccount();
  // 走到这里，登录已经清掉、画面还没有重画。
  left = platformSessionGeneration();
  mind('');
}

export async function switchAccount(id: string): Promise<void> {
  setSwitchTrouble(null);
  switching += 1;
  try {
    if (await switchSavedPlatformAccount(id)) return;
  } finally {
    switching -= 1;
  }
  const now = getPlatformAccountSnapshot();
  // 又换了一次，或者还在读：不是没切换成。
  if (now.user || !now.loaded) return;
  setSwitchTrouble(now.recoveryPending ? 'offline' : 'expired');
}
