import { useEffect, useState } from 'react';

export type CloseBehaviorMode = 'ask' | 'minimize_to_tray' | 'quit';

export const CLOSE_BEHAVIOR_STORAGE_KEY = 'xingshu.window.closeBehavior.v1';
export const CLOSE_BEHAVIOR_EVENT = 'xingshu:close-behavior-changed';

export function parseCloseBehavior(raw: unknown): CloseBehaviorMode {
  if (raw === 'minimize_to_tray' || raw === 'quit' || raw === 'ask') {
    return raw;
  }
  return 'ask';
}

export function getCloseBehavior(): CloseBehaviorMode {
  try {
    if (typeof localStorage === 'undefined') return 'ask';
    return parseCloseBehavior(localStorage.getItem(CLOSE_BEHAVIOR_STORAGE_KEY));
  } catch {
    return 'ask';
  }
}

export function setCloseBehavior(mode: CloseBehaviorMode): CloseBehaviorMode {
  const normalized = parseCloseBehavior(mode);
  try {
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem(CLOSE_BEHAVIOR_STORAGE_KEY, normalized);
    }
  } catch {
    // Ignore restricted storage environments.
  }
  try {
    if (typeof window !== 'undefined' && typeof window.dispatchEvent === 'function') {
      window.dispatchEvent(new CustomEvent<CloseBehaviorMode>(CLOSE_BEHAVIOR_EVENT, { detail: normalized }));
    }
  } catch {
    // Ignore non-DOM test runtimes.
  }
  return normalized;
}

export function subscribeCloseBehavior(listener: (mode: CloseBehaviorMode) => void): () => void {
  if (typeof window === 'undefined' || typeof window.addEventListener !== 'function') {
    return () => {};
  }
  const onCustom = (event: Event) => {
    const custom = event as CustomEvent<CloseBehaviorMode>;
    listener(parseCloseBehavior(custom.detail ?? getCloseBehavior()));
  };
  const onStorage = (event: StorageEvent) => {
    if (event.key === CLOSE_BEHAVIOR_STORAGE_KEY) {
      listener(parseCloseBehavior(event.newValue));
    }
  };
  window.addEventListener(CLOSE_BEHAVIOR_EVENT, onCustom);
  window.addEventListener('storage', onStorage);
  return () => {
    window.removeEventListener(CLOSE_BEHAVIOR_EVENT, onCustom);
    window.removeEventListener('storage', onStorage);
  };
}

export function useCloseBehavior(): [CloseBehaviorMode, (mode: CloseBehaviorMode) => void] {
  const [mode, setMode] = useState<CloseBehaviorMode>(() => getCloseBehavior());

  useEffect(() => {
    setMode(getCloseBehavior());
    return subscribeCloseBehavior(setMode);
  }, []);

  const update = (next: CloseBehaviorMode) => {
    const saved = setCloseBehavior(next);
    setMode(saved);
  };

  return [mode, update];
}
