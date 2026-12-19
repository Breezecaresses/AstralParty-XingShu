import { qqNow } from './qqBotClock.ts';

// The platform advertises support per verified binding. In particular,
// qqAuthorized from the separate game login never creates a platform grant.
type Base = { version: 1; scope: 'profile.read' };
export type QqBotGrant = Base & { status: 'linked'; grantId: string; expiresAt: number };
export type QqBotAccess = QqBotGrant | (Base & {
  status: 'unlinked' | 'expired' | 'revoked';
  grantId?: string;
  expiresAt?: number;
});
export interface QqBinding {
  id?: string;
  gameUid: string;
  platform: string;
  verified?: boolean;
  qqBotAccess?: QqBotAccess | null;
}

export const validQqId = (id: unknown): id is string =>
  typeof id === 'string' && !id.includes('..')
  && /^[a-zA-Z0-9_:-](?:[a-zA-Z0-9_.:-]{0,126}[a-zA-Z0-9_:-])?$/.test(id);

const cn = new Set(['STEAM_CN', 'STEAM', 'TAPTAP', 'BILIBILI', 'WEGAME', 'ANDROID_CN', 'IOS_CN', 'PHONE_CN']);
export function eligibleForQq(binding: QqBinding) {
  return binding.verified === true && validQqId(binding.id) && cn.has(binding.platform)
    && typeof binding.gameUid === 'string' && /^[1-9]\d{0,15}$/.test(binding.gameUid)
    && Number.isSafeInteger(Number(binding.gameUid));
}

export function qqBotAccess(binding: QqBinding): QqBotAccess | undefined {
  const value = binding.qqBotAccess;
  if (!eligibleForQq(binding) || !value || value.version !== 1 || value.scope !== 'profile.read') return;
  const { status, grantId, expiresAt } = value;
  const base = { version: 1, scope: 'profile.read' } as const;
  if (status === 'unlinked' || status === 'revoked') return { ...base, status };
  if (status !== 'linked' && status !== 'expired') return;
  if (status === 'expired' && grantId == null) return { ...base, status };
  if (!validQqId(grantId) || typeof expiresAt !== 'number' || !Number.isSafeInteger(expiresAt)
    || expiresAt <= 0 || expiresAt > 8_640_000_000_000_000) return;
  return { ...base, status, grantId, expiresAt };
}

export function qqBotGrant(binding: QqBinding): QqBotGrant | undefined {
  const access = qqBotAccess(binding);
  return access?.status === 'linked' && access.expiresAt > qqNow() ? access : undefined;
}

// Time passage is handled by the view's expiry timer. Compare the original
// server state here so a repeated /me is not mistaken for a binding change.
export function sameQqAccess(left: QqBinding, right: QqBinding) {
  const a = qqBotAccess(left), b = qqBotAccess(right);
  return a?.status === b?.status && a?.grantId === b?.grantId && a?.expiresAt === b?.expiresAt;
}
