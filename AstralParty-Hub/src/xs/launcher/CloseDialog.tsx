import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { getCurrentWindow } from '@tauri-apps/api/window';
import { useTranslation } from '../../i18n';
import { appUpdateStore } from '../../shared/appUpdateStore';
import { getCloseBehavior, setCloseBehavior } from '../../shared/closeBehavior';
import { isTauriRuntime } from '../../shared/runtime';
import { modalLayer, useModalKeys } from './modal';

type CloseChoice = 'minimize_to_tray' | 'quit';

async function hideToTray(): Promise<void> {
  await invoke('hide_main_to_tray');
}

/** 窗口收在托盘里、或者最小化着时，要人看的东西叫出来才看得到。本来就在最前面的不受影响。 */
const showWindow = () => invoke('module_panel_open_main').catch(() => {});

/** 退出星枢；如果有下好的新版本安排在“退出时安装”，就顺便装上。 */
async function quitApp(): Promise<void> {
  if (appUpdateStore.getSnapshot().phase === 'applying') return;
  if (appUpdateStore.canApplyOnExit()) {
    await appUpdateStore.applyUpdate(false, true);
    // 没装成（比如游戏还开着）就不会退出，原因写在更新弹窗里。
    if (appUpdateStore.getSnapshot().phase !== 'applying') await showWindow();
    return;
  }
  await invoke('quit_hub_app');
}

/**
 * 点右上角关闭时怎么办。
 *
 * 设置里选过“收进托盘”或“直接退出”就照做；选的是“每次问我”才弹这个框。
 * 框里两个按钮一步到位，不用先选再确认。
 */
export function WindowCloseController() {
  const zh = useTranslation().locale === 'zh-CN';
  const desktop = isTauriRuntime();
  const [open, setOpen] = useState(false);
  const [remember, setRemember] = useState(false);
  const [working, setWorking] = useState(false);
  const openRef = useRef(false);
  openRef.current = open;
  const trayButton = useRef<HTMLButtonElement>(null);

  const choose = useCallback(
    async (choice: CloseChoice) => {
      if (working) return;
      setWorking(true);
      try {
        if (remember) setCloseBehavior(choice);
        setOpen(false);
        if (choice === 'minimize_to_tray') await hideToTray();
        else await quitApp();
      } catch {
        // 后端没响应时不锁死对话框，让人可以再点一次。
      } finally {
        setWorking(false);
      }
    },
    [remember, working],
  );

  useEffect(() => {
    if (!desktop) return;
    let stopClose: Promise<() => void> | null = null;
    let stopTrayQuit: Promise<() => void> | null = null;
    try {
      stopClose = getCurrentWindow().onCloseRequested((event) => {
        event.preventDefault();
        if (appUpdateStore.getSnapshot().phase === 'applying') return;
        const mode = getCloseBehavior();
        if (mode === 'minimize_to_tray') {
          void hideToTray().catch(() => {});
          return;
        }
        if (mode === 'quit') {
          void quitApp().catch(() => {});
          return;
        }
        if (!openRef.current) {
          setRemember(false);
          setOpen(true);
        }
        // 从任务栏关闭时，窗口可能最小化着。
        void showWindow();
      });

      stopTrayQuit = listen('xingshu:tray-quit-requested', () => {
        if (appUpdateStore.getSnapshot().phase === 'applying') {
          void invoke('ack_tray_quit').catch(() => {});
          return;
        }
        if (appUpdateStore.canApplyOnExit()) {
          void invoke('ack_tray_quit').catch(() => {});
          setOpen(false);
        }
        void quitApp().catch(() => {});
      });
    } catch {
      return;
    }
    return () => {
      void stopClose?.then((stop) => stop()).catch(() => {});
      void stopTrayQuit?.then((stop) => stop()).catch(() => {});
    };
  }, [desktop]);

  useEffect(() => {
    if (open) trayButton.current?.focus();
  }, [open]);

  useModalKeys(open, (event) => {
    if (event.key !== 'Escape' || working) return;
    event.preventDefault();
    setOpen(false);
  });

  if (!desktop || !open) return null;

  const installsOnQuit = appUpdateStore.canApplyOnExit();

  return (
    <div
      className="xs-dialog-backdrop xs-dialog-backdrop--top"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !working) setOpen(false);
      }}
    >
      <div className="xs-card xs-dialog xs-dialog--narrow" role="dialog" aria-modal="true" aria-labelledby="xs-close-title">
        <div className="xs-dialog-text">
          <h2 className="xs-h-page" id="xs-close-title">
            {zh ? '收进托盘，还是退出星枢？' : 'Keep XingShu in the tray, or quit?'}
          </h2>
          <p className="xs-muted">
            {zh
              ? '收进托盘后星枢在屏幕右下角继续运行，联机和观战不会中断，点击托盘图标即可返回。'
              : 'In the tray XingShu keeps running, so rooms and spectating stay connected. Click the tray icon to bring it back.'}
          </p>
          {installsOnQuit && (
            <p className="xs-muted">
              {zh ? '现在退出会同时安装已下载的新版本。' : 'Quitting now also installs the update that is already downloaded.'}
            </p>
          )}
        </div>

        <label className="xs-check">
          <input type="checkbox" checked={remember} disabled={working} onChange={(event) => setRemember(event.target.checked)} />
          <span>{zh ? '记住此选择，不再询问。可在设置中更改。' : 'Do this every time. You can change it in Settings.'}</span>
        </label>

        <div className="xs-dialog-foot">
          <button type="button" className="xs-btn xs-btn--quiet" disabled={working} onClick={() => setOpen(false)}>
            {zh ? '取消' : 'Stay open'}
          </button>
          <div className="xs-chip-row">
            <button type="button" className="xs-btn xs-btn--outline" disabled={working} onClick={() => void choose('quit')}>
              {zh ? '退出星枢' : 'Quit XingShu'}
            </button>
            <button type="button" className="xs-btn xs-btn--primary" disabled={working} ref={trayButton} onClick={() => void choose('minimize_to_tray')}>
              {zh ? '收进托盘' : 'Keep in tray'}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
