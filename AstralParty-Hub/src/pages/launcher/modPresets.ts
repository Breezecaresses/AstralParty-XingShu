/**
 * 模组方案的纯数据逻辑（与 UI 解耦，便于单元测试）。
 */

export interface PresetItem {
  key: string;
  name: string;
  enabled: boolean;
}

export interface PresetChange {
  key: string;
  name: string;
  enabled: boolean;
}

export interface StoredPreset {
  name: string;
  enabledKeys: string[];
}

export const MAX_PRESETS = 12;
export const MAX_PRESET_NAME = 16;

export const presetStorageKey = (installationId: string) => `xingshu.mod.presets.v1:${installationId}`;

export function readPresets(installationId: string): StoredPreset[] {
  try {
    const raw = localStorage.getItem(presetStorageKey(installationId));
    const parsed = raw ? (JSON.parse(raw) as StoredPreset[]) : [];
    return Array.isArray(parsed)
      ? parsed.filter((p) => p && typeof p.name === 'string' && Array.isArray(p.enabledKeys))
      : [];
  } catch {
    return [];
  }
}

/** 应用方案时需要拨动哪些开关（只看本机能开关的模组）。 */
export function presetChanges(items: PresetItem[], enabledKeys: string[]): PresetChange[] {
  const want = new Set(enabledKeys);
  return items
    .filter((item) => item.enabled !== want.has(item.key))
    .map((item) => ({ key: item.key, name: item.name, enabled: want.has(item.key) }));
}
