import { useEffect, useState } from 'react';
import { fetchPlayerCredit, type PlayerCredit } from '../../../shared/webCloudClient';

/** 服务器只给中文的叫法，英文按等级的代号写。 */
const TIERS: Record<string, string> = { excellent: 'Excellent', good: 'Good', fair: 'Fair', warning: 'Poor', danger: 'Very poor' };

export const creditTier = (credit: PlayerCredit, zh: boolean): string | undefined => (zh ? credit.tierLabel : TIERS[credit.tier]) || undefined;

/** 拔线率：整数不带小数，其余留一位。 */
export const quitRate = (credit: PlayerCredit) => `${Number(credit.giveUpRate.toFixed(1))}%`;

/** 加了多少、扣了多少。没有加减就写 0。 */
export const change = (value: number) => (value > 0 ? `+${value}` : value < 0 ? `−${-value}` : '0');

/** 一名玩家的信誉。undefined 是还在读，null 是没读到。 */
export function usePlayerCredit(uid: string | number | undefined): PlayerCredit | null | undefined {
  const key = uid ? String(uid) : '';
  const [read, setRead] = useState<{ key: string; credit: PlayerCredit | null }>();
  useEffect(() => {
    if (!key) return;
    const request = new AbortController();
    fetchPlayerCredit(key, request.signal).then(
      (credit) => !request.signal.aborted && setRead({ key, credit }),
      () => !request.signal.aborted && setRead({ key, credit: null }),
    );
    return () => request.abort();
  }, [key]);
  return read?.key === key ? read.credit : undefined;
}
