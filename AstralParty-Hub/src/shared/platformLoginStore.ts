import { invoke } from '@tauri-apps/api/core';
import type { PlatformSavedAccount, PlatformUser } from './platformAccountClient.ts';
import { isTauriRuntime } from './runtime.ts';

// Keep the existing web keys. No password, binding, game session or profile
// history belongs in the platform account picker.
export const TOKEN_STORAGE_KEY = 'xingshu.platform.token';
export const SAVED_ACCOUNTS_KEY = 'xingshu.platform.savedAccounts';
export const TEMPORARY_LOGIN_KEY = 'xingshu.platform.temporaryLogin';
const BLOCK_NATIVE_RESTORE = 'xingshu.platform.pendingRemoval';
export type PersistenceIssue = 'read' | 'write' | 'clear' | null;
export interface LoginState {
  token: string;
  rememberLogin: boolean;
  savedAccounts: PlatformSavedAccount[];
}

const empty = (): LoginState => ({ token: '', rememberLogin: true, savedAccounts: [] });
export const validPlatformToken = (token: unknown): token is string =>
  typeof token === 'string' && /^[\x21-\x7e]{1,8192}$/.test(token);

export function savedLogin(user: PlatformUser | PlatformSavedAccount['user'], token: string): PlatformSavedAccount {
  const { id, username, displayName, avatarUrl, avatarColor } = user;
  return { token, user: { id, username: username || '', displayName: displayName || '',
    avatarUrl: avatarUrl || null, avatarColor: avatarColor || '' } };
}

function accounts(value: unknown): PlatformSavedAccount[] {
  if (!Array.isArray(value)) return [];
  const result: PlatformSavedAccount[] = [];
  for (const item of value) {
    if (!validPlatformToken(item?.token) || typeof item.user?.id !== 'string' || !item.user.id ||
        result.some(entry => entry.user.id === item.user.id || entry.token === item.token)) continue;
    const user = item.user;
    if (![user.username, user.displayName, user.avatarColor, user.avatarUrl].every(x => x == null || typeof x === 'string')) continue;
    result.push(savedLogin(user, item.token));
    if (result.length === 6) break;
  }
  return result;
}

function read(key: string, temporary = false) {
  try { return (temporary ? sessionStorage : localStorage).getItem(key) || ''; }
  catch { return ''; }
}

export function writeLocal(key: string, value: string, temporary = false) {
  try {
    const storage = temporary ? sessionStorage : localStorage;
    if (value) storage.setItem(key, value);
    else storage.removeItem(key);
    return (storage.getItem(key) || '') === value;
  } catch { return false; }
}

// A tab can be duplicated together with its sessionStorage. Only a random
// change marker is shared for temporary logins, never the temporary token.
function webToken() {
  const permanent = read(TOKEN_STORAGE_KEY);
  if (permanent) return validPlatformToken(permanent) ? permanent : '';
  const marker = read(TEMPORARY_LOGIN_KEY, true);
  if (!marker || marker !== read(TEMPORARY_LOGIN_KEY)) return '';
  const token = read(TOKEN_STORAGE_KEY, true);
  return validPlatformToken(token) ? token : '';
}

function webAccounts() {
  try { return accounts(JSON.parse(read(SAVED_ACCOUNTS_KEY) || '[]')); }
  catch { return []; }
}

function writeWebAccounts(savedAccounts: PlatformSavedAccount[]) {
  return writeLocal(SAVED_ACCOUNTS_KEY, savedAccounts.length ? JSON.stringify(savedAccounts) : '');
}

type NativeState = Pick<LoginState, 'token' | 'savedAccounts'>;
function decodeNative(value: string): NativeState {
  const data = JSON.parse(value);
  if (!data || (data.token !== '' && !validPlatformToken(data.token))) throw new Error('Invalid saved login');
  return { token: data.token, savedAccounts: accounts(data.savedAccounts) };
}

// Each WebView/tab has its own in-memory owner. A browser normally rereads
// shared storage synchronously to catch delayed cross-tab notifications.
export class PlatformLoginStore {
  private readonly native = isTauriRuntime();
  private memory?: LoginState;
  private restoring?: Promise<void>;
  private queued = Promise.resolve();
  private revision = 0;
  private nativeDenied = false;
  issue: PersistenceIssue = null;

  get ready() { return !this.native || !!this.memory; }
  get token() { return this.memory?.token ?? (this.native ? '' : webToken()); }
  get rememberLogin() {
    if (this.memory) return this.memory.rememberLogin;
    return this.native || !this.token || !!read(TOKEN_STORAGE_KEY);
  }
  get savedAccounts() { return this.memory?.savedAccounts ?? (this.native ? [] : webAccounts()); }

  // If a web write failed we may be operating in memory. A later change in
  // another tab must still revoke that fallback and any pending retry.
  externalChange() {
    if (this.native) return;
    this.memory = undefined;
    this.issue = null;
  }

  restore() {
    if (!this.ready && !this.restoring) this.restoring = this.readNative();
    return this.restoring;
  }

  private async readNative() {
    try {
      const temporary = read(TOKEN_STORAGE_KEY, true);
      const raw = await invoke<string | null>('get_platform_login_state', {
        restoreForObserver: !read(BLOCK_NATIVE_RESTORE),
        temporaryToken: validPlatformToken(temporary) ? temporary : null,
      });
      if (this.memory) return; // A login/logout superseded this read.
      // Older desktop versions only supported this window's session.
      // Never import a plaintext browser login into the desktop vault.
      writeLocal(TOKEN_STORAGE_KEY, '');
      writeLocal(SAVED_ACCOUNTS_KEY, '');
      const blocked = !!read(BLOCK_NATIVE_RESTORE);
      const saved = raw && !blocked ? decodeNative(raw) : empty();
      this.memory = { ...saved, rememberLogin: !!saved.token || !validPlatformToken(temporary),
        token: saved.token || (validPlatformToken(temporary) ? temporary : '') };
      if (blocked) this.issue = 'clear';
    } catch (error) {
      if (this.memory) return;
      this.memory = empty();
      this.nativeDenied = (error as { code?: string })?.code === 'PLATFORM_LOGIN_DENIED';
      if (!this.nativeDenied) this.issue = 'read';
    }
  }

  // Forgetting an inactive account must not rotate the temporary marker of
  // a different tab, or republish a stale active token.
  savePicker(savedAccounts: PlatformSavedAccount[]): Promise<void> {
    if (this.native || this.memory) {
      return this.save({ token: this.token, rememberLogin: this.rememberLogin, savedAccounts }, 'clear');
    }
    if (!writeWebAccounts(savedAccounts)) throw new Error('未能移除已保存的账号。');
    return Promise.resolve();
  }

  // Update the caller's authority synchronously. A late I/O completion may
  // never publish an older login, even across a rapid A -> B -> logout.
  save(state: LoginState, failure: 'write' | 'clear'): Promise<void> {
    const revision = ++this.revision;
    this.memory = state;
    this.issue = null;
    const durable = { token: state.rememberLogin ? state.token : '', savedAccounts: state.savedAccounts };
    const temporary = state.rememberLogin ? '' : state.token;
    if (!this.native) {
      const marker = temporary ? crypto.getRandomValues(new Uint32Array(4)).join('-') : '';
      const saved = writeWebAccounts(durable.savedAccounts);
      const tokenSaved = writeLocal(TOKEN_STORAGE_KEY, durable.token);
      const markerSaved = writeLocal(TEMPORARY_LOGIN_KEY, marker);
      const sessionSaved = writeLocal(TOKEN_STORAGE_KEY, temporary, true);
      const tabMarked = writeLocal(TEMPORARY_LOGIN_KEY, marker, true);
      if (saved && tokenSaved && markerSaved && (!temporary || (sessionSaved && tabMarked))) this.memory = undefined;
      else {
        // A quota failure must not silently restore a different previous user.
        if (!tokenSaved && read(TOKEN_STORAGE_KEY) !== durable.token) writeLocal(TOKEN_STORAGE_KEY, '');
        this.issue = failure;
      }
      return Promise.resolve();
    }
    if (this.nativeDenied) {
      this.issue = failure;
      return Promise.resolve();
    }
    // The marker contains no credentials. It also covers a process exit
    // between removing local access and the native deletion reaching disk.
    writeLocal(BLOCK_NATIVE_RESTORE, '1');
    writeLocal(SAVED_ACCOUNTS_KEY, '', true);
    const sessionSaved = writeLocal(TOKEN_STORAGE_KEY, temporary, true);
    const value = durable.token || durable.savedAccounts.length ? JSON.stringify(durable) : null;
    this.queued = this.queued.then(async () => {
      try {
        await invoke('set_platform_login_state', { value, temporaryToken: temporary || null });
        if (revision !== this.revision) return;
        if (!writeLocal(BLOCK_NATIVE_RESTORE, '') && read(BLOCK_NATIVE_RESTORE)) this.issue = failure;
        if (temporary && !sessionSaved) this.issue = 'write';
      } catch {
        if (revision === this.revision) this.issue = failure;
      }
    });
    return this.queued;
  }
}
