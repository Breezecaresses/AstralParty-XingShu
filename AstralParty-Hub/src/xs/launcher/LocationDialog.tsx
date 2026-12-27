import { invoke } from '@tauri-apps/api/core';
import { useEffect, useRef, useState } from 'react';
import { extensionChannels } from '../../pages/extensions/ExtensionWorkspace';
import { isTauriRuntime } from '../../shared/runtime';
import { Choice, Swap } from './controls';
import { locationError } from './errorText';
import { channelLabel, useLaunch } from './launchController';
import { modalLayer, useModalKeys } from './modal';
import { useMods } from './modsController';

/**
 * “游戏装在哪”对话框：选渠道、选或粘贴游戏位置。
 * 从主页的待办、启动栏的按钮和设置里都能打开，哪里需要哪里开。
 */
export function LocationDialog() {
  const launch = useLaunch();
  const { zh, target, installationId } = launch;
  // 正在安装、卸载或切换模组时不能换：做到一半换了位置，剩下的步骤和结果就落到另一处游戏上了。
  const working = Boolean(useMods().pendingKey);
  const busy = launch.busy || working;
  const open = launch.locationOpen;
  const scanWords = zh ? ['重新自动检测', '正在重新检测…'] : ['Scan again', 'Rescanning…'];
  const saveWords = zh ? ['使用此位置', '正在确认…'] : ['Use this folder', 'Checking…'];
  // target.busy 分不出是在确认填的位置，还是在检测。点的是哪个，就只有哪个换字。
  const [saving, setSaving] = useState(false);
  const [picking, setPicking] = useState(false);
  const desktop = isTauriRuntime();
  const scanning = target.busy && !saving;
  const cannotSave = target.busy || busy || picking || !target.path.trim();
  const close = () => launch.setLocationOpen(false);
  const pickExe = async () => {
    if (!desktop || busy || target.busy || picking) return;
    setPicking(true);
    try {
      const picked = await invoke<string[]>('customize_pick_files', {
        title: zh ? '选择游戏主程序（.exe）' : 'Choose the game executable (.exe)',
        filter: zh ? '游戏主程序 (*.exe)|*.exe|所有文件 (*.*)|*.*' : 'Game executable (*.exe)|*.exe|All files (*.*)|*.*',
        multi: false,
      });
      if (picked?.[0]) target.setPath(picked[0]);
    } catch {
      // 用户取消或原生框暂不可用时保持原路径不变。
    } finally {
      setPicking(false);
    }
  };
  const save = async () => {
    if (cannotSave) return;
    setSaving(true);
    await target.save();
    setSaving(false);
  };
  const cardRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    const card = cardRef.current;
    (card?.querySelector<HTMLElement>('button[aria-pressed="true"]:enabled') ?? card?.querySelector<HTMLElement>('.xs-dialog-foot .xs-btn--primary'))?.focus();
  }, [open]);

  useModalKeys(open, (event) => {
    if (event.key === 'Escape') close();
  });

  if (!open) return null;

  return (
    <div
      className="xs-dialog-backdrop"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) close();
      }}
    >
      <div className="xs-card xs-dialog xs-dialog--wide" role="dialog" aria-modal="true" aria-labelledby="xs-location-title" ref={cardRef}>
        <h2 className="xs-h-page" id="xs-location-title">
          {zh ? '游戏装在哪' : 'Where is the game'}
        </h2>
        {working && (
          <p className="xs-muted" role="status">
            {zh ? '正在处理模组，完成后即可更改渠道或游戏位置。' : 'A mod is being processed. You can change the folder once it finishes.'}
          </p>
        )}

        <fieldset className="xs-location-group" disabled={busy}>
          <legend className="xs-h-section">{zh ? '选择游戏渠道' : 'Which edition do you play'}</legend>
          <Choice
            label={zh ? '游戏渠道' : 'Edition'}
            value={target.channel}
            options={extensionChannels.map(([id]) => [id, channelLabel(id, zh)])}
            onChange={target.setChannel}
          />
          {target.channel.startsWith('STEAM_') && (
            <p className="xs-muted xs-small">
              {zh ? '如果 Steam 弹出版本选择，请选择与这里相同的国服或国际服。' : 'If Steam asks for an edition, choose the same one as here.'}
            </p>
          )}
        </fieldset>

        <div className="xs-location-group">
          <label className="xs-h-section" htmlFor="xs-launch-installation">
            {zh ? '游戏位置' : 'Game folder'}
          </label>
          {target.options.length > 0 ? (
            <select
              id="xs-launch-installation"
              className="xs-select"
              value={installationId}
              disabled={busy}
              onChange={(event) => target.select(event.target.value)}
            >
              {target.options.map((game) => (
                <option value={game.id} key={game.id}>
                  {game.install_path}
                </option>
              ))}
            </select>
          ) : (
            <p className="xs-muted">
              {scanning
                ? zh ? '正在检测…' : 'Detecting…'
                : zh ? '此渠道未自动找到游戏。将游戏文件夹的路径粘贴到下方即可。' : 'Not found automatically for this edition. Paste the game folder path below.'}
            </p>
          )}
          <form
            className="xs-location-form"
            onSubmit={(event) => {
              event.preventDefault();
              void save();
            }}
          >
            <input
              id={target.options.length ? undefined : 'xs-launch-installation'}
              className="xs-input"
              value={target.path}
              onChange={(event) => target.setPath(event.target.value)}
              aria-label={zh ? '游戏文件夹或程序的完整路径' : 'Full path to the game folder or executable'}
              placeholder={zh ? '例如 D:\\Steam\\steamapps\\common\\Astral Party' : 'e.g. D:\\Steam\\steamapps\\common\\Astral Party'}
            />
            {desktop && (
              <button
                type="button"
                className="xs-btn xs-btn--outline"
                aria-disabled={busy || target.busy || picking || undefined}
                aria-busy={picking || undefined}
                onClick={() => void pickExe()}
              >
                {zh ? '浏览…' : 'Browse…'}
              </button>
            )}
            <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={cannotSave || undefined} aria-busy={saving || undefined}>
              <Swap words={saveWords} now={saveWords[saving ? 1 : 0]} />
            </button>
          </form>
          {target.error && (
            <p className="xs-mods-error" role="alert">
              {locationError(target.error, zh)}
            </p>
          )}
        </div>

        <div className="xs-dialog-foot">
          <button
            type="button"
            className="xs-btn xs-btn--quiet"
            aria-disabled={busy || target.busy || undefined}
            aria-busy={scanning || undefined}
            onClick={() => !busy && !target.busy && void launch.refresh()}
          >
            <Swap words={scanWords} now={scanWords[scanning ? 1 : 0]} />
          </button>
          <button type="button" className="xs-btn xs-btn--primary" onClick={close}>
            {zh ? '完成' : 'Done'}
          </button>
        </div>
      </div>
    </div>
  );
}
