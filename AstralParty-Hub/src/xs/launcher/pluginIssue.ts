import type { LauncherDiskState } from '../../pages/launcher/launcherModel.ts';

/**
 * 星枢插件现在为什么装不上，以及该怎么办。
 *
 * 官方模组和含代码的模组都要靠星枢插件。插件已经装着，或者启动游戏时会自动装上，就没有问题（null）。
 * 其余几种情况启动游戏也不会装它，这些模组开着也不生效，凡是说“会载入几个模组”的地方都要照实说。
 *
 * - version   游戏程序和插件支持的版本对不上：游戏刚更新、插件还没适配，或者游戏自己还没更新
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

export function pluginIssueKind(disk?: Pick<LauncherDiskState, 'state' | 'installerAvailable'>): PluginIssueKind | null {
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
  disk: Pick<LauncherDiskState, 'state' | 'installerAvailable'> | undefined,
  channel: { id: string; name: string },
  zh: boolean,
): PluginIssue | null {
  const kind = pluginIssueKind(disk);
  if (!kind) return null;
  const effect = zh ? '暂时不会生效' : 'will not load for now';
  // Steam 渠道由 Steam 启动，不核对版本；其他渠道的版本不认得时，后端不让从星枢启动。
  const officialOnly = kind === 'version' && !channel.id.startsWith('STEAM_');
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
    effect: zh ? '暂时不会生效' : 'will not load for now',
    officialOnly: false,
  };
}

/** 插件还没装，启动游戏也不会顺带装上：要从游戏里读数据、指挥游戏的功能，得先去模组页装。 */
export function absentIssue(zh: boolean): PluginIssue {
  return {
    kind: 'absent',
    title: zh ? '游戏中尚未安装星枢插件' : 'The XingShu plugin is not installed in the game',
    note: zh ? '前往模组页点击“立即安装”即可。' : 'Open the Mods page and click “Install now”.',
    effect: zh ? '暂时不会生效' : 'will not load for now',
    officialOnly: false,
  };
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
