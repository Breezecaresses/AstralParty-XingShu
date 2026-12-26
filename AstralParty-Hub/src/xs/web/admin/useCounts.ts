import { useEffect } from 'react';
import type { AdminOverviewResponse } from '../../../shared/platformAccountClient';
import type { Reading } from './useRead';

/**
 * 清单的答复里带着现在各有几件。总览是打开后台时读的，开久了就旧了：清单比它新，标题和角标就照清单里的写，
 * 不会下面列着一件，上面却说都处理完了。总览正在读的不用管，读到的更新。
 */
export function useCounts<S>(overview: Reading<AdminOverviewResponse>, read: Pick<Reading<{ stats?: S }>, 'data' | 'old' | 'at'>, put: (one: AdminOverviewResponse, stats: S) => AdminOverviewResponse) {
  const { data, old, at } = read;
  useEffect(() => {
    const stats = data?.stats;
    if (stats && !old && !overview.busy && at > overview.at) overview.change((one) => put(one, stats));
    // 只在读到新的一份时换。处理完一件以后 at 不变，里面的个数还是处理之前的，不能再用。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [at, old, overview.busy]);
}
