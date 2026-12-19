import type { LibraryAccount } from './gameLibrary.ts';
import { currentQqBinding, platformQqRequest, platformSessionGeneration, recheckPlatformQq } from './platformAccountClient.ts';
import { profileRequests, ProfileRateLimit } from './profileRequests.ts';
import { qqBotAccess, qqBotGrant, validQqId, type QqBinding } from './qqBotProtocol.ts';
import { parseQqBotProfile } from './qqBotProfile.ts';
import { qqLocalDeadline, qqNow } from './qqBotClock.ts';

export { qqBotAccess, qqBotGrant, type QqBotGrant, type QqBotAccess } from './qqBotProtocol.ts';
export interface QqBotLinkRequest {
  requestId: string;
  code: string;
  expiresAt: number;
}

const changed = () => Object.assign(new Error('QQ Bot 关联状态已更改。'), { code: 'QQ_BOT_ACCESS_CHANGED' });

function available(binding: QqBinding) {
  if (!qqBotAccess(binding)) throw Object.assign(new Error('QQ Bot 关联暂未开放。'), { code: 'QQ_BOT_UNAVAILABLE' });
  return currentQqBinding(binding);
}

// All panels belonging to one platform session share the action lock. The
// one-time instruction only reaches its initiating panel, never a cache.
let pending: number | undefined;
const nextCheck = new Map<string, number>();
async function manage<T>(binding: QqBinding, signal: AbortSignal | undefined, action: () => Promise<T>) {
  signal?.throwIfAborted();
  const generation = platformSessionGeneration();
  available(binding);
  if (pending === generation) throw Object.assign(new Error('正在处理关联。'), { code: 'QQ_BOT_BUSY' });
  pending = generation;
  try {
    const result = await action();
    signal?.throwIfAborted();
    if (generation !== platformSessionGeneration()) throw changed();
    return result;
  } finally {
    if (pending === generation) pending = undefined;
  }
}

export function startQqBotLink(binding: QqBinding, signal?: AbortSignal): Promise<QqBotLinkRequest> {
  return manage(binding, signal, async () => {
    const result = await platformQqRequest(binding, { action: 'start' }, signal) as Partial<QqBotLinkRequest> & {
      bindingId?: string; gameUid?: string; platform?: string; scope?: string;
    };
    if (!result || result.bindingId !== binding.id || result.gameUid !== binding.gameUid ||
        result.platform !== binding.platform || result.scope !== 'profile.read') throw changed();
    const { requestId, code, expiresAt } = result;
    const now = qqNow();
    if (!validQqId(requestId) || requestId.length < 16 || typeof code !== 'string' || !/^[A-HJ-NP-Z2-9]{10}$/.test(code)
        || typeof expiresAt !== 'number' || !Number.isSafeInteger(expiresAt) || expiresAt <= now || expiresAt > now + 300_000) {
      throw new Error('关联请求无效，请重新发起。');
    }
    return { requestId, code, expiresAt };
  });
}

export type QqBotCancellation = 'linked' | 'cancelled' | 'expired' | 'uncertain';
export function cancelQqBotLink(binding: QqBinding, requestId: string, signal?: AbortSignal) {
  return manage<QqBotCancellation>(binding, signal, async () => {
    if (!validQqId(requestId) || requestId.length < 16) throw changed();
    try {
      await platformQqRequest(binding, { action: 'cancel', requestId }, signal);
      return 'cancelled';
    } catch (error) {
      signal?.throwIfAborted();
      const failure = error as { status?: number; code?: string } | null;
      if (failure?.status === 404 || failure?.status === 410) return 'expired';
      if (failure?.code === 'QQ_BOT_CANCEL_UNKNOWN') return 'uncertain';
      if (failure?.status !== 409) throw error;
      // The bot may have consumed this command first. Check once, never
      // withdraw a grant in response to a request cancellation.
      try {
        const latest = await recheckPlatformQq(binding, signal);
        return qqBotGrant(latest) ? 'linked' : 'uncertain';
      } catch {
        signal?.throwIfAborted();
        return 'uncertain';
      }
    }
  });
}

export function checkQqBotLink(binding: QqBinding, signal?: AbortSignal) {
  return manage(binding, signal, async () => {
    const key = JSON.stringify([platformSessionGeneration(), binding.id]);
    const now = Date.now();
    for (const [k, until] of nextCheck) if (until <= now) nextCheck.delete(k);
    const retryAt = nextCheck.get(key);
    if (retryAt) throw Object.assign(new Error('请稍后确认。'), { status: 429, retryAt });
    nextCheck.set(key, now + 3000);
    return !!qqBotGrant(await recheckPlatformQq(binding, signal));
  });
}

export function unlinkQqBot(binding: QqBinding, signal?: AbortSignal) {
  return manage(binding, signal, async () => {
    await platformQqRequest(binding, { action: 'unlink' }, signal);
  });
}

// Never create a game session, grant cloud ownership or start a sync here.
// This endpoint returns only the account projection allowed for the profile.
export async function readQqBotProfile(binding: QqBinding, signal: AbortSignal, refresh = false,
  onDeadline?: (until: number) => void): Promise<LibraryAccount | null> {
  signal.throwIfAborted();
  const current = available(binding);
  const grant = qqBotGrant(current);
  if (!grant) throw changed();
  const session = profileRequests.privateSession;
  const key = JSON.stringify([platformSessionGeneration(), current.id, current.platform, current.gameUid, grant.grantId, grant.expiresAt]);
  const check = () => {
    if (session !== profileRequests.privateSession || !qqBotGrant(currentQqBinding(current))) throw changed();
  };
  const result = await profileRequests.read('qq', key, async (shared, cap) => {
    check();
    try {
      const raw = await platformQqRequest(current, { action: 'profile' }, shared);
      check();
      cap(qqLocalDeadline(grant.expiresAt));
      const account = parseQqBotProfile(raw, current, grant.grantId);
      if (!account || account.partialMatches) cap(Date.now() + 15_000);
      return account;
    } catch (error) {
      if ((error as { status?: number })?.status === 429 && !(error instanceof ProfileRateLimit)) {
        throw new ProfileRateLimit((error as { retryAt?: number }).retryAt ?? Date.now() + 60_000);
      }
      throw error;
    }
  }, signal, refresh);
  signal.throwIfAborted();
  check();
  onDeadline?.(Math.min(qqLocalDeadline(grant.expiresAt), profileRequests.deadline('qq', key)));
  return result;
}
