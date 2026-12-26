import { useState, useSyncExternalStore } from 'react';
import { profileBindingDue, profileBindingRetryAt, usePlatformAccount } from '../../../shared/platformAccountClient';
import { useZh } from '../shell';
import { Head } from './Head';
import { Reread } from './Wait';

/** 绑定的游戏账号正在重新核对：别的标签页改过、断过网以后，清单先是空的。这不等于没有绑定，不能照没有绑定来说。 */
export function useLostBindings(): boolean {
  const { gameBindings } = usePlatformAccount();
  return !gameBindings.length && profileBindingDue(Infinity);
}

const onNet = (changed: () => void) => {
  window.addEventListener('online', changed);
  window.addEventListener('offline', changed);
  return () => {
    window.removeEventListener('online', changed);
    window.removeEventListener('offline', changed);
  };
};
const online = () => navigator.onLine;

/** 这时候的标题。没有核对成的，给一个重试。断着网时根本不会去核对，也算没有核对成；联网以后会自己重新读。 */
export function LostBindings() {
  const zh = useZh();
  const net = useSyncExternalStore(onNet, online, online);
  const [failed, setFailed] = useState(false);
  if (!failed && (!net || profileBindingRetryAt())) setFailed(true);
  return (
    <Head lines={[failed ? (zh ? '暂时无法核对绑定的游戏账号。' : 'Your game accounts could not be checked.') : zh ? '正在重新核对绑定的游戏账号…' : 'Checking your game accounts…']}>
      {failed && (
        <>
          <p className="xsa-lead">{zh ? '请检查网络连接，然后重试。' : 'Check your connection, then try again.'}</p>
          <Reread />
        </>
      )}
    </Head>
  );
}
