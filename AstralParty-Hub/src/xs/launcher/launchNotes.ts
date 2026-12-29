import { useLaunch } from './launchController';
import { absentIssue, conflictIssue, type PluginIssue, skippedNote, skippedTitle } from './pluginIssue';
import { useMods } from './modsController';

/**
 * 启动和星枢插件方面要用户处理的事：怎么说、按钮写什么、点了做什么。
 * 主页把它们列进“需要你处理”，模组页和方案页放在标题下面，用的是同一份。
 */
export interface LaunchNote {
  key: string;
  title: string;
  note: string;
  /** 只有一行地方时用的整句。 */
  line: string;
  /** 按钮上现在的字。 */
  action: string;
  /** 这个按钮会换的几种字。按最长的那种留宽，换字时旁边的东西不动。 */
  words?: string[];
  run: () => void;
  /** 已经点过，正在等结果：按钮换了字，不变淡。 */
  waiting?: boolean;
  /** 现在还不能点，比如游戏正开着。 */
  locked?: boolean;
  /** 按钮旁边多一个去处。 */
  also?: { label: string; to: string };
}

export function useLaunchNotes(): {
  /** 检查或启动没有成功。 */
  error: LaunchNote | null;
  /** 有文件和星枢插件冲突，处理之前插件装不上。 */
  conflict: LaunchNote | null;
  /** 上一次启动时插件没装上，游戏照常启动了。 */
  skipped: LaunchNote | null;
  /** 星枢插件现在装不上。 */
  plugin: LaunchNote | null;
  /** 官方已有新版游戏，要从官方启动器进入一次，星枢才找得到。 */
  newer: LaunchNote | null;
} {
  const launch = useLaunch();
  const mods = useMods();
  const { zh, pluginIssue } = launch;

  const checking = zh ? '正在检查…' : 'Checking…';
  const again = zh ? '重新检查' : 'Check again';
  const recheck = {
    action: launch.rechecking ? checking : again,
    words: [again, checking],
    waiting: launch.rechecking,
    run: () => void launch.refresh(),
  };
  // 备份安装会把冲突的文件移走，先让用户看到是哪些，再由用户决定。
  const files = zh ? '检查冲突文件' : 'Check the files';
  const inspect = {
    action: launch.rechecking ? checking : files,
    words: [files, checking],
    waiting: launch.rechecking,
    run: () => void mods.inspectCore(),
  };

  const errorTitle = zh ? '检查或启动时出现问题' : 'Checking or launching failed';
  const error: LaunchNote | null = launch.activeError
    ? {
        key: 'error',
        title: errorTitle,
        note: launch.activeError,
        line: zh ? `${errorTitle}：${launch.activeError}` : `${errorTitle}: ${launch.activeError}`,
        also: { label: zh ? '检查问题' : 'Diagnostics', to: '/diagnostics' },
        ...recheck,
      }
    : null;

  const { title: conflictTitle, note: conflictNote } = conflictIssue(zh);
  const conflict: LaunchNote | null = launch.conflict
    ? { key: 'conflict', title: conflictTitle, note: conflictNote, line: zh ? `${conflictTitle}。${conflictNote}` : `${conflictTitle}. ${conflictNote}`, ...inspect }
    : null;

  // 冲突的文件、装不上的原因已经有一条在说的，不再列这一条。
  const why = launch.skipped && !launch.conflict && !pluginIssue ? skippedNote(launch.skipped, zh) : '';
  const [install, installing] = zh ? ['立即安装', '安装中'] : ['Install now', 'Installing'];
  const skipped: LaunchNote | null = why
    ? {
        key: 'skipped',
        title: skippedTitle(zh),
        note: why,
        line: zh ? `${skippedTitle(zh)}。${why}` : `${skippedTitle(zh)}. ${why}`,
        action: mods.installingCore ? installing : install,
        words: [install, installing],
        waiting: mods.installingCore,
        locked: launch.action === 'running',
        run: () => void mods.installCore(),
      }
    : null;

  const version = launch.disk?.newerVersion;
  const newerTitle = zh ? `发现新的游戏版本 ${version}` : `Game version ${version} is available`;
  const newerNote = zh ? '请先从 TapTap 进入一次游戏，再重新检查。' : 'Start the game from TapTap once, then check again.';
  const newer: LaunchNote | null = version
    ? { key: 'newer-game', title: newerTitle, note: newerNote, line: zh ? `${newerTitle}。${newerNote}` : `${newerTitle}. ${newerNote}`, ...recheck }
    : null;

  const plugin: LaunchNote | null = pluginIssue && {
    key: 'plugin-issue',
    title: pluginIssue.title,
    note: pluginIssue.note,
    line: zh
      ? `${pluginIssue.title}，需要星枢插件的模组${pluginIssue.effect}。${pluginIssue.note}`
      : `${pluginIssue.title}. Mods that need the plugin ${pluginIssue.effect}. ${pluginIssue.note}`,
    ...(pluginIssue.kind === 'files'
      ? inspect
      : pluginIssue.kind === 'channel'
        ? { action: zh ? '更改渠道' : 'Change edition', run: () => launch.setLocationOpen(true) }
        : recheck),
  };

  return { error, conflict, skipped, plugin, newer };
}

/**
 * 要从游戏里读数据、或者指挥游戏的功能现在为什么用不了。比 launch.blocker 多一种：插件还没装，
 * 启用的模组又都不靠它，这时从星枢启动也不会装上，照“先启动游戏”去做永远连不上。
 */
export function usePluginGate(): PluginIssue | null {
  const launch = useLaunch();
  const mods = useMods();
  return launch.blocker ?? (launch.disk?.state === 'installable' && mods.ready && !mods.usesCore ? absentIssue(launch.zh) : null);
}
