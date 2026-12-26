import { fetchBotFeedback, getPlatformAccountSnapshot, type BotFeedbackListResponse } from '../../../../shared/platformAccountClient';
import { guestId } from '../../guest';
import { read, TOO_OFTEN } from '../../read';
import { PAGE } from './facts';

/** 读一页反馈。和 fetchBotFeedback 是同一个接口，多了时限：服务器一直不回话时，那一个会停在“正在读取”，再点也没有用。 */
export async function readFeedback(status: string, page: number): Promise<BotFeedbackListResponse> {
  const { token } = getPlatformAccountSnapshot();
  const params = new URLSearchParams({ page: String(page), limit: String(PAGE) });
  if (status) params.set('status', status);
  const guest = token ? '' : guestId();
  if (guest) params.set('guestId', guest);
  const { data, status: code } = await read<BotFeedbackListResponse>(`/api/bot/feedback?${params}`, { token });
  // 登录过期了，交给共用的那一份：它会把过期的登录收掉。
  if (code === 401) return fetchBotFeedback({ status, page, limit: PAGE });
  if (!Array.isArray(data?.items)) throw new Error(code === 429 ? TOO_OFTEN : '');
  return { ...data, counts: data.counts ?? {} };
}
