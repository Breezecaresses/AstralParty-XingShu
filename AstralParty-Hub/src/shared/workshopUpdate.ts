import type { WorkshopLocalItemState } from './api/tauri';
import type { WorkshopModFile, WorkshopModItem, WorkshopVersionEntry } from './workshopClient';

const SHA256_RE = /^[a-f0-9]{64}$/i;
const NAME_VERSION_RE = /(?:^|[\s([（【])v(\d+(?:\.\d+){1,3}(?:-[a-z0-9.]+)?)(?:$|[\s)\]）】])/i;

export interface WorkshopModUpdateInfo {
  hasUpdate: boolean;
  needsDetail?: boolean;
  targetVersionId?: string;
  needsVersionChoice?: boolean;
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
  const path = target.trim().toLowerCase();
  return path.includes('\\') ? path.replace(/\\/g, '/') : path;
}

function comparableFile(file: WorkshopModFile) {
  return typeof file?.target === 'string' && typeof file.sha256 === 'string' && SHA256_RE.test(file.sha256);
}

// 旧版安装记录以同一目标的最后一个有效校验值为准。重名时顺序也会影响更新判断。
export function uniqueWorkshopTargets(paths: readonly string[]): boolean {
  if (paths.length < 2) return true;
  const seen = new Set<string>();
  for (const path of paths) {
    const key = normalizeTargetKey(path);
    if (seen.has(key)) return false;
    seen.add(key);
  }
  return true;
}

// IDs identify package variants more precisely than their (often identical) version labels.
// Strip complete version components only. Keep style, platform and edition names intact.
function series(id: string): string {
  return id.toLowerCase().split(/[-_]/)
    .filter((part) => !/^(?:[vr]\d+(?:\.\d+)*|\d+(?:\.\d+)+)$/.test(part))
    .join('-');
}

// Mirror the native installer's accepted workshop routes, including its optional cache tag.
export function isHostedVariant(modId: string, entry: WorkshopVersionEntry): boolean {
  const id = entry.id;
  if (typeof id !== 'string' || !/^[a-z0-9._-]{1,96}$/i.test(id) || id.includes('..')
      || typeof entry.downloadUrl !== 'string' || !SHA256_RE.test(entry.sha256)
      || !Number.isSafeInteger(entry.sizeBytes) || entry.sizeBytes <= 0
      || (entry.reviewStatus && entry.reviewStatus !== 'approved')) return false;
  const root = '/api/workshop/mods/' + modId;
  const path = entry.downloadUrl.replace(/\?h=[a-fA-F0-9]{4,64}$/, '');
  return path === root + '/download' || path === root + '/versions/' + id + '/download';
}

// Web links can carry an exact package ID or a legacy version label. Never break ties by list order.
export function pickWorkshopVersion(files: WorkshopVersionEntry[], requested: string): WorkshopVersionEntry | undefined {
  const key = requested.trim().toLowerCase();
  if (!key) return undefined;
  const ids = files.filter((v) => v.id?.toLowerCase() === key);
  if (ids.length) return ids.length === 1 ? ids[0] : undefined;
  const labels = files.filter((v) => areModVersionsEquivalent(v.version, key));
  return labels.length === 1 ? labels[0] : undefined;
}

// Only order numeric releases and the workshop's common 3.3.0-rN revisions.
// Other labels need publication dates, or an explicit choice when the old file is gone.
function revisionOrder(candidate: string, installed: string): number | undefined {
  const parts = (label: string) => /^(\d+(?:\.\d+)*)(?:-r(\d+))?$/.exec(normalizeModVersion(label));
  const a = parts(candidate), b = parts(installed);
  if (!a || !b) return undefined;
  const left = a[1].split('.').map(Number), right = b[1].split('.').map(Number);
  for (let i = 0; i < Math.max(left.length, right.length); i++) {
    const delta = (left[i] ?? 0) - (right[i] ?? 0);
    if (delta) return delta;
  }
  return Number(a[2] ?? 0) - Number(b[2] ?? 0);
}

function compareVariants(
  local: WorkshopLocalItemState,
  item: WorkshopModItem,
  installedHash: string,
  installedVersion: string,
  platform?: string,
): WorkshopModUpdateInfo {
  const unchanged = { hasUpdate: false, installedVersion: installedVersion || undefined };
  if (!Array.isArray(item.versions)) return { ...unchanged, needsDetail: true };
  const platforms = (v: WorkshopVersionEntry) => v.platforms?.length ? v.platforms : item.platforms;
  const supports = (v: WorkshopVersionEntry) => !platform || platforms(v)?.includes(platform);
  const channel = (v: WorkshopVersionEntry) => v.channel || 'release';
  const platformSet = (v: WorkshopVersionEntry) => [...new Set(platforms(v))].sort().join(',');
  const savedId = local.installedVersionId?.trim().toLowerCase();
  const ids = new Map<string, number>();
  for (const v of item.versions) {
    const key = typeof v?.id === 'string' ? v.id.toLowerCase() : undefined;
    if (key) ids.set(key, (ids.get(key) ?? 0) + 1);
  }
  const entries = item.versions.filter((v) => v && (v.id == null || typeof v.id === 'string') && SHA256_RE.test(v.sha256) && (!v.reviewStatus || v.reviewStatus === 'approved'));
  if (!entries.length) return unchanged;
  const matches = entries.filter((v) => v.sha256.toLowerCase() === installedHash);
  // Identical archives can belong to different styles. A stored ID outranks a shared digest.
  const current = savedId ? matches.find((v) => v.id?.toLowerCase() === savedId)
    : matches.length === 1 ? matches[0] : undefined;
  if (current && (!current.id || !supports(current) || ids.get(current.id.toLowerCase()) !== 1)) return unchanged;
  if (!current && ((matches.length && !savedId) || item.sha256?.toLowerCase() === installedHash
      || (item.versionCount ?? 0) > item.versions.length)) return unchanged;

  const id = current?.id ?? savedId;
  const installable = entries.filter(v => supports(v) && isHostedVariant(item.id, v) && ids.get(v.id!.toLowerCase()) === 1);
  const candidates = installable.filter((v) => {
    if (!id || !v.id || !v.version || !Number.isFinite(Date.parse(v.publishedAt))
        || series(id) !== series(v.id) || v.sha256.toLowerCase() === installedHash) return false;
    if ((v.installKind || item.installKind) !== (current?.installKind || local.installKind)) return false;
    const order = revisionOrder(v.version, current?.version || installedVersion);
    if (order != null && order < 0) return false;
    if (!current) return channel(v) === 'release'
      && (v.id.toLowerCase() === savedId || (order != null && order > 0));
    return channel(v) === channel(current)
      && (!!platform || platformSet(v) === platformSet(current))
      && !areModVersionsEquivalent(current.version, v.version)
      && Date.parse(v.publishedAt) > Date.parse(current.publishedAt);
  });
  if (candidates.length) {
    const newest = candidates.reduce((time, v) => Math.max(time, Date.parse(v.publishedAt)), -Infinity);
    const group = candidates.filter((v) => Date.parse(v.publishedAt) === newest);
    // Bulk publications can share a timestamp. An indistinguishable pair needs a human choice.
    const next = group.reduce((a, b) => (revisionOrder(b.version, a.version) ?? 0) > 0 ? b : a);
    if (group.some((v) => v !== next && v.sha256.toLowerCase() !== next.sha256.toLowerCase()
        && (revisionOrder(next.version, v.version) ?? 0) <= 0)) {
      return { ...unchanged, hasUpdate: true, needsVersionChoice: true };
    }
    return { ...unchanged, hasUpdate: true, remoteVersion: normalizeModVersion(next.version), targetVersionId: next.id };
  }
  // Old receipts without a surviving hash cannot be assigned a variant safely.
  return current || !installable.length ? unchanged : { ...unchanged, hasUpdate: true, needsVersionChoice: true };
}

export function detectWorkshopModUpdate(
  localState?: WorkshopLocalItemState | null,
  workshopItem?: WorkshopModItem | null,
  platform?: string,
): WorkshopModUpdateInfo {
  const update = comparePublishedVersion(localState, workshopItem, platform);
  if (!localState?.needsAdaptation || localState.phase === 'restored') return update;
  return { ...update, needsAdaptation: true, adaptationReason: localState.adaptationReason || '游戏资源已变化，请检查模组兼容性。' };
}

function comparePublishedVersion(
  localState?: WorkshopLocalItemState | null,
  workshopItem?: WorkshopModItem | null,
  platform?: string,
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

  const count = Math.max(workshopItem.versionCount ?? 0, workshopItem.versions?.length ?? 0);
  // Even a single remaining package may be a different variant from the saved one.
  const compareSelection = count > 1 || !!localState.installedVersionId;
  if (compareSelection && !SHA256_RE.test(instSha)) {
    // A name or version label alone cannot distinguish several editions of the same mod.
    return { hasUpdate: false, installedVersion: installedVersion || undefined };
  }
  if (compareSelection && (instSha !== remSha || workshopItem.versions?.length)) {
    return compareVariants(localState, workshopItem, instSha, installedVersion, platform);
  }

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
  if (fileHashes && Array.isArray(workshopItem.files) && workshopItem.files.some(comparableFile)) {
    const paths = Object.keys(fileHashes);
    const installedByTarget = new Map<string, string>();
    if (workshopItem.files.length * 4 < paths.length) {
      // 远端只列了少数目标。倒着找最后一条有效记录，找齐后不用继续扫或复制其他校验值。
      const wanted = new Set<string>();
      for (const file of workshopItem.files) {
        if (comparableFile(file)) wanted.add(normalizeTargetKey(file.target));
      }
      for (let i = paths.length - 1; i >= 0 && wanted.size; i--) {
        const path = paths[i];
        const key = normalizeTargetKey(path);
        if (!wanted.has(key)) continue;
        const hash = fileHashes[path];
        if (!SHA256_RE.test(hash)) continue;
        installedByTarget.set(key, hash);
        wanted.delete(key);
      }
    } else {
      // 完整清单避免 Object.entries 创建成千上万个临时数组。重名时仍由最后一条有效值覆盖。
      for (const path of paths) {
        const key = normalizeTargetKey(path);
        const hash = fileHashes[path];
        if (!installedByTarget.has(key) || SHA256_RE.test(hash)) installedByTarget.set(key, hash);
      }
    }
    if (installedByTarget.size > 0) {
      let matchedAny = false;
      for (const rf of workshopItem.files) {
        if (!comparableFile(rf)) continue;
        const localHash = installedByTarget.get(normalizeTargetKey(rf.target));
        if (typeof localHash !== 'string') continue;
        // 已经验证过远端值。相同的本机值不必再过一次正则，只有不同时才需排除无效记录。
        if (localHash === rf.sha256 || localHash.toLowerCase() === rf.sha256.toLowerCase()) {
          matchedAny = true;
          continue;
        }
        if (SHA256_RE.test(localHash)) {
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
