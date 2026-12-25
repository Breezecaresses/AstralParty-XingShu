import { useCallback, useEffect, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from '../../shared/runtime';
import { resolveScheme, setSchemePreference, useScheme } from '../../xs/scheme';

export type PclThemeId = 'azure' | 'rose' | 'amber' | 'mint' | 'violet' | 'obsidian';

export interface PclThemePreset {
  id: PclThemeId;
  nameZh: string;
  nameEn: string;
  descZh: string;
  descEn: string;
  swatchPrimary: string;
  swatchSecondary: string;
  isDark?: boolean;
}

export const PCL_THEMES: readonly PclThemePreset[] = [
  {
    id: 'azure',
    nameZh: '星海蓝',
    nameEn: 'Azure Sky',
    descZh: '经典 PCL2 澄澈天蓝与亮白卡片',
    descEn: 'Classic PCL2 clear azure with crisp white cards',
    swatchPrimary: '#1370f3',
    swatchSecondary: '#4890f5',
  },
  {
    id: 'rose',
    nameZh: '星樱粉',
    nameEn: 'Astral Rose',
    descZh: '轻盈樱绯色调与明朗星光层',
    descEn: 'Soft sakura rose with bright daylight surfaces',
    swatchPrimary: '#d9467a',
    swatchSecondary: '#f472a8',
  },
  {
    id: 'amber',
    nameZh: '星辉金',
    nameEn: 'Astral Amber',
    descZh: '温暖琥珀金与清透象牙底色',
    descEn: 'Warm amber gold over clean ivory-white cards',
    swatchPrimary: '#c96a12',
    swatchSecondary: '#ef9b38',
  },
  {
    id: 'mint',
    nameZh: '晴空青',
    nameEn: 'Mint Breeze',
    descZh: '清冽薄荷碧与高通透质感',
    descEn: 'Fresh mint teal with crisp airy contrast',
    swatchPrimary: '#0f8c7a',
    swatchSecondary: '#2fb8a3',
  },
  {
    id: 'violet',
    nameZh: '星夜紫',
    nameEn: 'Nebula Iris',
    descZh: '沉静鸢尾紫与高对比白卡',
    descEn: 'Calm iris violet with high-contrast cards',
    swatchPrimary: '#5c4ad8',
    swatchSecondary: '#8474f0',
  },
  {
    id: 'obsidian',
    nameZh: '玄素黑',
    nameEn: 'Obsidian Slate',
    descZh: '低眩光玄铁深灰与素白字阶',
    descEn: 'Low-glare obsidian slate dark surface',
    swatchPrimary: '#3b4758',
    swatchSecondary: '#64748b',
    isDark: true,
  },
] as const;

export const REPLAY_STARTUP_EVENT = 'xingshu:replay-startup';

const STARTUP_ANIM_STORAGE_KEY = 'xingshu.launcher.startupAnim';
const THEME_CHANGE_EVENT = 'xingshu:theme-change';

/**
 * 新界面只有浅色（纸）和夜间两套。还没重写的旧页面仍然认“主题编号”，
 * 所以这里把浅色对应到 azure、夜间对应到 obsidian，颜色本身由 xs/legacy-bridge.css 换成新的。
 */
export function getStoredTheme(): PclThemeId {
  return resolveScheme() === 'dark' ? 'obsidian' : 'azure';
}

export function setStoredTheme(id: PclThemeId): void {
  setSchemePreference(PCL_THEMES.some((preset) => preset.id === id && preset.isDark) ? 'dark' : 'light');
}

export function getStartupAnimEnabled(): boolean {
  try {
    if (typeof localStorage === 'undefined') return true;
    const saved = localStorage.getItem(STARTUP_ANIM_STORAGE_KEY);
    if (saved === '0' || saved === 'false') return false;
    return true;
  } catch {
    return true;
  }
}

export function setStartupAnimEnabled(enabled: boolean): void {
  const normalized = Boolean(enabled);
  try {
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem(STARTUP_ANIM_STORAGE_KEY, normalized ? '1' : '0');
    }
  } catch {
    // Ignore storage errors in restricted contexts.
  }
  if (typeof window !== 'undefined') {
    window.dispatchEvent(
      new CustomEvent(THEME_CHANGE_EVENT, { detail: { startupAnimEnabled: normalized } }),
    );
  }
}

export function triggerStartupReplay(): void {
  if (typeof window === 'undefined') return;
  if (isTauriRuntime()) {
    invoke('replay_startup_splash').catch(() => {
      window.dispatchEvent(new CustomEvent(REPLAY_STARTUP_EVENT));
    });
    return;
  }
  window.dispatchEvent(new CustomEvent(REPLAY_STARTUP_EVENT));
}

export function useLauncherTheme(): {
  theme: PclThemeId;
  setTheme: (id: PclThemeId) => void;
  startupAnimEnabled: boolean;
  setStartupAnimEnabled: (enabled: boolean) => void;
  replayStartup: () => void;
} {
  const theme: PclThemeId = useScheme().scheme === 'dark' ? 'obsidian' : 'azure';
  const [startupAnimEnabled, setStartupAnimState] = useState<boolean>(getStartupAnimEnabled);

  useEffect(() => {
    if (typeof window === 'undefined') return;

    const handleThemeEvent = (event: Event) => {
      const detail = (event as CustomEvent<{ startupAnimEnabled?: boolean }>).detail;
      if (typeof detail?.startupAnimEnabled === 'boolean') {
        setStartupAnimState(detail.startupAnimEnabled);
      } else {
        setStartupAnimState(getStartupAnimEnabled());
      }
    };

    const handleStorage = (event: StorageEvent) => {
      if (event.key === STARTUP_ANIM_STORAGE_KEY) {
        setStartupAnimState(getStartupAnimEnabled());
      }
    };

    window.addEventListener(THEME_CHANGE_EVENT, handleThemeEvent);
    window.addEventListener('storage', handleStorage);
    return () => {
      window.removeEventListener(THEME_CHANGE_EVENT, handleThemeEvent);
      window.removeEventListener('storage', handleStorage);
    };
  }, []);

  const setTheme = useCallback((id: PclThemeId) => {
    setStoredTheme(id);
  }, []);

  const updateStartupAnimEnabled = useCallback((enabled: boolean) => {
    const normalized = Boolean(enabled);
    setStartupAnimState(normalized);
    setStartupAnimEnabled(normalized);
  }, []);

  const replayStartup = useCallback(() => {
    triggerStartupReplay();
  }, []);

  return {
    theme,
    setTheme,
    startupAnimEnabled,
    setStartupAnimEnabled: updateStartupAnimEnabled,
    replayStartup,
  };
}

export interface LauncherBgAppearance {
  imageUrl: string | null;
  fileName: string | null;
  blur: number;
  opacity: number;
}

const BG_BLUR_KEY = 'xingshu.launcher.bgBlur';
const BG_OPACITY_KEY = 'xingshu.launcher.bgOpacity';
const BG_IMAGE_CACHE_KEY = 'xingshu.launcher.bgImageCache';
const APPEARANCE_EVENT = 'xingshu:launcher-appearance';

function clampNum(val: number, min: number, max: number, fallback: number): number {
  return Number.isFinite(val) ? Math.min(max, Math.max(min, Math.round(val))) : fallback;
}

export function getStoredLauncherBgSettings(): { blur: number; opacity: number } {
  try {
    if (typeof localStorage === 'undefined') return { blur: 24, opacity: 82 };
    const blur = clampNum(Number(localStorage.getItem(BG_BLUR_KEY) ?? '24'), 0, 100, 24);
    const opacity = clampNum(Number(localStorage.getItem(BG_OPACITY_KEY) ?? '82'), 40, 100, 82);
    return { blur, opacity };
  } catch {
    return { blur: 24, opacity: 82 };
  }
}

export function saveLauncherBgSettings(next: { blur?: number; opacity?: number }): void {
  const cur = getStoredLauncherBgSettings();
  const blur = next.blur !== undefined ? clampNum(next.blur, 0, 100, cur.blur) : cur.blur;
  const opacity = next.opacity !== undefined ? clampNum(next.opacity, 40, 100, cur.opacity) : cur.opacity;
  try {
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem(BG_BLUR_KEY, String(blur));
      localStorage.setItem(BG_OPACITY_KEY, String(opacity));
    }
  } catch {
    // Ignore storage quota errors.
  }
  if (typeof window !== 'undefined') {
    window.dispatchEvent(new CustomEvent(APPEARANCE_EVENT, { detail: { blur, opacity } }));
  }
}

export function broadcastLauncherBgImage(imageUrl: string | null, fileName: string | null): void {
  try {
    if (typeof localStorage !== 'undefined') {
      if (imageUrl && imageUrl.length < 2_500_000) {
        localStorage.setItem(BG_IMAGE_CACHE_KEY, JSON.stringify({ imageUrl, fileName }));
      } else if (!imageUrl) {
        localStorage.removeItem(BG_IMAGE_CACHE_KEY);
      }
    }
  } catch {
    // Ignore storage quota errors.
  }
  if (typeof window !== 'undefined') {
    window.dispatchEvent(new CustomEvent(APPEARANCE_EVENT, { detail: { imageUrl, fileName } }));
  }
}

export function useLauncherAppearance(): LauncherBgAppearance & {
  setBlur: (blur: number) => void;
  setOpacity: (opacity: number) => void;
  refreshBackground: () => Promise<void>;
} {
  const [settings, setSettings] = useState(getStoredLauncherBgSettings);
  const [imageState, setImageState] = useState<{ imageUrl: string | null; fileName: string | null }>(() => {
    try {
      if (typeof localStorage !== 'undefined') {
        const raw = localStorage.getItem(BG_IMAGE_CACHE_KEY);
        if (raw) {
          const parsed = JSON.parse(raw) as { imageUrl?: string; fileName?: string };
          if (parsed?.imageUrl) return { imageUrl: parsed.imageUrl, fileName: parsed.fileName ?? null };
        }
      }
    } catch {
      // ignore
    }
    return { imageUrl: null, fileName: null };
  });

  const refreshBackground = useCallback(async () => {
    if (!isTauriRuntime()) return;
    try {
      const info = await invoke<{ hasImage?: boolean; fileName?: string | null; dataUrl?: string | null }>(
        'customize_get_launcher_bg',
      );
      const nextUrl = info?.hasImage && info.dataUrl ? info.dataUrl : null;
      const nextFile = info?.fileName ?? null;
      setImageState({ imageUrl: nextUrl, fileName: nextFile });
      broadcastLauncherBgImage(nextUrl, nextFile);
    } catch {
      // Ignore outside main Tauri window or offline preview.
    }
  }, []);

  useEffect(() => {
    void refreshBackground();
    const onAppearance = (event: Event) => {
      const detail = (event as CustomEvent<{
        blur?: number;
        opacity?: number;
        imageUrl?: string | null;
        fileName?: string | null;
      }>).detail;
      if (detail && (detail.blur !== undefined || detail.opacity !== undefined)) {
        setSettings(getStoredLauncherBgSettings());
      }
      if (detail && 'imageUrl' in detail) {
        setImageState({ imageUrl: detail.imageUrl ?? null, fileName: detail.fileName ?? null });
      }
    };
    const onStorage = (event: StorageEvent) => {
      if (event.key === BG_BLUR_KEY || event.key === BG_OPACITY_KEY) {
        setSettings(getStoredLauncherBgSettings());
      }
    };
    window.addEventListener(APPEARANCE_EVENT, onAppearance);
    window.addEventListener('storage', onStorage);
    return () => {
      window.removeEventListener(APPEARANCE_EVENT, onAppearance);
      window.removeEventListener('storage', onStorage);
    };
  }, [refreshBackground]);

  const setBlur = useCallback((blur: number) => {
    saveLauncherBgSettings({ blur });
  }, []);

  const setOpacity = useCallback((opacity: number) => {
    saveLauncherBgSettings({ opacity });
  }, []);

  return {
    imageUrl: imageState.imageUrl,
    fileName: imageState.fileName,
    blur: settings.blur,
    opacity: settings.opacity,
    setBlur,
    setOpacity,
    refreshBackground,
  };
}
