import React, { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { getCurrentWindow } from '@tauri-apps/api/window';
import { Check, LogOut, Minimize2, X } from 'lucide-react';
import { useTranslation } from '../i18n';
import { appUpdateStore } from '../shared/appUpdateStore';
import { getCloseBehavior, setCloseBehavior } from '../shared/closeBehavior';
import { isTauriRuntime } from '../shared/runtime';

type CloseChoice = 'minimize_to_tray' | 'quit';

async function executeHideToTray(): Promise<void> {
  await invoke('hide_main_to_tray');
}

async function executeQuitApp(): Promise<void> {
  const current = appUpdateStore.getSnapshot();
  if (current.phase === 'applying') {
    return;
  }
  if (appUpdateStore.canApplyOnExit()) {
    await appUpdateStore.applyUpdate(false, true);
    return;
  }
  await invoke('quit_hub_app');
}

export const WindowCloseController: React.FC = () => {
  const { locale } = useTranslation();
  const isZh = locale === 'zh-CN';
  const desktop = isTauriRuntime();

  const [open, setOpen] = useState(false);
  const [choice, setChoice] = useState<CloseChoice>('minimize_to_tray');
  const [remember, setRemember] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const openRef = useRef(false);
  openRef.current = open;

  const handleConfirm = useCallback(async () => {
    if (submitting) return;
    setSubmitting(true);
    try {
      if (remember) {
        setCloseBehavior(choice);
      }
      setOpen(false);
      if (choice === 'minimize_to_tray') {
        await executeHideToTray();
      } else {
        await executeQuitApp();
      }
    } catch {
      // If IPC fails, allow user to retry instead of locking the dialog.
    } finally {
      setSubmitting(false);
    }
  }, [choice, remember, submitting]);

  const handleCancel = useCallback(() => {
    if (submitting) return;
    setOpen(false);
  }, [submitting]);

  useEffect(() => {
    if (!desktop) return;
    let unlistenClose: Promise<() => void> | null = null;
    let unlistenTrayQuit: Promise<() => void> | null = null;
    try {
      unlistenClose = getCurrentWindow().onCloseRequested((event) => {
        const currentUpdate = appUpdateStore.getSnapshot();
        if (currentUpdate.phase === 'applying') {
          event.preventDefault();
          return;
        }
        event.preventDefault();
        const mode = getCloseBehavior();
        if (mode === 'minimize_to_tray') {
          void executeHideToTray().catch(() => {});
          return;
        }
        if (mode === 'quit') {
          void executeQuitApp().catch(() => {});
          return;
        }
        if (!openRef.current) {
          setChoice('minimize_to_tray');
          setRemember(false);
          setOpen(true);
        }
      });

      unlistenTrayQuit = listen('xingshu:tray-quit-requested', () => {
        const currentUpdate = appUpdateStore.getSnapshot();
        if (currentUpdate.phase === 'applying') {
          void invoke('ack_tray_quit').catch(() => {});
          return;
        }
        if (appUpdateStore.canApplyOnExit()) {
          void invoke('ack_tray_quit').catch(() => {});
          void appUpdateStore.applyUpdate(false, true);
          return;
        }
        void invoke('quit_hub_app').catch(() => {});
      });
    } catch {
      return;
    }
    return () => {
      void unlistenClose?.then((stop) => stop()).catch(() => {});
      void unlistenTrayQuit?.then((stop) => stop()).catch(() => {});
    };
  }, [desktop]);

  useEffect(() => {
    if (!open) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        handleCancel();
      } else if (event.key === 'Enter' && !submitting) {
        const activeTag = (document.activeElement as HTMLElement | null)?.tagName;
        if (activeTag !== 'BUTTON') {
          event.preventDefault();
          void handleConfirm();
        }
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [open, submitting, handleCancel, handleConfirm]);

  if (!desktop || !open) {
    return null;
  }

  const installOnExitArmed = appUpdateStore.canApplyOnExit();

  return (
    <div
      className="xingshu-update-modal-backdrop"
      role="dialog"
      aria-modal="true"
      aria-labelledby="xingshu-close-modal-title"
      onClick={handleCancel}
    >
      <div className="xingshu-update-modal xingshu-close-modal" onClick={(e) => e.stopPropagation()}>
        <div className="xingshu-update-modal-top">
          <span className="xingshu-update-modal-badge" aria-hidden="true">
            <Minimize2 size={20} />
          </span>
          <button
            type="button"
            className="xingshu-update-modal-x"
            disabled={submitting}
            onClick={handleCancel}
            aria-label={isZh ? '取消关闭' : 'Cancel'}
          >
            <X size={17} />
          </button>
        </div>

        <h2 id="xingshu-close-modal-title" className="xingshu-update-modal-title">
          {isZh ? '关闭星枢启动器' : 'Close XingShu Hub'}
        </h2>
        <p className="xingshu-update-modal-subtitle">
          {isZh
            ? '你可以将星枢缩小到右下角系统托盘后台运行，或直接退出程序。'
            : 'Minimize XingShu Hub to the system tray in the background, or exit completely.'}
        </p>

        <div className="xingshu-close-options" role="radiogroup" aria-label={isZh ? '关闭方式' : 'Close action'}>
          <button
            type="button"
            role="radio"
            aria-checked={choice === 'minimize_to_tray'}
            className={`xingshu-close-option${choice === 'minimize_to_tray' ? ' is-selected' : ''}`}
            onClick={() => setChoice('minimize_to_tray')}
          >
            <span className="xingshu-close-option-icon" aria-hidden="true">
              <Minimize2 size={18} />
            </span>
            <span className="xingshu-close-option-copy">
              <span className="xingshu-close-option-title">
                <span>{isZh ? '缩小到后台（系统托盘）' : 'Minimize to system tray'}</span>
                <span className="xingshu-close-option-tag">{isZh ? '推荐' : 'Recommended'}</span>
              </span>
              <span className="xingshu-close-option-desc">
                {isZh
                  ? '隐藏窗口到任务栏右下角托盘继续运行，保持本机网桥、观战与信誉代签在线；点击托盘图标可随时恢复。'
                  : 'Keep bridge, spectator, and credit services running in the tray. Click the tray icon anytime to restore.'}
              </span>
            </span>
            <span className="xingshu-close-option-check" aria-hidden="true">
              {choice === 'minimize_to_tray' && <Check size={14} />}
            </span>
          </button>

          <button
            type="button"
            role="radio"
            aria-checked={choice === 'quit'}
            className={`xingshu-close-option${choice === 'quit' ? ' is-selected' : ''}`}
            onClick={() => setChoice('quit')}
          >
            <span className="xingshu-close-option-icon is-danger" aria-hidden="true">
              <LogOut size={18} />
            </span>
            <span className="xingshu-close-option-copy">
              <span className="xingshu-close-option-title">
                <span>{isZh ? '直接退出星枢' : 'Exit XingShu Hub'}</span>
              </span>
              <span className="xingshu-close-option-desc">
                {installOnExitArmed
                  ? (isZh
                      ? '完全退出程序，并立即自动安装已准备好的更新包。'
                      : 'Exit completely and apply the staged update automatically.')
                  : (isZh
                      ? '完全关闭星枢启动器与后台网桥服务，不驻留系统托盘。'
                      : 'Close the launcher and background bridge completely.')}
              </span>
            </span>
            <span className="xingshu-close-option-check" aria-hidden="true">
              {choice === 'quit' && <Check size={14} />}
            </span>
          </button>
        </div>

        <label className="xingshu-close-remember">
          <input
            type="checkbox"
            checked={remember}
            disabled={submitting}
            onChange={(e) => setRemember(e.target.checked)}
          />
          <span>
            {choice === 'minimize_to_tray'
              ? (isZh ? '记住我的选择，下次默认缩小到后台（可在「设置」随时改回）' : 'Remember and minimize to tray by default (changeable in Settings)')
              : (isZh ? '记住我的选择，下次直接退出不再询问（可在「设置」随时改回）' : 'Remember and exit directly next time (changeable in Settings)')}
          </span>
        </label>

        <div className="xingshu-close-actions">
          <button
            type="button"
            className="btn btn-secondary"
            disabled={submitting}
            onClick={handleCancel}
          >
            {isZh ? '取消' : 'Cancel'}
          </button>
          <button
            type="button"
            className={`btn ${choice === 'quit' ? 'btn-danger' : 'btn-primary'}`}
            disabled={submitting}
            onClick={() => void handleConfirm()}
          >
            {choice === 'minimize_to_tray'
              ? (isZh ? '缩小到后台' : 'Minimize to Tray')
              : (isZh ? '确认退出' : 'Exit Hub')}
          </button>
        </div>
      </div>
    </div>
  );
};
