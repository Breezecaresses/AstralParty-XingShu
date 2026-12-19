import { invoke } from '@tauri-apps/api/core';
import type { CloudAccount } from '../pages/account/cloudLoginStatus';
import { profileRequests } from './profileRequests.ts';
import { nativeLoginRevision, rejectNativeLogin } from './profileLibrary.ts';

type Identity = { status?: string; account?: CloudAccount | null };

// Keep sign-in observations in one place. A running invoke can outlive
// the component that started it, but never the login it was issued for.
export async function readNativeIdentity(signal?: AbortSignal, refresh = false) {
  const session = profileRequests.privateSession;
  const revision = nativeLoginRevision();
  const identity = await profileRequests.read('cloud', 'native:identity', async shared => {
    const owner = profileRequests.cloudOwner;
    const active = () => !shared.aborted && profileRequests.privateSession === session && revision === nativeLoginRevision();
    try {
      const result = await invoke<Identity>('get_cloud_account');
      const account = result.status === 'signed_out' ? null : result.account ?? null;
      const uid = String(account?.uid ?? '') || null;
      if (!active() || (owner !== profileRequests.cloudOwner && uid !== profileRequests.cloudOwner)) {
        throw new DOMException('Cloud session changed', 'AbortError');
      }
      if (!uid && result.status !== 'signed_out') throw new Error('PROFILE_ID_MISMATCH');
      profileRequests.observeOwner(uid);
      return uid && account ? { ...account, uid } : null;
    } catch (error) {
      if (active() && (!owner || owner === profileRequests.cloudOwner)) rejectNativeLogin(error);
      throw error;
    }
  }, signal, refresh, { native: true, maxAge: 30_000 });
  if (session !== profileRequests.privateSession || revision !== nativeLoginRevision()
      || (identity?.uid ?? null) !== profileRequests.cloudOwner) {
    throw new DOMException('Cloud session changed', 'AbortError');
  }
  return identity;
}
