// Keep the original key for already signed-in browsers. A new random marker
// invalidates older temporary sessions in other tabs without sharing a token.
export const WEB_CLOUD_TOKEN = 'xingshu.web.cloudToken';
export const WEB_CLOUD_MARKER = 'xingshu.web.cloudSession';
type StorageSource = () => Storage;
type Issue = 'read' | 'write' | 'clear' | null;
export interface CloudLogin {
  token: string | null;
  rememberLogin: boolean;
  marker: string | null;
  issue: Issue;
}

function randomMarkerId(): string {
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, b => b.toString(16).padStart(2, '0')).join('');
}

function store(source: StorageSource, key: string, value: string | null) {
  try {
    const storage = source();
    // Avoid replacing an unseen session when reads fail but writes still work.
    storage.getItem(key);
    if (value === null) storage.removeItem(key);
    else storage.setItem(key, value);
    return storage.getItem(key) === value;
  } catch {
    return false;
  }
}

export class WebCloudLoginStore {
  private durable: StorageSource;
  private tab: StorageSource;
  private lastReadable?: CloudLogin;
  private pending?: { target: CloudLogin; observed: CloudLogin };

  constructor(durable: StorageSource, tab: StorageSource) {
    this.durable = durable;
    this.tab = tab;
  }

  private stored(): CloudLogin {
    try {
      const marker = this.durable().getItem(WEB_CLOUD_MARKER);
      if (marker?.startsWith('tab:')) {
        const raw = this.tab().getItem(WEB_CLOUD_TOKEN);
        const row = raw ? JSON.parse(raw) : null;
        const token = row?.marker === marker && typeof row.token === 'string' && row.token ? row.token : null;
        return { token, marker, rememberLogin: !token, issue: null };
      }
      if (marker === 'cleared') return { token: null, marker, rememberLogin: true, issue: 'clear' };
      const token = this.durable().getItem(WEB_CLOUD_TOKEN) || null;
      return { token, marker, rememberLogin: true, issue: null };
    } catch {
      return { token: null, marker: null, rememberLogin: true, issue: 'read' };
    }
  }

  read(): CloudLogin {
    const stored = this.stored();
    if (stored.issue !== 'read') this.lastReadable = stored;
    if (this.pending) {
      // Do not resurrect a failed deletion on a delayed storage event. A
      // genuinely newer sign-in from another tab still supersedes our retry.
      const { observed, target } = this.pending;
      if (stored.issue === 'read' ||
          (observed.marker === stored.marker && observed.token === stored.token)) return target;
      this.pending = undefined;
    }
    return stored;
  }

  save(token: string | null, rememberLogin: boolean): CloudLogin {
    const temporary = !!token && !rememberLogin;
    const marker = token ? (temporary ? 'tab:' : 'saved:') + randomMarkerId() : null;
    const current = store(this.durable, WEB_CLOUD_TOKEN, temporary ? null : token);
    // A quota error can leave the previous account's token intact. Never
    // publish a new saved marker over it, even if the smaller write would fit.
    const removed = !current && !!token && !temporary && store(this.durable, WEB_CLOUD_TOKEN, null);
    const durableMarker = current || temporary ? marker : removed ? null : 'cleared';
    const marked = store(this.durable, WEB_CLOUD_MARKER, durableMarker);
    // A stale tab record cannot be restored without its matching marker.
    const tabSaved = store(this.tab, WEB_CLOUD_TOKEN, temporary ? JSON.stringify({ marker, token }) : null);
    this.pending = undefined;
    if (!current || !marked || (temporary && !tabSaved)) {
      const issue = !token || (!current && !removed) ? 'clear' : 'write';
      // When reads recover compare against the pre-failure session. Never
      // let a past read error give a stale retry priority over a new login.
      const observed = this.stored();
      this.pending = {
        target: { token, marker, rememberLogin, issue },
        observed: observed.issue === 'read' ? this.lastReadable ?? observed : observed,
      };
    }
    return this.read();
  }

  externalChange() {
    const login = this.read();
    if (!login.issue && login.rememberLogin) store(this.tab, WEB_CLOUD_TOKEN, null);
    return login;
  }
}
