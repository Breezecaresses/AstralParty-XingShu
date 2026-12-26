import { fetchModComments, getPlatformAccountSnapshot, type ModCommentListResponse } from '../../../shared/platformAccountClient';
import { guestId } from '../guest';
import { read, TOO_OFTEN } from '../read';

/**
 * 读一页留言。和 fetchModComments 是同一个接口，多了时限：服务器一直不回话时，那一个会停在“正在读取”，再点也没有用。
 */
export async function readComments(modId: string, page: number, size: number): Promise<ModCommentListResponse> {
  const { token } = getPlatformAccountSnapshot();
  const params = new URLSearchParams({ page: String(page), limit: String(size) });
  const guest = token ? '' : guestId();
  if (guest) params.set('guestId', guest);
  const { data, status } = await read<ModCommentListResponse>(`/api/workshop/mods/${encodeURIComponent(modId)}/comments?${params}`, { token });
  // 登录过期了，交给共用的那一份：它会把过期的登录收掉。
  if (status === 401) return fetchModComments(modId, page, size);
  if (!Array.isArray(data?.items)) throw new Error(status === 429 ? TOO_OFTEN : '');
  return data;
}
