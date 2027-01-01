import { useCallback, useEffect, useRef, useState } from 'react';
import {
  DEFAULT_HOSTED_OBSERVER_AGREEMENT,
  fetchCloudSpectatorStatus,
  readHostedObservers,
  type HostedObserverAgreement,
} from '../../../services/cloudManagedAccountProvider';
import { plainRichGameName } from '../../../shared/richGameName';
import { serialRefresh } from '../../../shared/serialRefresh';
import type { GuideInput } from './handsGuide';
import { readAgreement } from './useHostedAuth';

type Pool = GuideInput['pool'] & { agreement: HostedObserverAgreement };
const UNREAD: Pool = { state: 'reading', idle: 0, hosted: [], agreement: DEFAULT_HOSTED_OBSERVER_AGREEMENT };

/**
 * 公共观战号有没有空位、自己托管了哪些小号。
 * 会带上设备标识和主账号编号去问服务器，所以登录了游戏账号才问（on），没登录时这一页也用不上。
 */
export function usePool(on: boolean, owner: string | undefined): { pool: Pool; refresh: () => Promise<void> } {
  const [pool, setPool] = useState(UNREAD);
  const asked = useRef(0);

  const refresh = useCallback(async () => {
    const mine = ++asked.current;
    try {
      const answer = await fetchCloudSpectatorStatus(owner);
      if (mine !== asked.current) return;
      const hosted = readHostedObservers(answer.myHostedObservers);
      if (!hosted || !Number.isSafeInteger(answer.poolIdle)) throw new Error('unreadable pool');
      setPool({
        state: 'ready',
        idle: answer.poolIdle,
        hosted: hosted.map((one) => ({
          uid: one.uid,
          nick: plainRichGameName(one.nick),
          usable: !one.paused && one.alive !== false && !['offline', 'expired', 'error', 'unavailable'].includes(one.state),
        })),
        agreement: readAgreement(answer.agreement) ?? DEFAULT_HOSTED_OBSERVER_AGREEMENT,
      });
    } catch {
      // 上一次问到的还能用，一次没问到不换掉它。
      if (mine === asked.current) setPool((last) => (last.state === 'ready' ? last : { ...last, state: 'failed' }));
    }
  }, [owner]);

  useEffect(() => {
    setPool(UNREAD);
    if (!on) return;
    const loop = serialRefresh(refresh, 30_000);
    return () => {
      asked.current++;
      loop.stop();
    };
  }, [on, refresh]);

  return { pool, refresh };
}
