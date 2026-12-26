import { useCallback, useEffect, useMemo, useState, useSyncExternalStore } from 'react';
import { savedHistory } from '../../../../shared/playerProfile';
import { cloudAccessIssue } from '../../../../shared/profileLibrary';
import { profileRequests } from '../../../../shared/profileRequests';
import { fetchWebCloudState, getWebCloudSnapshot, subscribeWebCloud } from '../../../../shared/webCloudClient';
import { troubleOf, type Trouble } from './facts';

const onSession = (changed: () => void) => profileRequests.subscribePrivate(changed);
const session = () => profileRequests.privateSession;

/** 登录过，但是读不了：登录过期了；这个账号没有权限；资料和登录的账号对不上。 */
export type Refused = 'expired' | 'forbidden' | 'mismatch';

/**
 * 登录着的这个人自己：是谁，在启动器里同步过的全部对局。
 * 登录、退出、同步以后，请求的会话都会换一个，这里跟着重新读；读的途中换了也一样。
 */
export function useOwn() {
  const now = useSyncExternalStore(onSession, session, session);
  const { hasToken, loaded, account, libraryAccount, authIssue } = useSyncExternalStore(subscribeWebCloud, getWebCloudSnapshot, getWebCloudSnapshot);
  const [round, setRound] = useState(0);
  const [done, setDone] = useState<{ at: string; trouble: Trouble | null; refused: Refused | null }>();
  const at = `${now}:${round}`;
  const told = done?.at === at ? done : null;
  /** 别的页面读过的直接用；人点了重试的，重新读。 */
  const ready = !hasToken || told !== null || (!round && loaded && account !== null);

  useEffect(() => {
    if (ready) return undefined;
    const stop = new AbortController();
    const end = (trouble: Trouble | null, refused: Refused | null) => {
      if (!stop.signal.aborted && now === session()) setDone({ at, trouble, refused });
    };
    fetchWebCloudState(stop.signal, undefined, round > 0).then(
      () => end(null, null),
      (error: unknown) => {
        const issue = cloudAccessIssue(error);
        if (issue && issue !== 'storage') end(null, issue);
        else end(troubleOf(error, Date.now()), null);
      },
    );
    return () => stop.abort();
  }, [ready, at, now, round]);

  // 公开的战绩只有国服的，国际服里同一个 UID 是另一个人：不能当成自己去查。
  const uid = account && account.platform !== 'STEAM_GLOBAL' ? String(account.uid) : '';
  const history = useMemo(() => {
    if (!uid || !libraryAccount) return null;
    const kept = savedHistory({ platform: libraryAccount.platform, gameUid: uid, verified: true }, [], libraryAccount, uid);
    return kept?.records.length ? kept : null;
  }, [uid, libraryAccount]);
  const refused = authIssue ?? told?.refused ?? null;
  const trouble = refused ? null : told?.trouble ?? null;
  return {
    /** 登录着的是谁，还不知道、没有登录的是空的。 */
    uid,
    busy: !ready,
    history,
    /** 读到了，确实没有同步过。 */
    empty: ready && Boolean(uid) && !history && !trouble && !refused,
    refused,
    trouble,
    again: useCallback(() => setRound((n) => n + 1), []),
  };
}
