// Only the platform's no-store responses supply this clock. Never change the
// wall clock used by request budgets, the ordinary QR login or local history.
const MAX_SKEW = 5 * 60_000;
const MAX_RTT = 15_000;
let offset = 0;
let lastRequest = -Infinity;
const listeners = new Set<() => void>();

export function observeQqClock(header: string | null, startedAt: number, receivedAt: number) {
  if (!header || !Number.isSafeInteger(startedAt) || !Number.isSafeInteger(receivedAt)) return;
  const stamp = Date.parse(header);
  const elapsed = receivedAt - startedAt;
  // Accept a canonical HTTP Date, not a local-time string or a stale response.
  if (!Number.isFinite(stamp) || new Date(stamp).toUTCString() !== header ||
      elapsed < 0 || elapsed > MAX_RTT || Math.abs(stamp - receivedAt) > MAX_SKEW) return;
  if (startedAt < lastRequest && lastRequest - startedAt <= MAX_RTT) return;
  lastRequest = startedAt;
  // HTTP Date has only second precision. Use the latest possible server time
  // so rounding and transit cannot lengthen a grant or its one-time command.
  const next = stamp + 999 + elapsed - receivedAt;
  if (next === offset) return;
  offset = next;
  listeners.forEach(listener => listener());
}

export function qqNow() { return Date.now() + offset; }
export function qqLocalDeadline(serverTime: number) { return serverTime - offset; }
export function qqClockOffset() { return offset; }
export function subscribeQqClock(listener: () => void) {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}
