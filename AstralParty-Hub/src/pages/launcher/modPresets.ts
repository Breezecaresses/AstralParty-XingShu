/**
 * 模组方案的纯数据逻辑（与 UI 解耦，便于单元测试）。
 */

export interface PresetItem {
  key: string;
  name: string;
  enabled: boolean;
  /** 清单里归在哪一类，方案页按它分组显示。 */
  group?: string;
}

export interface PresetChange {
  key: string;
  name: string;
  enabled: boolean;
}

export interface StoredPreset {
  name: string;
  enabledKeys: string[];
  /**
   * 存这个方案时，清单里有哪些模组。之后新装的模组不在这里面，换方案时不去动它。
   * 老版本存的方案没有这一项，按“清单里的都认识”处理（和以前一样：没写开着的就关掉）。
   */
  knownKeys?: string[];
  updatedAt?: number;
}

export const MAX_PRESETS = 12;
export const MAX_PRESET_NAME = 16;

export const presetStorageKey = (installationId: string) => `xingshu.mod.presets.v1:${installationId}`;
/** 记着“现在用的是哪个方案”。只记名字。 */
export const presetCurrentKey = (installationId: string) => `xingshu.mod.presets.current.v1:${installationId}`;

export function readPresets(installationId: string): StoredPreset[] {
  try {
    const raw = localStorage.getItem(presetStorageKey(installationId));
    const parsed = raw ? (JSON.parse(raw) as StoredPreset[]) : [];
    return Array.isArray(parsed)
      ? parsed
          .filter((p) => p && typeof p.name === 'string' && Array.isArray(p.enabledKeys))
          .map((p) => ({
            name: p.name,
            enabledKeys: p.enabledKeys.filter((key) => typeof key === 'string'),
            ...(Array.isArray(p.knownKeys) ? { knownKeys: p.knownKeys.filter((key) => typeof key === 'string') } : {}),
            ...(typeof p.updatedAt === 'number' ? { updatedAt: p.updatedAt } : {}),
          }))
      : [];
  } catch {
    return [];
  }
}

export function readCurrentPresetName(installationId: string): string {
  try {
    return localStorage.getItem(presetCurrentKey(installationId)) ?? '';
  } catch {
    return '';
  }
}

/** 游戏更新后换了文件夹（TapTap 是这样）：把方案带到新位置。那里已经存过方案的不动，删光了也算存过。 */
export function carryPresets(from: string, to: string): void {
  try {
    const saved = localStorage.getItem(presetStorageKey(from));
    if (from === to || saved === null || localStorage.getItem(presetStorageKey(to)) !== null) return;
    localStorage.setItem(presetStorageKey(to), saved);
    const current = localStorage.getItem(presetCurrentKey(from));
    if (current !== null) localStorage.setItem(presetCurrentKey(to), current);
  } catch {
    // 存不进去时，新位置从没有方案开始。
  }
}

/** 把现在这套开关记成一个方案。 */
export function capturePreset(name: string, items: PresetItem[], now?: number): StoredPreset {
  return {
    name,
    enabledKeys: items.filter((item) => item.enabled).map((item) => item.key),
    knownKeys: items.map((item) => item.key),
    ...(typeof now === 'number' ? { updatedAt: now } : {}),
  };
}

/**
 * 应用方案时需要拨动哪些开关（只看本机能开关的模组）。
 * 给了 knownKeys 时，方案不认识的模组（存方案之后才装的）不去动。
 */
export function presetChanges(items: PresetItem[], enabledKeys: string[], knownKeys?: string[]): PresetChange[] {
  const want = new Set(enabledKeys);
  const known = knownKeys ? new Set([...knownKeys, ...enabledKeys]) : null;
  return items
    .filter((item) => (!known || known.has(item.key)) && item.enabled !== want.has(item.key))
    .map((item) => ({ key: item.key, name: item.name, enabled: want.has(item.key) }));
}

export interface PresetStatus {
  /** 换成这个方案要拨动的开关；空的就是“现在就是这套”。 */
  changes: PresetChange[];
  /** 方案里开着、但这台电脑上现在没有的模组（卸载了）。换过去时跳过。 */
  missingKeys: string[];
  /** 装了、但方案不认识的模组。换过去时不动它们。 */
  extra: PresetItem[];
  /** 方案里开着、现在也能开的有几个。 */
  enabledCount: number;
}

export function presetStatus(items: PresetItem[], preset: StoredPreset): PresetStatus {
  const have = new Set(items.map((item) => item.key));
  const want = new Set(preset.enabledKeys);
  const known = preset.knownKeys ? new Set([...preset.knownKeys, ...preset.enabledKeys]) : null;
  return {
    changes: presetChanges(items, preset.enabledKeys, preset.knownKeys),
    missingKeys: preset.enabledKeys.filter((key) => !have.has(key)),
    extra: known ? items.filter((item) => !known.has(item.key)) : [],
    enabledCount: items.filter((item) => want.has(item.key)).length,
  };
}

/**
 * 现在算在用哪个方案：先认记着的名字（开关和它不一样就是“改过”）；
 * 没记着时，如果正好和某个方案一模一样，就认它。
 */
export function resolveCurrentPreset(presets: StoredPreset[], rememberedName: string, items: PresetItem[]): StoredPreset | null {
  if (!items.length) return null;
  const remembered = rememberedName ? presets.find((preset) => preset.name === rememberedName) : undefined;
  if (remembered) return remembered;
  return presets.find((preset) => presetChanges(items, preset.enabledKeys, preset.knownKeys).length === 0) ?? null;
}

/** 一个模组在某个方案里的状态：启用、停用，或方案保存时还没有它（应用时不改动）。 */
export type PresetModState = 'on' | 'off' | 'untouched';

export function presetModState(preset: StoredPreset, key: string): PresetModState {
  if (preset.enabledKeys.includes(key)) return 'on';
  if (preset.knownKeys && !preset.knownKeys.includes(key)) return 'untouched';
  return 'off';
}
