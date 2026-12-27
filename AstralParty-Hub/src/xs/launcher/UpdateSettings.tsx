import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { RESTART_SECONDS, type AppUpdateCheckResult, type AppUpdatePhase, type AppUpdateRelease, type AppUpdateState } from '../../shared/appUpdateCore';
import { appUpdateStore, useAppUpdateState } from '../../shared/appUpdateStore';
import { PROJECT_SOURCE } from '../../shared/projectSource';
import { openExternalUrl } from '../../shared/runtime';
import { SettingRow, Swap, SwitchRow } from './controls';
import { counted } from './counted';
import { parseNotes } from './notesText';
import { ReleaseNotes } from './ReleaseNotes';

/**
 * 设置页里的“更新”：现在是哪个版本、有没有新的、以后要不要自动更新。
 * 检查、下载、安装的逻辑都在 appUpdateStore 里，这里只负责显示。
 */

const RELEASES = `${PROJECT_SOURCE}/releases`;
const mb = (bytes: number) => (bytes / 1048576).toFixed(1);
/** 原因要接在一句话中间，去掉它自己的句号。 */
const inSentence = (text: string) => text.trim().replace(/[。.]+$/, '');

export function UpdateSettings({ zh }: { zh: boolean }) {
  const state = useAppUpdateState();
  useEffect(() => {
    void appUpdateStore.ensureBuildLoaded();
  }, []);

  const { prefs, phase, result, error, lastAutoError, isDesktopRuntime, buildVersion, buildLoadFailed } = state;
  const busy = phase === 'checking' || phase === 'downloading' || phase === 'applying';
  const release = result?.available ? result.release : null;
  const canCheck = !busy && isDesktopRuntime && typeof state.autoRestart !== 'number' && !state.installOnExit;
  const version = !isDesktopRuntime
    ? zh ? '（网页预览中不显示版本）' : '(version not shown in web preview)'
    : buildVersion || (buildLoadFailed ? (zh ? '（未能读取版本号）' : '(version unavailable)') : '');

  const held =
    phase === 'checking'
      ? zh ? '正在检查新版本，完成后可更改。' : 'Checking for updates. You can change this in a moment.'
      : phase === 'downloading'
        ? zh ? '正在下载新版本，完成后可更改。' : 'Downloading the update. You can change this afterwards.'
        : phase === 'applying'
          ? zh ? '正在安装新版本。' : 'Installing the update.'
          : '';
  const now = headline(state, zh);
  const needsCheck = prefs.autoCheck ? '' : zh ? '需先启用“自动检查更新”。' : 'Turn on “Check automatically” first.';
  const missing = [
    !prefs.autoInstall && (zh ? '“自动安装并重启”' : '“Install and restart automatically”'),
    !prefs.includePreview && (zh ? '“接收测试版”' : '“Include preview releases”'),
  ].filter(Boolean);
  const needsBoth = missing.length === 0 ? '' : zh ? `需先启用${missing.join('和')}。` : `Turn on ${missing.join(' and ')} first.`;
  const trouble =
    (release
      ? zh ? `更新失败：${inSentence(error)}。` : `Update failed: ${inSentence(error)}. `
      : zh ? `未能检查更新：${inSentence(error)}。` : `Could not check for updates: ${inSentence(error)}. `) +
    (zh ? '请重试，或前往官方发布页手动下载。' : 'Try again, or download it from the releases page.');

  return (
    <section aria-labelledby="xs-set-update">
      <h2 className="xs-h-section xs-page-section" id="xs-set-update">
        {zh ? '更新' : 'Updates'}
      </h2>
      <div className="xs-rows">
        <div>
          <SettingRow title={zh ? `星枢启动器 ${version}` : `XingShu launcher ${version}`} note={now && <span role="status">{now}</span>}>
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm"
              aria-disabled={!canCheck || undefined}
              aria-busy={phase === 'checking' || undefined}
              title={state.installOnExit ? (zh ? '已安排在退出时安装，取消后才能重新检查。' : 'An install is scheduled for when you quit. Cancel it to check again.') : undefined}
              onClick={() => {
                if (canCheck) void appUpdateStore.checkForUpdates({ silent: false });
              }}
            >
              <Swap
                words={zh ? ['检查更新', '正在检查…'] : ['Check now', 'Checking…']}
                now={phase === 'checking' ? (zh ? '正在检查…' : 'Checking…') : zh ? '检查更新' : 'Check now'}
              />
            </button>
          </SettingRow>
          {result && release && <NewVersion state={state} result={result} release={release} zh={zh} />}
          {result && !release && result.checkWarning && <Line>{result.checkWarning}</Line>}
          {/* 自己点的那次也没查成时，下面红字说的多半是同一个原因，不说两遍。 */}
          {lastAutoError && !error && (phase === 'idle' || (phase === 'checking' && state.preparedSequence === null)) && (
            <Line>{zh ? `后台更新未完成：${inSentence(lastAutoError)}。` : `The background update did not finish: ${inSentence(lastAutoError)}.`}</Line>
          )}
          {error &&
            (phase === 'checking' ? (
              // 又在查了，说的是上一次。原来那句看不见地留着，占的地方不变，下面几行不会先上去再下来。
              <p key="last" className="xs-setp-line xs-setp-last">
                <span>
                  {release
                    ? zh ? `上次更新失败：${inSentence(error)}。` : `The last update failed: ${inSentence(error)}.`
                    : zh ? `上次未能检查更新：${inSentence(error)}。` : `The last check failed: ${inSentence(error)}.`}
                </span>
                <span aria-hidden="true">{trouble}</span>
              </p>
            ) : (
              <p key="now" className="xs-setp-line xs-setp-bad" role="alert">
                {trouble}
              </p>
            ))}
        </div>

        <SwitchRow
          title={zh ? '自动检查更新' : 'Check automatically'}
          note={zh ? '打开星枢时检查，之后每 30 分钟检查一次。' : 'When XingShu opens, then every 30 minutes.'}
          held={held}
          checked={prefs.autoCheck}
          onChange={(next) => appUpdateStore.setPreference('autoCheck', next)}
        />
        <SwitchRow
          title={zh ? '自动下载新版本' : 'Download in the background'}
          note={zh ? '在后台下载并核对，是否安装仍由你决定。' : 'Downloads and verifies; installing still waits for you.'}
          why={needsCheck}
          held={held}
          checked={prefs.autoDownload}
          onChange={(next) => appUpdateStore.setPreference('autoDownload', next)}
        />
        <SwitchRow
          title={zh ? '自动安装并重启' : 'Install and restart automatically'}
          note={
            zh
              ? `会同时启用自动下载。游戏未运行且星枢空闲时，倒计时 ${RESTART_SECONDS} 秒后重启，可取消。`
              : `Turns on background downloads too. Restarts when the game is closed and XingShu is idle, after a ${RESTART_SECONDS}-second countdown.`
          }
          why={isDesktopRuntime ? needsCheck : zh ? '仅在桌面版星枢中可用。' : 'Available in the desktop app only.'}
          held={phase === 'downloading' ? '' : held}
          checked={prefs.autoInstall}
          onChange={(next) => appUpdateStore.setPreference('autoInstall', next)}
        />
        <SwitchRow
          title={zh ? '接收测试版' : 'Include preview releases'}
          note={zh ? '测试版发布更早，但可能不稳定。' : 'They arrive sooner but may be unstable.'}
          held={held}
          checked={prefs.includePreview}
          onChange={(next) => appUpdateStore.setPreference('includePreview', next)}
        />
        <SwitchRow
          title={zh ? '自动安装测试版' : 'Auto-install preview releases'}
          note={zh ? '停用时仅自动安装正式版，测试版仍可手动安装。' : 'When off, only stable releases install by themselves.'}
          why={needsBoth}
          held={held}
          checked={prefs.autoInstallPreview}
          onChange={(next) => appUpdateStore.setPreference('autoInstallPreview', next)}
        />

        <div className="xs-setp-more">
          {isDesktopRuntime && <UpdateHistory phase={phase} zh={zh} />}
          <button type="button" className="xs-link" onClick={() => void openExternalUrl(RELEASES)}>
            {zh ? '打开官方发布页' : 'Open the releases page'}
          </button>
        </div>
      </div>
      <p className="xs-muted xs-small">
        {zh
          ? '这里只更新启动器。星枢插件和模组在“模组”页更新，安卓版在“安卓版”页更新。'
          : 'This updates the launcher only. The plugin and mods update on the Mods page, the Android edition on the Android page.'}
      </p>
    </section>
  );
}

function Line({ children }: { children: ReactNode }) {
  return (
    <p className="xs-setp-line" role="status">
      {children}
    </p>
  );
}

/** 版本号下面那一句：查过没有，结果怎样。有新版本时，新版本自己有一块，这里只说什么时候查的；没查成时原因写在下面。 */
function headline({ phase, result, error, lastCheckedAt }: AppUpdateState, zh: boolean): string {
  if (error && !result) return '';
  if (phase === 'checking') return zh ? '正在检查新版本…' : 'Checking for a new version…';
  let at = '';
  if (lastCheckedAt) {
    try {
      at = new Date(lastCheckedAt).toLocaleTimeString(zh ? 'zh-CN' : 'en-US', { hour: '2-digit', minute: '2-digit' });
    } catch {
      at = '';
    }
  }
  if (result && !result.available) return zh ? `已是最新版本${at && `，检查于 ${at}`}。` : `Up to date${at && `, checked at ${at}`}.`;
  if (at) return zh ? `检查于 ${at}。` : `Checked at ${at}.`;
  return result ? '' : zh ? '尚未检查更新。' : 'Not checked yet.';
}

/** 前几条的标题。完整的在更新对话框里看。 */
function digest(notes: string): string {
  const blocks = parseNotes(notes.trim());
  const items = blocks.flatMap((block) => (block.kind === 'list' ? block.items : []));
  const plain = (parts: Array<{ text: string }>) => parts.map((part) => part.text).join('');
  if (items.length > 0) return items.slice(0, 3).map((item) => `- ${plain(item.title ?? item.body)}`).join('\n');
  const para = blocks.find((block) => block.kind === 'para');
  return para?.kind === 'para' ? plain(para.text) : '';
}

function NewVersion({ state, result, release, zh }: { state: AppUpdateState; result: AppUpdateCheckResult; release: AppUpdateRelease; zh: boolean }) {
  const { phase, progress, previewNotice, installOnExit, preparedSequence, autoRestart } = state;
  const highlights = useMemo(() => digest(release.notes), [release.notes]);
  const canSelfUpdate = result.canApply && !result.checkWarning;
  const working = phase === 'checking' || phase === 'downloading' || phase === 'applying';

  const labels = zh
    ? { idle: '下载新版本', checking: '下载新版本', downloading: '正在下载…', ready: '安装并重启星枢', applying: '正在安装并重启…' }
    : { idle: 'Download', checking: 'Download', downloading: 'Downloading…', ready: 'Install and restart', applying: 'Installing…' };
  const percent = progress && progress.total > 0 ? Math.min(100, Math.floor((progress.downloaded / progress.total) * 100)) : 0;
  const facts = [
    phase === 'ready' && result.reusedCache && (zh ? '安装包此前已下载，并已重新核对，可直接安装。' : 'The saved package was reverified and is ready.'),
    installOnExit
      ? zh ? '已安排：退出星枢时安装新版本。' : 'Scheduled: the update installs when you quit XingShu.'
      : autoRestart === 'waiting' &&
        (zh ? '新版本已准备就绪。待游戏和安装任务全部结束、星枢空闲时开始倒计时重启。' : 'Ready. The restart countdown starts once the game and installs finish and XingShu is idle.'),
    previewNotice && (zh ? `另有测试版 ${previewNotice}，仅自动安装正式版。` : `Preview ${previewNotice} is also out; only stable releases install automatically.`),
    result.legacyStartup && (zh ? '此版本安装后需要重启并确认能正常打开，因此不能在退出时安装。' : 'This release must confirm it starts after a restart, so it cannot be installed on exit.'),
    result.checkWarning,
    !result.canApply &&
      (zh
        ? '当前的星枢不是从安装位置打开的，无法自行更新。请从已安装的星枢或完整解压的文件夹中打开。'
        : 'This copy was not started from its install folder and cannot update itself. Start the installed XingShu or the fully extracted folder.'),
  ].filter((text): text is string => Boolean(text));

  return (
    <div className="xs-upd">
      <p className="xs-upd-head">
        <span className="xs-preset-mark" aria-hidden="true" />
        <strong className="xs-h-section">{zh ? `新版本 ${release.version}` : `Version ${release.version}`}</strong>
        <span className="xs-muted xs-small">{mb(release.desktop.size)} MB</span>
      </p>
      <div className="xs-upd-notes">
        <ReleaseNotes notes={highlights} fallback={zh ? '此版本修复了一些已知问题。' : 'This release fixes known issues.'} zh={zh} />
      </div>
      {facts.map((text) => (
        <p key={text} className="xs-upd-fact" role="status">
          {text}
        </p>
      ))}
      {phase === 'downloading' && (
        <p className="xs-upd-progress" role="status">
          <span>
            {!progress
              ? zh ? '正在准备下载…' : 'Preparing download…'
              : progress.verifying || progress.downloaded >= progress.total
                ? zh ? '正在核对安装包…' : 'Verifying the package…'
                : zh
                  ? `正在下载 ${percent}%，${mb(progress.downloaded)} / ${mb(progress.total)} MB`
                  : `Downloading ${percent}%, ${mb(progress.downloaded)} / ${mb(progress.total)} MB`}
          </span>
          <span className="xs-mods-progress-bar" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
            <i style={{ width: `${percent}%` }} />
          </span>
        </p>
      )}
      <div className="xs-upd-actions">
        {canSelfUpdate ? (
          <button
            type="button"
            className="xs-btn xs-btn--primary"
            aria-disabled={working || undefined}
            aria-busy={working || undefined}
            onClick={() => {
              if (!working) void (phase === 'ready' ? appUpdateStore.applyUpdate() : appUpdateStore.prepareUpdate());
            }}
          >
            <Swap words={[...new Set(Object.values(labels))]} now={labels[phase]} />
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
            {zh ? '前往发布页下载' : 'Get it from the releases page'}
          </button>
        )}
        {phase === 'ready' && preparedSequence !== null && canSelfUpdate && !result.legacyStartup && (
          <button type="button" className="xs-btn xs-btn--outline" onClick={appUpdateStore.toggleInstallOnExit}>
            {installOnExit ? (zh ? '取消“退出时安装”' : 'Cancel install on exit') : zh ? '下次退出时安装' : 'Install when I quit'}
          </button>
        )}
        <button type="button" className="xs-btn xs-btn--quiet" onClick={appUpdateStore.openModal}>
          {zh ? '查看完整更新内容' : 'Read everything'}
        </button>
      </div>
      {canSelfUpdate && (
        <p className="xs-muted xs-small">
          {zh
            ? '安装前会核对官方签名，并先备份当前文件。正在安装模组时，请等待完成后再更新。'
            : 'The official signature is verified and current files are backed up first. Wait for any mod install to finish before updating.'}
        </p>
      )}
    </div>
  );
}

type HistoryEntry = { at: string; status: string; previous: string | null; version: string | null; detail: string | null; removed: number };

const HISTORY_LABELS: Record<string, [string, string]> = {
  downloaded: ['下载并核对完成', 'Download verified'],
  reused: ['使用了此前下载的安装包', 'Saved package verified'],
  downloadFailed: ['下载或核对失败', 'Download or verification failed'],
  installed: ['安装成功', 'Installed'],
  failed: ['安装未完成', 'Installation failed'],
  rolledBack: ['安装失败，已恢复原版本', 'Rolled back'],
  recovered: ['已恢复更新前的文件', 'Interrupted update restored'],
  recoveryFailed: ['恢复未完成', 'Recovery failed'],
  confirmed: ['已确认新版本可正常打开', 'New version confirmed'],
  repaired: ['已核对安装并修复记录', 'Installation verified and records repaired'],
};

function readHistory(raw: unknown): HistoryEntry[] {
  const rows: HistoryEntry[] = [];
  for (const item of Array.isArray(raw) ? raw : []) {
    if (!item || typeof item !== 'object') continue;
    const rec = item as Record<string, unknown>;
    if (typeof rec.status !== 'string' || !rec.status) continue;
    rows.push({
      at: typeof rec.at === 'string' ? rec.at : '',
      status: rec.status,
      previous: typeof rec.previous === 'string' ? rec.previous : null,
      version: typeof rec.version === 'string' ? rec.version : null,
      detail: typeof rec.detail === 'string' ? rec.detail : null,
      removed: typeof rec.removed === 'number' && Number.isFinite(rec.removed) ? rec.removed : 0,
    });
  }
  return rows;
}

function historyNote(item: HistoryEntry, zh: boolean): string {
  const { previous, version, removed, detail } = item;
  const what =
    previous && version && previous !== version
      ? zh ? `从 ${previous} 更新到 ${version}` : `${previous} to ${version}`
      : version || previous
        ? zh ? `版本 ${version || previous}` : `Version ${version || previous}`
        : '';
  const facts = [what, removed > 0 && (zh ? `清理 ${removed} 个旧文件` : `${counted(removed, 'old file')} removed`), detail && inSentence(detail)].filter(Boolean);
  return facts.join(zh ? '，' : ', ');
}

function UpdateHistory({ phase, zh }: { phase: AppUpdatePhase; zh: boolean }) {
  const [open, setOpen] = useState(false);
  const [entries, setEntries] = useState<HistoryEntry[] | null>(null);
  const [failed, setFailed] = useState(false);

  const read = useCallback(() => {
    let active = true;
    setFailed(false);
    invoke<unknown>('get_app_update_history')
      .then((raw) => active && setEntries(readHistory(raw)))
      .catch(() => active && setFailed(true));
    return () => {
      active = false;
    };
  }, []);
  useEffect(() => (open ? read() : undefined), [open, phase, read]);

  const when = (raw: string) => {
    const date = new Date(raw);
    return Number.isNaN(date.getTime()) ? raw : date.toLocaleString(zh ? 'zh-CN' : 'en-US', { dateStyle: 'medium', timeStyle: 'short' });
  };

  return (
    <details className="xs-fold" onToggle={(event) => setOpen(event.currentTarget.open)}>
      <summary>{zh ? '历史更新记录' : 'Past updates'}</summary>
      {failed ? (
        <p className="xs-setp-line xs-setp-bad" role="alert">
          {zh ? '未能读取更新记录。' : 'Could not load the update history.'}{' '}
          <button type="button" className="xs-link xs-inline-link" onClick={read}>
            {zh ? '重试' : 'Try again'}
          </button>
        </p>
      ) : entries === null ? (
        <p className="xs-setp-line">{zh ? '正在读取…' : 'Loading…'}</p>
      ) : entries.length === 0 ? (
        <p className="xs-setp-line">{zh ? '这台电脑尚未更新过星枢。' : 'XingShu has not been updated on this computer yet.'}</p>
      ) : (
        <ol className="xs-rows">
          {entries.map((item, index) => (
            <li className="xs-row" key={`${item.at}-${index}`}>
              <span className="xs-row-main">
                <span>{HISTORY_LABELS[item.status]?.[zh ? 0 : 1] ?? item.status}</span>
                <span className="xs-row-note">{historyNote(item, zh)}</span>
              </span>
              {item.at && (
                <time className="xs-muted xs-small" dateTime={item.at}>
                  {when(item.at)}
                </time>
              )}
            </li>
          ))}
        </ol>
      )}
    </details>
  );
}
