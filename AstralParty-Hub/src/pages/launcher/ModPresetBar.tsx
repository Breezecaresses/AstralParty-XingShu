import React, { useEffect, useMemo, useState } from 'react';
import { Layers, Save, Trash2 } from 'lucide-react';

/**
 * 模组方案：把“现在开着哪些模组”存成一个名字，之后一键切回这套开关。
 *
 * 方案只记录开关，不安装也不卸载任何模组；方案里有、但本机已经没装的模组会被跳过。
 * 方案保存在本机（localStorage），按游戏目录分开。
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

interface StoredPreset {
  name: string;
  enabledKeys: string[];
}

const MAX_PRESETS = 12;
const MAX_NAME = 16;
const storageKey = (installationId: string) => `xingshu.mod.presets.v1:${installationId}`;

function readPresets(installationId: string): StoredPreset[] {
  try {
    const raw = localStorage.getItem(storageKey(installationId));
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

export const ModPresetBar: React.FC<{
  zh: boolean;
  installationId: string;
  items: PresetItem[];
  busy: boolean;
  onApply: (presetName: string, changes: PresetChange[]) => void | Promise<void>;
}> = ({ zh, installationId, items, busy, onApply }) => {
  const [presets, setPresets] = useState<StoredPreset[]>(() => readPresets(installationId));
  const [selected, setSelected] = useState('');
  const [naming, setNaming] = useState(false);
  const [draft, setDraft] = useState('');

  useEffect(() => {
    setPresets(readPresets(installationId));
    setSelected('');
    setNaming(false);
  }, [installationId]);

  const persist = (next: StoredPreset[]) => {
    setPresets(next);
    try {
      localStorage.setItem(storageKey(installationId), JSON.stringify(next));
    } catch {
      // 存不进去时方案只在本次打开期间有效。
    }
  };

  const current = presets.find((p) => p.name === selected) || null;
  const changes = useMemo(
    () => (current ? presetChanges(items, current.enabledKeys) : []),
    [current, items],
  );

  const name = draft.trim().slice(0, MAX_NAME);
  const overwriting = presets.some((p) => p.name === name);
  const full = !overwriting && presets.length >= MAX_PRESETS;

  const save = () => {
    if (!name || full) return;
    const preset: StoredPreset = { name, enabledKeys: items.filter((i) => i.enabled).map((i) => i.key) };
    persist(overwriting ? presets.map((p) => (p.name === name ? preset : p)) : [...presets, preset]);
    setSelected(name);
    setNaming(false);
    setDraft('');
  };

  if (!installationId || items.length === 0) return null;

  return (
    <div className="pcl-mod-presets">
      <span className="pcl-mod-presets-label">
        <Layers size={14} />
        {zh ? '模组方案' : 'Presets'}
      </span>

      {naming ? (
        <>
          <input
            className="pcl-mod-presets-input"
            autoFocus
            value={draft}
            maxLength={MAX_NAME}
            placeholder={zh ? '给这套开关起个名字，例如：合作局' : 'Name this setup'}
            onChange={(event) => setDraft(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') save();
              if (event.key === 'Escape') setNaming(false);
            }}
          />
          <button type="button" className="btn btn-primary btn-sm" disabled={!name || full} onClick={save}>
            {overwriting ? (zh ? '覆盖同名方案' : 'Overwrite') : zh ? '保存' : 'Save'}
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => setNaming(false)}>
            {zh ? '取消' : 'Cancel'}
          </button>
          {full && (
            <span className="pcl-mod-presets-hint">
              {zh ? `最多保存 ${MAX_PRESETS} 个方案，请先删除一个。` : `Up to ${MAX_PRESETS} presets.`}
            </span>
          )}
        </>
      ) : (
        <>
          {presets.length > 0 && (
            <select
              className="pcl-mod-presets-select"
              value={selected}
              aria-label={zh ? '选择方案' : 'Choose preset'}
              onChange={(event) => setSelected(event.target.value)}
            >
              <option value="">{zh ? '选择一个方案…' : 'Choose…'}</option>
              {presets.map((p) => (
                <option key={p.name} value={p.name}>
                  {p.name}
                </option>
              ))}
            </select>
          )}
          {current && (
            <>
              <button
                type="button"
                className="btn btn-primary btn-sm"
                disabled={busy || changes.length === 0}
                onClick={() => void onApply(current.name, changes)}
              >
                {changes.length === 0
                  ? zh
                    ? '当前就是这个方案'
                    : 'Already active'
                  : zh
                    ? `切换到此方案（改动 ${changes.length} 个开关）`
                    : `Apply (${changes.length} changes)`}
              </button>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                title={zh ? '只删除方案，不影响模组' : 'Deletes the preset only'}
                onClick={() => {
                  persist(presets.filter((p) => p.name !== current.name));
                  setSelected('');
                }}
              >
                <Trash2 size={14} />
                <span>{zh ? '删除方案' : 'Delete'}</span>
              </button>
            </>
          )}
          <button
            type="button"
            className="btn btn-secondary btn-sm"
            onClick={() => {
              setDraft(current?.name ?? '');
              setNaming(true);
            }}
          >
            <Save size={14} />
            <span>{zh ? '把当前开关存为方案' : 'Save current setup'}</span>
          </button>
          {presets.length === 0 && (
            <span className="pcl-mod-presets-hint">
              {zh
                ? '例如存一套“合作局”、一套“录视频”，之后一键切换。'
                : 'Save setups like “Co-op” or “Recording” and switch in one click.'}
            </span>
          )}
        </>
      )}
    </div>
  );
};
