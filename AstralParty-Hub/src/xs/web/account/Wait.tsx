import { useState, type ReactNode } from 'react';
import { profileBindingRetryAt, refreshPlatformAccount } from '../../../shared/platformAccountClient';
import { handFocus, mainSpot } from '../focus';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { useLeft } from './useLeft';

/** 要等几秒才能再按的按钮，还剩多久接在名字后面给眼睛看；读屏软件只听到“请稍候”，不会每秒念一次。 */
export function Wait({ seconds }: { seconds: number }) {
  const zh = useZh();
  if (seconds <= 0) return null;
  return (
    <>
      <span className="xs-sr">{zh ? '，请稍候' : ', please wait'}</span>
      <span className="xsw-count" aria-hidden="true">{zh ? `（${seconds} 秒）` : ` (${seconds}s)`}</span>
    </>
  );
}

/** 重新读一次自己的账号。服务器要求等一会儿的，写着还要几秒；又没有成功的，说一声。children 是排在后面的别的按钮。 */
export function Reread({ children }: { children?: ReactNode }) {
  const zh = useZh();
  const [busy, setBusy] = useState(false);
  /** 试过几次，都没有成功。 */
  const [tries, setTries] = useState(0);
  const wait = useLeft(profileBindingRetryAt());
  const retry = useOnce(() => {
    if (busy || wait) return;
    setBusy(true);
    void refreshPlatformAccount().finally(() => {
      setBusy(false);
      setTries((n) => n + 1);
      handFocus(mainSpot());
    });
  });
  return (
    <>
      <div className="xsw-acts">
        <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || wait > 0 || undefined} aria-busy={busy || undefined} {...retry}>
          {busy ? (zh ? '正在重试…' : 'Trying again…') : <>{zh ? '重试' : 'Try again'}<Wait seconds={wait} /></>}
        </button>
        {children}
      </div>
      {tries > 0 && !busy && <p key={tries} className="xsw-error" role="alert">{zh ? '重试后仍未成功。' : 'Still did not work.'}</p>}
    </>
  );
}
