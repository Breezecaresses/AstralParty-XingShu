import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { invoke, isTauri } from '@tauri-apps/api/core';
import { api } from './api/tauri';
import type { GameInstallation } from './types';
import { isTauriRuntime } from './runtime';

export interface EncyclopediaInstalledMod {
  modId: string;
  modName: string;
  source: string;
  enabled: boolean;
  assetCount: number;
}

export interface EncyclopediaAssetOverride {
  kind: 'character' | 'card' | 'chip' | 'map' | string;
  entityId: string;
  slot?: string | null;
  assetName: string;
  modId: string;
  modName: string;
  source: string;
  enabled: boolean;
  bundlePath: string;
  sha256: string;
}

export interface EncyclopediaModOverridesReport {
  installationId: string;
  installedMods: EncyclopediaInstalledMod[];
  overrides: EncyclopediaAssetOverride[];
}

// Four books read the same report. Share only pending reads, since installed
// mods may change between visits even if the game folder stays the same.
const reports = new Map<string, Promise<EncyclopediaModOverridesReport>>();
function readReport(installationId: string) {
  const active = reports.get(installationId);
  if (active) return active;
  const request = invoke<EncyclopediaModOverridesReport>('get_encyclopedia_mod_overrides', { installationId })
    .finally(() => reports.delete(installationId));
  reports.set(installationId, request);
  return request;
}

async function resolveActiveInstallationId(): Promise<string> {
  if (!isTauriRuntime() || !isTauri()) return '';
  try {
    const games = await invoke<GameInstallation[]>('list_extension_targets').catch(
      () => [] as GameInstallation[],
    );
    const primary = games.length ? null : await api.getPrimaryGame().catch(() => null);
    const list = games.length ? games : primary ? [primary] : [];
    if (!list.length) return '';
    const savedChannel =
      typeof localStorage !== 'undefined'
        ? localStorage.getItem('extensions.channel') || localStorage.getItem('xingshu.target.channel') || ''
        : '';
    const savedInst =
      typeof localStorage !== 'undefined' && savedChannel
        ? localStorage.getItem(`extensions.target.${savedChannel}`) ||
          localStorage.getItem(`xingshu.target.installation.${savedChannel}`) ||
          ''
        : '';
    const picked =
      list.find((g: GameInstallation) => g.id === savedInst) ||
      list.find((g: GameInstallation) => savedChannel && g.platform === savedChannel) ||
      list[0];
    return picked?.id || '';
  } catch {
    return '';
  }
}

export function useEncyclopediaModOverrides(kind: 'character' | 'card' | 'chip' | 'map', selectedId?: string) {
  const [result, setResult] = useState<{ selectedId?: string; installationId: string; report: EncyclopediaModOverridesReport | null }>();
  const current = result?.selectedId === selectedId ? result : undefined;
  const installationId = current?.installationId ?? '';
  const report = current?.report;
  const revision = useRef(0);
  const [loading, setLoading] = useState(false);

  const refresh = useCallback(async () => {
    if (!isTauriRuntime() || !isTauri()) return;
    const mine = ++revision.current;
    setLoading(true);
    let instId = '';
    try {
      instId = selectedId ?? await resolveActiveInstallationId();
      if (mine !== revision.current) return;
      const next = instId ? await readReport(instId) : null;
      if (mine === revision.current) {
        setResult({ selectedId, installationId: instId, report: next?.installationId === instId ? next : null });
      }
    } catch {
      if (mine === revision.current) setResult({ selectedId, installationId: instId, report: null });
    } finally {
      if (mine === revision.current) setLoading(false);
    }
  }, [selectedId]);

  useEffect(() => {
    void refresh();
    return () => { revision.current++; };
  }, [refresh]);

  const filteredOverrides = useMemo(() => {
    if (!report) return [];
    return report.overrides.filter((item) => item.kind === kind);
  }, [kind, report]);

  const overridesByEntity = useMemo(() => {
    const map = new Map<string, EncyclopediaAssetOverride[]>();
    for (const item of filteredOverrides) {
      const bucket = map.get(item.entityId) ?? [];
      bucket.push(item);
      map.set(item.entityId, bucket);
    }
    return map;
  }, [filteredOverrides]);

  const overridesByAsset = useMemo(() => {
    const map = new Map<string, EncyclopediaAssetOverride[]>();
    for (const item of filteredOverrides) {
      const bucket = map.get(item.assetName.toLowerCase()) ?? [];
      bucket.push(item);
      map.set(item.assetName.toLowerCase(), bucket);
    }
    return map;
  }, [filteredOverrides]);

  const activeMods = useMemo(() => {
    const ids = new Set(filteredOverrides.map((o) => o.modId));
    return (report?.installedMods ?? []).filter((m) => ids.has(m.modId));
  }, [filteredOverrides, report?.installedMods]);

  return {
    installationId,
    loading,
    refresh,
    installedMods: activeMods,
    allInstalledMods: report?.installedMods ?? [],
    overrides: filteredOverrides,
    overridesByEntity,
    overridesByAsset,
    replacedCount: overridesByEntity.size,
  };
}

// Cache a bounded amount of original, encoded artwork. Do not retain a
// path-only preview across report changes when no content hash is available.
const MAX_PREVIEWS = 64;
const MAX_PREVIEW_CHARS = 24 * 1024 * 1024;
const MAX_ACTIVE = 3;
const previewCache = new Map<string, string>();
let cachedChars = 0;
const unsigned = new WeakMap<EncyclopediaAssetOverride, number>();
let nextUnsigned = 0;
function previewKey(installationId: string, override: EncyclopediaAssetOverride) {
  let version: string | number = override.sha256;
  if (!version) {
    version = unsigned.get(override) ?? ++nextUnsigned;
    unsigned.set(override, version);
  }
  return JSON.stringify([installationId, version, override.bundlePath, override.assetName]);
}

function remember(key: string, value: string) {
  if (!value || value.length > MAX_PREVIEW_CHARS) return;
  const previous = previewCache.get(key);
  if (previous) {
    cachedChars -= previous.length;
    previewCache.delete(key);
  }
  previewCache.set(key, value);
  cachedChars += value.length;
  while (cachedChars > MAX_PREVIEW_CHARS || previewCache.size > MAX_PREVIEWS) {
    const oldest = previewCache.keys().next().value!;
    cachedChars -= previewCache.get(oldest)!.length;
    previewCache.delete(oldest);
  }
}

type Receiver = (src: string | null) => void;
type Preview = {
  key: string;
  installationId: string;
  override: EncyclopediaAssetOverride;
  listeners: Set<Receiver>;
};
const previews = new Map<string, Preview>();
const waiting = new Set<Preview>();
const featured = new Map<Preview, number>();
let active = 0;

// A visible detail and its thumbnail share the extraction. Keep the original
// queue position so scrolling away or changing selection undoes the boost.
function preferDetail(key: string) {
  const task = previews.get(key);
  if (!task || !waiting.has(task)) return;
  featured.set(task, (featured.get(task) ?? 0) + 1);
  return () => {
    const count = featured.get(task) ?? 0;
    if (count > 1) featured.set(task, count - 1);
    else featured.delete(task);
  };
}

// The host reads and unpacks a bundle for each miss. Scrolling past a tile
// before its turn should never start a new extraction for that tile.
function pump() {
  if (!waiting.size || active >= MAX_ACTIVE) return;
  if (document.hidden) {
    document.addEventListener('visibilitychange', pump, { once: true });
    return;
  }
  while (waiting.size && active < MAX_ACTIVE) {
    const task = featured.keys().next().value ?? waiting.values().next().value!;
    featured.delete(task);
    waiting.delete(task);
    active++;
    void extract(task);
  }
}

async function extract(task: Preview) {
  const { key, installationId, override, listeners } = task;
  let src: string | null = null;
  try {
    src = await invoke<string>('get_mod_texture_preview', {
      installationId, bundlePath: override.bundlePath, assetName: override.assetName, sha256: override.sha256 || null,
    });
    if (src && listeners.size && override.sha256) remember(key, src);
  } catch {
    // Leave the original game art in place. A later visit may retry.
  } finally {
    active--;
    previews.delete(key);
    for (const listener of listeners) listener(src);
    pump();
  }
}

function requestPreview(key: string, installationId: string, override: EncyclopediaAssetOverride, receive: Receiver) {
  const existing = previewCache.get(key);
  if (existing) {
    previewCache.delete(key);
    previewCache.set(key, existing);
    receive(existing);
    return;
  }
  let task = previews.get(key);
  if (!task) {
    task = { key, installationId, override, listeners: new Set() };
    previews.set(key, task);
    waiting.add(task);
  }
  task.listeners.add(receive);
  pump();
  return () => {
    task.listeners.delete(receive);
    if (!task.listeners.size && waiting.delete(task)) {
      featured.delete(task);
      previews.delete(key);
    }
    if (!waiting.size) document.removeEventListener('visibilitychange', pump);
  };
}

export function useModTexturePreview(
  installationId: string,
  override?: EncyclopediaAssetOverride | null,
  enabled: boolean | 'cached' = true,
  visibleDetail = false,
): { src: string | null; loading: boolean } {
  const available = enabled && installationId && isTauriRuntime() && isTauri();
  const key = available && enabled === true && override ? previewKey(installationId, override) : '';
  const [loaded, setLoaded] = useState<{ key: string; src: string | null } | null>(null);
  useEffect(() => {
    if (!key || !override) {
      setLoaded(null);
      return;
    }
    return requestPreview(key, installationId, override, src => setLoaded({ key, src }));
  }, [key, installationId, override]);
  // Changing visibility within the preload margin must not resubscribe.
  useEffect(() => {
    if (visibleDetail && key) return preferDetail(key);
  }, [key, override, visibleDetail]);

  // A reused cell can point to another card before React cleans up its
  // previous effect. Never paint the previous card under the new name.
  if (available && enabled === 'cached' && override?.sha256) {
    // Before the first intersection, never subscribe to an extraction or retain the image in state.
    return { src: previewCache.get(previewKey(installationId, override)) ?? null, loading: false };
  }
  if (!key) return { src: null, loading: false };
  if (loaded?.key === key) return { src: loaded.src, loading: false };
  const src = previewCache.get(key) ?? null;
  return { src, loading: !src };
}
