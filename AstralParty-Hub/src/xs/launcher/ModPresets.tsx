import { useEffect, useMemo, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { OFFICIAL_SUB_GROUPS } from '../../pages/launcher/launcherModMeta';
import {
  capturePreset,
  MAX_PRESET_NAME,
  presetModState,
  presetStatus,
  type PresetChange,
  type StoredPreset,
} from '../../pages/launcher/modPresets';
import { ConfirmButton, useReturnFocus } from './account/parts';
import { Halves } from './controls';
import { counted } from './counted';
import { Mark } from './Glyph';
import { useLaunch } from './launchController';
import { useLaunchNotes } from './launchNotes';
import { Foot, NoteStrip, useNoticeScope } from './ModActions';
import { useModsHold } from './ModRows';
import { applyingText, useMods } from './modsController';

/**
 * 模组方案：记录一组模组开关状态，之后一键切换。
 *
 * 整套逻辑只有三个动作，界面上的每句话都围绕它们：
 * - 保存：把当前的模组开关保存为一个方案。
 * - 应用：把模组开关切换为方案记录的状态。应用后它就是“当前方案”。
 * - 更新：用当前开关覆盖已有方案。应用方案后又改了开关，方案显示“已修改”，
 *   由玩家选择“保存修改”（更新方案）或“撤销修改”（重新应用方案）。
 *
 * 开关只在模组页改；方案页只读，不能单独勾选方案内容（2026-12-21 用户说上一版
 * “看不懂逻辑”：那一版在方案页同时显示方案状态和当前开关，还能单独勾选）。
 *
 * 两条不显眼的规则：保存方案之后才有的模组（自己安装的，或随更新新增的官方模组），
 * 应用时不改动；方案里启用但当前未安装的模组，应用时跳过。
 *
 * 样子：一个方案是一排小方格，一格一个模组，实心表示启用，按模组分类分段。
 *
 * 文案口径：书面但好懂。用“保存／应用／启用／停用／撤销／重命名／删除”，
 * 不用“存进去／换成／拨开关／改回去”这类口语。
 */

export const PRESETS_PATH = '/extensions/launcher?view=presets';

function names(list: string[], zh: boolean): string {
  return list.join(zh ? '、' : ', ');
}

/** 名字太多时只列前几个和总数。 */
export function someNames(list: string[], zh: boolean, max: number): string {
  if (list.length <= max) return names(list, zh);
  const head = names(list.slice(0, max - 1), zh);
  return zh ? `${head}等 ${list.length} 个模组` : `${head} and ${list.length - max + 1} more`;
}

/** 更新星枢插件有什么用：多出来的是哪几个模组。不知道是哪几个时笼统提一句，确定没有就不提。 */
export function pluginNews(fresh: string[] | null, zh: boolean): string {
  if (!fresh) return zh ? '新增的官方模组更新后才会生效。' : 'Newly added official mods work after the update.';
  if (!fresh.length) return '';
  if (fresh.length === 1) return zh ? `新增的“${fresh[0]}”更新后才会生效。` : `“${fresh[0]}” is new and works after the update.`;
  return zh ? `新增的${someNames(fresh, true, 3)}更新后才会生效。` : `${someNames(fresh, false, 3)} are new and work after the update.`;
}

/** drift 里的 enabled 是方案记录的状态：方案里停用、现在启用的，就是“启用了”。 */
function driftParts(drift: PresetChange[], zh: boolean): string {
  const enabled = drift.filter((change) => !change.enabled).map((change) => change.name);
  const disabled = drift.filter((change) => change.enabled).map((change) => change.name);
  return [
    enabled.length ? (zh ? `启用了${someNames(enabled, true, 4)}` : `enabled ${someNames(enabled, false, 4)}`) : '',
    disabled.length ? (zh ? `停用了${someNames(disabled, true, 4)}` : `disabled ${someNames(disabled, false, 4)}`) : '',
  ]
    .filter(Boolean)
    .join(zh ? '，' : '; ');
}

function changeTitle(changes: PresetChange[], zh: boolean): string {
  if (!changes.length) return zh ? '与当前开关一致' : 'Same as the current switches';
  const on = changes.filter((change) => change.enabled).map((change) => change.name);
  const off = changes.filter((change) => !change.enabled).map((change) => change.name);
  return [
    on.length ? (zh ? `启用：${names(on, true)}` : `Enable: ${names(on, false)}`) : '',
    off.length ? (zh ? `停用：${names(off, true)}` : `Disable: ${names(off, false)}`) : '',
  ]
    .filter(Boolean)
    .join('\n');
}

/** 模组按模组页的分类分组，顺序也和模组页一样。小方格和方案内容都按这个排。 */
function usePresetGroups() {
  const { presetItems, zh } = useMods();
  return useMemo(() => {
    const labels: Array<[string, string]> = [
      ...OFFICIAL_SUB_GROUPS.map((group): [string, string] => [group.id, zh ? group.labelZh : group.labelEn]),
      ['community', zh ? '社区和导入' : 'Community'],
    ];
    const known = new Set(labels.map(([id]) => id));
    return labels
      .map(([id, label]) => ({
        id,
        label,
        items: presetItems.filter((item) => (item.group && known.has(item.group) ? item.group : 'community') === id),
      }))
      .filter((group) => group.items.length > 0);
  }, [presetItems, zh]);
}

/** 方案的图示：一格一个模组，实心表示启用，一段是一个分类。只是图示，文字另外写。 */
export function PresetCells({ preset }: { preset: StoredPreset }) {
  const groups = usePresetGroups();
  return (
    <span className="xs-preset-cells" aria-hidden="true">
      {groups.map((group) => (
        <span key={group.id} title={group.label}>
          {group.items.map((item) => (
            <i key={item.key} data-state={presetModState(preset, item.key)} />
          ))}
        </span>
      ))}
    </span>
  );
}

/** 一排方案按钮。主页和模组页用的是同一排。 */
export function PresetChips({ disabled }: { disabled?: boolean }) {
  const mods = useMods();
  const { zh, currentPreset, presetDrift, applying } = mods;
  // 用 aria-disabled，不用 disabled：那样点完以后键盘焦点会丢，下面几处也一样。
  const off = disabled || Boolean(mods.pendingKey) || !mods.ready;
  return (
    <>
      {mods.presets.map((preset) => {
        // 正在应用时，先把要换成的那个填满；开关只切了一半，不说“已修改”。
        const current = preset.name === (applying?.name || currentPreset?.name);
        const modified = !applying && current && presetDrift.length > 0;
        const changes = presetStatus(mods.presetItems, preset).changes;
        return (
          <button
            key={preset.name}
            type="button"
            className="xs-btn xs-btn--outline xs-preset-chip"
            aria-pressed={current}
            data-modified={modified || undefined}
            aria-disabled={off || undefined}
            title={
              modified
                ? zh ? `已修改。点击可撤销修改，恢复为方案“${preset.name}”` : `Modified. Click to restore “${preset.name}”`
                : current
                  ? zh ? '正在使用' : 'In use'
                  : zh ? `应用方案“${preset.name}”\n${changeTitle(changes, true)}` : `Apply “${preset.name}”\n${changeTitle(changes, false)}`
            }
            onClick={() => {
              if (!off) void mods.applyPreset(preset);
            }}
          >
            {modified && <span className="xs-preset-mark" aria-hidden="true" />}
            {preset.name}
            {modified && <span className="xs-sr">{zh ? '（已修改）' : ' (modified)'}</span>}
          </button>
        );
      })}
    </>
  );
}

/** 给新方案命名的表单。出错时下面一句原因。 */
function SaveForm({
  onDone,
  onSaved,
  autoFocus,
  submitLabel,
  primary,
}: {
  onDone?: () => void;
  onSaved?: (name: string) => void;
  autoFocus?: boolean;
  submitLabel: string;
  primary?: boolean;
}) {
  const mods = useMods();
  const { zh } = mods;
  const [name, setName] = useState('');
  const [error, setError] = useState('');
  return (
    <form
      className="xs-preset-form"
      onSubmit={(event) => {
        event.preventDefault();
        const issue = mods.savePreset(name);
        setError(issue);
        if (!issue) {
          onSaved?.(name.trim().slice(0, MAX_PRESET_NAME));
          setName('');
          onDone?.();
        }
      }}
    >
      <input
        className="xs-input"
        value={name}
        maxLength={MAX_PRESET_NAME}
        autoFocus={autoFocus}
        onChange={(event) => {
          setName(event.target.value);
          setError('');
        }}
        onKeyDown={(event) => {
          if (event.key === 'Escape' && !event.nativeEvent.isComposing) onDone?.();
        }}
        aria-label={zh ? '方案名称' : 'Preset name'}
        placeholder={zh ? '方案名称，例如“日常对局”' : 'Preset name, e.g. “Casual”'}
      />
      <button type="submit" className={`xs-btn ${primary ? 'xs-btn--primary' : 'xs-btn--outline'}`} disabled={!mods.canSavePreset || !name.trim()}>
        {submitLabel}
      </button>
      {onDone && (
        <button type="button" className="xs-btn xs-btn--quiet" onClick={onDone}>
          {zh ? '取消' : 'Cancel'}
        </button>
      )}
      {error && (
        <p className="xs-mods-error" role="alert">
          {error}
        </p>
      )}
    </form>
  );
}

/** 当前方案“已修改”时的一句说明和两个选择。主页棋盘下面用；指着这句话能看到具体改了哪些。 */
export function DriftLine() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh, currentPreset, presetDrift } = mods;
  const busy = Boolean(mods.pendingKey) || launch.busy;
  if (!currentPreset || !presetDrift.length || mods.applying) return null;
  const name = currentPreset.name;
  return (
    <p className="xs-preset-drift" title={driftParts(presetDrift, zh)}>
      <span className="xs-preset-mark" aria-hidden="true" />
      <span className="xs-preset-drift-text">
        {zh ? `方案“${name}”有 ${presetDrift.length} 项修改尚未保存。` : `“${name}” has ${counted(presetDrift.length, 'unsaved change')}.`}
      </span>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={busy || undefined} onClick={() => !busy && mods.updatePreset(name)}>
        {zh ? '保存修改' : 'Save'}
      </button>
      <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" aria-disabled={busy || undefined} onClick={() => !busy && void mods.applyPreset(currentPreset)}>
        {zh ? '撤销修改' : 'Discard'}
      </button>
    </p>
  );
}

/**
 * 模组页标题下面的方案条：当前方案、一键切换、保存修改。
 * 高度固定，右端给“保存修改”留好了位置：拨一下开关就会变成“已修改”，这时清单不能往下移，不然接着点就点错。
 */
export function PresetStrip() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh, currentPreset, presetDrift } = mods;
  const { why } = useModsHold();
  const [naming, setNaming] = useState(false);
  const adder = useReturnFocus(naming);
  const noGame = !launch.installationId && !launch.target.busy;
  if (noGame || (mods.ready && !mods.presets.length && !mods.canSavePreset)) return null;
  const empty = mods.presets.length === 0;
  const busy = Boolean(mods.pendingKey) || launch.busy;
  const modified = Boolean(currentPreset) && presetDrift.length > 0 && !mods.applying;
  const saveNew = zh ? '保存为新方案' : 'Save as new';
  // 方案多了以后，这个按钮收成一个加号，把位置让给方案。
  const short = mods.presets.length > 2;

  return (
    <section className="xs-presets" aria-label={zh ? '模组方案' : 'Mod presets'}>
      <h2 className="xs-h-section">{zh ? '模组方案' : 'Mod presets'}</h2>
      {naming ? (
        <SaveForm autoFocus onDone={() => setNaming(false)} submitLabel={zh ? '保存' : 'Save'} />
      ) : (
        <>
          <div className="xs-presets-chips">
            {empty ? (
              <span className="xs-muted xs-presets-lead">
                {mods.ready
                  ? zh ? '将当前的模组开关保存为方案，之后可一键切换。' : 'Save the current switches as a preset and switch back to it in one click.'
                  : zh ? '正在读取模组清单…' : 'Reading your mods…'}
              </span>
            ) : (
              <PresetChips disabled={Boolean(why)} />
            )}
            {(mods.ready || !empty) && (
              <button
                ref={adder}
                type="button"
                className="xs-btn xs-preset-add"
                data-short={short || undefined}
                disabled={!mods.canSavePreset}
                aria-label={short ? saveNew : undefined}
                title={short ? saveNew : undefined}
                onClick={() => setNaming(true)}
              >
                <Mark name="plus" />
                {empty ? (zh ? '保存当前开关' : 'Save the current switches') : short ? null : saveNew}
              </button>
            )}
          </div>
          <div className="xs-presets-side" data-hold={!empty || undefined}>
            {why ? (
              <p className="xs-presets-held">
                <Halves text={why} />
              </p>
            ) : modified && currentPreset ? (
              <>
                <Link className="xs-presets-drift" to={PRESETS_PATH} title={driftParts(presetDrift, zh)}>
                  <span className="xs-preset-mark" aria-hidden="true" />
                  {zh ? `${presetDrift.length} 项修改未保存` : `${presetDrift.length} unsaved`}
                </Link>
                <button type="button" className="xs-btn xs-btn--outline" aria-disabled={busy || undefined} onClick={() => !busy && void mods.applyPreset(currentPreset)}>
                  {zh ? '撤销修改' : 'Discard'}
                </button>
                <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} onClick={() => !busy && mods.updatePreset(currentPreset.name)}>
                  {zh ? '保存修改' : 'Save'}
                </button>
              </>
            ) : (
              !empty && (
                <Link className="xs-presets-manage" to={PRESETS_PATH}>
                  {zh ? '管理方案' : 'Manage'}
                  <Mark name="go" />
                </Link>
              )
            )}
          </div>
        </>
      )}
    </section>
  );
}

function day(stamp: number | undefined, zh: boolean): string {
  if (!stamp) return '';
  return new Date(stamp).toLocaleDateString(zh ? 'zh-CN' : 'en-US', { month: 'short', day: 'numeric' });
}

/** 方案页：左边是已保存的方案，右边是选中方案的说明和内容。 */
export function PresetsView() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh, presets, currentPreset, presetDrift } = mods;
  const busy = Boolean(mods.pendingKey) || launch.busy;
  const [selectedName, setSelectedName] = useState('');
  const [naming, setNaming] = useState(false);
  const [renaming, setRenaming] = useState(false);
  const [nextName, setNextName] = useState('');
  const [renameError, setRenameError] = useState('');
  const groups = usePresetGroups();
  useNoticeScope();
  // 表单收起以后，键盘焦点回到打开它的按钮；存成了新方案，就落在那个新方案上。
  const adder = useReturnFocus(naming);
  const renamer = useReturnFocus(renaming);
  const rail = useRef<HTMLElement>(null);
  const [made, setMade] = useState('');
  useEffect(() => {
    if (made) rail.current?.querySelector<HTMLElement>('[aria-pressed="true"]')?.focus();
  }, [made]);
  const added = (name: string) => {
    setSelectedName(name);
    setMade(name);
  };

  const selected = presets.find((preset) => preset.name === selectedName) ?? currentPreset ?? presets[0];
  const selectedKey = selected?.name ?? '';
  useEffect(() => {
    setRenaming(false);
    setRenameError('');
  }, [selectedKey]);

  const noGame = !launch.installationId && !launch.target.busy;
  const total = mods.presetItems.length;
  const enabledNow = mods.presetItems.filter((item) => item.enabled).length;
  // 还没有方案时，把当前开关先画成一排方格：保存下来的就是这个。
  const nowAsPreset = useMemo(() => capturePreset('', mods.presetItems), [mods.presetItems]);

  const headline = noGame
    ? zh ? '尚未选择游戏位置，暂时无法使用方案。' : 'Pick the game folder to use presets.'
    : !mods.ready
      ? zh ? '正在读取模组列表…' : 'Loading your mods…'
      : mods.applying
        ? applyingText(mods.applying, zh, false)
        : !presets.length
          ? zh ? '尚未保存任何方案。' : 'No presets saved yet.'
          : !currentPreset
            ? zh ? `已保存 ${presets.length} 个方案，当前未使用其中任何一个。` : `${counted(presets.length, 'preset')} saved. None is in use.`
            : presetDrift.length
              ? zh ? `方案“${currentPreset.name}”有 ${presetDrift.length} 项修改尚未保存。` : `“${currentPreset.name}” has ${counted(presetDrift.length, 'unsaved change')}.`
              : zh ? `正在使用方案“${currentPreset.name}”。` : `Using “${currentPreset.name}”.`;

  const rename = () => {
    if (!selected) return;
    const issue = mods.renamePreset(selected.name, nextName);
    setRenameError(issue);
    if (!issue) {
      setSelectedName(nextName.trim().slice(0, MAX_PRESET_NAME));
      setRenaming(false);
    }
  };

  // 启用了要靠星枢插件的模组，而插件装不上：上面说的“下次启动游戏时生效”不成立，要说明原因。
  const { conflict, skipped, plugin } = useLaunchNotes();
  const running = launch.action === 'running' && !launch.busy;
  const hold = busy || !mods.ready || running;
  const cannotSave = busy || !mods.canSavePreset;
  const pluginNote = mods.blockedCount > 0 && !noGame ? conflict ?? skipped ?? plugin : null;

  const detail = selected ? presetStatus(mods.presetItems, selected) : null;
  const isCurrent = Boolean(selected && selected.name === currentPreset?.name);
  const modified = isCurrent && Boolean(detail?.changes.length);
  // changes 里的 enabled 是方案记录的状态，也就是应用后会变成的状态。
  const toEnable = detail?.changes.filter((change) => change.enabled).map((change) => change.name) ?? [];
  const toDisable = detail?.changes.filter((change) => !change.enabled).map((change) => change.name) ?? [];
  const missingNames = detail?.missingKeys.map((key) => mods.items.find((item) => item.key === key)?.name).filter((name): name is string => Boolean(name)) ?? [];
  const extraNames = detail?.extra.map((item) => item.name) ?? [];
  const hasNotes = Boolean(detail && (detail.changes.length || detail.missingKeys.length || detail.extra.length));

  return (
    <div className="xs-presetpage">
      <header className="xs-presets-head">
        <h1 className="xs-h-page">{headline}</h1>
        <p className="xs-muted">
          {zh
            ? '方案用于记录每个模组的启用状态。应用方案后，模组开关会切换为方案中的状态，下次启动游戏时生效。'
            : 'A preset records which mods are enabled. Applying one switches your mods to that state on the next launch.'}
        </p>
      </header>

      {noGame && (
        <p className="xs-note">
          <span>{zh ? '方案按游戏位置分别保存。' : 'Presets are stored per game folder.'}</span>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => launch.setLocationOpen(true)}>
            {zh ? '选择游戏位置' : 'Pick the game folder'}
          </button>
        </p>
      )}

      {pluginNote && (
        <div className="xs-mods-status">
          <NoteStrip note={pluginNote} />
        </div>
      )}

      {mods.ready && !presets.length && (
        <section className="xs-preset-first">
          <p>
            {zh
              ? '方案适合在不同场景之间切换，例如日常对局、直播，或关闭全部模组。输入名称后，当前的模组开关会保存为第一个方案。'
              : 'Presets help you switch between setups, such as casual play, streaming, or everything off. Enter a name to save the current switches as your first preset.'}
          </p>
          <div className="xs-preset-now">
            <PresetCells preset={nowAsPreset} />
            <span>
              {zh
                ? `当前开关：${total} 个模组中已启用 ${enabledNow} 个。每个方格代表一个模组，实心表示已启用。`
                : `Current switches: ${enabledNow} of ${total} mods enabled. One square per mod; solid means enabled.`}
            </span>
          </div>
          <SaveForm primary onSaved={added} submitLabel={zh ? '保存为方案' : 'Save as preset'} />
        </section>
      )}

      {presets.length > 0 && (
        <div className="xs-presetpage-cols">
          <nav className="xs-preset-rail" ref={rail} aria-label={zh ? '已保存的方案' : 'Saved presets'}>
            {presets.map((preset) => {
              const status = presetStatus(mods.presetItems, preset);
              const current = preset.name === currentPreset?.name;
              const picked = preset.name === selected?.name;
              // “使用中”只是说明，用平常的标签；改过没保存的才用黄的提醒。
              const drifted = current && status.changes.length > 0 && !mods.applying;
              return (
                <button key={preset.name} type="button" className="xs-preset-item" aria-pressed={picked} onClick={() => setSelectedName(preset.name)}>
                  <span className="xs-preset-item-top">
                    <span className="xs-dot" aria-hidden="true" />
                    <span className="xs-preset-item-name" title={preset.name}>{preset.name}</span>
                    {current && (
                      <span className={drifted ? 'xs-tag' : 'xs-tag xs-tag--plain'}>{drifted ? (zh ? '使用中，已修改' : 'In use, modified') : zh ? '使用中' : 'In use'}</span>
                    )}
                  </span>
                  <PresetCells preset={preset} />
                  <span className="xs-preset-item-meta">{zh ? `启用 ${status.enabledCount} 个模组` : `${counted(status.enabledCount, 'mod')} enabled`}</span>
                </button>
              );
            })}

            {naming ? (
              <div className="xs-preset-new">
                <SaveForm autoFocus onDone={() => setNaming(false)} onSaved={added} submitLabel={zh ? '保存' : 'Save'} />
                <span className="xs-muted xs-small">
                  {zh ? `将按当前的模组开关保存（已启用 ${enabledNow} 个）。` : `Saves the current switches (${enabledNow} enabled).`}
                </span>
              </div>
            ) : (
              <button ref={adder} type="button" className="xs-btn xs-preset-add xs-preset-add--row" disabled={!mods.canSavePreset} onClick={() => setNaming(true)}>
                <Mark name="plus" />
                {zh ? '将当前开关保存为新方案' : 'Save the current switches as new'}
              </button>
            )}
          </nav>

          {selected && detail && (
            <section className="xs-card xs-preset-sheet" aria-label={zh ? `方案“${selected.name}”` : `Preset “${selected.name}”`}>
              <header className="xs-preset-sheet-head">
                {renaming ? (
                  <form
                    className="xs-preset-form"
                    onSubmit={(event) => {
                      event.preventDefault();
                      rename();
                    }}
                  >
                    <input
                      className="xs-input"
                      value={nextName}
                      maxLength={MAX_PRESET_NAME}
                      autoFocus
                      onChange={(event) => {
                        setNextName(event.target.value);
                        setRenameError('');
                      }}
                      onKeyDown={(event) => {
                        if (event.key === 'Escape' && !event.nativeEvent.isComposing) setRenaming(false);
                      }}
                      aria-label={zh ? '新的方案名称' : 'New preset name'}
                    />
                    <button type="submit" className="xs-btn xs-btn--outline" disabled={!nextName.trim()}>
                      {zh ? '保存名称' : 'Save name'}
                    </button>
                    <button type="button" className="xs-btn xs-btn--quiet" onClick={() => setRenaming(false)}>
                      {zh ? '取消' : 'Cancel'}
                    </button>
                    {renameError && (
                      <p className="xs-mods-error" role="alert">
                        {renameError}
                      </p>
                    )}
                  </form>
                ) : (
                  <div className="xs-preset-sheet-title">
                    <h2>{selected.name}</h2>
                    <span className="xs-muted xs-small">
                      {[
                        zh ? `启用 ${detail.enabledCount} 个模组` : `${counted(detail.enabledCount, 'mod')} enabled`,
                        selected.updatedAt ? (zh ? `更新于 ${day(selected.updatedAt, true)}` : `updated ${day(selected.updatedAt, false)}`) : '',
                      ]
                        .filter(Boolean)
                        .join(zh ? '，' : ', ')}
                    </span>
                  </div>
                )}
                {!renaming && (
                  <div className="xs-preset-tools">
                    <button
                      ref={renamer}
                      type="button"
                      className="xs-btn xs-btn--quiet xs-btn--sm"
                      onClick={() => {
                        setNextName(selected.name);
                        setRenaming(true);
                      }}
                    >
                      {zh ? '重命名' : 'Rename'}
                    </button>
                    {!modified && (detail.changes.length > 0 || detail.extra.length > 0) && (
                      <ConfirmButton
                        key={`overwrite-${selected.name}`}
                        className="xs-btn xs-btn--quiet xs-btn--sm"
                        label={zh ? '用当前开关覆盖' : 'Overwrite with the current switches'}
                        confirmLabel={zh ? `再次点击，用当前开关覆盖“${selected.name}”` : `Click again to overwrite “${selected.name}”`}
                        disabled={cannotSave}
                        onConfirm={() => mods.updatePreset(selected.name)}
                      />
                    )}
                    <ConfirmButton
                      key={`delete-${selected.name}`}
                      className="xs-btn xs-btn--quiet xs-btn--sm"
                      label={zh ? '删除方案' : 'Delete preset'}
                      confirmLabel={zh ? `再次点击，删除“${selected.name}”` : `Click again to delete “${selected.name}”`}
                      disabled={busy}
                      onConfirm={() => mods.deletePreset(selected.name)}
                    />
                  </div>
                )}
                {modified ? (
                  <div className="xs-preset-sheet-actions">
                    <button type="button" className="xs-btn xs-btn--outline" aria-disabled={hold || undefined} onClick={() => !hold && void mods.applyPreset(selected)}>
                      {zh ? '撤销修改' : 'Discard'}
                    </button>
                    <button type="button" className="xs-btn xs-btn--primary" aria-disabled={cannotSave || undefined} onClick={() => !cannotSave && mods.updatePreset(selected.name)}>
                      {zh ? '保存修改' : 'Save'}
                    </button>
                  </div>
                ) : isCurrent ? (
                  <span className="xs-preset-sheet-state">{zh ? '正在使用' : 'In use'}</span>
                ) : (
                  <button type="button" className="xs-btn xs-btn--primary xs-preset-sheet-go" aria-disabled={hold || undefined} onClick={() => !hold && void mods.applyPreset(selected)}>
                    {zh ? '应用此方案' : 'Apply this preset'}
                  </button>
                )}
              </header>

              {(running || launch.busy) && (
                <p className="xs-muted xs-small">
                  {running
                    ? zh ? '游戏正在运行，退出游戏后才能应用方案。' : 'The game is running. Quit it to apply a preset.'
                    : zh ? '正在启动游戏，暂时不能应用方案。' : 'The game is starting. Presets are on hold.'}
                </p>
              )}

              {hasNotes && (
                <section className="xs-preset-will">
                  {detail.changes.length > 0 && (
                    <>
                      <h3>{modified ? (zh ? '尚未保存的修改' : 'Unsaved changes') : zh ? '应用后的变化' : 'What applying changes'}</h3>
                      <ul>
                        {/* 已修改时说的是“相对方案，现在多启用/停用了什么”，方向和应用正好相反。 */}
                        {(modified ? toDisable : toEnable).length > 0 && (
                          <li>
                            <i data-state="on" aria-hidden="true" />
                            <span>
                              {modified ? (zh ? '已启用' : 'Enabled') : zh ? '启用' : 'Enables'} <strong>{someNames(modified ? toDisable : toEnable, zh, 8)}</strong>
                            </span>
                          </li>
                        )}
                        {(modified ? toEnable : toDisable).length > 0 && (
                          <li>
                            <i data-state="off" aria-hidden="true" />
                            <span>
                              {modified ? (zh ? '已停用' : 'Disabled') : zh ? '停用' : 'Disables'} <strong>{someNames(modified ? toEnable : toDisable, zh, 8)}</strong>
                            </span>
                          </li>
                        )}
                      </ul>
                    </>
                  )}
                  {detail.missingKeys.length > 0 && (
                    <p>
                      {zh
                        ? `方案中有 ${detail.missingKeys.length} 个模组当前未安装${missingNames.length ? `（${someNames(missingNames, true, 4)}）` : ''}，应用时会跳过。`
                        : `${counted(detail.missingKeys.length, 'mod in this preset is', 'mods in this preset are')} not installed${missingNames.length ? ` (${someNames(missingNames, false, 4)})` : ''} and will be skipped.`}
                    </p>
                  )}
                  {detail.extra.length > 0 && (
                    <p>
                      {zh
                        ? `${someNames(extraNames, true, 4)}是在方案保存之后新增的，不在方案内，应用时保持当前状态。`
                        : `${someNames(extraNames, false, 4)} ${extraNames.length > 1 ? 'were' : 'was'} added after this preset was saved and ${extraNames.length > 1 ? 'keep their' : 'keeps its'} current state when applying.`}
                    </p>
                  )}
                </section>
              )}

              <section className="xs-preset-groups" aria-label={zh ? '方案内容' : 'In this preset'}>
                {groups.map((group) => (
                  <div key={group.id} className="xs-preset-group" data-wide={group.id === 'community' || undefined}>
                    <h3>
                      {group.label}
                      <span>
                        {group.items.filter((item) => presetModState(selected, item.key) === 'on').length} / {group.items.length}
                      </span>
                    </h3>
                    <ul className="xs-preset-grid">
                      {group.items.map((item) => {
                        const state = presetModState(selected, item.key);
                        return (
                          <li key={item.key} className="xs-preset-mod" data-state={state}>
                            <i data-state={state} aria-hidden="true" />
                            <span className="xs-preset-mod-name" title={item.name}>{item.name}</span>
                            <span className="xs-sr">{state === 'on' ? (zh ? '，已启用' : ', enabled') : state === 'off' ? (zh ? '，未启用' : ', disabled') : ''}</span>
                            {state === 'untouched' && <span className="xs-preset-mod-now">{zh ? '不在方案内' : 'not in preset'}</span>}
                          </li>
                        );
                      })}
                    </ul>
                  </div>
                ))}
              </section>

              <p className="xs-muted xs-small xs-preset-how">
                {zh
                  ? '实心方格表示已启用。如需调整，请先应用此方案，在模组页更改开关后保存修改。'
                  : 'Solid squares are enabled. To change a preset, apply it, adjust the switches on the Mods page, then save the changes.'}
              </p>
            </section>
          )}
        </div>
      )}

      {/* 应用到哪里了，大标题和启动栏都写着，这里只说结果。 */}
      <Foot quiet={Boolean(mods.applying)} />
    </div>
  );
}
