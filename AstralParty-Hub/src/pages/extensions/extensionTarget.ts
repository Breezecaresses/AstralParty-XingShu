import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from '../../shared/runtime';
import type { GameInstallation } from '../../shared/types';

export const extensionChannels = [['STEAM_CN', 'Steam 国服'], ['STEAM_GLOBAL', 'Steam 国际服'], ['TAPTAP', 'TapTap Windows'], ['BILIBILI', '哔哩哔哩'], ['WEGAME', 'WeGame']] as const;
const message = (e: unknown) => e && typeof e === 'object' && 'message' in e ? String(e.message) : String(e);

const TARGETS_CACHE_TTL_MS = 60_000;
let cachedTargetsAt: number | null = null;
let activeScan: {
  force: boolean;
  promise: Promise<void>;
  release: (replacement?: Promise<void>) => void;
  registered: Map<string, GameInstallation>;
} | undefined;
let selectionRevision = 0;
// 外壳的启动栏和各个页面各有一份这个钩子，改了渠道或目录要互相通知，免得两边显示不一致。
const TARGET_SYNC_EVENT = 'xingshu:extension-target';
const announceTargetChange = () => { if (typeof window !== 'undefined') window.dispatchEvent(new Event(TARGET_SYNC_EVENT)); };

// 扫描与其状态共用一份。任一入口替换了慢扫描，其他入口也随最新请求结束等待。
let snapshot = { targets: [] as GameInstallation[], defaults: new Map<string, string>(), scanning: false, error: '' };
const read = () => snapshot;
const listeners = new Set<() => void>();
function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}
function publish(next: Omit<typeof snapshot, 'defaults'>) {
  if (next.targets === snapshot.targets) {
    snapshot = { ...snapshot, ...next };
  } else {
    // 扫描会按更新时间重排。只要原来默认的目录仍然有效，就不因顺序变化换到另一份游戏。
    const targets = next.targets.filter(game => game.is_valid !== false);
    const defaults = new Map<string, string>();
    for (const { platform, id } of targets) {
      if (!defaults.has(platform) || snapshot.defaults.get(platform) === id) defaults.set(platform, id);
    }
    snapshot = { ...next, targets, defaults };
  }
  listeners.forEach(listener => listener());
}
function withTarget(targets: GameInstallation[], game: GameInstallation) {
  return targets.some(g => g.id === game.id)
    ? targets.map(g => g.id === game.id ? game : g)
    : [...targets, game];
}
function refresh(force = false) {
  if (!isTauriRuntime()) return Promise.resolve();
  if (activeScan && (!force || (activeScan.force && !activeScan.registered.size))) return activeScan.promise;
  if (!force && !snapshot.error && cachedTargetsAt !== null && Date.now() - cachedTargetsAt < TARGETS_CACHE_TTL_MS) {
    return Promise.resolve();
  }
  // 登记完成后立即解除等待，保留这轮扫描发现的其他位置。更晚的强制扫描仍然优先。
  const registered = new Map<string, GameInstallation>();
  let release!: (replacement?: Promise<void>) => void;
  const replaced = new Promise<void>(resolve => { release = resolve; });
  const scan = invoke<GameInstallation[]>('list_extension_targets').then(targets => {
    if (activeScan?.promise !== promise) return;
    activeScan = undefined;
    cachedTargetsAt = Date.now();
    for (const game of registered.values()) targets = withTarget(targets, game);
    publish({ targets, scanning: false, error: '' });
    announceTargetChange();
  }, e => {
    if (activeScan?.promise !== promise) return;
    activeScan = undefined;
    if (!registered.size) publish({ ...snapshot, scanning: false, error: message(e) });
  });
  const promise = Promise.race([scan, replaced]);
  activeScan?.release(promise);
  activeScan = { force, promise, release, registered };
  publish({ ...snapshot, scanning: true });
  return promise;
}

export function useExtensionTarget() {
  const [channel, setChannelState] = useState(() => localStorage.getItem('extensions.channel') || 'STEAM_CN');
  const { targets, defaults, scanning, error: scanError } = useSyncExternalStore(subscribe, read, read);
  const [id, setId] = useState(() => localStorage.getItem(`extensions.target.${channel}`) || '');
  const [path, setPathState] = useState('');
  const [saveError, setSaveError] = useState('');
  const [saving, setSaving] = useState(false);
  const savingRef = useRef(false);
  const edit = useRef(0);
  const setPath = useCallback((value: string) => { edit.current++; setPathState(value); setSaveError(''); }, []);
  const draftChannel = useRef(channel);
  useEffect(() => { void refresh(); }, []);
  useEffect(() => {
    const sync = () => {
      const nextChannel = localStorage.getItem('extensions.channel') || 'STEAM_CN';
      if (draftChannel.current !== nextChannel) {
        draftChannel.current = nextChannel;
        setPath('');
      }
      setChannelState(nextChannel);
      setId(localStorage.getItem(`extensions.target.${nextChannel}`) || '');
    };
    window.addEventListener(TARGET_SYNC_EVENT, sync);
    return () => window.removeEventListener(TARGET_SYNC_EVENT, sync);
  }, [setPath]);
  const options = targets.filter(g => g.platform === channel);
  const selected = options.find(g => g.id === id) || options.find(g => g.id === defaults.get(channel));
  const select = (value: string) => {
    selectionRevision++;
    setId(value);
    localStorage.setItem(`extensions.target.${channel}`, value);
    announceTargetChange();
  };
  const setChannel = (value: string) => {
    selectionRevision++;
    localStorage.setItem('extensions.channel', value);
    if (value === channel) setPath('');
    announceTargetChange();
  };
  const save = async () => {
    if (!path.trim() || savingRef.current) return;
    savingRef.current = true;
    // 两个入口同时登记时，两份结果都可用，但只有最后发起的选择能生效。
    const choice = ++selectionRevision;
    const input = edit.current;
    const current = () => choice === selectionRevision && input === edit.current;
    setSaving(true); setSaveError('');
    try {
      const game = await invoke<GameInstallation>('register_extension_target', { platformId: channel, path: path.trim() });
      activeScan?.registered.set(game.id, game);
      activeScan?.release();
      publish({ targets: withTarget(snapshot.targets, game), scanning: false, error: '' });
      if (current()) { select(game.id); setPath(''); }
    } catch (e) {
      if (current()) setSaveError(message(e));
    } finally {
      savingRef.current = false;
      setSaving(false);
    }
  };
  return { channel, setChannel, targets, options, selected, select, path, setPath, error: saveError || scanError, busy: scanning || saving, save, refresh };
}
