import { useCallback, useEffect, useState, useSyncExternalStore } from 'react';
import type { CloudAccount } from '../../../pages/account/cloudLoginStatus';
import { bindingChannel } from '../../../shared/platformAccountClient';
import type { ProfileCloudStatus } from '../../../shared/profileHistoryLoader';
import { cloudAccessIssue } from '../../../shared/profileLibrary';
import { ProfileRateLimit, profileRequests } from '../../../shared/profileRequests';
import { getWebCloudIdentity, getWebCloudSnapshot, subscribeWebCloud } from '../../../shared/webCloudClient';

const onSession = (changed: () => void) => profileRequests.subscribePrivate(changed);
const session = () => profileRequests.privateSession;
const onOwner = (changed: () => void) => profileRequests.subscribeOwner(changed);
const owner = () => profileRequests.cloudOwner;

export type Cloud = ReturnType<typeof useCloud>;

/**
 * 这个浏览器里登录着哪个游戏账号。只问是谁，不读它的对局。
 * 登录、绑定、解绑以后请求的会话都会换一个，这里跟着重新问一次。
 */
export function useCloud() {
  const now = useSyncExternalStore(onSession, session, session);
  const uid = useSyncExternalStore(onOwner, owner, owner);
  const saved = useSyncExternalStore(subscribeWebCloud, getWebCloudSnapshot, getWebCloudSnapshot);
  const [round, setRound] = useState(0);
  const [found, setFound] = useState<{ at: string; round: number; held: boolean; account: CloudAccount | null; status: ProfileCloudStatus }>();
  const at = `${now}:${round}`;

  useEffect(() => {
    const stop = new AbortController();
    const tell = (account: CloudAccount | null, status: ProfileCloudStatus) => {
      if (!stop.signal.aborted && now === session()) setFound({ at, round, held: getWebCloudSnapshot().hasToken, account, status });
    };
    getWebCloudIdentity(stop.signal).then(
      (value) => {
        const id = value?.uid == null ? '' : String(value.uid);
        if (value && id) tell({ ...value, uid: id }, 'signed-in');
        else tell(null, 'signed-out');
      },
      (reason: unknown) => tell(null, cloudAccessIssue(reason) ?? (reason instanceof ProfileRateLimit ? 'limit' : 'network')),
    );
    return () => stop.abort();
  }, [at, now, round]);

  const fresh = found?.at === at ? found : undefined;
  /** 绑定、解绑以后会重新问一次，这时先照刚才的画，不会闪一下。人点了重新检测、登录或退出了的，不算。 */
  const before = !fresh && found?.round === round && found.held === saved.hasToken ? found : undefined;
  const told = fresh ?? before;
  // 正在重新问的时候写“正在查看”，不拿上一次的原因顶着；查得太勤要等几秒，比登录出了什么问题先说。
  const status: ProfileCloudStatus = !told && saved.hasToken ? 'checking'
    : told?.status === 'limit' ? 'limit' : saved.authIssue ?? told?.status ?? 'signed-out';
  /** 现在登录着的。要和请求的会话对得上，才能拿来绑定。 */
  const active = fresh?.account && fresh.account.uid === uid ? fresh.account : null;
  const library = active && String(saved.libraryAccount?.snapshot.playerId) === active.uid ? saved.libraryAccount : null;
  return {
    status,
    active,
    /** 画在界面上的。 */
    shown: active ?? before?.account ?? null,
    /** 从登录里认出来的渠道。认不出来时要请人自己选。 */
    channel: bindingChannel(active?.platform) ?? bindingChannel(library?.platform),
    saved,
    /** 查得太勤，要等到这个时刻。 */
    until: status === 'limit' ? profileRequests.retryTime('cloud') : 0,
    recheck: useCallback(() => setRound((n) => n + 1), []),
    /** 真要绑定以前再对一次：登录的还是这个账号。 */
    still: (account: CloudAccount) => now === session() && account.uid === owner(),
  };
}
