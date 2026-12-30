import type { LauncherDiskState, SkippedInstall } from '../../pages/launcher/launcherModel.ts';
import { errorText } from './errorText.ts';

type PluginDisk = Pick<LauncherDiskState, 'state' | 'installerAvailable' | 'adaptation' | 'gameBehind' | 'channelOffline'>;

/**
 * 星枢插件现在为什么装不上，以及该怎么办。
 *
 * 官方模组和含代码的模组都要靠星枢插件。插件已经装着，或者启动游戏时会自动装上，就没有问题（null）。
 * 其余几种情况启动游戏也不会装它，这些模组开着也不生效，凡是说“会载入几个模组”的地方都要照实说。
 *
 * - version   游戏程序和插件支持的版本对不上：游戏刚更新、插件还没适配，或者游戏自己还没更新；
 *             星枢试过自动适配、没有成功的，和没有连上服务器、还不能确认的也算，只是说法不同
 * - files     版本对得上，但插件要替换的那个文件不认得：多半是别的插件改过，备份后可以装
 * - resource  那个文件不在：这台电脑上还没进过大厅，或者游戏更新后换了位置
 * - channel   插件不支持这个渠道（现在是 Steam 国际服）
 * - conflict  游戏文件夹里有和插件冲突的文件。检查插件状态时看不出来，安装或启动时被拦下才知道，见 conflictIssue
 * - absent    插件只是还没装，但启用的模组都不靠它，启动游戏不会顺带装上，见 absentIssue 和 usePluginGate
 * - unknown   别的说不清的情况
 */
export type PluginIssueKind = 'version' | 'files' | 'resource' | 'channel' | 'conflict' | 'absent' | 'unknown';

export interface PluginIssue {
  kind: PluginIssueKind;
  /** 原因，半句话，后面能接“，……”。不带句号。 */
  title: string;
  /** 怎么处理，完整的句子。 */
  note: string;
  /** 要靠插件的模组会怎样，接在“N 个模组”后面。 */
  effect: string;
  /** 星枢多半启动不了这个版本的游戏，要请玩家从官方启动器启动。 */
  officialOnly: boolean;
}

export function pluginIssueKind(disk?: PluginDisk): PluginIssueKind | null {
  if (!disk) return null;
  switch (disk.state) {
    case 'installed':
    case 'updateAvailable':
    case 'installable':
      return null;
    case 'incompatible':
      // 后端先核对游戏程序，对不上就停在那里，installerAvailable 是 false；程序对得上、文件不认得时是 true。
      return disk.installerAvailable ? 'files' : 'version';
    case 'resourceMissing':
      return 'resource';
    case 'unsupported':
      return 'channel';
    default:
      return 'unknown';
  }
}

export function pluginIssue(
  disk: PluginDisk | undefined,
  channel: { id: string; name: string },
  zh: boolean,
): PluginIssue | null {
  const kind = pluginIssueKind(disk);
  if (!kind) return null;
  const effect = notForNow(zh);
  // 适配过的版本后端认得，哪个渠道都能从星枢启动。
  if (kind === 'version' && adaptFailed(disk)) {
    return {
      kind,
      title: zh ? '星枢插件未能适配当前的游戏版本' : 'The XingShu plugin could not be adapted to this game version',
      // 不说“已恢复原版”：自动还原可能还没做成。从星枢启动时后端会再还原一次，不成就拦下并说明原因。
      note: disk?.gameBehind
        ? zh
          ? '当前的游戏版本低于星枢插件支持的版本，请先更新游戏。在此之前从星枢启动游戏，不会载入星枢插件。'
          : 'This game version is older than the one the plugin supports. Update the game first. Until then, launching from XingShu starts the game without the plugin.'
        : zh
          ? '自动适配没有成功，请等待插件更新。在此之前从星枢启动游戏，不会载入星枢插件。'
          : 'Automatic adapting did not work. Wait for a plugin update. Until then, launching from XingShu starts the game without the plugin.',
      effect,
      officialOnly: false,
    };
  }
  // Steam 渠道由 Steam 启动，不核对版本；其他渠道的版本不认得时，后端不让从星枢启动。
  const officialOnly = kind === 'version' && !channel.id.startsWith('STEAM_');
  // 连上以后可能就能用，不能说成“不支持”。
  if (kind === 'version' && disk?.channelOffline) {
    return {
      kind,
      title: zh ? '没有连上游戏官方服务器，还不能确认星枢插件是否支持当前的游戏版本' : 'The game’s official server was not reached, and support for this game version is not confirmed yet',
      note: zh
        ? '请连接网络后重新检查。在此之前，请从官方启动器启动游戏。'
        : 'Connect to the internet, then check again. Until then, start the game from its official launcher.',
      effect,
      officialOnly,
    };
  }
  switch (kind) {
    case 'version':
      return {
        kind,
        title: zh ? '星枢插件暂不支持当前的游戏版本' : 'The XingShu plugin does not support this game version yet',
        note: officialOnly
          ? zh
            ? '请先将游戏更新到最新版本。如果已是最新版本，请等待插件适配，期间请从官方启动器启动游戏。'
            : 'Update the game first. If it is already up to date, wait for the plugin to catch up and start the game from its official launcher meanwhile.'
          : zh
            ? '请先将游戏更新到最新版本。如果已是最新版本，请等待插件适配，期间仍可启动游戏。'
            : 'Update the game first. If it is already up to date, wait for the plugin to catch up. You can still launch the game.',
        effect,
        officialOnly,
      };
    case 'files':
      return {
        kind,
        title: zh ? '星枢插件要用的游戏文件已被改动' : 'A game file the XingShu plugin needs has been changed',
        note: zh
          ? '通常是其他插件占用了同一个文件。检查后可以备份这些文件，再安装星枢插件。'
          : 'Usually another plugin uses the same file. Check which files are involved, back them up, then install the plugin.',
        // 文件不认得，里面到底有没有插件说不准。
        effect: zh ? '可能不会生效' : 'may not load',
        officialOnly,
      };
    case 'resource':
      return {
        kind,
        title: zh ? '未找到星枢插件要用的游戏资源' : 'A game file the XingShu plugin needs was not found',
        note: zh
          ? '请启动游戏进入大厅，再退出游戏回到这里。如果仍有此提示，请等待插件适配。'
          : 'Launch the game, reach the lobby, then quit and come back. If this message stays, wait for the plugin to catch up.',
        effect,
        officialOnly,
      };
    case 'channel':
      return {
        kind,
        title: zh ? `星枢插件暂不支持 ${channel.name}` : `The XingShu plugin does not support ${channel.name} yet`,
        note: zh ? '如果选错了渠道，可以重新选择。' : 'If this is the wrong edition, pick another one.',
        effect,
        officialOnly,
      };
    default:
      return {
        kind,
        title: zh ? '暂时无法安装星枢插件' : 'The XingShu plugin cannot be installed right now',
        note: zh ? '未能读取插件的安装信息，请检查网络后重新检查。' : 'Its install details could not be read. Check your network and try again.',
        effect,
        officialOnly,
      };
  }
}

/** 安装或启动时查出了冲突的文件：处理之前插件装不上，要靠它的功能都用不了。 */
export function conflictIssue(zh: boolean): PluginIssue {
  return {
    kind: 'conflict',
    title: zh ? '游戏文件夹中存在与星枢冲突的文件' : 'Files in the game folder conflict with XingShu',
    note: zh
      ? '通常是其他插件留下的。检查后可以备份这些文件，再安装星枢插件。'
      : 'Usually left by another plugin. Check which files they are, back them up, then install the plugin.',
    effect: notForNow(zh),
    officialOnly: false,
  };
}

/** 插件还没装，启动游戏也不会顺带装上：要从游戏里读数据、指挥游戏的功能，得先去模组页装。 */
export function absentIssue(zh: boolean): PluginIssue {
  return {
    kind: 'absent',
    title: zh ? '游戏中尚未安装星枢插件' : 'The XingShu plugin is not installed in the game',
    note: zh ? '前往模组页点击“立即安装”即可。' : 'Open the Mods page and click “Install now”.',
    effect: notForNow(zh),
    officialOnly: false,
  };
}

/** 装上去或重装时，星枢会先把插件适配到当前的游戏版本。 */
export function adaptReady(disk?: PluginDisk): boolean {
  return disk?.adaptation?.status === 'ready' && (disk.state === 'installable' || disk.state === 'updateAvailable');
}

/** 试过自动适配，没有成功。 */
export function adaptFailed(disk?: PluginDisk): boolean {
  return disk?.adaptation?.status === 'failed';
}

/** 装着的插件里，哪几个官方模组在当前的游戏版本上停用了。插件没装时不算：装上以后才知道。 */
export function pausedModules(disk?: PluginDisk): string[] {
  return disk?.state === 'installed' || disk?.state === 'updateAvailable' ? disk.adaptation?.pausedModules ?? [] : [];
}

/**
 * 插件要先适配才能装时的说法。不说“游戏已更新”：游戏比插件旧时也是这个状态。
 * when：launch 启动游戏时会自动装，now 只能点按钮装，quit 游戏正开着，wait 正忙着别的（原因由页面另写）。
 */
export function adaptText(when: 'launch' | 'now' | 'quit' | 'wait', zh: boolean): string {
  const lead = zh ? '星枢插件尚未适配当前的游戏版本' : 'The XingShu plugin is not adapted to this game version yet';
  switch (when) {
    case 'launch':
      return zh ? `${lead}。启动游戏时会自动适配并安装，也可以立即安装。` : `${lead}. Launching the game adapts and installs it automatically, or you can install it now.`;
    case 'now':
      return zh ? `${lead}，可以立即适配并安装。` : `${lead}. You can adapt and install it now.`;
    case 'quit':
      return zh ? `${lead}，退出游戏后即可适配并安装。` : `${lead}. Quit the game to adapt and install it.`;
    default:
      return zh ? `${lead}。` : `${lead}. `;
  }
}

/** 装着的是以前适配的插件，要重做一次。启动游戏时不会自动重做，和插件有新版本时一样。working：已经在做了，不再叫人去点。 */
export function readaptWords(zh: boolean, working = false): { title: string; note: string } {
  return {
    title: zh ? '星枢插件需重新适配当前的游戏版本' : 'The XingShu plugin needs re-adapting to this game version',
    note: working
      ? zh ? '星枢会自动完成适配。' : 'XingShu adapts it automatically.'
      : zh ? '点击“立即更新”，星枢会自动完成适配。' : 'Click “Upgrade now” and XingShu adapts it automatically.',
  };
}

/** 检查问题页说装着哪一版：官方发布的只写版本号，自动适配的要说明。 */
export function installedNote(disk: PluginDisk | undefined, version: string | undefined, zh: boolean): string {
  const number = version ? (zh ? `版本 ${version}` : `Version ${version}`) : '';
  if (disk?.adaptation?.status !== 'active') return number;
  return zh ? `${number && `${number}，`}已由星枢自动适配当前的游戏版本。` : `${number ? `${number}, adapted` : 'Adapted'} by XingShu to this game version.`;
}

/** 这一局要用到插件，但游戏的文件启动后才换成新的，插件没能带上。不是这种情况时是空串。只看文件，这一局的情况由调用的地方判断。 */
export function missedUpdate(disk: PluginDisk | undefined, zh: boolean): string {
  if (disk?.state === 'resourceMissing') {
    return zh
      ? '游戏文件刚更新，这一局没有星枢。请进入大厅后退出，再从星枢启动一次即可。'
      : 'The game files were just updated, so XingShu is not in this session. Reach the lobby, quit, then launch from XingShu once more.';
  }
  if (disk?.state !== 'installable') return '';
  return zh
    ? '游戏文件刚更新，这一局没有星枢。退出后从星枢再启动一次即可。'
    : 'The game files were just updated, so XingShu is not in this session. Quit, then launch from XingShu once more.';
}

/** 从启动栏启动时插件没装上，游戏照常启动。这一次没有插件，原因见 skippedNote。 */
export function skippedTitle(zh: boolean): string {
  return zh ? '这一次启动未载入星枢插件' : 'This launch went ahead without the XingShu plugin';
}

/** 启动栏里，游戏开着的时候写的。 */
export function skippedRunning(zh: boolean): string {
  return zh ? '游戏正在运行，这一次启动未载入星枢插件' : 'The game is running, this time without the XingShu plugin';
}

/** 没装上的原因和接下来怎么做。已经有别的提示在说的（冲突的文件、未能适配），是空串。 */
export function skippedNote({ code, message }: SkippedInstall, zh: boolean): string {
  const said = errorText({ code, message }, zh);
  switch (code) {
    case 'CONFLICT_CONFIRM_REQUIRED':
    case 'ADAPT_FAILED':
      return '';
    case 'RUNTIME_PREFETCH':
      return zh
        ? '游戏刚更新，新的游戏文件没有下载成功。请检查网络，再次启动游戏时会重试。'
        : 'The game was just updated and its new files could not be downloaded. Check your network. The next launch tries again.';
    case 'REMOTE_CONTENT':
      return zh
        ? '星枢插件下载失败。请检查网络，再次启动游戏时会重试。'
        : 'The plugin could not be downloaded. Check your network. The next launch tries again.';
    case 'ADAPT_INCOMPLETE':
      return zh
        ? '自动适配未完成，适配程序可能被安全软件拦截。再次启动游戏时会重试。'
        : 'Automatic adapting did not finish. Security software may have blocked it. The next launch tries again.';
    case 'INSTALL_FAILED':
      return zh ? `星枢插件安装失败。${said}` : `Installing the plugin failed. ${said}`;
    default:
      return said;
  }
}

/** 再启动一次也还是装不上，要玩家先处理的。其余的下次启动会自己重试。 */
export function skippedStays(skipped: SkippedInstall | null): boolean {
  return skipped?.code === 'ADAPT_MODIFIED' || skipped?.code === 'ORIGINAL_MISSING';
}

/**
 * 没装上时后端答复的状态，记成下次检查会读到的样子。适配没跑完的，这一次写的是“适配失败”，
 * 其实还可以再试，照原样记下来，页面会同时叫人等插件更新。
 */
export function skippedDisk({ skipped, ...disk }: LauncherDiskState): LauncherDiskState {
  if (skipped?.code !== 'ADAPT_INCOMPLETE' || !disk.adaptation) return disk;
  return { ...disk, state: 'installable', installerAvailable: true, adaptation: { ...disk.adaptation, status: 'ready' } };
}

export interface InstallBytes {
  downloadedBytes?: number;
  totalBytes?: number;
  /** 后端写的说明，只用来分辨下载的是什么，不显示。 */
  detail?: string;
}

/** 下载了多少，“4.1 / 10.0 MB”。不写百分之几：旁边的进度条按整个安装算，会对不上。还不知道多大时是空串。 */
export function bytesDone({ downloadedBytes = 0, totalBytes = 0 }: InstallBytes): string {
  return totalBytes > 0 ? `${(downloadedBytes / 1048576).toFixed(1)} / ${(totalBytes / 1048576).toFixed(1)} MB` : '';
}

/** 安装插件走到哪一步。下载插件那一步由启动栏自己写。 */
export function installStep(stage: string, zh: boolean, bytes: InstallBytes = {}): string {
  if (stage === 'fetching') {
    const done = bytesDone(bytes);
    // 手里没有原版的备份，卸载或“备份后安装”时重新下载一份，和游戏更新无关。
    const words = bytes.detail?.includes('原版')
      ? zh ? '正在重新下载游戏原版资源' : 'Downloading the original game file again'
      : zh ? '正在下载游戏更新的文件' : 'Downloading the updated game files';
    return done ? (zh ? `${words}（${done}）` : `${words} (${done})`) : words;
  }
  return stage === 'adapting'
    ? zh ? '正在为当前的游戏版本适配星枢插件' : 'Adapting the XingShu plugin to this game version'
    : zh ? '正在备份并安装星枢插件' : 'Backing up and installing';
}

/**
 * 模组页安装插件时进度条旁边的字。下载游戏文件、适配这两步要多花时间，说清楚在做什么，做完接着往下说；
 * 两步都没有的，一直是开头那一句。opening 是开头那一句，说过别的以后才有。
 */
export function installDetail<T extends { detail: string; opening?: string }>(shown: T, step: InstallBytes & { stage: string }, zh: boolean): T {
  const extra = step.stage === 'fetching' || step.stage === 'adapting';
  if (!extra && !shown.opening) return shown;
  const opening = shown.opening ?? shown.detail;
  return { ...shown, opening, detail: step.stage === 'downloading' ? opening : `${installStep(step.stage, zh, step)}…` };
}

/**
 * 暂停的模组要等什么：
 * - release   没有能用的新版插件，等作者发布
 * - update    官方的新版插件已经支持当前的游戏版本，更新就恢复
 * - readapt   要重新适配一次，做完才知道能不能用
 * - launcher  悬浮球只知道装着的插件不是最新，分不清是上面哪一种，请人去启动器里更新
 */
export type PausedUntil = 'release' | 'update' | 'readapt' | 'launcher';

export function pausedUntil(disk?: PluginDisk): PausedUntil {
  if (disk?.state !== 'updateAvailable') return 'release';
  return adaptReady(disk) ? 'readapt' : 'update';
}

/** 被暂停的模组：一句标题、一句原因、放在“已启用”后面的状态，各页都用这一份。 */
export function pausedTitle(names: string[], zh: boolean): string {
  if (names.length === 1) return zh ? `“${names[0]}”暂停使用` : `“${names[0]}” is paused`;
  return zh ? `${names.length} 个模组暂停使用` : `${names.length} mods are paused`;
}

/** listed：有好几个时列出来的名字；只说一个、前面已经写了是哪个的不用传。 */
export function pausedNote(zh: boolean, until: PausedUntil, listed = ''): string {
  if (until === 'release') {
    return zh
      ? `当前的游戏版本暂不支持${listed || '此模组'}，请等待插件更新。`
      : `This game version does not support ${listed || 'it'} yet. Wait for a plugin update.`;
  }
  const lead = zh ? `当前的星枢插件暂不支持${listed || '此模组'}` : `The installed plugin does not support ${listed || 'this mod'} yet`;
  switch (until) {
    case 'update':
      return zh ? `${lead}，更新后恢复使用。` : `${lead}. Update the plugin to fix this.`;
    case 'readapt':
      return zh ? `${lead}，重新适配后再确认能否使用。` : `${lead}. Re-adapt the plugin to check again.`;
    default:
      return zh ? `${lead}，请在启动器中更新插件。` : `${lead}. Update the plugin in the launcher.`;
  }
}

/** 放在“已启用”后面，也接在“N 个模组暂停使用，”后面。 */
export function pausedState(zh: boolean, until: PausedUntil): string {
  switch (until) {
    case 'update':
      return zh ? '更新星枢插件后恢复使用' : 'Works again once the plugin is updated';
    case 'readapt':
      return zh ? '重新适配后再确认能否使用' : 'Re-adapt the plugin to check again';
    case 'launcher':
      return zh ? '请在启动器中更新星枢插件' : 'Update the plugin in the launcher';
    default:
      return zh ? '目前暂停使用，等待插件更新' : 'Paused until the plugin is updated';
  }
}

/** 接在“已安装，下次启动游戏时生效。”这类结果后面。 */
export function pausedAfter(done: string, names: string[], until: PausedUntil, zh: boolean): string {
  const title = pausedTitle(names, zh);
  if (zh) return `${done}${title}，${until === 'release' ? '请等待插件更新' : pausedState(zh, until)}。`;
  return `${done} ${until === 'readapt' || until === 'launcher' ? `${title}. ${pausedState(zh, until)}` : `${title} until the plugin is updated`}.`.trim();
}

/** 一次启用了好几个、里面有暂停的：说清哪些什么时候生效。 */
export function pausedRest(zh: boolean, until: PausedUntil): string {
  switch (until) {
    case 'update':
      return zh ? '暂停使用的模组更新星枢插件后恢复使用，其余下次启动游戏时生效。' : 'Paused mods work again once the plugin is updated, the rest take effect on the next launch.';
    case 'readapt':
      return zh ? '暂停使用的模组需重新适配后再确认能否使用，其余下次启动游戏时生效。' : 'Paused mods need the plugin re-adapted, the rest take effect on the next launch.';
    case 'launcher':
      return zh ? '暂停使用的模组需在启动器中更新星枢插件，其余下次启动游戏时生效。' : 'Paused mods need the plugin updated in the launcher, the rest take effect on the next launch.';
    default:
      return zh ? '暂停使用的模组需等待插件更新，其余下次启动游戏时生效。' : 'Paused mods wait for a plugin update, the rest take effect on the next launch.';
  }
}

/** 启动栏里接在“N 个”后面。fresh：里面还有新增的模组，它们没有用过，不能说“恢复”。重新适配要另外点，直接启动的这一次仍不会生效。 */
export function pausedEffect(zh: boolean, until: PausedUntil, fresh = false): string {
  if (until !== 'update') return notForNow(zh);
  return zh ? `更新星枢插件后${fresh ? '生效' : '恢复使用'}` : 'will load once the plugin is updated';
}

/** 停用着的里面也有几个用不了，接在说明末尾。没有时是空串。 */
export function pausedOff(count: number, zh: boolean): string {
  if (!count) return '';
  return zh ? `另有 ${count} 个已停用的模组也暂不支持。` : `${count} disabled ${count === 1 ? 'mod is' : 'mods are'} not supported either.`;
}

export function notForNow(zh: boolean): string {
  return zh ? '暂时不会生效' : 'will not load for now';
}

/** 玩家自己处理完就能装上插件：备份冲突的文件，或者前往模组页安装。其余的只能等。 */
export function canInstall(issue: PluginIssue | null): boolean {
  return !issue || issue.kind === 'files' || issue.kind === 'conflict' || issue.kind === 'absent';
}

/** 要靠插件、插件又没装上的模组什么时候生效，放在“已启用”后面。 */
export function needsPlugin(issue: PluginIssue | null, zh: boolean): string {
  if (issue && !canInstall(issue)) return issue.effect;
  return zh ? '安装星枢插件后生效' : 'takes effect once the plugin is installed';
}

/** 没有原版文件的备份，卸载时要从官方重新下载。 */
export function noOriginal(zh: boolean): string {
  return zh ? '没有游戏原文件的备份，卸载时会重新下载，需要联网。' : 'There is no backup of the original game file. Removing the plugin downloads it again, which needs an internet connection.';
}

/** 卸载以后说什么。没有原版备份、也没重新下载成的，插件文件已经移走，游戏下次启动时自己下载，同样算卸载成功。 */
export function removedText(disk: PluginDisk, zh: boolean): string {
  if (disk.state === 'installed' || disk.state === 'updateAvailable') {
    return zh
      ? '未能还原为游戏原版，星枢插件仍在游戏中，请重试。'
      : 'The original game file could not be put back, so the XingShu plugin is still in the game. Try again.';
  }
  if (disk.state === 'resourceMissing') {
    return zh ? '已卸载星枢插件，游戏下次启动时会自动下载原版文件。' : 'Plugin removed. The game downloads its original file the next time it starts.';
  }
  return zh ? '已卸载星枢插件，游戏已还原为原版。' : 'Plugin removed. The game is back to vanilla.';
}

/**
 * 检查问题页除了自己列的几行，还会把后端读游戏文件时的提醒原样列出来。有两条不用再列：
 * - “指纹不同”：后端只和最早的一版插件比，插件好好装着也会报。装没装、文件认不认得，“星枢插件”那一行已经说了。
 * - “同定位冲突插件文件”：文件不认得、或者查出了冲突时，那一行说的就是这件事。
 */
export function fileWarnings(warnings: string[], kind: PluginIssueKind | null | undefined): string[] {
  const told = kind === 'files' || kind === 'conflict';
  return warnings.filter(
    (text) =>
      !text.includes('运行时指纹不同') &&
      !text.includes('与已知版本不一致') &&
      !(told && text.includes('同定位冲突插件文件')),
  );
}

/** “原因，暂时无法做某事。”给开房、网桥这些要靠插件的功能用。文件不认得时说不准，只说“可能”。 */
export function pluginBlocks(issue: PluginIssue, what: { zh: string; en: string }, zh: boolean): string {
  if (issue.kind === 'absent') {
    return zh ? `${issue.title}，在模组页安装后才能${what.zh}。` : `${issue.title}, so ${what.en} will not work until you install it on the Mods page.`;
  }
  const unsure = issue.kind === 'files';
  return zh
    ? `${issue.title}，${unsure ? '可能' : '暂时'}无法${what.zh}。`
    : `${issue.title}, so ${what.en} ${unsure ? 'may not work' : 'will not work for now'}.`;
}
