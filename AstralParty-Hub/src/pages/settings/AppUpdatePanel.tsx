import { useEffect } from 'react';
import { openExternalUrl } from '../../shared/runtime';
import { CheckCircle2, Download, RefreshCw } from 'lucide-react';
import { useTranslation } from '../../i18n';
import { appUpdateStore, useAppUpdateState } from '../../shared/appUpdateStore';
import { RESTART_SECONDS } from '../../shared/appUpdateCore';
import { UpdateDownloadProgress } from '../../components/UpdateDownloadProgress';
import { AppUpdateHistory } from './AppUpdateHistory';
import { PROJECT_SOURCE } from '../../shared/projectSource';

function formatCheckTime(timestamp: number | null, locale: string): string {
  if (!timestamp) return '';
  try {
    return new Date(timestamp).toLocaleTimeString(locale === 'zh-CN' ? 'zh-CN' : 'en-US', {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
    });
  } catch {
    return '';
  }
}

type UpdateSwitchRowProps = {
  id: string;
  checked: boolean;
  disabled?: boolean;
  title: string;
  description: string;
  onChange: (checked: boolean) => void;
};

function UpdateSwitchRow({ id, checked, disabled, title, description, onChange }: UpdateSwitchRowProps) {
  const toggle = () => {
    if (!disabled) onChange(!checked);
  };
  return (
    <div
      className={`xingshu-update-switch-row${disabled ? ' is-disabled' : ''}`}
      onClick={toggle}
    >
      <div className="xingshu-update-switch-copy" id={`${id}-label`}>
        <span className="xingshu-update-switch-title">{title}</span>
        <span className="xingshu-update-switch-desc">{description}</span>
      </div>
      <button
        id={id}
        type="button"
        role="switch"
        aria-checked={checked}
        aria-labelledby={`${id}-label`}
        disabled={disabled}
        className={`xingshu-switch-track${checked ? ' is-on' : ''}`}
        onClick={(e) => {
          e.stopPropagation();
          toggle();
        }}
      >
        <span className="xingshu-switch-thumb" />
      </button>
    </div>
  );
}

export function AppUpdatePanel() {
  const { locale } = useTranslation();
  const isZh = locale === 'zh-CN';
  const state = useAppUpdateState();

  useEffect(() => {
    void appUpdateStore.ensureBuildLoaded();
  }, []);

  const { prefs, phase, result, error, lastAutoError, lastCheckedAt, isDesktopRuntime, buildVersion, buildLoadFailed } = state;
  const busy = phase === 'checking' || phase === 'downloading' || phase === 'applying';
  const checkedAtLabel = formatCheckTime(lastCheckedAt, locale);

  const versionText = !isDesktopRuntime
    ? (isZh ? '本地网页预览（构建版本与在线更新仅在桌面端生效）' : 'Web preview (build version & updates require desktop app)')
    : buildVersion
      ? buildVersion
      : buildLoadFailed
        ? (isZh ? '无法读取构建版本' : 'Unable to read build version')
        : (isZh ? '读取中…' : 'Loading…');

  return (
    <section className="panel">
      <div className="panel-header">
        <div className="xingshu-update-panel-heading">
          <h2 className="panel-title">
            <RefreshCw size={18} color="var(--primary)" />
            <span>{isZh ? '软件更新' : 'Software Updates'}</span>
          </h2>
          <span className={`xingshu-update-mode-pill${prefs.autoCheck ? ' is-auto' : ''}`}>
            {prefs.autoCheck
              ? (isZh ? '已开启自动接收更新' : 'Auto-check enabled')
              : (isZh ? '仅手动检查' : 'Manual checks only')}
          </span>
        </div>
        <button
          type="button"
          className="btn btn-secondary"
          disabled={busy || !isDesktopRuntime || typeof state.autoRestart === 'number' || state.installOnExit}
          onClick={() => void appUpdateStore.checkForUpdates({ silent: false })}
        >
          {phase === 'checking'
            ? (isZh ? '正在检查…' : 'Checking…')
            : (isZh ? '检查更新' : 'Check for Updates')}
        </button>
      </div>

      <p className="xingshu-update-version-line">
        {isZh ? `当前 Hub：${versionText}` : `Current Hub: ${versionText}`}
        {checkedAtLabel && (
          <span className="xingshu-update-checked-at">
            {isZh ? ` · 上次检查 ${checkedAtLabel}` : ` · Last checked ${checkedAtLabel}`}
          </span>
        )}
      </p>

      <div className="xingshu-update-toggles" role="group" aria-label={isZh ? '软件更新偏好设置' : 'Software update preferences'}>
        <UpdateSwitchRow
          id="xingshu-pref-auto-check"
          checked={prefs.autoCheck}
          disabled={busy}
          title={isZh ? '自动接收更新推送' : 'Automatically receive updates'}
          description={isZh
            ? '启动星枢 Hub 时及每 30 分钟在后台静默检查官方签名新版本，发现可用更新时通过顶部提示条与弹窗通知。'
            : 'Automatically check for signed updates on startup and every 30 minutes while running.'}
          onChange={checked => appUpdateStore.setPreference('autoCheck', checked)}
        />
        <UpdateSwitchRow
          id="xingshu-pref-include-preview"
          checked={prefs.includePreview}
          disabled={busy}
          title={isZh ? '接收测试版 / 群测更新推送' : 'Receive preview / test releases'}
          description={isZh
            ? '与手机端保持一致，开启后同步接收 test / 群测先行补丁与新功能更新。'
            : 'Include signed pre-release and beta patches alongside stable releases.'}
          onChange={checked => appUpdateStore.setPreference('includePreview', checked)}
        />
        <UpdateSwitchRow
          id="xingshu-pref-auto-download"
          checked={prefs.autoDownload}
          disabled={busy || !prefs.autoCheck}
          title={isZh ? '发现新版本后自动后台下载安装包' : 'Auto-download & verify updates in background'}
          description={isZh
            ? '后台下载并校验签名与 SHA256。默认等待你确认后再安装。'
            : 'Download and verify the signed update in the background. By default, installation waits for confirmation.'}
          onChange={checked => appUpdateStore.setPreference('autoDownload', checked)}
        />
        <UpdateSwitchRow
          id="xingshu-pref-auto-install"
          checked={prefs.autoInstall}
          disabled={!isDesktopRuntime || !prefs.autoCheck || phase === 'checking' || phase === 'applying'}
          title={isZh ? '自动安装并重启星枢' : 'Automatically install and restart Hub'}
          description={isZh
            ? `同时开启后台下载。游戏和安装任务结束、星枢在前台空闲后，倒计时 ${RESTART_SECONDS} 秒再重启，可取消。${prefs.autoInstallPreview ? '当前也会安装测试版。' : '仅安装正式版。'}`
            : `Also enables background downloads. After games and installs finish, you can cancel during a ${RESTART_SECONDS}-second countdown. ${prefs.autoInstallPreview ? 'Includes preview releases.' : 'Stable releases only.'}`}
          onChange={checked => appUpdateStore.setPreference('autoInstall', checked)}
        />
        <UpdateSwitchRow
          id="xingshu-pref-auto-install-preview"
          checked={prefs.autoInstallPreview}
          disabled={!prefs.autoInstall || !prefs.includePreview || busy}
          title={isZh ? '允许自动安装群测版' : 'Allow automatic preview installation'}
          description={isZh ? '默认关闭。群测版可能不稳定，关闭后仍可手动安装。' : 'Off by default. Preview releases may be unstable and can still be installed manually.'}
          onChange={checked => appUpdateStore.setPreference('autoInstallPreview', checked)}
        />
      </div>

      <p style={{ color: 'var(--text-muted)', lineHeight: 1.8 }}>
        {isZh
          ? '这里只更新电脑端星枢 Hub。安卓版请在手机端点击「检查更新」升级；「星枢官方插件 Mod」及官方局内功能模组请在顶部「模组」页直接更新与管理。'
          : 'This updates Desktop Hub only. Android APK and in-game mods update in their own Mods screens.'}
      </p>

      {phase === 'checking' && (
        <p role="status" style={{ marginTop: 14, color: 'var(--text-secondary)' }}>
          {isZh ? '正在检查可用更新并校验签名，网络异常时会在约 30 秒内结束。' : 'Checking for signed updates (times out within ~30s on network failure).'}
        </p>
      )}

      {phase === 'downloading' && <UpdateDownloadProgress progress={state.progress} zh={isZh} />}
      {phase === 'ready' && result?.reusedCache && (
        <p role="status">{isZh ? '已重新校验并使用本地更新包。' : 'Reverified the saved update package.'}</p>
      )}

      {state.autoRestart === 'waiting' && (
        <p role="status">{isZh ? '更新已就绪，等待游戏和任务结束，并在星枢前台空闲时倒计时。' : 'Update ready. Waiting for tasks to finish and Hub to be idle in the foreground.'}</p>
      )}

      {state.installOnExit && <p role="status">{isZh ? '已安排退出时安装，验证完成后将自动关闭。' : 'Installing on exit. Hub will close after verification.'}</p>}

      {lastAutoError && phase === 'idle' && (
        <p role="status" style={{ marginTop: 12, color: 'var(--text-muted)', fontSize: 12.5 }}>
          {isZh ? `后台更新未完成：${lastAutoError}` : `Background update did not complete: ${lastAutoError}`}
        </p>
      )}

      {result && (
        <div style={{ marginTop: 14, lineHeight: 1.8 }}>
          <p>{result.message}{result.downloadSource ? (isZh ? `（通道：${result.downloadSource}）` : ` (${result.downloadSource})`) : ''}</p>
          {result.checkWarning && <p role="status" style={{ color: 'var(--warning)' }}>{result.checkWarning}</p>}
          {result.available && result.release && (
            <>
              <p>
                <strong>{isZh ? `新版本 ${result.release.version}` : `New version ${result.release.version}`}</strong>
                {' · '}
                {(result.release.desktop.size / 1048576).toFixed(1)} MB
              </p>
              {state.previewNotice && (
                <p>{isZh ? `另有群测版 ${state.previewNotice}，自动安装仍使用正式版。` : `Preview ${state.previewNotice} is available separately. Automatic updates use stable releases.`}</p>
              )}
              {result.legacyStartup && (
                <p>{isZh ? '此版本需重启后验证启动窗口，不支持退出时安装。' : 'This release needs a visible window after restart. Install on exit is unavailable.'}</p>
              )}
              <p style={{ whiteSpace: 'pre-wrap', color: 'var(--text-secondary)' }}>{result.release.notes}</p>
              <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 12 }}>
                {phase === 'ready' ? (
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={busy || !result.canApply || !!result.checkWarning}
                    onClick={() => void appUpdateStore.applyUpdate()}
                  >
                    <CheckCircle2 size={14} />
                    <span>{isZh ? '更新并重启 Hub' : 'Install & Restart Hub'}</span>
                  </button>
                ) : (
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={busy || !result.canApply || !!result.checkWarning}
                    onClick={() => void appUpdateStore.prepareUpdate()}
                  >
                    <Download size={14} />
                    <span>
                      {phase === 'downloading'
                        ? (isZh ? '下载和校验中，请稍候…' : 'Downloading & verifying…')
                        : (isZh ? '下载更新' : 'Download Update')}
                    </span>
                  </button>
                )}
                {phase === 'ready' && state.preparedSequence !== null && result.canApply && !result.checkWarning && !result.legacyStartup && (
                  <button type="button" className="btn btn-secondary" onClick={appUpdateStore.toggleInstallOnExit}>
                    {state.installOnExit
                      ? (isZh ? '取消退出时安装' : 'Cancel install on exit')
                      : (isZh ? '下次退出时安装' : 'Install on exit')}
                  </button>
                )}
                <button
                  type="button"
                  className="btn btn-secondary"
                  onClick={appUpdateStore.openModal}
                >
                  {isZh ? '查看更新详情弹窗' : 'Open Release Dialog'}
                </button>
              </div>
              <p style={{ color: 'var(--text-muted)', marginTop: 10 }}>
                {result.canApply
                  ? (isZh
                    ? '请等待安装或还原任务完成，再更新并重启。更新时会暂停本包的手机连接服务，保留配对身份；下次连接手机时服务自动启动。更新前会备份本包文件。'
                    : 'Wait for active install/restore jobs before restarting. Phone pairing identity is preserved and files are backed up first.')
                  : (isZh
                    ? '请从已安装的星枢启动器或完整解压的电脑版 ZIP 中的 Hub 文件夹启动。'
                    : 'Start the installed Hub or run it from the Hub folder of the fully extracted desktop ZIP.')}
              </p>
            </>
          )}
        </div>
      )}

      {error && (
        <p role="alert" style={{ marginTop: 12, color: 'var(--danger)' }}>
          {isZh ? `未完成：${error}。可重试或从官方发布页下载。` : `Failed: ${error}. Retry or download from Releases.`}
        </p>
      )}

      <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 10 }}>
        {isZh
          ? '检查与下载共用自动加速通道，后续版本也会自动选择响应较快的官方或国内镜像；所有更新包均强制校验签名与 SHA256。'
          : 'Auto-selected accelerated mirror channel with mandatory signature and SHA256 verification.'}
      </p>
      <button
        type="button"
        className="btn btn-secondary btn-sm"
        style={{ marginTop: 14 }}
        onClick={() => void openExternalUrl(PROJECT_SOURCE + '/releases')}
      >
        {isZh ? '打开官方发布页 ↗' : 'Open Official Releases ↗'}
      </button>
      {isDesktopRuntime && <AppUpdateHistory phase={phase} zh={isZh} />}
    </section>
  );
}
