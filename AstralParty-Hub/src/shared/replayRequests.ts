import { ProfileRateLimit, ProfileRequests, retryAt } from './profileRequests.ts';

// Share limits across full reports, summary lookups and uploads, but never block account login.
const budget = new ProfileRequests();
const running = new Set<AbortSignal>();

export function limitReplayRequests(header: string | null) {
  return budget.throttle(retryAt(header));
}

export async function requestReplay<T>(
  work: (signal: AbortSignal) => Promise<T>,
  caller?: AbortSignal,
  timeoutMs = 45_000,
): Promise<T> {
  caller?.throwIfAborted();
  if (running.size >= 2) throw new Error('正在解析其他回放，请稍后再试。');
  const controller = new AbortController();
  const { signal } = controller;
  const cancel = () => controller.abort(caller?.reason);
  const timer = setTimeout(() => controller.abort(new Error('回放解析超时，请稍后再试。')), timeoutMs);
  const stopped = new Promise<never>((_, reject) => {
    signal.addEventListener('abort', () => {
      running.delete(signal);
      reject(signal.reason);
    }, { once: true });
  });
  caller?.addEventListener('abort', cancel, { once: true });
  try {
    budget.reserveHttp();
    running.add(signal);
    // Also cover response body reads and transports that ignore AbortSignal.
    return await Promise.race([work(signal), stopped]);
  } catch (error) {
    if (error instanceof ProfileRateLimit) {
      const seconds = Math.max(1, Math.ceil((error.until - Date.now()) / 1000));
      throw Object.assign(new Error(`回放查询暂时受限，请在 ${seconds} 秒后重试。`), { retryAt: error.until });
    }
    throw error;
  } finally {
    running.delete(signal);
    caller?.removeEventListener('abort', cancel);
    clearTimeout(timer);
  }
}
