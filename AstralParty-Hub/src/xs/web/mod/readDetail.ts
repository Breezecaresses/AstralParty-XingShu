import type { WorkshopModItem } from '../../../shared/workshopClient.ts';
import { read } from '../read.ts';

/** missing 是没有这个模组，failed 是网络或服务器的问题。 */
export type Answer = { item: WorkshopModItem; problem: '' } | { item: null; problem: 'missing' | 'failed' };

/**
 * 读一个模组的完整内容。和 workshopClient 的 fetchWorkshopModDetail 是同一个接口：那一个没有时限，服务器出错时也会说成“未找到”。
 * 共用的那一个补上时限和状态码以后改用它，这个文件就可以去掉。
 */
export async function readDetail(ref: string, token: string, wait?: number, signal?: AbortSignal): Promise<Answer> {
  const { data, problem } = await read<{ item?: WorkshopModItem | null }>(`/api/workshop/mods/${encodeURIComponent(ref.trim())}`, { token, wait, signal });
  if (problem) return { item: null, problem };
  return data.item ? { item: data.item, problem: '' } : { item: null, problem: 'missing' };
}
