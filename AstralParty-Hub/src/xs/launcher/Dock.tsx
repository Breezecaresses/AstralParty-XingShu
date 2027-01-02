import { lazy, Suspense, useEffect, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { useLaunch } from './launchController';
import { LaunchWords, useLaunchKey } from './LaunchKey';
import { useLaunchNotes } from './launchNotes';
import { applyingText, CORE_KEY, useMods } from './modsController';
import { notForNow, pausedEffect, skippedRunning } from './pluginIssue';
import { useDockFigures } from './scenes/dockFigures';
import { useParade } from './scenes/medals/waiting';
import { seasonOf } from './scenes/season';
import { forwardWheel } from './trail';

const DockScene = lazy(() => import('./scenes/DockScene'));
const MedalParade = lazy(() => import('./scenes/medals/MedalParade'));

/** 启动进度画成几格，一格是百分之五。 */
const STEPS = 20;

/** 这次亮到第几格。新亮的几格一格接一格地亮，再多也在 150 毫秒里亮完。 */
function useSteps(lit: number): Array<{ on: boolean; delay: number }> {
  const [shown, setShown] = useState({ lit, from: 0 });
  if (shown.lit !== lit) setShown({ lit, from: Math.min(shown.lit, lit) });
  const pace = Math.min(14, 150 / Math.max(1, lit - shown.from));
  return Array.from({ length: STEPS }, (_, index) => ({ on: index < lit, delay: Math.round(Math.max(0, index - shown.from) * pace) }));
}

/** 启动成功后，进度走满，停一下再收起。不停这一下，格子会在亮到一半时忽然不见。 */
function useFinish(busy: boolean, started: boolean): boolean {
  const [was, setWas] = useState(busy);
  const [finishing, setFinishing] = useState(false);
  if (was !== busy) {
    setWas(busy);
    setFinishing(!busy && started);
  }
  useEffect(() => {
    if (!finishing) return undefined;
    const timer = window.setTimeout(() => setFinishing(false), 700);
    return () => window.clearTimeout(timer);
  }, [finishing]);
  return finishing;
}

/**
 * 底部启动栏：左边说启动的是哪个渠道、哪个版本的游戏，这次会带上什么，右边是整个窗口里唯一的黄色按钮。
 * 在主页和模组页都有，所以改完开关不用回主页就能启动。
 *
 * 按钮从打开那一刻起就能点：还在检查、还在读清单、还在切开关时点了也算，做完就启动（见 modsController 的 startGame）。
 * 启动时中间排一行小方格，走到哪一步就亮到哪一格，和战绩那一排是同一种读法。
 * 游戏开着的时候没有什么可启动的，按钮换成“收进托盘”。
 * 过年期间，不启动的时候中间有个像素小场景，设置里可以关。
 */
export function Dock() {
  const launch = useLaunch();
  const mods = useMods();
  const { zh, target, installationId, busy, action, pluginIssue, phase } = launch;
  const count = mods.enabledCount;
  const { error } = useLaunchNotes();
  const onHome = useLocation().pathname === '/dashboard';
  const state = useLaunchKey();
  const { running, queued, going, pickFolder, checkFailed, locked, press } = state;
  const [figures] = useDockFigures();
  const [festive] = useState(() => seasonOf(new Date()) !== undefined);
  // 小场景正演着隐藏款。
  const [changed, setChanged] = useState(false);
  const parade = useParade();
  const finishing = useFinish(busy, phase === 'connected' || phase === 'waiting');
  const steps = useSteps(finishing ? STEPS : busy ? Math.max(1, Math.round((launch.phasePercent / 100) * STEPS)) : queued ? 1 : 0);

  // 星枢插件装不上时，要靠它的模组不会载入，不能算在“启动后载入”里。
  // 插件装着、只是有几个暂停使用的也一样。那时还要等更新的几个一起算进去，不分成两句。
  const paused = mods.pausedCount;
  const blocked = mods.blockedCount || (paused && paused + mods.lateCount);
  const effect = launch.blocker?.effect ?? (paused ? pausedEffect(zh, launch.pausedUntil, mods.lateCount > 0) : blocked ? notForNow(zh) : undefined);
  const modsEn = (n: number) => `${n} ${n === 1 ? 'mod' : 'mods'}`;
  // 插件是旧的，新增的官方模组它还不认识，这次也载入不了。
  const late = mods.lateCount;
  const loads =
    !blocked || !effect
      ? late > 0 && count > late
        ? zh ? `启动后载入 ${count - late} 个模组，另有 ${late} 个更新星枢插件后生效` : `${modsEn(count - late)} will load, ${late} once the plugin is updated`
        : late > 0
          ? zh ? `已启用的 ${count} 个模组更新星枢插件后生效` : `Your ${modsEn(count)} will load once the plugin is updated`
          : zh ? `启动后载入 ${count} 个模组` : `${modsEn(count)} will load`
      : count > blocked
        ? zh ? `启动后载入 ${count - blocked} 个模组，另有 ${blocked} 个${effect}` : `${modsEn(count - blocked)} will load, ${blocked} ${effect}`
        : zh ? `已启用的 ${count} 个模组${effect}` : `Your ${count} enabled ${count === 1 ? 'mod' : 'mods'} ${effect}`;

  // 游戏文件被别的插件改过时，不带星枢的模组启动，也不是原版。
  const altered = launch.blocker?.kind === 'files' || launch.blocker?.kind === 'conflict';

  const idleNote = !installationId
    ? target.busy
      ? zh ? '正在检测游戏位置…' : 'Looking for the game…'
      : zh ? '尚未找到游戏，请先选择游戏位置' : 'Game not found yet. Pick its folder first.'
    : running
      ? launch.session?.runtimeVersion
        ? zh ? '游戏正在运行，星枢插件已连接' : 'The game is running, plugin connected'
        : launch.missed || (launch.skipped ? skippedRunning(zh) : zh ? '游戏正在运行' : 'The game is running')
      : mods.changingFiles
        ? mods.pendingKey === CORE_KEY
          ? zh ? '正在处理星枢插件，完成后才能启动游戏' : 'Working on the plugin. The game can start once it is done'
          : zh ? '正在处理模组文件，完成后才能启动游戏' : 'Working on mod files. The game can start once it is done'
        : mods.applying
          ? applyingText(mods.applying, zh)
          : !mods.ready
            ? zh ? '正在读取模组清单…' : 'Reading your mods…'
      : pluginIssue?.officialOnly
        ? zh ? `${pluginIssue.title}，请从官方启动器启动游戏` : `${pluginIssue.title}. Start the game from its official launcher`
        : count === 0
          ? altered
            ? zh ? '本次启动不载入星枢的模组' : 'No XingShu mods this time'
            : zh ? '本次为原版启动，不载入模组' : 'Vanilla launch, no mods'
          : mods.activePreset
            ? zh ? `当前方案“${mods.activePreset}”，${loads}` : `Preset “${mods.activePreset}”, ${loads}`
            : mods.currentPreset
              ? zh
                ? `方案“${mods.currentPreset.name}”有 ${mods.presetDrift.length} 项修改未保存，${loads}`
                : `Preset “${mods.currentPreset.name}” with ${mods.presetDrift.length} ${mods.presetDrift.length === 1 ? 'change' : 'changes'}, ${loads}`
              : loads;

  /** 点过启动、还差一步时，说在等哪一步。 */
  const queuedNote = () => {
    const step = !installationId
      ? zh ? '正在检测游戏位置' : 'Looking for the game'
      : action === 'checking'
        ? zh ? '正在检查游戏' : 'Checking the game'
        : mods.applying
          ? applyingText(mods.applying, zh).replace(/…$/, '')
          : !mods.ready
            ? zh ? '正在读取模组清单' : 'Reading your mods'
            : zh ? '正在切换模组开关' : 'Switching mods';
    return zh ? `${step}，完成后启动游戏` : `${step}, then the game starts`;
  };

  // 检查没成功时，不说“启动后载入”，只说还差哪一步，原因主页上方已经写了。
  // 别的页面没有地方写检查、启动失败的原因，就写在这里。启动失败时，主页的启动栏不变，原因在上方的待办里。
  const failure =
    !installationId || running || mods.changingFiles
      ? ''
      : !onHome
        ? error?.line ?? ''
        : checkFailed
          ? zh ? '检查完成后才能启动游戏' : 'The game can start once the check finishes'
          : '';
  const gameVersion = launch.disk?.gameVersion;

  const shown = busy || finishing ? launch.progressText : queued ? queuedNote() : failure || idleNote;
  // 应用方案时“3 / 22”一直在变，读屏软件会一遍一遍念，所以念的那份不带数字。
  const said = shown.replace(/（\d+ \/ \d+）| \(\d+ \/ \d+\)/, '');

  return (
    <footer className="xs-dock" aria-label={zh ? '启动栏' : 'Launch bar'} onWheel={forwardWheel}>
      <div className="xs-dock-status">
        <div className="xs-dock-game">
          <span className="xs-dock-name">{zh ? '吉星派对' : 'Astral Party'}</span>
          {installationId && (
            <button
              type="button"
              className="xs-dock-where"
              disabled={going}
              title={zh ? '更改渠道或游戏位置' : 'Change edition or folder'}
              aria-label={
                zh
                  ? `${launch.channelShort}${gameVersion ? `，游戏版本 ${gameVersion}` : ''}，更改渠道或游戏位置`
                  : `${launch.channelShort}${gameVersion ? `, game version ${gameVersion}` : ''}. Change edition or folder`
              }
              onClick={() => launch.setLocationOpen(true)}
            >
              {launch.channelShort}
              {gameVersion && <span>{gameVersion}</span>}
              <u>{zh ? '更改' : 'Change'}</u>
            </button>
          )}
        </div>
        <span
          className={!going && (failure || blocked || pluginIssue?.officialOnly || launch.missed || (running && launch.skipped)) ? 'xs-dock-note is-long' : 'xs-dock-note'}
          aria-live="polite"
        >
          {said === shown ? (
            shown
          ) : (
            <>
              <span aria-hidden="true">{shown}</span>
              <span className="xs-sr">{said}</span>
            </>
          )}
        </span>
      </div>

      {(going || finishing) && (
        <div
          className="xs-dock-steps"
          role="progressbar"
          aria-valuemin={0}
          aria-valuemax={100}
          aria-valuenow={finishing ? 100 : busy ? launch.phasePercent : 0}
          aria-label={zh ? '启动进度' : 'Launch progress'}
        >
          {steps.map((step, index) => (
            <i key={index} data-on={step.on || undefined} style={{ transitionDelay: `${step.delay}ms` }} />
          ))}
        </div>
      )}
      {festive && figures && !going && !finishing && (
        <Suspense fallback={null}>
          <DockScene resting={running} zh={zh} onChanged={setChanged} />
        </Suspense>
      )}
      {/* 平时也会拿到奖章，所以不看是不是过节、小场景开没开着。隐藏款正演着的时候不打断它。 */}
      {parade && (
        <Suspense fallback={null}>
          <MedalParade waits={running || going || finishing || changed} zh={zh} />
        </Suspense>
      )}

      <button
        type="button"
        className={`xs-btn xs-dock-go ${running ? 'xs-btn--outline' : 'xs-btn--launch'}`}
        aria-disabled={going || locked || undefined}
        aria-busy={going || undefined}
        title={running ? (zh ? '星枢会在后台继续运行，可从任务栏右侧的托盘图标重新打开' : 'XingShu keeps running. Open it again from the tray icon.') : undefined}
        onClick={press}
      >
        {running && !pickFolder ? (zh ? '收进托盘' : 'Hide to tray') : <LaunchWords state={state} zh={zh} />}
      </button>
    </footer>
  );
}
