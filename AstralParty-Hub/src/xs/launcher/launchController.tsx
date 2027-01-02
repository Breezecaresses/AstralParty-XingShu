import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { useTranslation } from '../../i18n';
import { readNativeIdentity } from '../../shared/nativeCloudIdentity';
import { nativeLoginIssue } from '../../shared/profileLibrary';
import { profileRequests } from '../../shared/profileRequests';
import { isTauriRuntime } from '../../shared/runtime';
import { sameSnapshot, serialRefresh, sharedCheck } from '../../shared/serialRefresh';
import { errorText, isCoreConflict, isGameGone, locationError, saysGameGone } from './errorText';
import { adaptReady, bytesDone, conflictIssue, installStep, missedUpdate, pausedUntil, pluginIssue as explainPluginIssue, skippedDisk, skippedStays, skippedTitle } from './pluginIssue';
import { warmHotHeroes } from './useHomeStats';
import { useWindowReturn } from './useWindowReturn';
import type { GameLaunchResult } from '../../shared/types';
import { extensionChannels, useExtensionTarget } from '../../pages/extensions/extensionTarget';
import {
  LAUNCH_TIPS_EN,
  LAUNCH_TIPS_ZH,
  type LaunchPhase,
  type ConflictInspectReport,
  type LauncherDiskState,
  type LauncherSession,
  type SkippedInstall,
  launchPhaseProgress,
  launcherAction,
  shortFolderName,
} from '../../pages/launcher/launcherModel';

/**
 * 启动游戏这件事的全部状态和动作。
 *
 * 以前它们写在主页组件里；现在启动栏固定在窗口底部、多个页面共用，
 * 所以挪到外壳这一层，主页和启动栏读的是同一份。检查、安装、启动、
 * 等待连接的顺序和调用的后端接口都没有变。
 */

export type GameAccount = { uid: string; nick?: string };
export type NodeState = 'ok' | 'info' | 'warn' | 'idle';

export interface ComponentProgress {
  channel: string;
  stage: string;
  downloadedBytes: number;
  totalBytes: number;
  percent: number;
  detail: string;
}

export interface PipelineNode {
  key: 'account' | 'directory' | 'component' | 'bridge';
  label: string;
  value: string;
  detail: string;
  state: NodeState;
}

const DISK_CACHE_TTL_MS = 30_000;
const SESSION_INTERVAL_MS = 5_000;
const STARTUP_FAST_POLL_MS = 60_000;
const cachedDiskByInstallId = new Map<string, { value: LauncherDiskState; at: number }>();

const channelShortNames: Record<string, string> = {
  STEAM_CN: 'Steam CN',
  STEAM_GLOBAL: 'Steam Global',
  TAPTAP: 'TapTap',
  BILIBILI: 'Bilibili',
  WEGAME: 'WeGame',
};

export function channelLabel(id: string, zh: boolean): string {
  if (!zh) return channelShortNames[id] ?? 'Astral Party';
  const name = extensionChannels.find(([channelId]) => channelId === id)?.[1] ?? '吉星派对';
  return name.replace(' Windows', '').replace('哔哩哔哩', 'B 站');
}

const stripComponentPrefix = (version?: string) => version?.replace(/^1\.0\.0-game-ui-/, '');

function useLaunchState(active: boolean) {
  const zh = useTranslation().locale === 'zh-CN';
  const target = useExtensionTarget();
  const installationId = target.selected?.id ?? '';

  const [diskRead, setDiskRead] = useState<{ id: string; value: LauncherDiskState } | undefined>(() => {
    if (!installationId) return undefined;
    const hit = cachedDiskByInstallId.get(installationId);
    return hit ? { id: installationId, value: hit.value } : undefined;
  });
  // 运行状态决定点击是启动还是收起窗口。切回旧目录也要等这次的进程检查。
  const [sessionRead, setSessionRead] = useState<{ id: string; value?: LauncherSession; error: string }>();
  const sessionAt = useRef<number | null>(null);
  const disk = diskRead?.id === installationId ? diskRead.value : undefined;
  const observation = sessionRead?.id === installationId ? sessionRead : undefined;
  const session = observation?.value;
  const [account, setAccount] = useState<GameAccount | null>();
  const [accountError, setAccountError] = useState(false);
  const [phase, setPhase] = useState<LaunchPhase>('idle');
  const phaseRef = useRef<LaunchPhase>('idle');
  phaseRef.current = phase;
  const [componentProgress, setComponentProgress] = useState<ComponentProgress | null>(null);
  const [locationOpen, setLocationOpen] = useState(false);
  const [tipIndex, setTipIndex] = useState(0);
  /** 文件与进程独立检查，一边恢复不能清掉另一边的问题。 */
  const [diskProblem, setDiskProblem] = useState('');
  const checkProblem = diskProblem || observation?.error || '';
  /** 上一次启动没有成功。再次启动、点“重新检查”之后不再提。 */
  const [launchProblem, setLaunchProblem] = useState('');
  /** 在哪个游戏位置查出过和星枢插件冲突的文件。检查插件状态时看不出冲突，所以单独记着，装上插件或者查过没有了才清掉。 */
  const [conflictAt, setConflictAt] = useState('');
  /** 在哪个游戏位置，上一次从这里启动时插件没装上，以及原因。再次启动、装过插件、换了位置才清掉。 */
  const [skippedAt, setSkippedAt] = useState<(SkippedInstall & { id: string }) | null>(null);
  /** 在哪个游戏位置，上一次从这里启动是要带上星枢插件的。 */
  const [pluginWantedAt, setPluginWantedAt] = useState('');
  const [busy, setBusy] = useState(false);
  const [refreshes, setRefreshes] = useState(0);
  const [checkingFiles, setRechecking] = useState(false);
  // 进程检查已失败时，按钮和启动队列立即按检查失败处理，不能等慢文件检查后再启动。
  const rechecking = checkingFiles && !observation?.error;
  const scanOrigin = useRef<number | null>(null);
  const pendingScan = useRef<Promise<void> | null>(null);
  const sessionPoll = useRef<ReturnType<typeof serialRefresh> | null>(null);
  const launching = useRef(false);
  const waitingForPlugin = useRef<'starting' | 'running' | null>(null);
  const fastStartupUntil = useRef(0);
  /** 在哪个游戏位置看到过游戏在运行、还没看到它退出。 */
  const ranAt = useRef('');
  const mounted = useRef(true);
  const here = useRef(installationId);
  const targetRevision = useRef(0);
  here.current = installationId;
  const [disks] = useState(() => sharedCheck((id, forceRefresh) =>
    invoke<LauncherDiskState>('launcher_check', { installationId: id, forceRefresh })));
  const [conflicts] = useState(() => sharedCheck((id) =>
    invoke<ConflictInspectReport>('launcher_inspect_conflicts', { installationId: id })));

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  const accountReads = useRef(0);
  const readAccount = (refresh = false) => {
    const mine = ++accountReads.current;
    const latest = () => mounted.current && mine === accountReads.current;
    readNativeIdentity(undefined, refresh).then(
      (next) => {
        if (!latest()) return;
        setAccount(next);
        setAccountError(false);
      },
      () => {
        if (!latest()) return;
        // 只是这一次没读成，登录还在：照旧显示原来的账号。
        const uid = profileRequests.cloudOwner;
        setAccount((current) => (uid ? (current?.uid === uid ? current : { uid }) : null));
        setAccountError(!uid);
      },
    );
  };
  useEffect(() => {
    readAccount(refreshes > 0);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [refreshes]);

  // 在“游戏账号”页登录、退出或换了账号，这里跟着变，不用等下一次检查。
  useEffect(() => {
    const offOwner = profileRequests.subscribeOwner(() => {
      const uid = profileRequests.cloudOwner;
      setAccount((current) => (uid ? (current?.uid === uid ? current : { uid }) : null));
      // 登录过期、被拒绝时，要请玩家去看登录状态；自己退出的不用。
      setAccountError(!uid && Boolean(nativeLoginIssue()));
    });
    // 登录、退出星枢账号时，游戏账号也会先被清空，其实还登录着，要再读一次才知道。只在这时重读：
    // 登录被拒绝也会清空，那时再读只会又被拒绝，没完没了。
    const offSession = profileRequests.subscribePrivate((change) => {
      if (change !== 'session') return;
      accountReads.current++; // 正在读的那次会被取消，不算数
      setAccount(undefined);
      setAccountError(false);
      // 等这一轮清理做完再读，否则刚发出去的请求会被一起取消；清理时已经换上了新账号的，不用再读。
      queueMicrotask(() => {
        if (!profileRequests.cloudOwner) readAccount();
      });
    });
    return () => {
      offOwner();
      offSession();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const clearConflict = (id: string) => setConflictAt((at) => (at === id ? '' : at));
  const showSession = (id: string, value: LauncherSession | undefined, error = '') => {
    sessionAt.current = value ? Date.now() : null;
    setSessionRead((previous) => {
      if (!value && !error) return undefined;
      return previous?.id === id && previous.error === error && sameSnapshot(previous.value, value) ? previous : { id, value, error };
    });
  };
  const noteLiveSession = (id: string, value: LauncherSession) => {
    if (value.running) ranAt.current = id;
    // 启动较慢时可能还看不到进程。只有本次亲眼看到过运行，之后才把未运行视为退出。
    if (value.runtimeVersion || (!value.running && waitingForPlugin.current === 'running')) {
      waitingForPlugin.current = null;
    } else if (value.running && waitingForPlugin.current === 'starting') {
      // 首次看到进程才开始等插件，迟启动也有完整的一分钟，后续运行快照不续期。
      waitingForPlugin.current = 'running';
      fastStartupUntil.current = Date.now() + STARTUP_FAST_POLL_MS;
    }
    showSession(id, value);
  };
  const showDisk = (id: string, value: LauncherDiskState) => {
    setDiskRead((previous) => previous?.id === id && sameSnapshot(previous.value, value) ? previous : { id, value });
  };
  const noteDisk = (id: string, value: LauncherDiskState) => {
    cachedDiskByInstallId.set(id, { value, at: Date.now() });
    if (!mounted.current || here.current !== id) return;
    showDisk(id, value);
    setDiskProblem('');
    if (value.state === 'installed') clearConflict(id);
  };
  // beforeLaunch：后端先问一次官方服务器有没有新的游戏文件，等到回答再给结果。平时的检查不等，见 xingshu:game-release-changed。
  const readDisk = (id: string, forceRefresh = false, launch?: 'directSteam' | 'beforeLaunch' | 'full') => {
    const local = (launch === 'directSteam' || launch === 'beforeLaunch') && !disks.pendingFor(id);
    const request = disks.read(id, forceRefresh, local
      ? () => invoke<LauncherDiskState>('launcher_check', { installationId: id, ...(launch === 'beforeLaunch' ? { beforeLaunch: true } : { launchOnly: true }) })
      : undefined);
    // 请求结束到调用方写入状态之间也可能已经换了目录、装了插件或开始强制刷新。
    const follow = launch ? disks.follow(request) : undefined;
    const current = () => (follow ? follow.current() : disks.current(request)) && mounted.current && here.current === id;
    const value = (follow?.value ?? request).then(
      (result) => {
        if (result && !local && current() && disks.current(request)) noteDisk(id, result);
        return result;
      },
      (error) => {
        if (current()) throw error;
        return undefined;
      },
    );
    return { current, value, get local() { return local && disks.current(request); } };
  };
  // 目录还在扫描，或已排好下一轮强制检查时，上一轮的结束不能解锁按钮。
  const finishRecheck = () => {
    if (!pendingScan.current && scanOrigin.current === null) setRechecking(false);
  };
  // 插件文件已经换过，旧检查的成功和失败都不能再影响新状态。
  const invalidatePlugin = (id: string) => {
    cachedDiskByInstallId.delete(id);
    if (!mounted.current || here.current !== id) return false;
    disks.invalidate();
    conflicts.invalidate();
    finishRecheck();
    setLaunchProblem('');
    setPluginWantedAt('');
    return true;
  };
  /** 刚装上或卸掉插件：后端会把新的状态一起带回来，直接用，页面不用等整套检查再跑一遍才改口。 */
  const notePluginChange = (value: LauncherDiskState) => {
    if (!invalidatePlugin(installationId)) return;
    setSkippedAt(null);
    noteDisk(installationId, value);
    clearConflict(installationId);
  };
  /** 查出了冲突的文件，或者查过确实没有。 */
  const noteConflict = (found: boolean) => (found ? setConflictAt(installationId) : clearConflict(installationId));
  /** 查出过冲突的，重新检查时顺便看文件还在不在：玩家可能已经自己挪走了。没查成就保持原样。 */
  const recheckConflict = async (id: string) => {
    if (!id || id !== conflictAt || launching.current) return;
    const request = conflicts.read(id);
    const report = await request.catch(() => undefined);
    if (report && !report.hasConflicts && conflicts.current(request) && mounted.current && !launching.current) clearConflict(id);
  };

  // 换了游戏位置，上一处的结果就不算数了。
  useEffect(() => {
    sessionAt.current = null;
    setSessionRead(undefined);
    setDiskProblem('');
    setLaunchProblem('');
    setSkippedAt(null);
    setPhase('idle');
    waitingForPlugin.current = null;
    return () => {
      targetRevision.current++;
      disks.invalidate();
      conflicts.invalidate();
    };
  }, [installationId, disks, conflicts]);

  useEffect(() => {
    // 扫描未找到目录时也要消费本轮请求，不能留给以后手动添加的目录。
    const origin = scanOrigin.current;
    scanOrigin.current = null;
    if (!installationId) {
      if (origin !== null || !pendingScan.current) setRechecking(false);
      return;
    }
    const forceRefresh = origin !== null;
    // 新目录自己的轮询会立刻查进程，只有原地刷新需要主动唤醒。
    if (origin === targetRevision.current) sessionPoll.current?.refresh();
    const cachedDisk = cachedDiskByInstallId.get(installationId);
    if (cachedDisk) {
      showDisk(installationId, cachedDisk.value);
    }
    if (!forceRefresh && cachedDisk && Date.now() - cachedDisk.at < DISK_CACHE_TTL_MS) {
      finishRecheck();
      return;
    }
    // 目录已发布，扫描 Promise 还没结算，随后的强制检查就够了。扫描中手动切服仍立即检查。
    if (!forceRefresh && pendingScan.current && !target.busy) return;
    let alive = true;
    const check = readDisk(installationId, forceRefresh);
    void Promise.all([
      check.value.catch((error) => {
        if (!alive || !check.current()) return;
        // 之前读到的也不留，否则下次重新检查会先闪一下旧状态。
        cachedDiskByInstallId.delete(installationId);
        setDiskRead(undefined);
        setDiskProblem(errorText(error, zh));
      }),
      recheckConflict(installationId),
    ]).finally(() => {
      if (alive) finishRecheck();
    });
    return () => {
      alive = false;
    };
    // 只在换了位置、点了重新检查时做；换语言不用重查。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [installationId, refreshes]);

  // 悄悄重看一遍“星枢插件装没装、是哪个版本”：没读成就保持原样，不打断正在进行的启动。
  // 撤销了一次安装、或者用户离开窗口又回来之后用它，免得页面还说着旧状态。
  // changed：刚动过插件，在那之前发出去的检查读到的都是旧的，不算数。
  const recheck = async (changed = false) => {
    // 异步安装完成时可能已经切到了另一个目录，只有原目录的缓存需要失效。
    const id = changed ? installationId : here.current;
    if (changed && !invalidatePlugin(id)) return;
    if (id && (changed || !launching.current)) await readDisk(id).value.catch(() => undefined);
  };
  useWindowReturn(() => {
    void recheck();
    void recheckConflict(here.current);
  }, 10_000);

  // 只在要说“游戏在不在运行”的页面才轮询，别的页面不打扰后端。
  const [watchers, setWatchers] = useState(0);
  const watch = useCallback(() => {
    setWatchers((count) => count + 1);
    return () => setWatchers((count) => count - 1);
  }, []);
  /** 现在就问一次游戏在不在运行。别的页面平时不看，留着的可能还是上次的。 */
  const confirmSession = async () => {
    const id = here.current;
    if (!id || launching.current) return;
    const value = await invoke<LauncherSession>('launcher_session', { installationId: id }).catch(() => undefined);
    if (value && mounted.current && here.current === id && !launching.current) noteLiveSession(id, value);
  };
  // 启动中的连接检查由 launch 单独负责，不另开一条轮询。
  const polling = !busy && (active || watchers > 0);
  const confirmedLaunch = useRef<{ id: string; at: number } | null>(null);
  useEffect(() => {
    const confirmed = confirmedLaunch.current;
    confirmedLaunch.current = null;
    if (!installationId || !polling) return;
    // 短暂切窗保留状态。久停后即使前一轮还在读，也不能让过期状态决定点击行为。
    const page = typeof document === 'undefined' ? undefined : document;
    const expireSession = () => {
      if (page?.hidden || sessionAt.current === null || here.current !== installationId || launching.current) return;
      const age = Date.now() - sessionAt.current;
      if (age < 0 || age >= 2 * SESSION_INTERVAL_MS) showSession(installationId, undefined);
    };
    expireSession();
    page?.addEventListener('visibilitychange', expireSession);
    // 在别的页面看到过游戏不见了，回到这里时已经接回来了，也要再看一遍。
    let gone = saysGameGone(checkProblem);
    const interval = () => {
      // Steam 的渠道选择也可能被取消。久等不到进程就回到平时的频率，真正启动后再加快。
      const fast = waitingForPlugin.current && Date.now() < fastStartupUntil.current;
      return phaseRef.current === 'waiting' && fast ? 2000 : SESSION_INTERVAL_MS;
    };
    // 启动刚确认过同一游戏进程，就从那次接着计时。主动检查、回前台仍立即读。
    const age = confirmed?.id === installationId ? Date.now() - confirmed.at : -1;
    const initialDelay = age >= 0 ? Math.max(0, interval() - age) : 0;
    const poll = serialRefresh(async (current) => {
      let missing = false;
      let problem = '';
      const result = await invoke<LauncherSession>('launcher_session', { installationId }).catch((error) => {
        missing = isGameGone(error);
        problem = errorText(error, zh);
        return undefined;
      });
      if (!current() || launching.current || here.current !== installationId) return;
      // 开着星枢时游戏被移走或卸载了，要说出来，不能一直写“正在检查”；又回来了（比如重新接上硬盘）就再看一遍。
      if (missing) setDiskProblem(previous => previous || problem);
      else if (result) {
        // 游戏运行时可能更新过自己的文件，退出后重看一遍插件还在不在、要不要重新适配。
        const quit = !result.running && ranAt.current === installationId;
        if (quit) {
          ranAt.current = '';
          setPluginWantedAt('');
        }
        if (gone || quit) void recheck();
      }
      // 游戏不在时点过启动，留下的也是这一句，找得到了就不作数。别的没启动成的原因照旧留着。
      if (result) setLaunchProblem((said) => (saysGameGone(said) ? '' : said));
      gone = missing || (gone && !result);
      if (result) noteLiveSession(installationId, result);
      else showSession(installationId, undefined, problem || (zh ? '无法确认游戏是否在运行' : 'Could not tell whether the game is running'));
      // 游戏已经开起来了，刚才没启动成功就不用再提。
      if (result?.running) setLaunchProblem('');
      if (result?.runtimeVersion) setPhase((previous) => (previous === 'waiting' ? 'connected' : previous));
    }, interval, undefined, initialDelay);
    sessionPoll.current = poll;
    return () => {
      page?.removeEventListener('visibilitychange', expireSession);
      poll.stop();
      sessionPoll.current = null;
    };
  }, [installationId, polling, busy]);

  useEffect(() => {
    if (!busy) setComponentProgress(null);
  }, [busy]);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    let alive = true;
    let unlisten: (() => void) | undefined;
    void listen<ComponentProgress>('xingshu:component-install-progress', ({ payload }) => {
      if (!alive || !payload) return;
      setComponentProgress(payload);
    }).then((fn) => {
      if (!alive) fn();
      else unlisten = fn;
    });
    return () => {
      alive = false;
      if (unlisten) unlisten();
    };
  }, []);

  // 检查时后端另外去问官方服务器，页面不等它。问出来和刚才显示的不一样，才重看一遍。
  useEffect(() => {
    if (!isTauriRuntime()) return;
    let alive = true;
    let unlisten: (() => void) | undefined;
    void listen<string>('xingshu:game-release-changed', ({ payload }) => {
      cachedDiskByInstallId.delete(payload);
      if (alive && payload === here.current) void recheck();
    }).then((fn) => {
      if (!alive) fn();
      else unlisten = fn;
    });
    return () => {
      alive = false;
      if (unlisten) unlisten();
    };
    // 只订阅一次；recheck 用到的都是 ref。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const tips = zh ? LAUNCH_TIPS_ZH : LAUNCH_TIPS_EN;

  useEffect(() => {
    if (!busy) return;
    const timer = setInterval(() => {
      setTipIndex((index) => (index + 1) % tips.length);
    }, 6500);
    return () => clearInterval(timer);
  }, [busy, tips.length]);

  /** 启动游戏。both 是先装上星枢插件再启动，start 是直接启动。 */
  const launch = async (behavior: 'start' | 'both') => {
    if (!installationId || launching.current) return;
    const revision = targetRevision.current;
    const stillHere = () => mounted.current && installationId === here.current && revision === targetRevision.current;
    launching.current = true;
    setLocationOpen(false);
    setTipIndex((index) => (index + 1) % tips.length);
    // 在别处装过、卸过星枢插件的，最后那条进度还留着，不清掉会先显示一下旧的。
    setComponentProgress(null);
    setBusy(true);
    setLaunchProblem('');
    setSkippedAt(null);
    setPhase('checking');
    try {
      // Steam 直接启动时仍核对文件。优先共用在途检查，否则可沿用已验证的清单，
      // 结果仅用于判断是否等待插件连接，不更新模组页的版本或缓存时间。
      const directSteam = behavior === 'start' && target.channel.startsWith('STEAM_') && !rechecking;
      const withPlugin = behavior === 'both';
      let check = readDisk(installationId, false, withPlugin ? 'beforeLaunch' : directSteam ? 'directSteam' : 'full');
      let current = await check.value;
      // 检查时若碰上强制刷新或插件变更，跟随最新的检查，不能拿旧状态决定是否安装。
      // 跟着页面的检查读到的，没有等官方服务器回答：游戏刚更新的还看不出来，进了游戏插件就被换掉，所以也再查一次。
      const unasked = withPlugin && !check.local && current?.state !== 'installable';
      if ((!current || !check.current() || unasked) && stillHere()) {
        check = readDisk(installationId, false, withPlugin ? 'beforeLaunch' : 'full');
        current = await check.value;
      }
      if (!stillHere()) return;
      if (!current || !check.current()) {
        setPhase('idle');
        return;
      }
      if (check.local && withPlugin) noteDisk(installationId, current);
      else if (check.local && !sameSnapshot(disk, current)) {
        // 直启读到了文件变化。让普通检查独立更新页面，不把旧清单当成刚从服务器取到的。
        cachedDiskByInstallId.delete(installationId);
        void readDisk(installationId).value.catch(() => undefined);
      }
      let installed = current.state === 'installed';
      // 点的时候页面上的状态可能已经过时（比如游戏刚更新），以刚读到的为准：装得上才装，装不上就直接启动。
      if (behavior === 'both' && current.state === 'installable') {
        setPhase('installing');
        // 插件装不上时后端也照常答复，原因在 skipped 里，游戏接着启动。报错的（比如游戏正在运行）才停下。
        const value = await invoke<LauncherDiskState>('launcher_install', { installationId });
        if (!stillHere()) {
          cachedDiskByInstallId.delete(installationId);
          return;
        }
        notePluginChange(skippedDisk(value));
        if (value.skipped) {
          setSkippedAt({ ...value.skipped, id: installationId });
          if (isCoreConflict(value.skipped)) noteConflict(true);
        }
        installed = value.state === 'installed';
      }
      setPhase('starting');
      const start = await invoke<GameLaunchResult>('launcher_start', { installationId });
      if (!stillHere()) return;
      if (!start.success && !start.alreadyRunning) throw new Error(start.message);
      setPluginWantedAt(behavior === 'both' ? installationId : '');
      waitingForPlugin.current = installed || current.state === 'updateAvailable' ? 'starting' : null;
      fastStartupUntil.current = Date.now() + STARTUP_FAST_POLL_MS;
      setPhase('connecting');
      for (let attempt = 0; attempt < 14 && stillHere(); attempt++) {
        const value = await invoke<LauncherSession>('launcher_session', { installationId }).catch(() => undefined);
        if (!stillHere()) return;
        if (value) noteLiveSession(installationId, value);
        if (value?.runtimeVersion || (value?.running && !installed)) {
          confirmedLaunch.current = { id: installationId, at: Date.now() };
          setPhase(value.runtimeVersion ? 'connected' : 'waiting');
          return;
        }
        await new Promise((resolve) => setTimeout(resolve, 1100));
      }
      if (stillHere()) setPhase('waiting');
    } catch (error) {
      if (!stillHere()) return;
      if (isCoreConflict(error)) noteConflict(true);
      else setLaunchProblem(errorText(error, zh));
      setPhase('idle');
    } finally {
      launching.current = false;
      if (mounted.current) setBusy(false);
    }
  };

  const refresh = () => {
    if (pendingScan.current) return pendingScan.current;
    const origin = targetRevision.current;
    setRechecking(true);
    setSessionRead(previous => previous?.error ? undefined : previous);
    // 在点的这一下就清掉，不等检查完：那时可能已经又启动过一次，会把新的报错也清掉。
    setLaunchProblem('');
    const scan = target.refresh(true).then(() => {
      if (!mounted.current) return;
      scanOrigin.current = origin;
      setRefreshes((count) => count + 1);
    }).finally(() => {
      pendingScan.current = null;
    });
    pendingScan.current = scan;
    return scan;
  };

  const channelShort = channelLabel(target.channel, zh);
  // 星枢插件现在装不上的原因，只看文件；已经装了、或者启动时会自动装的，是 null。
  const fileIssue = explainPluginIssue(disk, { id: target.channel, name: channelShort }, zh);
  const componentUpdate = disk?.state === 'updateAvailable';
  const hasPlugin = disk?.state === 'installed' || componentUpdate;
  /** 上一次从这里启动时插件没装上的原因。插件连上了，或者游戏没开着、插件已经在了，就不用再提。 */
  const skipped = skippedAt?.id === installationId && !session?.runtimeVersion && (session?.running || !hasPlugin) ? skippedAt : null;
  /** 从这里启动、本该带上插件的这一局，因为游戏刚更新没带上。写明接下来怎么做，别的情况是空串。已经说了没装上的原因时，不再说这一句。 */
  const missed =
    session?.running && !session.runtimeVersion && pluginWantedAt === installationId && !(skipped && disk?.state === 'installable') ? missedUpdate(disk, zh) : '';
  const diskIssue = fileIssue && missed ? { ...fileIssue, note: missed } : fileIssue;
  // 游戏里的插件正连着，说明它在起作用，文件认不认得都不影响。
  const pluginIssue = session?.runtimeVersion ? null : diskIssue;
  // 文件能不能装（diskIssue）已经说清楚的，不再另说冲突；插件已经装着的，冲突只碍着更新，点更新时会说。
  const conflict = disk?.state === 'installable' && conflictAt === installationId;
  /** 要靠插件的功能现在为什么用不了：插件装不上，或者有冲突的文件要先处理。只看文件，游戏连没连着由各页自己看。 */
  const blocker = diskIssue ?? (conflict ? conflictIssue(zh) : null);
  /** 要靠插件的模组现在启用了，也得等插件装上才生效。启动时会自动装上插件的不算。 */
  const waitsForPlugin = Boolean(pluginIssue) || conflict || skippedStays(skipped);
  const action = launcherAction(disk, session);
  const installedComponentVersion = stripComponentPrefix(disk?.version);
  const availableComponentVersion = stripComponentPrefix(disk?.availableVersion);
  const folderShort = shortFolderName(target.selected?.install_path);

  const actionLabel = {
    checking: zh ? '正在检查游戏' : 'Checking game',
    running: zh ? '游戏正在运行' : 'Game running',
    start: zh ? '启动游戏' : 'Launch game',
    startOfficial: zh ? '启动游戏' : 'Launch game',
  }[action];

  const downloaded = componentProgress ? bytesDone(componentProgress) : '';

  const progressText = {
    idle: '',
    checking: zh ? '正在核对安装位置' : 'Checking installation',
    installing:
      // 后端也写了一句，但叫法和这里不一样，英文界面里也还是中文。
      // 后端先联网取清单，取到了才报第一条进度，那时还没开始装。
      !componentProgress || componentProgress.stage === 'downloading'
        ? `${zh ? '正在下载星枢插件' : 'Downloading the XingShu plugin'}${downloaded && (zh ? `（${downloaded}）` : ` (${downloaded})`)}`
        : installStep(componentProgress.stage, zh, componentProgress),
    starting: zh ? '正在启动游戏' : 'Starting game',
    connecting: zh ? '等待游戏连接星枢' : 'Waiting for XingShu',
    connected: zh ? '星枢插件已连接' : 'XingShu plugin connected',
    waiting: missed || (skipped ? skippedTitle(zh) : zh ? '游戏已启动，进入大厅后会自动更新状态' : 'Game launched; status updates in the lobby'),
  }[phase];

  // 装插件占“核对”到“启动”中间那一段，照后端报的百分之几往前走，装完接着往下，不会退回去。
  const installFrom = launchPhaseProgress('checking');
  const phasePercent =
    phase === 'installing'
      ? Math.round(installFrom + ((launchPhaseProgress('starting') - installFrom) * (componentProgress?.percent ?? 0)) / 100)
      : launchPhaseProgress(phase);

  const diskLabel = disk
    ? {
        installed: zh ? '已安装' : 'Installed',
        installable: zh ? '未安装，纯净启动' : 'Not installed, clean launch',
        updateAvailable: zh
          ? `已安装旧版 ${installedComponentVersion || ''}`.trim()
          : `Installed ${installedComponentVersion || 'older'} (update available)`,
        incompatible: zh ? '资源版本需核对' : 'Version mismatch',
        resourceMissing: zh ? '需先进入游戏一次' : 'Open the game first',
        packageMissing: zh ? '缺少安装包' : 'Package missing',
        unsupported: zh ? '此渠道暂无插件' : 'Unsupported edition',
      }[disk.state]
    : installationId
      ? checkProblem
        ? zh
          ? '检查未完成'
          : 'Check failed'
        : zh
          ? '检查中'
          : 'Checking'
      : zh
        ? '待选择游戏'
        : 'Choose an installation';

  const connectionLabel = session?.runtimeVersion
    ? zh
      ? '星枢插件已连接'
      : 'Plugin connected'
    : session?.running
      ? zh
        ? '游戏正在运行'
        : 'Game running'
      : session
        ? zh
          ? '游戏未运行'
          : 'Game stopped'
        : zh
          ? '待检测'
          : 'Pending detection';

  const accountLabel = accountError
    ? zh
      ? '暂时无法校验'
      : 'Check unavailable'
    : account === undefined
      ? zh
        ? '查询中'
        : 'Checking'
      : account
        ? zh
          ? '已连接'
          : 'Connected'
        : zh
          ? '未连接'
          : 'Not connected';

  const componentDetail =
    componentUpdate && installedComponentVersion && availableComponentVersion
      ? zh
        ? `已安装 ${installedComponentVersion}，可前往模组页更新到 ${availableComponentVersion} 或还原`
        : `${installedComponentVersion} → ${availableComponentVersion}`
      : installedComponentVersion
        ? zh
          ? `已安装 ${installedComponentVersion}`
          : `Installed ${installedComponentVersion}`
        : availableComponentVersion && disk?.state === 'installable'
          ? zh
            ? `可前往模组页选择安装 ${availableComponentVersion}`
            : `Optional in Mods (${availableComponentVersion})`
          : zh
            ? '纯净原版直接启动'
            : 'Pure vanilla launch';

  const uidMismatch = Boolean(account && session?.playerId && String(account.uid) !== session.playerId);

  const pipelineNodes: PipelineNode[] = [
    {
      key: 'account',
      label: zh ? '游戏账号' : 'Game account',
      value: accountLabel,
      detail: account
        ? account.nick
          ? `${account.nick} · UID ${account.uid}`
          : `UID ${account.uid}`
        : zh
          ? '可选：登录后同步云端数据'
          : 'Optional cloud data sync',
      state: account ? 'ok' : accountError ? 'warn' : 'idle',
    },
    {
      key: 'directory',
      label: zh ? '游戏位置' : 'Game folder',
      value: installationId ? folderShort || (zh ? '已选择' : 'Selected') : zh ? '尚未选择' : 'Not set',
      detail: target.selected?.install_path || (zh ? '在底部启动栏中选择或粘贴游戏位置' : 'Pick or paste a folder in the launch bar'),
      state: installationId ? 'ok' : 'warn',
    },
    {
      key: 'component',
      label: zh ? '星枢插件' : 'XingShu plugin',
      value: diskLabel,
      detail: componentDetail,
      state: disk?.state === 'installed' ? 'ok' : disk?.state === 'installable' || componentUpdate ? 'info' : disk ? 'warn' : 'idle',
    },
    {
      key: 'bridge',
      label: zh ? '局内连接' : 'In-game bridge',
      value: connectionLabel,
      detail: session?.runtimeVersion
        ? zh
          ? `运行时 ${session.runtimeVersion}`
          : `Runtime ${session.runtimeVersion}`
        : session?.playerId
          ? `UID ${session.playerId}`
          : zh
            ? '进入游戏大厅后自动连接'
            : 'Connects after entering the lobby',
      state: session?.runtimeVersion ? 'ok' : session?.running ? 'info' : 'idle',
    },
  ];

  return {
    zh,
    target,
    installationId,
    disk,
    session,
    account,
    accountError,
    phase,
    busy,
    checkProblem,
    conflict,
    noteConflict,
    // 已经选好位置时，在对话框里填错路径不影响检查和启动，只在对话框里说。
    activeError: launchProblem || checkProblem || (installationId ? '' : locationError(target.error, zh)),
    locationOpen,
    setLocationOpen,
    tip: tips[tipIndex % tips.length],
    nextTip: () => setTipIndex((index) => (index + 1) % tips.length),
    launch,
    watch,
    confirmSession,
    refresh,
    /** 点了“重新检查”、还没出结果。 */
    rechecking,
    recheck,
    notePluginChange,
    channelShort,
    folderShort,
    action,
    actionLabel,
    progressText,
    missed,
    skipped,
    phasePercent,
    hasPlugin: Boolean(hasPlugin),
    diskIssue,
    pluginIssue,
    blocker,
    waitsForPlugin,
    componentUpdate,
    /** 安装或更新插件时，星枢要先把它适配到当前的游戏版本。 */
    needsAdapting: adaptReady(disk),
    /** 暂停使用的模组要等什么。 */
    pausedUntil: pausedUntil(disk),
    installedComponentVersion,
    availableComponentVersion,
    diskLabel,
    connectionLabel,
    accountLabel,
    uidMismatch,
    pipelineNodes,
  };
}

export type LaunchController = ReturnType<typeof useLaunchState>;

const LaunchContext = createContext<LaunchController | null>(null);

/** active：现在这一页要说游戏在不在运行、星枢连没连上，要一直看着。 */
export function LaunchProvider({ active, children }: { active: boolean; children: ReactNode }) {
  const value = useLaunchState(active);
  // 数据页右栏的全服出场率读一次要几秒，启动器打开后就在后台先读好。
  // 等 1.5 秒再读，让开刚打开时读游戏目录、读模组清单的那一阵。
  useEffect(() => {
    const timer = window.setTimeout(warmHotHeroes, 1500);
    return () => window.clearTimeout(timer);
  }, []);
  return <LaunchContext.Provider value={value}>{children}</LaunchContext.Provider>;
}

export function useLaunch(): LaunchController {
  const value = useContext(LaunchContext);
  if (!value) throw new Error('useLaunch must be used inside <LaunchProvider>');
  return value;
}

/**
 * 这一页放着“启动游戏”，或者要说游戏在不在运行：开着这一页时一直看着，
 * 游戏一退出按钮就回来，一开起来按钮就让开。外壳已经替它看着的页面（Layout 的 LIVE_ROUTES）不用再写。
 */
export function useWatchGame() {
  const { watch } = useLaunch();
  useEffect(() => watch(), [watch]);
}
