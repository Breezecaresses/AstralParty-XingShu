import { errorMessage } from '../../pages/launcher/launcherModel.ts';

export function errorCode(error: unknown): string {
  return error && typeof error === 'object' && 'code' in error ? String((error as { code?: unknown }).code || '') : '';
}

/** 游戏文件夹里有别的插件的文件，后端要先得到确认才肯装星枢插件。 */
export const isCoreConflict = (error: unknown) =>
  errorCode(error) === 'CONFLICT_CONFIRM_REQUIRED' || errorMessage(error).includes('CONFLICT_CONFIRM_REQUIRED');

/** 选好的那处游戏不在了：被移动、卸载，或者装它的硬盘断开了。 */
export const isGameGone = (error: unknown) => ['GAME_NOT_FOUND', 'GAME_MISSING'].includes(errorCode(error));
/** 界面上写着的正是上面这件事。换过语言以后，写着的可能还是另一种语言。 */
export const saysGameGone = (said: string) => [true, false].some((zh) => said === errorText({ code: 'GAME_NOT_FOUND' }, zh));

/**
 * 从选文件的窗口导入模组时，后端先存一份临时副本，文件名前面加了一串编号，模组的名字也跟着带上了。
 * 名字和后端写好的句子里都会有，显示之前去掉。
 */
export const withoutTempId = (text: string) => text.replace(/[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}-/gi, '');

/**
 * 选游戏位置时的报错。后端在中文原因前面拼了一句英文，去掉它；认不出游戏版本、路径不对的，换成能照着做的话。
 */
export function locationError(message: string, zh: boolean): string {
  const detail = message.replace(/^Astral Party installation not found: /, '');
  if (detail.includes('唯一确认渠道')) {
    return zh
      ? '星枢无法识别这个文件夹中的游戏版本。请确认渠道是否选对。如果游戏刚更新，请先将星枢更新到最新版本；暂无新版本时，请从官方启动器启动游戏。'
      : 'XingShu does not recognise the game version in this folder. Check that the edition is right. If the game was just updated, update XingShu first; until a new version is out, start the game from its official launcher.';
  }
  return detail;
}

/** 后端的话里，渠道写的是编号。 */
const CHANNELS: Record<string, [string, string]> = {
  STEAM_CN: ['Steam 国服', 'Steam CN'],
  STEAM_GLOBAL: ['Steam 国际服', 'Steam Global'],
  TAPTAP: ['TapTap', 'TapTap'],
  BILIBILI: ['哔哩哔哩', 'Bilibili'],
  WEGAME: ['WeGame', 'WeGame'],
  ANDROID_CN: ['安卓', 'Android'],
};
const nameChannels = (text: string, zh: boolean) =>
  text.replace(/\b[A-Z]+(?:_[A-Z]+)?\b/g, (code) => CHANNELS[code]?.[zh ? 0 : 1] ?? code).replace(/(服|安卓|哩) (?=[一-鿿])/g, '$1');

/** 游戏更新或校验以后，模组改过的文件被换掉了。后端说的是“先核对安装状态”，换成能照着做的话。 */
export function adaptationText(reason: string | null | undefined, zh: boolean): string {
  if (!reason || /资源已更新、缺失或被其他模组修改|已被更新或替换/.test(reason)) {
    return zh
      ? '它替换的游戏文件已被游戏更新或文件校验换掉，请尝试卸载后重新安装。'
      : 'The game files it replaced were changed by a game update or a file check. Try removing it and installing it again.';
  }
  return reason;
}

/**
 * 出错时给玩家看的字。后端写的大多可以直接显示，这里只换掉几句：
 * 有的写死了英文，有的看完不知道该做什么。
 */
export function errorText(error: unknown, zh: boolean): string {
  const message = withoutTempId(errorMessage(error));
  switch (errorCode(error)) {
    case 'INSTALL_GAME_RUNNING':
    // 切换“原版立绘”时后端用的是另一个代号。
    case 'GAME_RUNNING':
      return zh ? '游戏正在运行，请先退出游戏，然后重试。' : 'The game is running. Quit it first, then try again.';
    case 'GAME_NOT_FOUND':
    case 'GAME_MISSING':
      return zh
        ? '未找到游戏，它可能已被移动或卸载，请重新选择游戏位置。'
        : 'The game was not found. It may have been moved or removed. Pick its folder again.';
    case 'FILE_READ_ERROR':
      return zh
        ? '无法读取文件，它可能正在更新，或者被其他程序占用，请稍后重试。'
        : 'A file could not be read. It may be updating or in use by another program. Try again in a moment.';
    // 只有 Steam（国服和国际服）切换“原版立绘”时会有：游戏的设置都在这一个文件里，读不懂就不写。
    case 'ANTI_CENSOR_ES3':
      return zh
        ? '无法读取游戏的设置文件，没有做任何更改。请启动一次游戏再退出，然后重试；也可以直接在游戏设置里更改“直播模式”。'
        : 'The game settings file could not be read, so nothing was changed. Start the game once, quit it, then try again. You can also change Live Mode in the game settings.';
    case 'LOADER_DENIED':
      return zh ? message : 'A file in the game folder could not be moved. Quit the game, run XingShu as administrator, then try again.';
    case 'LOADER_MOVE':
      return zh ? message : 'A file in the game folder could not be moved. Another program may be using it. Close that program, then try again.';
    case 'LOADER_BACKUPS':
      return zh ? message : 'There are too many backups of this file in “.xingshu-backup/loaders”. Clear some of them first.';
    case 'LOADER_UNFINISHED':
      return zh ? message : 'The game folder could not be checked. Try again.';
    case 'LOADER_CHANGED':
      return zh ? message : 'The file is no longer where it was. Check again.';
    case 'LOADER_TAKEN':
      return zh ? message : 'The game folder already has another file with that name, so nothing was changed.';
    case 'INSUFFICIENT_DISK_SPACE':
      return zh ? '磁盘空间不足，请先清理出一些空间，然后重试。' : 'Not enough disk space. Free up some space, then try again.';
    case 'ORIGINAL_MISSING':
      return zh
        ? message
        : 'There is no original game file to adapt the XingShu plugin to this game version, and your game files were not changed. Remove the XingShu plugin, then install it again.';
    case 'ORIGINAL_PENDING':
      return zh
        ? message
        : 'The changed game file was moved to “.xingshu-backup” in the game folder, but the original could not be downloaded. Check your network and try again, or launch the game to the lobby once, quit it, then install.';
    case 'ADAPT_MODIFIED':
      return zh
        ? message
        : 'A game file contains content from another plugin, so the XingShu plugin cannot be adapted, and your game files were not changed. Remove that plugin the way it provides, then try again.';
    case 'ADAPT_FAILED':
      return zh
        ? message
        : 'The XingShu plugin could not be adapted to this game version. Your game files were not changed, and you can still launch the game.';
    case 'ADAPT_INCOMPLETE':
      return zh
        ? message
        : 'Adapting the XingShu plugin did not finish, and your game files were not changed. Security software may have blocked it. Try again in a moment.';
    case 'RUNTIME_PREFETCH':
      return zh
        ? message
        : 'The new game files could not be downloaded. Check your network and disk space, then try again, or launch the game once so it updates itself.';
    case 'INCOMPATIBLE':
      if (message === '所选渠道的版本需要检查。') {
        return zh ? '当前的游戏版本暂时无法安装星枢插件。' : 'The XingShu plugin cannot be installed into this game version right now.';
      }
      if (message.startsWith('请从官方渠道启动') || message.startsWith('请先用官方启动器')) {
        return zh
          ? '星枢无法识别当前的游戏版本，请从官方启动器启动游戏。如果选错了渠道或游戏位置，请更改后重试。'
          : 'XingShu does not recognise this game version. Start the game from its official launcher. If the edition or folder is wrong, change it and try again.';
      }
      return message;
    default:
      if (message.startsWith('目标文件已被外部修改或游戏已更新') || message.startsWith('资源事务路径、文件归属或指纹已变化')) {
        return zh
          ? '它替换的游戏文件已被游戏更新或其他程序换掉。为避免覆盖新文件，星枢没有做任何更改。'
          : 'The game files it replaced were changed by a game update or another program. Nothing was changed, so the new files are safe.';
      }
      return nameChannels(message, zh);
  }
}
