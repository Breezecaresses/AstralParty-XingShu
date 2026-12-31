import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { Link } from 'react-router-dom';
import { api } from '../../shared/api/tauri';
import { isTauriRuntime } from '../../shared/runtime';
import { sameSnapshot, serialRefresh } from '../../shared/serialRefresh';
import type { ProbeResult, ProviderMetadata } from '../../shared/types';
import type { Inventory } from '../../pages/extensions/ExtensionWorkspace';
import { selectedRuntimeSessions } from '../../pages/runtime/selectedRuntimeSessions';
import { Sentences, Swap } from './controls';
import { errorText } from './errorText';
import { Mark } from './Glyph';
import { useLaunch, useWatchGame } from './launchController';
import { LaunchHere } from './LaunchKey';
import { useNoticeScope } from './ModActions';
import { WorkBar } from './ModRows';
import { CORE_KEY, useMods } from './modsController';
import { someNames } from './ModPresets';
import { HelpBlock } from './HelpBlock';
import { adaptFailed, adaptText, conflictIssue, fileWarnings, installedNote, pausedNote, pausedOff, pausedTitle, readaptWords, skippedNote } from './pluginIssue';
import { fileNames, type Loader } from './otherLoaders';
import { useWindowReturn } from './useWindowReturn';
import './upkeep.css';

interface Session {
  connectionId: string;
  platformId: string;
  pid: number;
  executablePath?: string;
  runtimeVersion?: string;
  boundRole?: string;
  connectionState: string;
}

interface ProcessState {
  processIds: number[];
  bepInExFilesDetected: boolean;
}

interface LiveCheck {
  id: string;
  process: ProcessState | null;
  versions: (string | undefined)[];
  error: string;
}

type CheckState = 'ok' | 'warn' | 'idle' | 'busy';

interface Check {
  key: string;
  state: CheckState;
  title: string;
  note?: ReactNode;
  /** 鼠标停在上面才显示的细节。 */
  hint?: string;
  /** main：现在最该点的就是它，用重的那种按钮。 */
  action?: (main: boolean) => ReactNode;
  /** 没有问题、但还能改主意的，右边清单那一行后面的按钮。 */
  side?: ReactNode;
  /** 刚在这一行处理好的，留在原处说完结果，不立刻收走。 */
  stay?: boolean;
}

/** 每次都查的几件事，右边的清单一直是这几行。其余的是额外发现的，只列在左边。 */
const ALWAYS = new Set(['game', 'plugin', 'process', 'link', 'loader']);

const button = (main: boolean) => `xs-btn ${main ? 'xs-btn--primary' : 'xs-btn--outline xs-btn--sm'}`;

function CheckMark({ state }: { state: CheckState }) {
  return (
    <span className="xs-exam-mark" data-state={state} aria-hidden="true">
      {state === 'ok' ? <Mark name="check" /> : state === 'idle' ? <Mark name="dash" /> : <span className={state === 'warn' ? 'xs-bang' : 'xs-dots'} />}
    </span>
  );
}

/**
 * “检查问题”：把“为什么模组没生效”拆成几件能看懂的事，一行一件。
 * 要处理的放在标题下面，按先后排（位置不对，后面都查不了），当场能办的就给按钮；右边是查过的每一件事。
 */
export function DiagnosticsPage() {
  const launch = useLaunch();
  const mods = useMods();
  useWatchGame();
  const { zh, target, disk } = launch;
  const game = target.selected;
  const desktop = isTauriRuntime();

  const [inventory, setInventory] = useState<{ id: string; value: Inventory } | null>(null);
  const [fileFailure, setFileFailure] = useState<{ id: string; message: string } | null>(null);
  const inventoryError = fileFailure && fileFailure.id === game?.id ? fileFailure.message : '';
  const fileRequest = useRef<Promise<Inventory> | null>(null);
  const [live, setLive] = useState<LiveCheck | null>(null);
  const refreshLive = useRef<(() => void) | null>(null);
  /** 点了“重新检查”、还没查完。切回窗口时的重读是悄悄做的，按钮不跟着变。 */
  const [asked, setAsked] = useState<Promise<void> | null>(null);
  useEffect(() => setAsked(null), [game?.id]);
  const ticket = useRef(0);

  const readFiles = useCallback(async () => {
    if (!desktop) return;
    const mine = ++ticket.current;
    if (!game) {
      setInventory(null);
      setFileFailure(null);
      return;
    }
    try {
      fileRequest.current ??= invoke<Inventory>('get_extension_inventory', { installationId: game.id });
      const value = await fileRequest.current;
      if (mine !== ticket.current) return;
      setInventory({ id: game.id, value });
      setFileFailure(null);
    } catch (error) {
      if (mine === ticket.current) setFileFailure({ id: game.id, message: errorText(error, zh) });
    } finally {
      if (mine === ticket.current) fileRequest.current = null;
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [desktop, game?.id]);

  // 在这一页装完、更新完星枢插件，文件变了，也要重读一次。
  useEffect(() => {
    void readFiles();
    return () => {
      ticket.current++;
      fileRequest.current = null;
    };
  }, [readFiles, mods.changingFiles]);

  // 前台每 3 秒看一次。手动检查和切回窗口时，正在读的这一轮可以共用。
  useEffect(() => {
    if (!desktop || !game) {
      setLive(null);
      return;
    }
    let reading = false;
    let lastRead = 0;
    let previous: LiveCheck | null = null;
    const poll = serialRefresh(async (current) => {
      reading = true;
      const [sessions, process] = await Promise.allSettled([
        invoke<Session[]>('get_runtime_sessions'),
        invoke<ProcessState>('get_extension_runtime_state', { installationId: game.id }),
      ]);
      reading = false;
      const cancelled = !current();
      if (cancelled) return;
      lastRead = Date.now();
      // 只比较这里要展示的版本和进程信息，会话里的心跳和对局数据一直在变。
      const next: LiveCheck = {
        id: game.id,
        versions: sessions.status === 'fulfilled'
          ? selectedRuntimeSessions(sessions.value, game.platform, game.executable_path).map(session => session.runtimeVersion)
          : [],
        process: process.status === 'fulfilled' ? process.value : null,
        error: [sessions, process]
          .filter((result): result is PromiseRejectedResult => result.status === 'rejected')
          .map((result) => errorText(result.reason, zh))
          .join(zh ? '；' : '; '),
      };
      if (sameSnapshot(previous, next)) return;
      previous = next;
      setLive(next);
    }, 3000);
    const refresh = () => { if (!reading) poll.refresh(); };
    // 可见性变化已经触发过一次检查。同一轮的焦点事件不必再查。
    const focus = () => { if (Date.now() - lastRead >= 500) refresh(); };
    refreshLive.current = refresh;
    window.addEventListener('focus', focus);
    return () => {
      window.removeEventListener('focus', focus);
      refreshLive.current = null;
      poll.stop();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [desktop, game?.id, game?.platform, game?.executable_path]);

  // 在这一页装星枢插件的结果。
  const said = mods.notice?.about?.key === CORE_KEY ? mods.notice : null;
  useNoticeScope();

  const checking = asked !== null || launch.rechecking;
  const recheck = async () => {
    if (checking) return;
    if (said) mods.clearNotice();
    refreshLive.current?.();
    const files = readFiles();
    setAsked(files);
    await Promise.allSettled([launch.refresh(), files]);
    // 离开旧目录后，旧文件检查不再控制新目录的按钮。
    setAsked(current => current === files ? null : current);
  };
  useWindowReturn(() => {
    void launch.recheck();
    void readFiles();
  }, 5000);

  const current = live && game && live.id === game.id ? live : null;
  const files = inventory && game && inventory.id === game.id ? inventory.value : null;
  const running = Boolean(current?.process?.processIds.length);
  const connected = Boolean(current?.versions.length);

  const checkWords = zh ? ['重新检查', '正在检查…'] : ['Check again', 'Checking…'];
  const checkAgain = (main: boolean) => (
    <button type="button" className={button(main)} aria-disabled={checking || undefined} aria-busy={checking || undefined} onClick={() => void recheck()}>
      <Swap words={checkWords} now={checkWords[checking ? 1 : 0]} />
    </button>
  );
  const pickGame = (words: string) => (main: boolean) => (
    <button type="button" className={button(main)} onClick={() => launch.setLocationOpen(true)}>
      {words}
    </button>
  );
  /** 冲突的是哪些文件，在模组页列出来，由玩家看过再决定要不要备份后安装。 */
  const seeFiles = (main: boolean) => (
    <Link className={button(main)} to="/extensions/launcher" onClick={() => void mods.inspectCore()}>
      {zh ? '检查冲突文件' : 'Check the files'}
    </Link>
  );

  const installed = zh ? '星枢插件已安装到游戏' : 'The XingShu plugin is installed';
  const notInstalled = zh ? '游戏中尚未安装星枢插件' : 'The XingShu plugin is not installed';
  // 装到一半发现有冲突的文件：没装过插件时 blocker 会说；已经装着旧版、只是更新不了的，要自己看提示里有没有列出文件。
  const issue = launch.blocker ?? (said?.files ? conflictIssue(zh) : null);
  const working = mods.installingCore;
  // 当前的游戏版本用不了的模组。只列启用着的，和首页、启动栏一样；都停用着的话不碍事，只在说明里提一句。
  const stopped = mods.items.filter((item) => item.paused);
  const pausedNow = mods.pausedCount > 0;
  const paused = pausedNow ? stopped.filter((item) => item.enabled) : stopped;

  // 处理好一件，它的按钮就没有了。焦点还在那个按钮上的话，放到标题上，读屏会念出现在的情况。
  const title = useRef<HTMLHeadingElement>(null);
  const held = useRef<Element | null>(null);
  useEffect(() => {
    if (!held.current || held.current.isConnected) return;
    held.current = null;
    title.current?.focus({ preventScroll: true });
  });

  /** 星枢插件这一行。有新版本、没装的，按钮就在这里，进度和结果也写在这里。 */
  const pluginCheck = (): Check => {
    // 刚卸载完，留下的也是一条成功的提示，所以还要看它现在是不是真的装着。
    if (said?.kind === 'ok' && !working && !pausedNow && disk?.state === 'installed') return { key: 'plugin', state: 'ok', title: installed, note: said.text, stay: true };
    // 游戏里的插件正连着，说明它在起作用：文件没读成、或者认不出来，都不要紧。
    if (connected && (!disk || launch.diskIssue)) return { key: 'plugin', state: 'ok', title: installed };
    if (!disk) {
      return launch.checkProblem
        ? { key: 'plugin', state: 'warn', title: zh ? '无法确认星枢插件是否已安装' : 'Could not read the XingShu plugin', note: launch.checkProblem, action: checkAgain }
        : { key: 'plugin', state: 'busy', title: zh ? '正在检测星枢插件是否已安装…' : 'Checking the XingShu plugin…' };
    }
    if (disk.state === 'installed') {
      const about = installedNote(disk, launch.installedComponentVersion, zh);
      if (!paused.length) return { key: 'plugin', state: 'ok', title: installed, note: about || undefined };
      const names = paused.map((item) => item.name);
      const notes = [pausedNote(zh, 'release', someNames(names, zh, names.length)), about, pausedOff(stopped.length - paused.length, zh)].filter(Boolean);
      return {
        key: 'plugin',
        state: pausedNow ? 'warn' : 'ok',
        title: pausedNow ? (zh ? `星枢插件已安装，${pausedTitle(names, zh)}` : `The XingShu plugin is installed. ${pausedTitle(names, zh)}`) : installed,
        note: <Sentences texts={notes} zh={zh} />,
        action: pausedNow
          ? (main) => (
              <Link className={button(main)} to="/extensions/launcher" state={{ xsPick: paused[0].key }}>
                {zh ? '前往模组页' : 'Open Mods'}
              </Link>
            )
          : undefined,
      };
    }
    if (issue) {
      const { kind, title, note } = issue;
      return {
        key: 'plugin',
        state: 'warn',
        title,
        note,
        action:
          kind === 'files' || kind === 'conflict'
            ? seeFiles
            : kind === 'channel'
              ? pickGame(zh ? '更改渠道' : 'Change edition')
              : kind === 'resource'
                ? () => !running && <LaunchHere needsPlugin={false} />
                : checkAgain,
      };
    }

    const updating = disk.state === 'updateAvailable';
    const words = updating
      ? zh ? ['立即更新', '更新中'] : ['Upgrade now', 'Updating']
      : zh ? ['立即安装', '安装中'] : ['Install now', 'Installing'];
    const failed = !working && said?.kind === 'error' ? said.text : '';
    const wait = working
      ? ''
      : running
        ? zh ? `退出游戏后即可${updating ? '更新' : '安装'}。` : `Quit the game to ${updating ? 'update' : 'install it'}.`
        : launch.busy
          ? zh ? '正在启动游戏，请稍候。' : 'The game is starting.'
          : mods.pendingKey === CORE_KEY
            ? mods.progress?.detail ?? ''
            : mods.pendingKey
              ? zh ? `正在处理其他模组，完成后即可${updating ? '更新' : '安装'}。` : 'Another mod is being changed. Try again once that finishes.'
              : '';
    const readapt = updating && launch.needsAdapting ? readaptWords(zh) : null;
    // 刚才启动时没装上的，说原因，不再说“启动游戏时会自动安装”。
    const why = launch.skipped ? skippedNote(launch.skipped, zh) : '';
    const about = why
      ? zh ? why : `${why} `
      : readapt
      ? wait ? '' : readapt.note
      : launch.needsAdapting
      ? adaptText(wait ? 'wait' : mods.enabledNeedCore ? 'launch' : 'now', zh)
      : updating
      ? zh
        ? `已安装 ${launch.installedComponentVersion ?? '旧版'}，最新为 ${launch.availableComponentVersion ?? '更新版'}。`
        : `Installed ${launch.installedComponentVersion ?? 'older'}, available ${launch.availableComponentVersion ?? 'newer'}. `
      : zh
        ? `官方模组需要安装星枢插件后才会在游戏中生效。${mods.enabledNeedCore && !wait ? '启动游戏时会自动安装，也可以立即安装。' : ''}`
        : `Official mods need the XingShu plugin. ${mods.enabledNeedCore && !wait ? 'It installs automatically on launch, or you can install it now.' : ''}`;
    const off = working || Boolean(wait);
    return {
      key: 'plugin',
      state: 'warn',
      title: readapt ? readapt.title : updating ? (zh ? '星枢插件有新版本' : 'The XingShu plugin has an update') : notInstalled,
      note: working ? mods.progress?.detail : failed || about + wait,
      action: (main) => (
        <button
          type="button"
          className={`${button(main)} xs-work`}
          aria-disabled={off || undefined}
          aria-busy={working || undefined}
          onClick={() => {
            if (!off) void mods.installCore();
          }}
        >
          <Swap words={words} now={words[working ? 1 : 0]} />
          {working && <WorkBar percent={mods.progress?.percent ?? 0} />}
        </button>
      ),
    };
  };

  /** 其他插件的加载文件：没问过玩家的算问题，玩家说过保留的只说一声。 */
  const loaderCheck = (): Check => {
    const active = mods.loaders?.active ?? [];
    const aside = mods.loaders?.aside ?? [];
    const moved = mods.notice?.start === 'loaders' ? mods.notice : null;
    const failed = moved?.kind === 'error' ? moved.text : '';
    const locked = running || Boolean(mods.pendingKey) || launch.busy;
    const move = (words: string, list: Loader[], restore: boolean) => (
      <button
        type="button"
        className="xs-btn xs-btn--quiet xs-btn--sm"
        aria-disabled={locked || undefined}
        title={running ? (zh ? '请先退出游戏。' : 'Quit the game first.') : undefined}
        onClick={() => !locked && void mods.moveLoaders(list, restore)}
      >
        {words}
      </button>
    );
    if (!active.length && aside.length) {
      return {
        key: 'loader',
        state: 'ok',
        title: zh ? '已停用其他插件' : 'Other plugins are off',
        note: failed || (zh ? `文件是 ${fileNames(aside, true)}，需要时可以恢复。` : `The file is ${fileNames(aside, false)}. You can put it back.`),
        side: move(zh ? '恢复' : 'Put back', aside, true),
      };
    }
    if (!active.length) return { key: 'loader', state: 'ok', title: zh ? '未发现其他插件加载器' : 'No other plugin loader found' };
    const names = fileNames(active, zh);
    if (!mods.loadersToAsk.length) {
      return { key: 'loader', state: 'idle', title: zh ? '游戏还会加载其他插件' : 'Another plugin loads with the game', note: failed || (zh ? `已选择保留 ${names}。` : `You chose to keep ${names}.`), side: move(zh ? '停用' : 'Turn off', active, false) };
    }
    return {
      key: 'loader',
      state: 'warn',
      title: zh ? '游戏还会加载其他插件' : 'Another plugin loads with the game',
      note: failed || (zh ? `文件是 ${names}。与星枢同时使用，可能导致功能重复或闪退。` : `The file is ${names}. Using it with XingShu can double up features or crash the game.`),
      action: (main) => {
        return (
          <button
            type="button"
            className={button(main)}
            aria-disabled={locked || undefined}
            title={running ? (zh ? '请先退出游戏。' : 'Quit the game first.') : undefined}
            onClick={() => !locked && void mods.moveLoaders(mods.loadersToAsk, false)}
          >
            {zh ? '停用' : 'Turn off'}
          </button>
        );
      },
    };
  };

  const checks: Check[] = [];
  const startFailed = Boolean(launch.activeError) && launch.activeError !== launch.checkProblem;
  // 开着星枢时游戏被移走了：各处读出来的都是同一句，合成一行说，后面几件也都无从检查。
  const missing = errorText({ code: 'GAME_NOT_FOUND' }, zh);
  const gone = Boolean(game) && [launch.activeError, inventoryError, current?.error].some((text) => text?.includes(missing));
  // 又回来了（比如重新接上硬盘）：每 3 秒看一次的那边已经找得到，就把没读成的游戏文件也重读一遍。
  const back = Boolean(current && !current.error.includes(missing)) && inventoryError.includes(missing);
  useEffect(() => {
    if (back) void readFiles();
  }, [back, readFiles]);

  if (!game) {
    checks.push({ key: 'game', state: target.busy ? 'busy' : 'warn', title: target.busy ? (zh ? '正在检测游戏位置…' : 'Looking for the game…') : zh ? '尚未找到游戏' : 'The game was not found' });
  } else if (gone) {
    checks.push({ key: 'game', state: 'warn', title: zh ? '游戏不在原来的位置' : 'The game is not where it was', note: missing, action: pickGame(zh ? '选择游戏位置' : 'Pick the game folder') });
  } else {
    checks.push({ key: 'game', state: 'ok', title: zh ? `已找到游戏，${launch.channelShort}` : `Game found, ${launch.channelShort}`, note: game.install_path });

    // 主页的“检查或启动时出现问题”会把人带到这里来。检查没成功的原因，插件那一行已经写着。
    if (launch.activeError && (disk || startFailed)) {
      checks.push({
        key: 'launch',
        state: 'warn',
        title: zh ? '检查或启动时出现问题' : 'Checking or launching failed',
        note: launch.activeError,
        // 没启动成的，再启动一次才知道好没好。只能从官方启动器启动的版本除外。
        // 缺游戏资源时，插件那一行也请玩家启动游戏，按钮放在那里，这一行只说原因。
        action:
          !startFailed || running || launch.blocker?.officialOnly
            ? checkAgain
            : issue?.kind === 'resource'
              ? undefined
              : () => <LaunchHere needsPlugin={false} />,
      });
    }

    checks.push(pluginCheck());

    if (!current) {
      checks.push({ key: 'process', state: 'busy', title: zh ? '正在检测游戏是否在运行…' : 'Checking whether the game is running…' });
    } else if (!current.process) {
      checks.push({ key: 'process', state: 'warn', title: zh ? '无法确认游戏是否在运行' : 'Could not tell whether the game is running', note: current.error });
    } else if (running) {
      const { processIds } = current.process;
      checks.push({
        key: 'process',
        state: 'ok',
        title: zh ? '游戏正在运行' : 'The game is running',
        note: processIds.length > 1 ? (zh ? `同时运行着 ${processIds.length} 个` : `${processIds.length} copies at once`) : undefined,
        hint: zh ? `进程号 ${processIds.join('、')}` : `Process ${processIds.join(', ')}`,
      });
      // 插件没装上就连不上，这是同一件事，前面已经算过一处，这里只说明原因。
      const blocked = launch.blocker?.title ?? (disk?.state === 'installable' ? notInstalled : '');
      const versions = current.versions;
      checks.push(
        connected
          ? {
              key: 'link',
              state: 'ok',
              title: zh ? '星枢已连接游戏' : 'XingShu is connected to the game',
              note: !versions.some(Boolean)
                ? zh ? '游戏内的星枢插件版本未知' : 'In-game XingShu version unknown'
                : zh
                  ? `游戏内的星枢插件版本 ${versions.map((version) => version || '未知').join('、')}`
                  : `In-game XingShu ${versions.map((version) => version || 'unknown').join(', ')}`,
            }
          : launch.busy
            ? { key: 'link', state: 'busy', title: zh ? '正在等待游戏连接星枢…' : 'Waiting for the game to connect…' }
            : {
                key: 'link',
                state: blocked ? 'idle' : 'warn',
                title: zh ? '游戏正在运行，但星枢尚未连接' : 'The game is running but XingShu is not connected',
                note: !blocked
                  ? zh
                    ? '刚启动时需等待十几秒。如果始终无法连接，请退出游戏，再从星枢启动。'
                    : 'Give it ten seconds or so after launch. If it never connects, close the game and launch it from XingShu.'
                  : adaptFailed(disk) && !disk?.gameBehind
                    ? zh ? '星枢插件更新后才能连接。' : 'XingShu can connect once its plugin is updated.'
                  : launch.diskIssue?.kind === 'files'
                    ? zh
                      ? `刚启动时需等待十几秒。如果始终无法连接，请先处理“${blocked}”。`
                      : `Give it ten seconds or so after launch. If it never connects, deal with “${blocked}” first.`
                    : zh
                      ? `星枢要通过星枢插件连接游戏，请先处理“${blocked}”。`
                      : `XingShu connects through its plugin in the game. Deal with “${blocked}” first.`,
              },
      );
    } else {
      checks.push({
        key: 'process',
        state: 'idle',
        title: zh ? '游戏未运行' : 'The game is not running',
        note: zh ? '游戏运行时，这里会继续检查星枢是否已连接。' : 'While the game runs, this also checks whether XingShu is connected.',
      });
    }

    if (current?.process) {
      const withPlugin = launch.hasPlugin || connected;
      checks.push(
        current.process.bepInExFilesDetected
          ? {
              key: 'loader',
              state: 'warn',
              title: zh ? '游戏中还安装了 BepInEx' : 'BepInEx is also installed in the game',
              // 安装助手把它当成冲突：不移走就不给安装或更新星枢插件。
              note: withPlugin
                ? zh
                  ? '它和星枢都会在游戏启动时加载，同时使用可能导致游戏闪退。更新星枢插件前，也需要先备份并移走它。'
                  : 'Both load when the game starts, and using them together can crash it. It also has to be backed up and moved away before the XingShu plugin is updated.'
                : zh
                  ? '安装星枢插件前，需要先备份并移走它。'
                  : 'It has to be backed up and moved away before the XingShu plugin can be installed.',
              // 插件那一行已经给了去看冲突文件的按钮时，这里不再放一个。
              action: issue ? undefined : seeFiles,
            }
          : loaderCheck(),
      );
    }

    for (const raw of fileWarnings(files?.warnings ?? [], connected ? null : issue?.kind)) {
      // 后端写的是“现象。怎么处理。”连在一起，拆成一行标题、一行说明。系统错误的编号对玩家没有用。
      const text = raw.replace(/\s*\(os error \d+\)/g, '');
      const end = text.indexOf('。') + 1;
      const conflict = text.includes('同定位冲突插件文件');
      checks.push(
        conflict
          ? { key: text, state: 'warn', ...conflictWords(text, zh), action: seeFiles }
          : { key: text, state: 'warn', title: end ? text.slice(0, end - 1) : text, note: end ? text.slice(end) : undefined },
      );
    }
    if (inventoryError) checks.push({ key: 'files', state: 'warn', title: zh ? '未能读取游戏文件' : 'The game files could not be read', note: inventoryError, action: checkAgain });
  }

  const todo = checks.filter((check) => check.state === 'warn' || check.stay);
  const always = checks.filter((check) => ALWAYS.has(check.key));
  const problems = todo.filter((check) => check.state === 'warn').length;
  const lost = desktop && !game && !target.busy;
  const settled = desktop && Boolean(game) && problems === 0 && !checks.some((check) => check.state === 'busy');

  const headline = !desktop
    ? zh ? '检查问题要在电脑上的星枢里进行。' : 'Diagnostics run in the desktop app.'
    : lost
      ? zh ? '先告诉星枢游戏装在哪。' : 'First, tell XingShu where the game is.'
      : problems > 0
        ? zh ? `有 ${problems} 处需要你看一下。` : `${problems} thing${problems > 1 ? 's need' : ' needs'} your attention.`
        : launch.busy
          ? zh ? '正在启动游戏，请稍候。' : 'The game is starting.'
          : !settled
            ? zh ? '正在检查…' : 'Checking…'
            : connected
              ? zh ? '都正常，星枢已连接游戏。' : 'All good, and XingShu is connected to the game.'
              : zh ? '都正常，没发现问题。' : 'All good. Nothing to fix.';

  const lead = lost
    ? launch.activeError || (zh ? '选择渠道和游戏位置后，即可检查星枢插件是否已安装、是否已连接游戏。' : 'Pick your edition and game folder. XingShu can then check its plugin and the connection.')
    : problems > 0
      ? startFailed && problems === 1
        ? zh ? '处理后，再次启动游戏即可。' : 'Sort that out, then launch the game again.'
        : pausedNow && disk?.state === 'installed' && problems === 1
          ? zh ? '其他模组不受影响，可以照常启动游戏。' : 'Your other mods are not affected, and the game launches as usual.'
        : zh ? '处理完后，这里会自动重新检查。' : 'Everything is checked again once that is done.'
      : launch.busy
        ? zh ? '游戏运行后，这里会检查星枢是否已连接。' : 'Once it runs, this checks whether XingShu is connected.'
        : settled
          ? zh
            ? `如果模组仍未生效，请在模组页确认它已启用，再${running ? '重新' : ''}启动游戏。`
            : `If a mod still does not work, make sure it is on in Mods, then ${running ? 're' : ''}launch the game.`
          : '';

  const first = todo.find((check) => check.action)?.key;

  return (
    <div className="xs-page xs-exam" onFocus={(event) => (held.current = event.target)} onBlur={() => (held.current = null)}>
      <div className="xs-exam-main">
        <header className="xs-look-head">
          <h1 className="xs-h-page" ref={title} tabIndex={-1}>
            {headline}
          </h1>
          {lead && <p className="xs-muted">{lead}</p>}
          {lost && <div className="xs-look-actions">{pickGame(zh ? '选择游戏位置' : 'Pick the game folder')(true)}</div>}
        </header>

        {todo.length > 0 && !lost && (
          <ul className="xs-exam-todo xs-checks" aria-label={zh ? '需要处理的' : 'Needs attention'}>
            {todo.map((check) => (
              <li className="xs-row" key={check.key} title={check.hint}>
                <CheckMark state={check.state} />
                <div>
                  <h2>{check.title}</h2>
                  {check.note && <p aria-live={check.key === 'plugin' || check.key === 'loader' ? 'polite' : undefined}>{check.note}</p>}
                  {check.action?.(check.key === first)}
                </div>
              </li>
            ))}
          </ul>
        )}

        {(settled || launch.busy) && problems === 0 && (
          <div className="xs-exam-next">
            {!running && <LaunchHere />}
            <Link className={running ? 'xs-btn xs-btn--primary' : 'xs-btn xs-btn--quiet'} to="/extensions/launcher">
              {zh ? '前往模组页' : 'Open Mods'}
            </Link>
          </div>
        )}

        {desktop && <HelpBlock zh={zh} installationId={game?.id} />}

        {desktop && !lost && (
          <footer className="xs-exam-foot">
            <p className="xs-muted">
              {zh ? '如需撤销出错的安装，可查看' : 'Need to undo an install? See '}
              <Link className="xs-link xs-inline-link" to="/maintenance/transactions">
                {zh ? '安装记录' : 'install history'}
              </Link>
              {zh ? '。' : '.'}
            </p>
            <Sources zh={zh} />
          </footer>
        )}
      </div>

      {/* 游戏不在原来的位置时，后面几件都无从查起，左边那一行就是全部。 */}
      {desktop && !lost && !gone && (
        <section className="xs-upkeep-card xs-exam-list" aria-labelledby="xs-exam-list">
          <div className="xs-upkeep-bar">
            <h2 className="xs-h-section" id="xs-exam-list">
              {zh ? '检查结果' : 'Results'}
            </h2>
            {checkAgain(false)}
          </div>
          <ul className="xs-checks">
            {always.map((check) => (
              <li className="xs-row" key={check.key} title={check.hint}>
                <CheckMark state={check.state} />
                <div>
                  <strong>{check.title}</strong>
                  {/* 要处理的，说明和办法在左边，不写两遍。 */}
                  {check.note && !todo.includes(check) && <span aria-live={check.side ? 'polite' : undefined}>{check.note}</span>}
                </div>
                {check.side}
                {check.key === 'game' && check.state === 'ok' && (
                  <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => launch.setLocationOpen(true)}>
                    {zh ? '更改游戏位置' : 'Change folder'}
                  </button>
                )}
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  );
}

/** 后端说的“同定位冲突插件文件（A、B）”和别处说的冲突是一回事，换成同样的说法，留下是哪些文件（只留文件名，别的说法不照抄）。 */
function conflictWords(text: string, zh: boolean) {
  const files = (/（(.+)）/.exec(text)?.[1] ?? '').split('、').filter((name) => /^[\w./-]+$/.test(name));
  const names = files.join(zh ? '、' : ', ');
  const { title, note } = conflictIssue(zh);
  return { title: names ? (zh ? `${title}（${names}）` : `${title} (${names})`) : title, note };
}

/** 两个数据来源和它们的状态，后端只有英文。 */
const SOURCE_NAMES: Record<string, [string, string]> = {
  ImportedDataProvider: ['从文件导入的玩家资料', 'Player data imported from a file'],
  XingShuSpectatorProvider: ['观战连接', 'Spectator connection'],
};
const SOURCE_STATES: Record<string, string> = {
  'Imported data cache populated': '已导入',
  'Imported data cache empty (ready for file import)': '尚未导入',
  Disconnected: '未连接',
  Connecting: '正在连接',
  Idle: '已连接，没有在观战',
  Spectating: '正在观战',
  Reconnecting: '正在重新连接',
  Failed: '连接失败',
  'Probe failed': '检测失败',
};

function sourceState(message: string, zh: boolean): string {
  const state = /^Spectator State: (\w+)/.exec(message)?.[1] ?? message;
  return zh ? SOURCE_STATES[state] ?? message : state;
}

/** 数据来源的探测结果：只在排查时才用得到，所以收在折叠里，展开才去探测。 */
function Sources({ zh }: { zh: boolean }) {
  const [open, setOpen] = useState(false);
  const [rows, setRows] = useState<Array<[ProviderMetadata, ProbeResult]> | null>(null);
  const [failure, setFailure] = useState('');
  const [busy, setBusy] = useState(false);

  const probe = useCallback(() => {
    setBusy(true);
    setFailure('');
    api
      .probeProviders()
      .then((found) => setRows(found ?? []))
      .catch((error) => setFailure(errorText(error, zh)))
      .finally(() => setBusy(false));
  }, [zh]);

  useEffect(() => {
    if (open && rows === null && !busy && !failure) probe();
  }, [open, rows, busy, failure, probe]);

  const words = zh ? ['重新检测', '正在检测…'] : ['Probe again', 'Probing…'];
  return (
    <details className="xs-fold" onToggle={(event) => setOpen(event.currentTarget.open)}>
      <summary>{zh ? '查看数据来源的状态' : 'See the state of the data sources'}</summary>
      <div className="xs-exam-sources">
        {failure ? (
          <p className="xs-said" role="alert">
            <span className="xs-preset-mark" aria-hidden="true" />
            <span>{zh ? `未能检测数据来源：${failure}` : `The data sources could not be probed: ${failure}`}</span>
          </p>
        ) : rows === null ? (
          <p>{zh ? '正在逐个检测…' : 'Probing…'}</p>
        ) : rows.length === 0 ? (
          <p>{zh ? '未读取到任何数据来源。' : 'No data sources were found.'}</p>
        ) : (
          <dl>
            {rows.map(([meta, result]) => (
              <div key={meta.id}>
                <dt>{SOURCE_NAMES[meta.id]?.[zh ? 0 : 1] ?? meta.name}</dt>
                <dd>{sourceState(result.status_message, zh)}</dd>
              </div>
            ))}
          </dl>
        )}
        <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={busy || undefined} aria-busy={busy || undefined} onClick={() => !busy && probe()}>
          <Swap words={words} now={words[busy ? 1 : 0]} />
        </button>
      </div>
    </details>
  );
}
