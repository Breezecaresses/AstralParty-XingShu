import { webApiBaseUrl } from '../../shared/runtime.ts';

/** 等这么久还没有读完，就算没有读到。和读清单的一样。 */
const WAIT = 12_000;

/** missing 是没有这个东西，failed 是网络或服务器的问题。 */
export type Problem = '' | 'missing' | 'failed';

/** status 是服务器回的状态码；没有连上、没有等到的，没有这一项。 */
export type Answer<T> = { data: T; problem: ''; status?: number } | { data: null; problem: 'missing' | 'failed'; status?: number };

/** 问得太勤，服务器暂时不答。whyNot 认得这一句。 */
export const TOO_OFTEN = '请求过于频繁，请稍后重试。';

/** 从星枢的服务器读一份数据。没有读到不抛错，说清是没有，还是没读成。 */
export async function read<T>(path: string, { token = '', wait = WAIT, signal }: { token?: string; wait?: number; signal?: AbortSignal } = {}): Promise<Answer<T>> {
  if (signal?.aborted) return { data: null, problem: 'failed' };
  const stop = new AbortController();
  const cancel = () => stop.abort();
  signal?.addEventListener('abort', cancel, { once: true });
  // 到时间就断开。挂着不管的话，对同一个地址再读一次，浏览器会让新的排在它后面等。
  const timer = setTimeout(cancel, wait);
  try {
    const answer = await fetch(`${webApiBaseUrl()}${path}`, { headers: token ? { Authorization: `Bearer ${token}` } : {}, signal: stop.signal });
    const { ok, status } = answer;
    if (!ok) return { data: null, problem: status === 404 || status === 410 ? 'missing' : 'failed', status };
    return { data: (await answer.json()) as T, problem: '', status };
  } catch {
    return { data: null, problem: 'failed' };
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener('abort', cancel);
  }
}
