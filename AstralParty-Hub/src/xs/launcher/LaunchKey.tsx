import { invoke } from '@tauri-apps/api/core';
import { Swap } from './controls';
import { useLaunch } from './launchController';
import { useLaunchNotes } from './launchNotes';
import { useMods } from './modsController';

/**
 * “启动游戏”这个黄色按钮：现在写什么、点了做什么。启动栏和页面里的那一个（LaunchHere）用的是同一份，
 * 不会一处说正在启动、另一处还能点。
 */
export function useLaunchKey(needsPlugin = false) {
  const launch = useLaunch();
  const mods = useMods();
  const { target, installationId, busy, action } = launch;
  const running = action === 'running' && !busy;
  const queued = mods.launchQueued && !busy;
  const going = busy || queued;
  const pickFolder = !installationId && !target.busy;
  // 没检查成功，就不知道插件装没装、该不该先装，这时不能直接启动，按钮换成重新检查。
  const checkFailed = Boolean(installationId) && !busy && action === 'checking' && Boolean(launch.checkProblem) && !launch.rechecking;
  // 游戏文件改到一半时不能启动。按钮不用 disabled，键盘焦点才不会丢。
  const locked = mods.changingFiles && !pickFolder && !running;

  const press = () => {
    if (going || locked) return;
    if (pickFolder) launch.setLocationOpen(true);
    else if (running) void invoke('hide_main_to_tray').catch(() => {});
    else if (checkFailed) void launch.refresh();
    else mods.startGame(needsPlugin);
  };
  return { running, queued, going, pickFolder, checkFailed, locked, press };
}

/** 按钮里的字。没有启动这回事的时候（选位置、重新检查）不画小三角。locked：旁边没有地方说为什么不能点，写在按钮上。 */
export function LaunchWords({ state, zh, locked = false }: { state: ReturnType<typeof useLaunchKey>; zh: boolean; locked?: boolean }) {
  if (state.pickFolder) return <>{zh ? '选择游戏位置' : 'Pick the game folder'}</>;
  if (locked && state.locked && !state.going) return <>{zh ? '正在处理模组…' : 'Working on mods…'}</>;
  if (state.checkFailed) return <>{zh ? '重新检查' : 'Check again'}</>;
  const words = zh ? ['启动游戏', '正在启动…'] : ['Launch game', 'Launching…'];
  return (
    <>
      {!state.going && (
        <svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24">
          <path d="M7 4l13 8-13 8z" fill="currentColor" />
        </svg>
      )}
      <Swap words={words} now={words[state.going ? 1 : 0]} />
    </>
  );
}

/**
 * 页面里的“启动游戏”：只给下一步必须先启动游戏的页面用（开房、网桥、还没有战绩可看的几页），一页最多一个。
 * 游戏开着时不显示，由那一页自己说接下来做什么。
 * needsPlugin：这一页要靠星枢插件从游戏里读数据、或者指挥游戏，启动时一定带上插件，不管启用了哪些模组。
 */
export function LaunchHere({ needsPlugin = true }: { needsPlugin?: boolean }) {
  const { zh } = useLaunch();
  const state = useLaunchKey(needsPlugin);
  if (state.running) return null;
  return (
    <button
      type="button"
      className="xs-btn xs-btn--launch xs-launch-here"
      aria-disabled={state.going || state.locked || undefined}
      aria-busy={state.going || undefined}
      onClick={state.press}
    >
      <LaunchWords state={state} zh={zh} locked />
    </button>
  );
}

/**
 * 从页面里启动、检查没有成功时的原因，放在那个按钮下面。启动栏和主页的待办不在这些页上，
 * 不写出来就只看到按钮变了一下又变回来。有文件冲突时，那一页自己会说。
 */
export function LaunchSaid() {
  const launch = useLaunch();
  const { error } = useLaunchNotes();
  if (!error || launch.busy || launch.conflict || launch.action === 'running') return null;
  return (
    <p className="xs-launch-said" role="alert">
      <span className="xs-preset-mark" aria-hidden="true" />
      <span>{error.line}</span>
    </p>
  );
}
