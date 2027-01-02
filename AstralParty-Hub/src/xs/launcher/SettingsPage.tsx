import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import fontLicense from '@fontsource-variable/noto-serif-sc/LICENSE?raw';
import { invoke } from '@tauri-apps/api/core';
import { useTranslation } from '../../i18n';
import { broadcastLauncherBgImage, useLauncherAppearance, useLauncherTheme } from '../../pages/launcher/launcherTheme';
import { useCloseBehavior, type CloseBehaviorMode } from '../../shared/closeBehavior';
import { PROJECT_SOURCE, PROJECT_SOURCE_LABEL } from '../../shared/projectSource';
import { isLauncherPreview, isTauriRuntime, openExternalUrl } from '../../shared/runtime';
import { useScheme, type SchemePreference } from '../scheme';
import { deskBall, useDeskBall } from './ball/useDeskBall';
import { cellOf, LEAST, MOST, sizeOfCell } from './ball/ballSize';
import { Choice, Range, SettingRow, Swap, SwitchRow, formatBytes } from './controls';
import { counted } from './counted';
import { errorText } from './errorText';
import { feedbackDesk, useCatShown } from './feedback/feedbackDesk';
import { useDockFigures } from './scenes/dockFigures';
import { useMedalPops } from './scenes/medals/waiting';
import { seasonOf } from './scenes/season';
import { CopyButton, Groups } from './HelpBlock';
import { versionLine } from './help';
import { useLaunch } from './launchController';
import { useVersions } from './useVersions';
import { UpdateSettings } from './UpdateSettings';
import './settings.css';

/** 直接停在“悬浮球”那一节。 */
export const BALL_SETTINGS_PATH = '/settings#ball';

/**
 * 设置：只放“星枢启动器自己”的事——长什么样、关窗口时怎么办、怎么更新、游戏在哪、占了多少空间。
 * 改游戏里的样子去“游戏外观”，查问题去“检查问题”。
 *
 * 窗口够宽时分两栏，一眼看全；每一行都是左边说是什么，右边是控件，控件右边对齐成一条线。
 */
export function SettingsPage() {
  const { zh } = useLaunch();
  return (
    <div className="xs-page">
      <div className="xs-setp xs-setlist">
        <h1 className="xs-h-page">{zh ? '设置' : 'Settings'}</h1>
        <div className="xs-setp-cols">
          <div className="xs-setp-col">
            <WindowSection zh={zh} />
            <BallSection zh={zh} />
            <GameSection zh={zh} />
          </div>
          <div className="xs-setp-col">
            {!isLauncherPreview && <UpdateSettings zh={zh} />}
            <AboutSection zh={zh} />
          </div>
        </div>
      </div>
    </div>
  );
}

/* -- 界面与窗口 -------------------------------------------------------------- */

function WindowSection({ zh }: { zh: boolean }) {
  const { locale, setLocale } = useTranslation();
  const { preference, setPreference } = useScheme();
  const { startupAnimEnabled, setStartupAnimEnabled, replayStartup } = useLauncherTheme();
  const [mode, setMode] = useCloseBehavior();
  const desktop = isTauriRuntime();
  const closing: Record<CloseBehaviorMode, [string, string]> = {
    ask: ['每次关闭时都会询问。', 'XingShu asks each time.'],
    minimize_to_tray: ['联机和观战不会中断。', 'Rooms and spectating keep running.'],
    quit: ['联机和观战也会停止。', 'Rooms and spectating stop too.'],
  };
  return (
    <section aria-labelledby="xs-set-look">
      <h2 className="xs-h-section xs-page-section" id="xs-set-look">
        {zh ? '界面与窗口' : 'Look and window'}
      </h2>
      <div className="xs-rows">
        <SettingRow title={zh ? '配色' : 'Colours'} note={zh ? '跟随系统时，与电脑的深浅色一致。' : 'Follow system matches Windows.'}>
          <Choice<SchemePreference>
            label={zh ? '配色' : 'Colours'}
            value={preference}
            onChange={setPreference}
            options={[
              ['system', zh ? '跟随系统' : 'Follow system'],
              ['light', zh ? '浅色' : 'Light'],
              ['dark', zh ? '夜间' : 'Night'],
            ]}
          />
        </SettingRow>
        <BackgroundRow zh={zh} />
        <SwitchRow
          title={zh ? '开屏动画' : 'Startup animation'}
          note={
            <>
              <span className="xs-setp-lead">{zh ? '打开星枢时播放，系统设为减少动画时跳过。' : 'Skipped when the system asks for reduced motion.'}</span>
              {desktop && (
                <button type="button" className="xs-link xs-inline-link" onClick={replayStartup}>
                  {zh ? '立即播放' : 'Play it now'}
                </button>
              )}
            </>
          }
          checked={startupAnimEnabled}
          onChange={setStartupAnimEnabled}
        />
        <SettingRow title={zh ? '界面语言' : 'Language'}>
          <Choice
            label={zh ? '界面语言' : 'Language'}
            value={locale === 'zh-CN' ? 'zh-CN' : 'en-US'}
            onChange={(next) => setLocale(next)}
            options={[
              ['zh-CN', '简体中文'],
              ['en-US', 'English'],
            ]}
          />
        </SettingRow>
        <SettingRow
          title={zh ? '点击右上角关闭时' : 'When you close the window'}
          note={
            <>
              <span className="xs-setp-lead">{closing[mode][zh ? 0 : 1]}</span>
              {desktop && (
                <button
                  type="button"
                  className="xs-link xs-inline-link"
                  title={zh ? '点击右下角的托盘图标可返回，右键可退出。' : 'Click the tray icon to come back, right-click it to quit.'}
                  onClick={() => void invoke('hide_main_to_tray').catch(() => {})}
                >
                  {zh ? '立即收进托盘' : 'Send to tray now'}
                </button>
              )}
            </>
          }
        >
          <Choice<CloseBehaviorMode>
            label={zh ? '点击右上角关闭时' : 'When you close the window'}
            value={mode}
            onChange={setMode}
            options={[
              ['ask', zh ? '每次询问' : 'Ask me'],
              ['minimize_to_tray', zh ? '收进托盘' : 'Keep in tray'],
              ['quit', zh ? '直接退出' : 'Quit'],
            ]}
          />
        </SettingRow>
      </div>
    </section>
  );
}

/** 背景图：设了以后，图片、换图、移除都在这一行，下面跟着两条滑块，拖动时整个界面当场变。 */
function BackgroundRow({ zh }: { zh: boolean }) {
  const appearance = useLauncherAppearance();
  const desktop = isTauriRuntime();
  const [working, setWorking] = useState<'pick' | 'clear' | null>(null);
  const [failed, setFailed] = useState('');
  const off = !desktop || Boolean(working);
  const name = appearance.fileName || (zh ? '自己的图片' : 'Your image');

  const act = async (what: 'pick' | 'clear', job: () => Promise<void>) => {
    if (off) return;
    setWorking(what);
    setFailed('');
    try {
      await job();
    } catch (issue) {
      setFailed(errorText(issue, zh));
    } finally {
      setWorking(null);
    }
  };
  const pick = () =>
    act('pick', async () => {
      const paths = await invoke<string[]>('customize_pick_files', {
        title: zh ? '选择星枢的背景图' : 'Pick a background image for XingShu',
        filter: `${zh ? '图片文件' : 'Images'} (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp`,
        multi: false,
      });
      if (!paths?.length) return;
      const info = await invoke<{ hasImage: boolean; fileName: string | null; dataUrl: string | null }>('customize_save_launcher_bg', {
        sourcePath: paths[0],
      });
      broadcastLauncherBgImage(info.dataUrl, info.fileName);
    });
  const clear = () =>
    act('clear', async () => {
      await invoke('customize_clear_launcher_bg');
      broadcastLauncherBgImage(null, null);
    });

  return (
    <div data-update-busy={working ? 'true' : undefined}>
      <SettingRow
        title={zh ? '背景图' : 'Background image'}
        note={
          failed ? (
            <span className="xs-setp-bad" role="alert">
              {failed}
            </span>
          ) : appearance.imageUrl ? (
            <span className="xs-setp-cut" title={name}>
              {name}
            </span>
          ) : zh ? (
            '在界面底层显示一张自己的图片，不影响游戏。'
          ) : (
            'Shown under the interface, not in the game.'
          )
        }
      >
        {appearance.imageUrl && (
          <>
            <img className="xs-setp-thumb" src={appearance.imageUrl} alt="" />
            <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" aria-disabled={off || undefined} aria-busy={working === 'clear' || undefined} onClick={() => void clear()}>
              {zh ? '移除' : 'Remove'}
            </button>
          </>
        )}
        <button
          type="button"
          className="xs-btn xs-btn--outline xs-btn--sm"
          aria-disabled={off || undefined}
          aria-busy={working === 'pick' || undefined}
          title={desktop ? undefined : zh ? '仅在桌面版星枢中可用。' : 'Available in the desktop app only.'}
          onClick={() => void pick()}
        >
          {appearance.imageUrl ? (zh ? '更换图片' : 'Change') : zh ? '选择图片' : 'Pick an image'}
        </button>
      </SettingRow>
      {appearance.imageUrl && (
        <div className="xs-setp-sub">
          <SettingRow title={zh ? '模糊程度' : 'Blur'}>
            <Range label={zh ? '背景图的模糊程度' : 'Background blur'} value={appearance.blur} min={0} max={100} unit="" live onCommit={appearance.setBlur} />
          </SettingRow>
          <SettingRow title={zh ? '淡化程度' : 'Fade'}>
            <Range label={zh ? '背景图的淡化程度' : 'Background fade'} value={appearance.opacity} min={40} max={100} live onCommit={appearance.setOpacity} />
          </SettingRow>
        </div>
      )}
    </div>
  );
}

/* -- 悬浮球 ------------------------------------------------------------------ */

function BallSection({ zh }: { zh: boolean }) {
  const ball = useDeskBall();
  const asked = useLocation().hash === BALL_SETTINGS_PATH.slice('/settings'.length);
  const section = useRef<HTMLElement>(null);
  useEffect(() => {
    if (!asked) return;
    // 换页时外壳会滚回顶上，等它滚完再停到这里。
    const frame = requestAnimationFrame(() => {
      section.current?.scrollIntoView({ block: 'center' });
      section.current?.querySelector<HTMLElement>('[role="switch"]')?.focus({ preventScroll: true });
    });
    return () => cancelAnimationFrame(frame);
  }, [asked]);
  return (
    <section ref={section} aria-labelledby="xs-set-ball">
      <h2 className="xs-h-section xs-page-section" id="xs-set-ball">
        {zh ? '悬浮球' : 'Floating ball'}
      </h2>
      <div className="xs-rows">
        <SwitchRow
          title={zh ? '在桌面上显示悬浮球' : 'Show the ball on the desktop'}
          note={
            zh
              ? '可以启动游戏、更改常用开关；进入游戏后，它会到游戏里去。右键任务栏右下角的星枢图标也能更改此项。'
              : 'Start the game and flip switches from it. It moves into the game once you are in. The XingShu icon in the taskbar corner has this switch too.'
          }
          checked={ball?.shown ?? true}
          disabled={!ball}
          onChange={(shown) => void deskBall.settings({ shown })}
        />
        {ball?.shown && (
          <SettingRow
            title={zh ? '桌面上的大小' : 'Size on the desktop'}
            note={zh ? '拖动时，桌面上的悬浮球马上变；游戏里的不受影响。' : 'The ball on the desktop changes as you drag. The one in the game stays as it is.'}
          >
            <Range
              label={zh ? '桌面上的大小' : 'Size on the desktop'}
              value={cellOf(ball.size)}
              min={cellOf(LEAST)}
              max={cellOf(MOST)}
              text={(cell) => String(Math.round(sizeOfCell(cell)))}
              live
              onCommit={(cell) => void deskBall.settings({ size: sizeOfCell(cell) })}
            />
          </SettingRow>
        )}
        {/* 桌面上不显示时，它只会留在游戏里，没有可选的。 */}
        {ball?.shown && (
          <SettingRow title={zh ? '切出游戏时' : 'When you leave the game window'}>
            <Choice
              label={zh ? '切出游戏时' : 'When you leave the game window'}
              value={ball.leave}
              onChange={(leave) => void deskBall.settings({ leave })}
              options={[
                ['desk', zh ? '到桌面上' : 'Move to the desktop'],
                ['game', zh ? '留在游戏里' : 'Stay in the game'],
              ]}
            />
          </SettingRow>
        )}
      </div>
    </section>
  );
}

/* -- 游戏与存储 -------------------------------------------------------------- */

function GameSection({ zh }: { zh: boolean }) {
  const launch = useLaunch();
  const path = launch.target.selected?.install_path;
  const reading = !path && launch.target.busy;
  const where = path ? (zh ? `${launch.channelShort}，${path}` : `${launch.channelShort}, ${path}`) : '';
  return (
    <section aria-labelledby="xs-set-game">
      <h2 className="xs-h-section xs-page-section" id="xs-set-game">
        {zh ? '游戏与存储' : 'Game and storage'}
      </h2>
      <div className="xs-rows">
        <SettingRow
          title={path || reading ? (zh ? '游戏位置' : 'Game folder') : zh ? '尚未选择游戏位置' : 'XingShu does not know where the game is yet'}
          note={
            path ? (
              <span className="xs-setp-cut" title={where}>
                {where}
              </span>
            ) : reading ? (
              zh ? '正在读取…' : 'Reading…'
            ) : zh ? (
              '选择后才能安装模组和启动游戏。'
            ) : (
              'Mods and launching need this first.'
            )
          }
        >
          <button
            type="button"
            className="xs-btn xs-btn--outline xs-btn--sm"
            aria-label={path ? (zh ? '更改渠道或游戏位置' : 'Change edition or folder') : undefined}
            onClick={() => launch.setLocationOpen(true)}
          >
            {path || reading ? (zh ? '更改' : 'Change') : zh ? '选择游戏位置' : 'Pick the game folder'}
          </button>
        </SettingRow>
        <CacheRow zh={zh} />
      </div>
    </section>
  );
}

type CacheCategory = { key: string; label: string; bytes: number; files: number };
type CacheSummary = { totalBytes: number; totalFiles: number; categories: CacheCategory[] };
type CacheCleanupResult = {
  freedBytes: number;
  removedFiles: number;
  skippedLockedFiles: number;
  remainingBytes: number;
  remainingFiles: number;
  categories: CacheCategory[];
};

function CacheRow({ zh }: { zh: boolean }) {
  const desktop = isTauriRuntime();
  const [summary, setSummary] = useState<CacheSummary | null>(null);
  const [unread, setUnread] = useState(false);
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState('');
  const [failed, setFailed] = useState('');

  const measure = useCallback(() => {
    if (!desktop) return;
    setUnread(false);
    invoke<CacheSummary>('get_hub_cache_summary')
      .then((value) => (value ? setSummary(value) : setUnread(true)))
      .catch(() => setUnread(true));
  }, [desktop]);
  useEffect(measure, [measure]);

  const empty = summary?.totalBytes === 0;
  // 没读到大小时，旁边也还没写出会一并清除什么，先不让点。
  const off = busy || !desktop || !summary || empty;
  const clear = async () => {
    if (off) return;
    setBusy(true);
    setDone('');
    setFailed('');
    try {
      const res = await invoke<CacheCleanupResult>('clear_hub_caches');
      setSummary({ totalBytes: res.remainingBytes, totalFiles: res.remainingFiles, categories: res.categories });
      setUnread(false);
      const left = res.skippedLockedFiles;
      setDone(
        zh
          ? `已释放 ${formatBytes(res.freedBytes)}${left > 0 ? `，${left} 个正在使用的文件未清理` : `，清理了 ${res.removedFiles} 个文件`}。`
          : `Freed ${formatBytes(res.freedBytes)}${left > 0 ? `; ${counted(left, 'file in use was', 'files in use were')} left alone` : ` from ${counted(res.removedFiles, 'file')}`}.`,
      );
    } catch (issue) {
      setFailed(errorText(issue, zh));
    } finally {
      setBusy(false);
    }
  };

  const parts = summary?.categories.filter((cat) => cat.bytes > 0).map((cat) => `${cat.label} ${formatBytes(cat.bytes)}`) ?? [];
  const words = zh ? ['清理缓存', '正在清理…'] : ['Clear cache', 'Clearing…'];

  return (
    // 更新的自动重启会等这一步做完，靠的就是这个标记。
    <div data-update-busy={busy ? 'true' : undefined}>
      <SettingRow
        title={
          <span title={parts.join(zh ? '，' : ', ') || undefined}>
            {summary
              ? zh ? `缓存占用 ${formatBytes(summary.totalBytes)}` : `Cache uses ${formatBytes(summary.totalBytes)}`
              : zh ? '缓存' : 'Cache'}
          </span>
        }
        note={
          failed ? (
            <span className="xs-setp-bad" role="alert">
              {failed}
            </span>
          ) : done ? (
            <span role="status">{done}</span>
          ) : unread ? (
            <>
              <span className="xs-setp-lead">{zh ? '未能读取缓存大小。' : 'Could not measure the cache.'}</span>
              <button type="button" className="xs-link xs-inline-link" onClick={measure}>
                {zh ? '重试' : 'Try again'}
              </button>
            </>
          ) : desktop && !summary ? (
            zh ? '正在计算缓存大小…' : 'Measuring the cache…'
          ) : zh ? (
            '仅清理浏览器缓存、预览图与安装包缓存。模组方案、回放收藏、备注、设置、登录状态和已安装的模组均会保留。'
          ) : (
            'Clears WebView caches, previews, and downloaded packages only. Mod presets, replay history, settings, sign-ins, and installed mods stay intact.'
          )
        }
      >
        <button
          type="button"
          className="xs-btn xs-btn--outline xs-btn--sm"
          aria-disabled={off || undefined}
          aria-busy={busy || undefined}
          title={!desktop ? (zh ? '仅在桌面版星枢中可用。' : 'Available in the desktop app only.') : empty ? (zh ? '没有可清理的缓存。' : 'There is nothing to clear.') : undefined}
          onClick={() => void clear()}
        >
          <Swap words={words} now={busy ? words[1] : words[0]} />
        </button>
      </SettingRow>
    </div>
  );
}

/* -- 关于 -------------------------------------------------------------------- */

function AboutSection({ zh }: { zh: boolean }) {
  const line = versionLine(useVersions(), zh);
  const [cat, setCat] = useCatShown();
  const [figures, setFigures] = useDockFigures();
  const [pops, setPops] = useMedalPops();
  const [festive] = useState(() => seasonOf(new Date()) !== undefined);
  return (
    <section aria-labelledby="xs-set-about">
      <h2 className="xs-h-section xs-page-section" id="xs-set-about">
        {zh ? '反馈与关于' : 'Feedback and about'}
      </h2>
      <div className="xs-rows">
        <SettingRow
          title={zh ? '反馈问题' : 'Report a problem'}
          note={zh ? '可以先检查一遍，常见的问题当场就能处理。' : 'Run the checks first: common problems can be fixed right there.'}
        >
          <Link className="xs-btn xs-btn--quiet xs-btn--sm" to="/diagnostics">{zh ? '检查问题' : 'Run checks'}</Link>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => feedbackDesk.open({ platform: 'pc' })}>{zh ? '写反馈' : 'Write'}</button>
        </SettingRow>
        <SwitchRow
          title={zh ? '右下角的小猫' : 'The cat in the corner'}
          note={zh ? '点击即可写反馈、许愿和看进展。关闭后，只在你写的有新进展时出现。' : 'Click it to report a problem, make a wish or see progress. With it off, it only shows up when there is news on what you wrote.'}
          checked={cat}
          onChange={setCat}
        />
        {festive && (
          <SwitchRow
            title={zh ? '启动栏上的新年小场景' : 'New Year scenes on the launch bar'}
            note={zh ? '到元宵节为止，每次打开启动器更换一个。点击小人会有反应。' : 'Until the Lantern Festival, a new one each time you open the launcher. Click it and see.'}
            checked={figures}
            onChange={setFigures}
          />
        )}
        <SwitchRow
          title={zh ? '获得成就时弹出动画' : 'Animation when you earn a medal'}
          note={zh ? '关闭后照样能获得，在成就页查看。' : 'With it off you still earn them, and can see them on the Medals page.'}
          checked={pops}
          onChange={(on) => void setPops(on)}
        />
        <SettingRow title={zh ? '版本信息' : 'Versions'} note={line}>
          <CopyButton zh={zh} className="xs-btn xs-btn--outline xs-btn--sm" text={line} words={zh ? '复制' : 'Copy'} />
        </SettingRow>
        <SettingRow stack title={zh ? 'QQ 群' : 'QQ groups'} note={zh ? '点击群号即可复制。' : 'Click a number to copy it.'}>
          <Groups zh={zh} />
        </SettingRow>
        <SettingRow
          title={zh ? '源代码公开' : 'The source is open'}
          note={zh ? `${PROJECT_SOURCE_LABEL}，许可见仓库中的 LICENSE。` : `${PROJECT_SOURCE_LABEL}; see LICENSE there.`}
        >
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => void openExternalUrl(PROJECT_SOURCE)}>
            {zh ? '在浏览器打开' : 'Open in browser'}
          </button>
        </SettingRow>
        <p className="xs-setp-line">
          {zh
            ? '角色、卡面和游戏配置素材来自《吉星派对》，相关权利归原权利人所有。'
            : 'Characters, card art and game data come from Astral Party and belong to their respective owners.'}
        </p>
        <div className="xs-setp-more">
          <p className="xs-setp-line">
            {zh ? '标题使用思源宋体（Noto Serif SC），按 SIL Open Font License 1.1 授权。' : 'Headings use Noto Serif SC, licensed under the SIL Open Font License 1.1.'}
          </p>
          {/* 字体随程序一起分发，许可要求全文也要随程序带着、让人看得到。 */}
          <details className="xs-fold">
            <summary>{zh ? '查看字体许可全文' : 'Read the font license'}</summary>
            <pre className="xs-notes-code xs-setp-license">{fontLicense}</pre>
          </details>
        </div>
      </div>
    </section>
  );
}
