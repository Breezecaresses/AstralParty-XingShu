import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { useTranslation } from '../../i18n';
import { readNativeIdentity } from '../../shared/nativeCloudIdentity';
import { nativeLoginIssue } from '../../shared/profileLibrary';
import { profileRequests } from '../../shared/profileRequests';
import { isTauriRuntime } from '../../shared/runtime';
import { errorText, isCoreConflict, isGameGone, locationError, saysGameGone } from './errorText';
import { conflictIssue, pluginIssue as explainPluginIssue } from './pluginIssue';
import { warmHotHeroes } from './useHomeStats';
import { useWindowReturn } from './useWindowReturn';
import type { GameLaunchResult } from '../../shared/types';
import { extensionChannels, useExtensionTarget } from '../../pages/extensions/ExtensionWorkspace';
import {
  LAUNCH_TIPS_EN,
  LAUNCH_TIPS_ZH,
  type LaunchPhase,
  type ConflictInspectReport,
  type LauncherDiskState,
  type LauncherSession,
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
const cachedDiskByInstallId = new Map<string, { value: LauncherDiskState; at: number }>();
const cachedSessionByInstallId = new Map<string, LauncherSession>();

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
  const [sessionRead, setSessionRead] = useState<{ id: string; value: LauncherSession } | undefined>(() => {
    if (!installationId) return undefined;
    const hit = cachedSessionByInstallId.get(installationId);
    return hit ? { id: installationId, value: hit } : undefined;
  });
  const disk = diskRead?.id === installationId ? diskRead.value : undefined;
  const session = sessionRead?.id === installationId ? sessionRead.value : undefined;
  const [account, setAccount] = useState<GameAccount | null>();
  const [accountError, setAccountError] = useState(false);
  const [phase, setPhase] = useState<LaunchPhase>('idle');
  const phaseRef = useRef<LaunchPhase>('idle');
  phaseRef.current = phase;
  const [componentProgress, setComponentProgress] = useState<ComponentProgress | null>(null);
  const [locationOpen, setLocationOpen] = useState(false);
  const [tipIndex, setTipIndex] = useState(0);
  /** 上一次检查没有成功。任何一次检查成功，包括自动重看的那些，就不再提。 */
  const [checkProblem, setCheckProblem] = useState('');
  /** 上一次启动没有成功。再次启动、点“重新检查”之后不再提。 */
  const [launchProblem, setLaunchProblem] = useState('');
  /** 在哪个游戏位置查出过和星枢插件冲突的文件。检查插件状态时看不出冲突，所以单独记着，装上插件或者查过没有了才清掉。 */
  const [conflictAt, setConflictAt] = useState('');
  const [busy, setBusy] = useState(false);
  const [refreshes, setRefreshes] = useState(0);
  const [rechecking, setRechecking] = useState(false);
  const forceCoreRefresh = useRef(false);
  const launching = useRef(false);
  const mounted = useRef(true);
  const here = useRef(installationId);
  here.current = installationId;
  /** 装上或卸掉过几次插件。检查途中发生过，那次读到的就是旧的。 */
  const pluginChanges = useRef(0);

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
  const noteDisk = (id: string, value: LauncherDiskState) => {
    cachedDiskByInstallId.set(id, { value, at: Date.now() });
    if (!mounted.current || here.current !== id) return;
    setDiskRead({ id, value });
    setCheckProblem('');
    if (value.state === 'installed') clearConflict(id);
  };
  const readDisk = async (id: string, forceRefresh = false) => {
    const before = pluginChanges.current;
    const value = await invoke<LauncherDiskState>('launcher_check', { installationId: id, forceRefresh });
    if (before === pluginChanges.current) noteDisk(id, value);
    return value;
  };
  /** 刚装上或卸掉插件：后端会把新的状态一起带回来，直接用，页面不用等整套检查再跑一遍才改口。 */
  const notePluginChange = (value: LauncherDiskState) => {
    pluginChanges.current++;
    noteDisk(installationId, value);
    clearConflict(installationId);
    // 上一次没启动成功多半就是插件没装上，现在动过了，不再提。
    setLaunchProblem('');
  };
  /** 查出了冲突的文件，或者查过确实没有。 */
  const noteConflict = (found: boolean) => (found ? setConflictAt(installationId) : clearConflict(installationId));
  /** 查出过冲突的，重新检查时顺便看文件还在不在：玩家可能已经自己挪走了。没查成就保持原样。 */
  const recheckConflict = async (id: string) => {
    if (!id || id !== conflictAt || launching.current) return;
    const report = await invoke<ConflictInspectReport>('launcher_inspect_conflicts', { installationId: id }).catch(() => undefined);
    if (report && !report.hasConflicts && mounted.current && !launching.current) clearConflict(id);
  };

  // 换了游戏位置，上一处的结果就不算数了。
  useEffect(() => {
    setCheckProblem('');
    setLaunchProblem('');
    setPhase('idle');
  }, [installationId]);

  useEffect(() => {
    if (!installationId) {
      setRechecking(false);
      return;
    }
    const forceRefresh = forceCoreRefresh.current;
    forceCoreRefresh.current = false;
    const cachedDisk = cachedDiskByInstallId.get(installationId);
    if (cachedDisk) {
      setDiskRead({ id: installationId, value: cachedDisk.value });
    }
    if (refreshes === 0 && !forceRefresh && cachedDisk && Date.now() - cachedDisk.at < DISK_CACHE_TTL_MS) {
      return;
    }
    let alive = true;
    void Promise.all([
      readDisk(installationId, forceRefresh).catch((error) => {
        if (!alive) return;
        // 之前读到的也不留，否则下次重新检查会先闪一下旧状态。
        cachedDiskByInstallId.delete(installationId);
        setDiskRead(undefined);
        setCheckProblem(errorText(error, zh));
      }),
      recheckConflict(installationId),
    ]).finally(() => {
      if (alive) setRechecking(false);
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
    const id = here.current;
    if (changed) {
      pluginChanges.current++;
      setLaunchProblem('');
    }
    if (id && (changed || !launching.current)) await readDisk(id).catch(() => undefined);
  };
  useWindowReturn(() => {
    void recheck();
    void recheckConflict(here.current);
  }, 10_000);

  // 只在要说“游戏在不在运行”的页面（或正在启动）才轮询，别的页面不打扰后端。
  const [watchers, setWatchers] = useState(0);
  const watch = useCallback(() => {
    setWatchers((count) => count + 1);
    return () => setWatchers((count) => count - 1);
  }, []);
  const polling = active || busy || watchers > 0;
  useEffect(() => {
    if (!installationId || !polling) return;
    const cachedSess = cachedSessionByInstallId.get(installationId);
    if (cachedSess) {
      setSessionRead({ id: installationId, value: cachedSess });
    }
    let alive = true;
    // 在别的页面看到过游戏不见了，回到这里时已经接回来了，也要再看一遍。
    let gone = saysGameGone(checkProblem);
    let timer: ReturnType<typeof setTimeout> | undefined;
    async function poll() {
      if (!alive) return;
      if (typeof document !== 'undefined' && document.hidden) {
        timer = setTimeout(poll, 5000);
        return;
      }
      let missing = '';
      const result = await invoke<LauncherSession>('launcher_session', { installationId }).catch((error) => {
        if (isGameGone(error)) missing = errorText(error, zh);
        return undefined;
      });
      if (!alive) return;
      // 开着星枢时游戏被移走或卸载了，要说出来，不能一直写“正在检查”；又回来了（比如重新接上硬盘）就再看一遍。
      if (missing) setCheckProblem(missing);
      else if (gone && result) void recheck();
      // 游戏不在时点过启动，留下的也是这一句，找得到了就不作数。别的没启动成的原因照旧留着。
      if (result) setLaunchProblem((said) => (saysGameGone(said) ? '' : said));
      gone = Boolean(missing) || (gone && !result);
      if (result) {
        cachedSessionByInstallId.set(installationId, result);
      } else {
        cachedSessionByInstallId.delete(installationId);
      }
      setSessionRead(result ? { id: installationId, value: result } : undefined);
      // 游戏已经开起来了，刚才没启动成功就不用再提。
      if (result?.running) setLaunchProblem('');
      if (result?.runtimeVersion) setPhase((previous) => (previous === 'waiting' ? 'connected' : previous));
      const delay = phaseRef.current === 'waiting' ? 2000 : 5000;
      timer = setTimeout(poll, delay);
    }
    const onVisibilityChange = () => {
      if (!document.hidden && alive) {
        if (timer) clearTimeout(timer);
        void poll();
      }
    };
    if (typeof document !== 'undefined') {
      document.addEventListener('visibilitychange', onVisibilityChange);
    }
    void poll();
    return () => {
      alive = false;
      if (timer) clearTimeout(timer);
      if (typeof document !== 'undefined') {
        document.removeEventListener('visibilitychange', onVisibilityChange);
      }
    };
  }, [installationId, refreshes, polling]);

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
    launching.current = true;
    setLocationOpen(false);
    setTipIndex((index) => (index + 1) % tips.length);
    // 在别处装过、卸过星枢插件的，最后那条进度还留着，不清掉会先显示一下旧的。
    setComponentProgress(null);
    setBusy(true);
    setLaunchProblem('');
    setPhase('checking');
    try {
      const current = await readDisk(installationId);
      if (!mounted.current) return;
      let installed = current.state === 'installed';
      // 点的时候页面上的状态可能已经过时（比如游戏刚更新），以刚读到的为准：装得上才装，装不上就直接启动。
      if (behavior === 'both' && current.state === 'installable') {
        setPhase('installing');
        const value = await invoke<LauncherDiskState>('launcher_install', { installationId });
        if (!mounted.current) return;
        notePluginChange(value);
        installed = value.state === 'installed';
      }
      setPhase('starting');
      const start = await invoke<GameLaunchResult>('launcher_start', { installationId });
      if (!mounted.current) return;
      if (!start.success && !start.alreadyRunning) throw new Error(start.message);
      setPhase('connecting');
      for (let attempt = 0; attempt < 14 && mounted.current; attempt++) {
        const value = await invoke<LauncherSession>('launcher_session', { installationId }).catch(() => undefined);
        if (!mounted.current) return;
        if (value) {
          cachedSessionByInstallId.set(installationId, value);
          setSessionRead({ id: installationId, value });
        }
        if (value?.runtimeVersion) {
          setPhase('connected');
          return;
        }
        // An official-only launch is complete when its process is confirmed.
        if (value?.running && !installed) break;
        await new Promise((resolve) => setTimeout(resolve, 1100));
      }
      if (mounted.current) setPhase('waiting');
    } catch (error) {
      if (!mounted.current) return;
      if (isCoreConflict(error)) noteConflict(true);
      else setLaunchProblem(errorText(error, zh));
      setPhase('idle');
    } finally {
      launching.current = false;
      if (mounted.current) setBusy(false);
    }
  };

  const refresh = async () => {
    setRechecking(true);
    // 在点的这一下就清掉，不等检查完：那时可能已经又启动过一次，会把新的报错也清掉。
    setLaunchProblem('');
    forceCoreRefresh.current = true;
    await target.refresh(true);
    if (mounted.current) setRefreshes((count) => count + 1);
  };

  /** 打开悬浮球。没打开时返回原因，成功返回空串。 */
  const openModulePanel = () =>
    invoke('open_module_panel', { installationId: installationId || null }).then(
      () => '',
      (error) => errorText(error, zh),
    );

  const channelShort = channelLabel(target.channel, zh);
  // 星枢插件现在装不上的原因，只看文件；已经装了、或者启动时会自动装的，是 null。
  const diskIssue = explainPluginIssue(disk, { id: target.channel, name: channelShort }, zh);
  // 游戏里的插件正连着，说明它在起作用，文件认不认得都不影响。
  const pluginIssue = session?.runtimeVersion ? null : diskIssue;
  // 文件能不能装（diskIssue）已经说清楚的，不再另说冲突；插件已经装着的，冲突只碍着更新，点更新时会说。
  const conflict = disk?.state === 'installable' && conflictAt === installationId;
  /** 要靠插件的功能现在为什么用不了：插件装不上，或者有冲突的文件要先处理。只看文件，游戏连没连着由各页自己看。 */
  const blocker = diskIssue ?? (conflict ? conflictIssue(zh) : null);
  /** 要靠插件的模组现在启用了，也得等插件装上才生效。启动时会自动装上插件的不算。 */
  const waitsForPlugin = Boolean(pluginIssue) || conflict;
  const action = launcherAction(disk, session);
  const componentUpdate = disk?.state === 'updateAvailable';
  const hasPlugin = disk?.state === 'installed' || componentUpdate;
  const installedComponentVersion = stripComponentPrefix(disk?.version);
  const availableComponentVersion = stripComponentPrefix(disk?.availableVersion);
  const folderShort = shortFolderName(target.selected?.install_path);

  const actionLabel = {
    checking: zh ? '正在检查游戏' : 'Checking game',
    running: zh ? '游戏正在运行' : 'Game running',
    start: zh ? '启动游戏' : 'Launch game',
    startOfficial: zh ? '启动游戏' : 'Launch game',
  }[action];

  const downloaded =
    componentProgress && componentProgress.totalBytes > 0
      ? `${(componentProgress.downloadedBytes / 1048576).toFixed(1)} / ${(componentProgress.totalBytes / 1048576).toFixed(1)} MB`
      : '';

  const progressText = {
    idle: '',
    checking: zh ? '正在核对安装位置' : 'Checking installation',
    installing:
      // 后端也写了一句，但叫法和这里不一样，英文界面里也还是中文。
      // 后端先联网取清单，取到了才报第一条进度，那时还没开始装。
      !componentProgress || componentProgress.stage === 'downloading'
        ? `${zh ? '正在下载星枢插件' : 'Downloading the XingShu plugin'}${downloaded && (zh ? `（${downloaded}）` : ` (${downloaded})`)}`
        : zh
          ? '正在备份并安装星枢插件'
          : 'Backing up and installing',
    starting: zh ? '正在启动游戏' : 'Starting game',
    connecting: zh ? '等待游戏连接星枢' : 'Waiting for XingShu',
    connected: zh ? '星枢插件已连接' : 'XingShu plugin connected',
    waiting: zh ? '游戏已启动，进入大厅后会自动更新状态' : 'Game launched; status updates in the lobby',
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
    refresh,
    /** 点了“重新检查”、还没出结果。 */
    rechecking,
    recheck,
    notePluginChange,
    openModulePanel,
    channelShort,
    folderShort,
    action,
    actionLabel,
    progressText,
    phasePercent,
    hasPlugin: Boolean(hasPlugin),
    diskIssue,
    pluginIssue,
    blocker,
    waitsForPlugin,
    componentUpdate,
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
