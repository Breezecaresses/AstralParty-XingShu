import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { useTranslation } from '../../i18n';
import { allowsAutoInstall, type UpdateProgress } from '../../shared/appUpdateCore';
import { appUpdateStore, useAppUpdateState } from '../../shared/appUpdateStore';
import { openExternalUrl } from '../../shared/runtime';
import { Swap } from './controls';
import { modalLayer, useModalKeys } from './modal';
import { ReleaseNotes } from './ReleaseNotes';

const RELEASES = 'https://github.com/Breezecaresses/AstralParty-XingShu/releases';
const mb = (bytes: number) => (bytes / 1048576).toFixed(1);

function timeLeft(seconds: number, zh: boolean): string {
  if (seconds < 60) return zh ? `大约还需 ${seconds} 秒` : `about ${seconds}s left`;
  const minutes = Math.ceil(seconds / 60);
  return zh ? `大约还需 ${minutes} 分钟` : `about ${minutes} min left`;
}

function progressSentence(progress: UpdateProgress | null, zh: boolean): string {
  if (!progress) return zh ? '正在准备下载…' : 'Preparing download…';
  const { downloaded, total, verifying } = progress;
  if (verifying || (total > 0 && downloaded >= total)) return zh ? '正在核对安装包…' : 'Verifying the package…';
  const percent = total > 0 ? Math.min(100, Math.floor((downloaded / total) * 100)) : 0;
  return zh ? `正在下载 ${percent}%` : `Downloading ${percent}%`;
}

function DownloadProgress({ progress, zh }: { progress: UpdateProgress | null; zh: boolean }) {
  const percent = progress && progress.total > 0 ? Math.min(100, Math.floor((progress.downloaded / progress.total) * 100)) : 0;
  const downloading = progress && !progress.verifying && progress.downloaded < progress.total;
  return (
    <div className="xs-update-progress" role="status">
      <div className="xs-update-progress-line">
        <strong>{progressSentence(progress, zh)}</strong>
        {progress && progress.total > 0 && (
          <span className="xs-muted">
            {mb(progress.downloaded)} / {mb(progress.total)} MB
            {downloading && progress.bytesPerSecond > 0
              ? `${zh ? '，' : ', '}${timeLeft(Math.ceil((progress.total - progress.downloaded) / progress.bytesPerSecond), zh)}`
              : ''}
          </span>
        )}
      </div>
      <span className="xs-mods-progress-bar" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
        <i style={{ width: `${percent}%` }} />
      </span>
    </div>
  );
}

/**
 * 有新版本时：顶栏下面一条黄色提示，点开是更新对话框。
 * 检查、下载、安装的逻辑都在 appUpdateStore 里，这里只负责显示。
 *
 * 它会自己弹出来，那时可能正开着别的对话框，所以挂在外壳最外面一层，和关窗口的询问、登录框同一处，才能压在它们上面。
 * data-update-dialog 是给 appUpdateStore 认的：在它里面点、滚动都不算“正在做别的事”。
 */
export function UpdatePromptController() {
  const zh = useTranslation().locale === 'zh-CN';
  const state = useAppUpdateState();

  useEffect(() => appUpdateStore.startBackgroundSync(), []);

  const result = state.result;
  useModalKeys(state.modalOpen && Boolean(result?.available && result.release), (event) => {
    if (event.key !== 'Escape' || appUpdateStore.getSnapshot().phase === 'applying') return;
    event.preventDefault();
    appUpdateStore.closeModal();
  });

  const [rechecking, setRechecking] = useState(false);
  /** 查的途中点了“知道了”：这一次没查成，也不再把黄条放回来。 */
  const dismissed = useRef(false);
  const recheck = () => {
    if (rechecking) return;
    dismissed.current = false;
    setRechecking(true);
    void appUpdateStore.checkForUpdates().finally(() => {
      setRechecking(false);
      // 查到了新版本的，这时写着的是下载的事，不归“知道了”管。
      if (dismissed.current && !appUpdateStore.getSnapshot().result) appUpdateStore.dismissError();
    });
  };
  const dismiss = () => {
    dismissed.current = true;
    appUpdateStore.dismissError();
  };

  if (!result?.available || !result.release) {
    if (!result && state.error && state.isDesktopRuntime) {
      const words = zh ? ['重新检查', '正在检查…'] : ['Check again', 'Checking…'];
      return (
        <div className="xs-update-bar" role="alert">
          <span className="xs-update-bar-text">{zh ? `检查更新失败：${state.error}` : `Could not check for updates: ${state.error}`}</span>
          <button
            type="button"
            className="xs-btn xs-btn--sm xs-update-bar-btn"
            aria-disabled={rechecking || undefined}
            aria-busy={rechecking || undefined}
            onClick={recheck}
          >
            <Swap words={words} now={words[rechecking ? 1 : 0]} />
          </button>
          <button type="button" className="xs-btn xs-btn--sm xs-update-bar-quiet" onClick={dismiss}>
            {zh ? '知道了' : 'Dismiss'}
          </button>
        </div>
      );
    }
    return null;
  }

  const release = result.release;
  const phase = state.phase === 'checking' ? 'idle' : state.phase;
  const applying = phase === 'applying';
  const working = phase === 'downloading' || applying;
  const busy = state.phase === 'checking' || working;
  const countdown = typeof state.autoRestart === 'number' ? state.autoRestart : null;
  const waiting = state.autoRestart === 'waiting';
  const automatic = state.autoRestart !== null || (allowsAutoInstall(state.prefs, result) && phase === 'downloading');
  const restartText = state.installOnExit
    ? zh ? '已安排：退出星枢时安装新版本。' : 'Scheduled: the update installs when you quit XingShu.'
    : countdown !== null
      ? zh ? `${countdown} 秒后自动安装并重启星枢。` : `Installing and restarting in ${countdown}s.`
      : waiting
        ? zh ? '新版本已准备就绪。待游戏和安装任务全部结束、星枢空闲时开始倒计时重启。' : 'Update ready. The countdown starts once the game and installs finish and XingShu is idle.'
        : '';
  const size = release.desktop?.size && release.desktop.size > 0 ? `${mb(release.desktop.size)} MB` : '';
  const bannerDismissed = state.bannerDismissedSequence === release.sequence;
  const blockedReason = !result.canApply
    ? zh
      ? '当前的星枢不是从安装位置打开的，无法自行更新。请从已安装的星枢或完整解压的文件夹中打开。'
      : 'This copy was not started from its install folder and cannot update itself. Start the installed XingShu or the fully extracted folder.'
    : result.checkWarning || '';
  const canSelfUpdate = result.canApply && !result.checkWarning;

  const barText =
    waiting || state.installOnExit || countdown !== null
      ? restartText
      : phase === 'downloading'
        ? zh ? `新版本 ${release.version}：${progressSentence(state.progress, zh)}` : `Version ${release.version}: ${progressSentence(state.progress, zh)}`
        : phase === 'ready'
          ? zh ? `新版本 ${release.version} 已下载完成，可以安装。` : `Version ${release.version} is downloaded and ready.`
          : zh ? `有新版本 ${release.version}。` : `Version ${release.version} is available.`;

  const laterLabel = state.installOnExit
    ? zh ? '取消“退出时安装”' : 'Cancel install on exit'
    : automatic
      ? zh ? '本次不自动重启' : 'Skip this automatic restart'
      : zh ? '暂不提醒' : 'Not now';

  const primaryLabel =
    phase === 'downloading'
      ? zh ? '正在下载…' : 'Downloading…'
      : phase === 'ready'
        ? zh ? '安装并重启星枢' : 'Install and restart'
        : phase === 'applying'
          ? state.applyingOnExit
            ? zh ? '正在退出并安装…' : 'Quitting to install…'
            : zh ? '正在安装并重启…' : 'Installing and restarting…'
          : zh ? `下载新版本${size ? `（${size}）` : ''}` : `Download${size ? ` (${size})` : ''}`;

  return (
    <>
      {(!bannerDismissed || state.installOnExit) && (
        <div className="xs-update-bar" role="status" aria-live="polite">
          <span className="xs-update-bar-text">{barText}</span>
          <button type="button" className="xs-btn xs-btn--sm xs-update-bar-btn" onClick={appUpdateStore.openModal}>
            {zh ? '查看更新内容' : 'See what changed'}
          </button>
          <button
            type="button"
            className="xs-btn xs-btn--sm xs-update-bar-quiet"
            disabled={phase === 'applying'}
            onClick={state.installOnExit ? appUpdateStore.toggleInstallOnExit : appUpdateStore.dismissBanner}
          >
            {laterLabel}
          </button>
        </div>
      )}

      {state.modalOpen && createPortal(
        <div className="xs-dialog-backdrop xs-dialog-backdrop--top" ref={modalLayer} data-update-dialog>
          <div className="xs-card xs-dialog xs-update-dialog" role="dialog" aria-modal="true" aria-labelledby="xs-update-title">
            <div className="xs-update-head">
              <h2 className="xs-h-page" id="xs-update-title">
                {zh ? `新版本 ${release.version}` : `Version ${release.version}`}
              </h2>
              <p className="xs-muted">
                {zh ? `你当前使用的是 ${result.currentVersion}` : `You are on ${result.currentVersion}`}
                {result.channel === 'preview' && (zh ? '，这是测试版' : ', a preview release')}
                {result.channel === 'unknown' && (zh ? '，尚未确认是正式版还是测试版' : ', release type not confirmed')}
                {zh ? '。以下是新版本的更新内容。' : '. Here is what changed.'}
              </p>
            </div>

            <div className="xs-update-notes" tabIndex={0} aria-label={zh ? '更新内容' : 'What changed'}>
              <ReleaseNotes notes={release.notes} fallback={zh ? '此版本修复了一些已知问题。' : 'This release fixes known issues.'} zh={zh} />
            </div>

            {(phase === 'downloading' || restartText || blockedReason || state.error || state.previewNotice || result.legacyStartup || (phase === 'ready' && result.reusedCache)) && (
              <div className="xs-update-status">
                {phase === 'downloading' && <DownloadProgress progress={state.progress} zh={zh} />}
                {phase === 'ready' && result.reusedCache && (
                  <p role="status">{zh ? '安装包此前已下载，并已重新核对，可直接安装。' : 'The saved package was reverified and is ready.'}</p>
                )}
                {state.previewNotice && (
                  <p role="status">
                    {zh ? `另有测试版 ${state.previewNotice}；本次仅安装正式版。` : `Preview ${state.previewNotice} is also out; only the stable release is installed this time.`}
                  </p>
                )}
                {result.legacyStartup && (
                  <p>{zh ? '此版本安装并重启后，请保持星枢打开约 10 秒，以便星枢确认能正常打开。' : 'After restarting, leave XingShu open for about 10 seconds so it can confirm it starts correctly.'}</p>
                )}
                {restartText && <p role="status">{restartText}</p>}
                {blockedReason && <p className="xs-note xs-update-note">{blockedReason}</p>}
                {state.error && (
                  <p className="xs-update-warn" role="alert">
                    {zh ? `更新失败：${state.error}` : `Update failed: ${state.error}`}
                  </p>
                )}
              </div>
            )}

            <div className="xs-dialog-foot">
              <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={applying || undefined} onClick={() => !applying && appUpdateStore.closeModal()}>
                {automatic ? (zh ? '本次不自动重启' : 'Skip this automatic restart') : zh ? '稍后' : 'Later'}
              </button>
              <div className="xs-chip-row">
                {phase === 'ready' && state.preparedSequence !== null && !blockedReason && !result.legacyStartup && (
                  <button type="button" className="xs-btn xs-btn--outline" onClick={appUpdateStore.toggleInstallOnExit}>
                    {state.installOnExit ? (zh ? '取消“退出时安装”' : 'Cancel install on exit') : zh ? '下次退出时安装' : 'Install when I quit'}
                  </button>
                )}
                {canSelfUpdate ? (
                  <button
                    type="button"
                    className="xs-btn xs-btn--primary"
                    aria-disabled={busy || undefined}
                    aria-busy={working || undefined}
                    onClick={() => !busy && void (phase === 'ready' ? appUpdateStore.applyUpdate() : appUpdateStore.prepareUpdate())}
                  >
                    {primaryLabel}
                  </button>
                ) : (
                  <button
                    type="button"
                    className="xs-btn xs-btn--primary"
                    onClick={() => {
                      const target = result.releaseUrl && /^https:\/\//i.test(result.releaseUrl) ? result.releaseUrl : RELEASES;
                      void openExternalUrl(target);
                    }}
                  >
                    {zh ? `前往发布页下载 ${release.version}` : `Download ${release.version} from the releases page`}
                  </button>
                )}
              </div>
            </div>

            <p className="xs-muted xs-small">
              {result.downloadSource && canSelfUpdate && (zh ? `从 ${result.downloadSource} 下载。` : `Downloads from ${result.downloadSource}. `)}
              {zh
                ? '安装前会核对官方签名，并先备份当前文件；手机配对不会丢失。是否自动更新可在设置中更改。'
                : 'The official signature is verified and current files are backed up first; phone pairing is kept. Change automatic updates in Settings.'}
            </p>
          </div>
        </div>,
        document.querySelector('.xs-shell') ?? document.body,
      )}
    </>
  );
}
