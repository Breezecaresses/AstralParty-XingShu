import React, { useEffect } from 'react';
import { CheckCircle2, Download, ExternalLink, X } from 'lucide-react';
import { getCurrentWindow } from '@tauri-apps/api/window';
import { UpdateDownloadProgress } from './UpdateDownloadProgress';
import { allowsAutoInstall } from '../shared/appUpdateCore';
import { useTranslation } from '../i18n';
import { appUpdateStore, useAppUpdateState } from '../shared/appUpdateStore';

export type { AppUpdateCheckResult, AppUpdateRelease } from '../shared/appUpdateStore';

function formatSizeMb(bytes?: number): string {
  if (!bytes || bytes <= 0) return '';
  return `${(bytes / 1048576).toFixed(1)} MB`;
}

export const UpdatePromptController: React.FC = () => {
  const { locale } = useTranslation();
  const isZh = locale === 'zh-CN';
  const state = useAppUpdateState();

  useEffect(() => appUpdateStore.startBackgroundSync(), []);

  useEffect(() => {
    if (!state.isDesktopRuntime) return;
    let unlisten: Promise<() => void> | null = null;
    try {
      unlisten = getCurrentWindow().onCloseRequested(event => {
        const current = appUpdateStore.getSnapshot();
        if (current.phase === 'applying') {
          event.preventDefault();
        } else if (appUpdateStore.canApplyOnExit()) {
          event.preventDefault();
          void appUpdateStore.applyUpdate(false, true);
        }
      });
    } catch {
      return;
    }
    return () => { void unlisten?.then(stop => stop()).catch(() => {}); };
  }, [state.isDesktopRuntime]);

  useEffect(() => {
    if (!state.modalOpen) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && appUpdateStore.getSnapshot().phase !== 'applying') {
        event.preventDefault();
        appUpdateStore.closeModal();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [state.modalOpen]);

  const result = state.result;
  if (!result?.available || !result.release) {
    if (!result && state.error && state.phase === 'idle' && state.isDesktopRuntime) {
      return (
        <div className="xingshu-update-banner" role="alert">
          <span className="xingshu-update-banner-title">{state.error}</span>
          <div className="xingshu-update-banner-actions">
            <button type="button" className="xingshu-update-banner-cta" onClick={() => void appUpdateStore.checkForUpdates()}>
              {isZh ? '重新检查' : 'Check again'}
            </button>
            <button type="button" className="xingshu-update-banner-close" onClick={appUpdateStore.dismissError}
              aria-label={isZh ? '关闭' : 'Dismiss'}><X size={14} /></button>
          </div>
        </div>
      );
    }
    return null;
  }

  const release = result.release;
  const phase = state.phase === 'checking' ? 'idle' : state.phase;
  const busy = state.phase === 'checking' || phase === 'downloading' || phase === 'applying';
  const countdown = typeof state.autoRestart === 'number' ? state.autoRestart : null;
  const waiting = state.autoRestart === 'waiting';
  const automatic = state.autoRestart !== null || (allowsAutoInstall(state.prefs, result) && phase === 'downloading');
  const restartText = state.installOnExit
    ? (isZh ? '将在退出时安装，验证后自动关闭' : 'Will install on exit and close after verification')
    : countdown !== null
    ? (isZh ? `${countdown} 秒后自动安装并重启星枢` : `Installing and restarting Hub in ${countdown}s`)
    : waiting
      ? (isZh ? '等待游戏或任务结束，并在星枢前台空闲时倒计时' : 'Waiting for tasks to finish and Hub to be idle in the foreground')
      : '';
  const sizeLabel = formatSizeMb(release.desktop?.size);
  const bannerDismissed = state.bannerDismissedSequence === release.sequence;
  const blockedReason = !result.canApply
    ? (isZh ? '请从已安装的星枢启动器或完整解压的电脑版 ZIP 中的 Hub 文件夹启动。' : 'Start the installed Hub or run it from the Hub folder of the fully extracted desktop ZIP.')
    : (result.checkWarning || '');

  const handlePrimaryAction = () => {
    if (busy) return;
    if (phase === 'ready') {
      void appUpdateStore.applyUpdate();
      return;
    }
    void appUpdateStore.prepareUpdate();
  };

  const ctaText = (() => {
    if (phase === 'downloading') return isZh ? '正在下载并校验更新包…' : 'Downloading & verifying…';
    if (phase === 'ready') return isZh ? `立即更新并重启 · ${release.version}` : `Install & Restart · ${release.version}`;
    if (phase === 'applying') {
      return state.applyingOnExit
        ? (isZh ? '正在退出并安装更新…' : 'Exiting to install update…')
        : (isZh ? '正在切换版本并重启 Hub…' : 'Applying update & restarting…');
    }
    return isZh
      ? `下载更新 ${release.version}${sizeLabel ? ` · ${sizeLabel}` : ''}`
      : `Download Update ${release.version}${sizeLabel ? ` · ${sizeLabel}` : ''}`;
  })();

  return (
    <>
      {(!bannerDismissed || state.installOnExit) && (
        <div className="xingshu-update-banner" role="status" aria-live="polite">
          <div className="xingshu-update-banner-left">
            <span className="xingshu-update-banner-icon" aria-hidden="true">
              <Download size={14} />
            </span>
            <span className="xingshu-update-banner-title">
              {waiting || state.installOnExit ? restartText : phase === 'downloading'
                ? <>{release.version} · <UpdateDownloadProgress progress={state.progress} zh={isZh} compact /></>
                : (isZh ? `发现新版本 ${release.version}` : `New version ${release.version} available`)}
            </span>
            {phase === 'ready' && (
              <span className="xingshu-update-pill-ready">{isZh ? '已就绪' : 'Ready'}</span>
            )}
          </div>
          <div className="xingshu-update-banner-actions">
            <button
              type="button"
              className="xingshu-update-banner-cta"
              onClick={appUpdateStore.openModal}
            >
              {isZh ? '查看更新' : 'View update'}
            </button>
            <button
              type="button"
              className="xingshu-update-banner-close"
              disabled={phase === 'applying'}
              onClick={state.installOnExit ? appUpdateStore.toggleInstallOnExit : appUpdateStore.dismissBanner}
              aria-label={state.installOnExit ? (isZh ? '取消退出时安装' : 'Cancel install on exit') : automatic ? (isZh ? '取消本次自动重启' : 'Cancel automatic restart') : (isZh ? '关闭更新提示' : 'Dismiss update notice')}
              title={state.installOnExit ? (isZh ? '取消退出时安装' : 'Cancel install on exit') : automatic ? (isZh ? '取消本次自动重启' : 'Cancel automatic restart') : (isZh ? '暂不提示' : 'Dismiss')}
            >
              <X size={14} />
            </button>
          </div>
        </div>
      )}

      {state.modalOpen && (
        <div
          className="xingshu-update-modal-backdrop"
          role="dialog"
          aria-modal="true"
          aria-labelledby="xingshu-update-modal-title"
        >
          <div className="xingshu-update-modal">
            <div className="xingshu-update-modal-top">
              <span className="xingshu-update-modal-badge" aria-hidden="true">
                {phase === 'ready' ? <CheckCircle2 size={20} /> : <Download size={20} />}
              </span>
              <button
                type="button"
                className="xingshu-update-modal-x"
                disabled={phase === 'applying'}
                onClick={appUpdateStore.closeModal}
                aria-label={isZh ? '关闭窗口' : 'Close dialog'}
              >
                <X size={17} />
              </button>
            </div>

            <h2 id="xingshu-update-modal-title" className="xingshu-update-modal-title">
              {isZh ? `发现新版本 ${release.version}` : `Update Available ${release.version}`}
            </h2>
            <p className="xingshu-update-modal-subtitle">
              {isZh ? `当前版本 ${result.currentVersion}` : `Current version ${result.currentVersion}`}
              {result.channel === 'preview' && (isZh ? ' · 群测版' : ' · Preview')}
              {result.channel === 'unknown' && (isZh ? ' · 发布类型未确认' : ' · Unconfirmed channel')}
              {result.downloadSource ? ` · ${result.downloadSource}` : ''}
            </p>

            <div className="xingshu-update-notes-box">
              <div className="xingshu-update-notes-heading"># 星枢 Hub {release.version}</div>
              <pre className="xingshu-update-notes-body">
                {release.notes?.trim() || (isZh ? '修复已知问题并提升双端同步体验。' : 'Stability and UX improvements.')}
              </pre>
            </div>

            {phase === 'downloading' && (
              <UpdateDownloadProgress progress={state.progress} zh={isZh} />
            )}

            {phase === 'ready' && result.reusedCache && (
              <p role="status">{isZh ? '已重新校验并使用本地更新包。' : 'Reverified the saved update package.'}</p>
            )}
            {state.previewNotice && (
              <p role="status">{isZh ? `另有群测版 ${state.previewNotice}，本次仅安装正式版。` : `Preview ${state.previewNotice} is also available. Only the stable release will be installed.`}</p>
            )}
            {result.legacyStartup && (
              <p className="xingshu-update-warning">{isZh ? '此版本通过启动窗口验证，需重启后保持窗口打开约 10 秒。' : 'This version uses a window check. Leave Hub open for about 10 seconds after restart.'}</p>
            )}
            {blockedReason && (
              <p className="xingshu-update-warning">{blockedReason}</p>
            )}

            {restartText && (
              <p role="status" className="xingshu-update-warning">{restartText}</p>
            )}

            {state.error && (
              <p className="xingshu-update-error">{state.error}</p>
            )}

            {result.canApply && !result.checkWarning ? (
              <button
                type="button"
                className="xingshu-update-primary-cta"
                disabled={busy}
                onClick={handlePrimaryAction}
              >
                {phase === 'ready' ? <CheckCircle2 size={17} /> : <Download size={17} />}
                <span>{ctaText}</span>
              </button>
            ) : (
              <a
                className="xingshu-update-primary-cta"
                href={result.releaseUrl}
                target="_blank"
                rel="noreferrer"
              >
                <ExternalLink size={17} />
                <span>{isZh ? `前往 GitHub 下载 ${release.version}` : `Download ${release.version} on GitHub`}</span>
              </a>
            )}

            {phase === 'ready' && state.preparedSequence !== null && !blockedReason && !result.legacyStartup && (
              <button type="button" className="xingshu-update-later-btn" onClick={appUpdateStore.toggleInstallOnExit}>
                {state.installOnExit
                  ? (isZh ? '取消退出时安装' : 'Cancel install on exit')
                  : (isZh ? '下次退出时安装' : 'Install on exit')}
              </button>
            )}
            <button
              type="button"
              className="xingshu-update-later-btn"
              disabled={phase === 'applying'}
              onClick={appUpdateStore.closeModal}
            >
              {automatic ? (isZh ? '取消本次自动重启' : 'Cancel automatic restart') : (isZh ? '稍后再说' : 'Later')}
            </button>

            <p className="xingshu-update-footer-note">
              {isZh
                ? '安装前会校验官方签名与 SHA256，更新前会自动备份当前文件并保留手机配对身份。可在「设置 -> 软件更新」调整自动接收更新策略。'
                : 'Signatures and SHA256 hashes are verified before applying updates. Configure auto-update preferences in Settings.'}
            </p>
          </div>
        </div>
      )}
    </>
  );
};
