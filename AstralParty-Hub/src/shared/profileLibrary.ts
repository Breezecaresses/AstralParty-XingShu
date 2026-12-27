import type { LibraryAccount } from './gameLibrary.ts';
import { checkMatchList, profileRequests, REFRESH_DELAY } from './profileRequests.ts';

export interface NativeLibrary {
  identity?: { uid: string; nick?: string; platform?: string } | null;
  account?: LibraryAccount | null;
  sync?: { status: string; stage?: string };
}

export function checkedLibraryAccount(account: LibraryAccount | null | undefined, capExpiry: (until: number) => void) {
  if (!account) return null;
  const matches = checkMatchList(account.snapshot.matches);
  if (!matches) return account;
  capExpiry(Date.now() + REFRESH_DELAY);
  return { ...account, partialMatches: true, snapshot: { ...account.snapshot, matches } };
}

export const NATIVE_LIBRARY = 'native:library';

// A rejected credential must also invalidate a parallel identity/library
// read that started before the rejection, even if neither knew the UID yet.
let nativeRevision = 0;
let nativeIssue: 'expired' | 'forbidden' | 'mismatch' | 'storage' | undefined;
export const nativeLoginRevision = () => nativeRevision;
export const nativeLoginIssue = () => nativeIssue;
profileRequests.subscribePrivate(change => {
  if (change === 'session') nativeIssue = undefined;
});
profileRequests.subscribeOwner(() => {
  if (profileRequests.cloudOwner) nativeIssue = undefined;
});

export function cloudAccessIssue(error: unknown) {
  const reason = error as { code?: string; message?: string } | null;
  switch (reason?.code ?? reason?.message) {
    case 'ACCOUNT_LOGIN_EXPIRED': return 'expired';
    case 'ACCOUNT_LOGIN_FORBIDDEN': return 'forbidden';
    case 'ACCOUNT_LOGIN_STORAGE': return 'storage';
    case 'ACCOUNT_LOGIN_CHANGED':
    case 'PROFILE_ID_MISMATCH': return 'mismatch';
    default: return undefined;
  }
}

export function rejectNativeLogin(error: unknown) {
  const issue = cloudAccessIssue(error);
  if (!issue) return;
  nativeRevision++;
  nativeIssue = issue;
  profileRequests.observeOwner(null);
}

// Account pages, the encyclopedia and the profile must see the same owner
// and validate the same IPC payload before any of them publishes it.
export async function readNativeLibrary(invoke: () => Promise<NativeLibrary>, signal?: AbortSignal, refresh = false) {
  const session = profileRequests.privateSession;
  const revision = nativeLoginRevision();
  const result = await profileRequests.read('cloud', NATIVE_LIBRARY, async (shared, capExpiry) => {
    const owner = profileRequests.cloudOwner;
    const active = () => !shared.aborted && session === profileRequests.privateSession && revision === nativeLoginRevision();
    try {
      const data = await invoke();
      const uid = String(data.identity?.uid ?? '') || null;
      if (!active() || (owner !== profileRequests.cloudOwner && uid !== profileRequests.cloudOwner)) {
        throw new DOMException('Cloud session changed', 'AbortError');
      }
      if (data.account && (!uid || String(data.account.snapshot?.playerId) !== uid)) {
        throw new Error('PROFILE_ID_MISMATCH');
      }
      profileRequests.observeOwner(uid);
      const account = checkedLibraryAccount(data.account, capExpiry);
      if (data.sync?.status === 'running') capExpiry(Date.now());
      return { ...data, identity: data.identity && uid ? { ...data.identity, uid } : null, account };
    } catch (error) {
      if (active() && (!owner || owner === profileRequests.cloudOwner)) rejectNativeLogin(error);
      throw error;
    }
  }, signal, refresh, { native: true });
  if (session !== profileRequests.privateSession || revision !== nativeLoginRevision()
      || (result.identity?.uid ?? null) !== profileRequests.cloudOwner) {
    throw new DOMException('Cloud session changed', 'AbortError');
  }
  return result;
}
