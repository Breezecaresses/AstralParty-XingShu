import { useEffect, useState } from 'react';

/**
 * 界面的浅色 / 夜间。默认跟随系统，设置里可以固定成其中一种。
 * 选择存在本机，开着的几个窗口（主窗口、开屏、悬浮球）会一起跟着变。
 */

export type SchemePreference = 'system' | 'light' | 'dark';
export type Scheme = 'light' | 'dark';

const STORAGE_KEY = 'xingshu.ui.scheme';
const CHANGE_EVENT = 'xingshu:scheme-change';
const DARK_QUERY = '(prefers-color-scheme: dark)';

export function getSchemePreference(): SchemePreference {
  try {
    const saved = typeof localStorage === 'undefined' ? null : localStorage.getItem(STORAGE_KEY);
    return saved === 'light' || saved === 'dark' ? saved : 'system';
  } catch {
    return 'system';
  }
}

function systemScheme(): Scheme {
  return typeof window !== 'undefined' && window.matchMedia?.(DARK_QUERY).matches ? 'dark' : 'light';
}

export function resolveScheme(preference: SchemePreference = getSchemePreference()): Scheme {
  return preference === 'system' ? systemScheme() : preference;
}

export function setSchemePreference(preference: SchemePreference): void {
  try {
    if (typeof localStorage !== 'undefined') {
      if (preference === 'system') localStorage.removeItem(STORAGE_KEY);
      else localStorage.setItem(STORAGE_KEY, preference);
    }
  } catch {
    // 存不了时，这次打开期间照样生效。
  }
  if (typeof window !== 'undefined') window.dispatchEvent(new Event(CHANGE_EVENT));
}

export function useScheme(): {
  preference: SchemePreference;
  scheme: Scheme;
  setPreference: (preference: SchemePreference) => void;
} {
  const [preference, setPreferenceState] = useState<SchemePreference>(getSchemePreference);
  const [system, setSystem] = useState<Scheme>(systemScheme);

  useEffect(() => {
    if (typeof window === 'undefined') return;
    const sync = () => setPreferenceState(getSchemePreference());
    const onStorage = (event: StorageEvent) => {
      if (event.key === STORAGE_KEY) sync();
    };
    const media = window.matchMedia?.(DARK_QUERY);
    const onMedia = () => setSystem(systemScheme());
    window.addEventListener(CHANGE_EVENT, sync);
    window.addEventListener('storage', onStorage);
    media?.addEventListener('change', onMedia);
    return () => {
      window.removeEventListener(CHANGE_EVENT, sync);
      window.removeEventListener('storage', onStorage);
      media?.removeEventListener('change', onMedia);
    };
  }, []);

  return {
    preference,
    scheme: preference === 'system' ? system : preference,
    setPreference: setSchemePreference,
  };
}
