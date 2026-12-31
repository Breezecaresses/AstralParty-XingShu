/**
 * Canonical `xingshu://` custom URL protocol helpers shared between
 * XingShu Web Workshop, Desktop Hub, and unit tests.
 */

export const XINGSHU_PROTOCOL_SCHEME = 'xingshu';

/** `xingshu://hands`: the in-game hint opens the Desktop Hub guide for seeing teammates' hands. */
export const HANDS_GUIDE_URI = `${XINGSHU_PROTOCOL_SCHEME}://hands`;
/** The in-app route the backend hands over for it. */
export const HANDS_GUIDE_ROUTE = '/hands';

const SAFE_MOD_REF_RE = /^[A-Za-z0-9._-]{1,120}$/;
const SAFE_VERSION_RE = /^[A-Za-z0-9._+-]{1,64}$/;

export interface ParsedModDeepLink {
  modRef: string;
  version?: string;
}

export function isSafeLauncherModRef(raw: string): boolean {
  const s = raw.trim();
  if (!SAFE_MOD_REF_RE.test(s)) return false;
  if (s.includes('..') || s === '.' || s.startsWith('-')) return false;
  return true;
}

export function isSafeLauncherVersion(raw: string): boolean {
  const s = raw.trim();
  if (!SAFE_VERSION_RE.test(s)) return false;
  if (s.includes('..')) return false;
  return true;
}

/**
 * Builds an official `xingshu://mod/<ref>` protocol URI to open a mod detail
 * modal in XingShu Desktop Hub or XingShu Android Launcher for user-confirmed install.
 */
export function buildLauncherModDeepLink(modRef: string, version?: string | null): string {
  const cleanRef = modRef.trim();
  if (!isSafeLauncherModRef(cleanRef)) {
    return `${XINGSHU_PROTOCOL_SCHEME}://open`;
  }
  const base = `${XINGSHU_PROTOCOL_SCHEME}://mod/${encodeURIComponent(cleanRef)}`;
  const cleanVer = (version || '').trim().replace(/^[vV]/, '');
  if (cleanVer && isSafeLauncherVersion(cleanVer)) {
    return `${base}?version=${encodeURIComponent(cleanVer)}`;
  }
  return base;
}

/**
 * Builds the in-app SPA route used by Desktop Hub to open a mod detail modal.
 */
export function buildLauncherRouteForMod(modRef: string, version?: string | null): string {
  const cleanRef = modRef.trim();
  if (!isSafeLauncherModRef(cleanRef)) {
    return '/extensions/launcher';
  }
  const params = new URLSearchParams();
  params.set('openMod', cleanRef);
  const cleanVer = (version || '').trim().replace(/^[vV]/, '');
  if (cleanVer && isSafeLauncherVersion(cleanVer)) {
    params.set('openVer', cleanVer);
  }
  return `/extensions/launcher?${params.toString()}`;
}

/**
 * Parses and strictly validates an incoming `xingshu://` URI.
 * Supports:
 *   - xingshu://mod/<slug-or-id>
 *   - xingshu://mod/<slug-or-id>?version=<ver>
 *   - xingshu://open/mod/<slug-or-id>
 */
export function parseLauncherDeepLink(raw: string): ParsedModDeepLink | null {
  const trimmed = (raw || '').trim();
  if (!trimmed || trimmed.length > 512) return null;
  if (trimmed.includes('..') || /%2e/i.test(trimmed) || trimmed.includes('\\')) return null;
  let parsed: URL;
  try {
    parsed = new URL(trimmed);
  } catch {
    return null;
  }
  if (parsed.protocol.toLowerCase() !== `${XINGSHU_PROTOCOL_SCHEME}:`) {
    return null;
  }
  const host = parsed.hostname.toLowerCase();
  const segments = parsed.pathname
    .split('/')
    .map((s) => {
      try {
        return decodeURIComponent(s).trim();
      } catch {
        return '';
      }
    })
    .filter(Boolean);

  let modRef = '';
  if (host === 'mod' && segments.length === 1) {
    modRef = segments[0];
  } else if (host === 'open' && segments.length === 2 && segments[0].toLowerCase() === 'mod') {
    modRef = segments[1];
  } else {
    return null;
  }

  if (!isSafeLauncherModRef(modRef)) return null;

  const rawVer = (parsed.searchParams.get('version') || parsed.searchParams.get('ver') || '').trim().replace(/^[vV]/, '');
  const version = rawVer && isSafeLauncherVersion(rawVer) ? rawVer : undefined;
  return version ? { modRef, version } : { modRef };
}

/**
 * Triggers the `xingshu://` custom protocol from a web browser.
 */
export function launchProtocolUriInBrowser(uri: string): void {
  if (typeof window === 'undefined' || !uri.startsWith(`${XINGSHU_PROTOCOL_SCHEME}://`)) {
    return;
  }
  window.location.href = uri;
}
