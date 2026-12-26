import { useCallback, useSyncExternalStore } from 'react';
import { mainSpot, useHandOver } from '../focus';
import { useZh } from '../shell';
import { lostOf, setLost, watchMine } from './myMods';

/** 上传的时候人离开了，后来没有投稿成功：写出是哪一个、为什么。关掉或者再投一次就没有了。 */
export function Missed({ user }: { user: string }) {
  const zh = useZh();
  const hand = useHandOver();
  const lost = useSyncExternalStore(watchMine, useCallback(() => lostOf(user), [user]));
  if (!lost) return null;
  return (
    <div className="xsw-error xsw-missed" role="alert">
      <p>
        {zh ? `“${lost.name}”没有投稿成功，填写的内容没有保留，请重新投稿。原因：${lost.why}` : `“${lost.name}” was not sent, and what you filled in was not kept. Please send it again. Reason: ${lost.why}`}
      </p>
      <button
        type="button"
        className="xs-btn xs-btn--outline"
        onClick={() => {
          setLost(null);
          hand(mainSpot);
        }}
      >
        {zh ? '关闭' : 'Close'}
      </button>
    </div>
  );
}
