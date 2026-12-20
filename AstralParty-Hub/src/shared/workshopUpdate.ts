import type { WorkshopLocalItemState } from './api/tauri';
import type { WorkshopModItem } from './workshopClient';

const SHA256_RE = /^[a-f0-9]{64}$/i;
const NAME_VERSION_RE = /(?:^|[\s([（【])v(\d+(?:\.\d+){1,3}(?:-[a-z0-9.]+)?)(?:$|[\s)\]）】])/i;

export interface WorkshopModUpdateInfo {
  hasUpdate: boolean;
  needsAdaptation?: boolean;
  adaptationReason?: string;
  installedVersion?: string;
  remoteVersion?: string;
}

export function normalizeModVersion(raw?: string | null): string {
  if (!raw) return '';
  let s = raw.trim();
  while (s.startsWith('v') || s.startsWith('V')) {
    s = s.slice(1).trim();
  }
  return s.toLowerCase();
}

export function areModVersionsEquivalent(a?: string | null, b?: string | null): boolean {
  const na = normalizeModVersion(a);
  const nb = normalizeModVersion(b);
  if (na === nb) return true;
  if (!na || !nb) return false;
  const pa = na.split('.');
  const pb = nb.split('.');
  if (pa.every((p) => /^\d+$/.test(p)) && pb.every((p) => /^\d+$/.test(p))) {
    const len = Math.max(pa.length, pb.length);
    for (let i = 0; i < len; i += 1) {
      const va = i < pa.length ? Number(pa[i]) : 0;
      const vb = i < pb.length ? Number(pb[i]) : 0;
      if (va !== vb) return false;
    }
    return true;
  }
  return false;
}

function extractVersionFromName(name?: string | null): string {
  if (!name) return '';
  const match = name.match(NAME_VERSION_RE);
  return match ? normalizeModVersion(match[1]) : '';
}

function normalizeTargetKey(target: string): string {
  return target.trim().replace(/\\/g, '/').toLowerCase();
}

export function detectWorkshopModUpdate(
  localState?: WorkshopLocalItemState | null,
  workshopItem?: WorkshopModItem | null,
): WorkshopModUpdateInfo {
  const update = comparePublishedVersion(localState, workshopItem);
  if (!localState?.needsAdaptation || localState.phase === 'restored') return update;
  return { ...update, needsAdaptation: true, adaptationReason: localState.adaptationReason || '游戏资源已变化，请检查模组兼容性。' };
}

function comparePublishedVersion(
  localState?: WorkshopLocalItemState | null,
  workshopItem?: WorkshopModItem | null,
): WorkshopModUpdateInfo {
  if (!localState || !workshopItem) {
    return { hasUpdate: false };
  }
  if (localState.source === 'library') {
    return { hasUpdate: false };
  }
  if (!['installed', 'disabled', 'prepared', 'downloaded'].includes(localState.phase)) {
    return { hasUpdate: false };
  }
  if (workshopItem.id.startsWith('xingshu.launcher.')) {
    // Official launcher modules are upgraded via the core runtime manifest.
    return { hasUpdate: false };
  }
  if (!workshopItem.downloadable) {
    return { hasUpdate: false };
  }

  const remoteVersion = normalizeModVersion(workshopItem.version);
  const installedVersion = normalizeModVersion(localState.installedVersion) || extractVersionFromName(localState.name);
  const instSha = (localState.installedSha256 || '').trim().toLowerCase();
  const remSha = (workshopItem.sha256 || '').trim().toLowerCase();

  // Primary signal: exact package SHA-256 comparison when both sides have valid hashes.
  if (SHA256_RE.test(instSha) && SHA256_RE.test(remSha)) {
    return {
      hasUpdate: instSha !== remSha,
      installedVersion: installedVersion || undefined,
      remoteVersion: remoteVersion || undefined,
    };
  }

  // Secondary signal: explicit stored version comparison.
  const explicitInstVer = normalizeModVersion(localState.installedVersion);
  if (explicitInstVer && remoteVersion) {
    return {
      hasUpdate: !areModVersionsEquivalent(explicitInstVer, remoteVersion),
      installedVersion: explicitInstVer,
      remoteVersion,
    };
  }

  // Legacy receipt fallback 1: compare installed target file hashes against remote file hashes.
  const fileHashes = localState.installedFileHashes;
  if (fileHashes && workshopItem.files && workshopItem.files.length > 0) {
    const installedByTarget = new Map<string, string>();
    for (const [target, hash] of Object.entries(fileHashes)) {
      if (SHA256_RE.test(hash)) {
        installedByTarget.set(normalizeTargetKey(target), hash.toLowerCase());
      }
    }
    if (installedByTarget.size > 0) {
      let matchedAny = false;
      for (const rf of workshopItem.files) {
        if (!SHA256_RE.test(rf.sha256 || '')) continue;
        const localHash = installedByTarget.get(normalizeTargetKey(rf.target));
        if (!localHash) continue;
        matchedAny = true;
        if (localHash !== rf.sha256.toLowerCase()) {
          return {
            hasUpdate: true,
            installedVersion: installedVersion || undefined,
            remoteVersion: remoteVersion || undefined,
          };
        }
      }
      if (matchedAny) {
        return {
          hasUpdate: false,
          installedVersion: installedVersion || undefined,
          remoteVersion: remoteVersion || undefined,
        };
      }
    }
  }

  // Legacy receipt fallback 2: compare explicit version token in legacy receipt name (e.g. "Mod v1.3") vs remote version ("1.4.0").
  const nameVer = extractVersionFromName(localState.name);
  if (nameVer && remoteVersion && !areModVersionsEquivalent(nameVer, remoteVersion)) {
    return {
      hasUpdate: true,
      installedVersion: nameVer,
      remoteVersion,
    };
  }

  return {
    hasUpdate: false,
    installedVersion: installedVersion || undefined,
    remoteVersion: remoteVersion || undefined,
  };
}
