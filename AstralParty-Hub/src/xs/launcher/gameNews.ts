import type { LauncherDiskState } from '../../pages/launcher/launcherModel.ts';
import { adaptFailed, adaptReady, pausedModules } from './pluginIssue.ts';

/**
 * 游戏更新以后，主页用一句话说清星枢现在能不能用。
 *
 * 能不能用看的是这台电脑上查出来的情况，不等作者发公告：作者没来得及写，这里也照样说得准。
 * 只有亲眼见过版本从旧变新，才说“游戏更新到”。游戏比插件旧时，查出来的情况是一样的，不能说反。
 */
export type NewsMood =
  /** 照常能用 */ | 'ok'
  /** 能用，有几个模组先停着 */ | 'part'
  /** 启动游戏时会自动适配 */ | 'wait'
  /** 现在用不了 */ | 'down';

export interface GameSeen {
  version: string;
  /** 换到这个版本以前是哪一版；第一次见到时没有。 */
  from?: string;
  /** 什么时候见到它换的。 */
  at: number;
  /** 已经点过“知道了”。 */
  read?: boolean;
}

/** 照常能用的，几天以后就不算新闻了。 */
const FRESH = 3 * 24 * 60 * 60 * 1000;

const numbers = (version: string) => version.split(/\D+/).filter(Boolean).map(Number);

/** a 比 b 新。换成旧的（换渠道、退回旧版）不算更新。 */
export function newerGame(a: string, b: string): boolean {
  const [x, y] = [numbers(a), numbers(b)];
  for (let i = 0; i < Math.max(x.length, y.length); i++) {
    if ((x[i] ?? 0) !== (y[i] ?? 0)) return (x[i] ?? 0) > (y[i] ?? 0);
  }
  return false;
}

/** 这一次查出来的版本，和以前记着的合起来。没有变化时原样返回。 */
export function seeGame(before: GameSeen | null, version: string | null | undefined, now: number): GameSeen | null {
  if (!version || before?.version === version) return before;
  if (!before || !newerGame(version, before.version)) return { version, at: now };
  return { version, from: before.version, at: now };
}

/** 每处游戏各记各的：正式版和测试版更新的日子不一样。 */
const SEEN = 'xingshu.game.seen.v1:';

export function loadSeen(id: string): GameSeen | null {
  try {
    const value = JSON.parse(localStorage.getItem(SEEN + id) ?? 'null') as GameSeen | null;
    return value && typeof value.version === 'string' && typeof value.at === 'number' ? value : null;
  } catch {
    return null;
  }
}

export function keepSeen(id: string, value: GameSeen | null) {
  try {
    localStorage.setItem(SEEN + id, JSON.stringify(value));
  } catch {
    // 存不了就下次再说一遍。
  }
}

/** 游戏更新后换了文件夹（TapTap 是这样）：把以前是哪一版带过去，新位置才看得出是更新。 */
export function carrySeen(from: string, to: string) {
  const before = loadSeen(from);
  if (from !== to && before && !loadSeen(to)) keepSeen(to, { version: before.version, at: before.at });
}

export function newsMood(disk: LauncherDiskState | null | undefined): NewsMood | null {
  if (!disk) return null;
  if (adaptFailed(disk)) return 'down';
  // 装着旧的适配插件时，启动不会自动重做，待处理里会请玩家点“立即更新”，这里就不说。
  if (adaptReady(disk)) return disk.state === 'installable' ? 'wait' : null;
  // 没有连上服务器、还不能确认的，不说能用，也不说不能用。原因在待处理里。
  if (disk.state === 'incompatible' && !disk.installerAvailable) return disk.channelOffline ? null : 'down';
  if (disk.state === 'installed' || disk.state === 'updateAvailable' || disk.state === 'installable') return pausedModules(disk).length ? 'part' : 'ok';
  return null;
}

export interface GameNews {
  mood: NewsMood;
  /** 主页的两行大字。 */
  headline: [string, string];
  note: string;
}

/**
 * paused：停着的那几个里玩家启用了的，叫什么。没有启用的不提，和主页别处一样。
 * usesCore：有没有启用要靠插件的模组。没有的话，启动时不装也不适配插件。
 */
export function gameNews(seen: GameSeen | null, disk: LauncherDiskState | null | undefined, paused: string[], usesCore: boolean, now: number, zh: boolean): GameNews | null {
  let mood = newsMood(disk);
  // 查不出现在是哪一版时不说：手上记着的可能还是上一次更新。
  if (!seen?.from || seen.read || !mood || disk?.gameVersion !== seen.version) return null;
  if (mood === 'wait' && !usesCore) return null;
  if (mood === 'part' && !paused.length) mood = 'ok';
  if (mood === 'ok' && now - seen.at > FRESH) return null;
  const lead = zh ? `游戏更新到 ${seen.version}，` : `The game is now ${seen.version}.`;
  const adapted = disk?.adaptation?.status === 'active';
  switch (mood) {
    case 'ok':
      return {
        mood,
        headline: [lead, zh ? '星枢照常能用。' : 'XingShu still works.'],
        note: adapted
          ? zh ? '星枢已经自动适配这个版本，启用的模组都会生效。' : 'XingShu adapted itself to this version. All your mods load.'
          : zh ? '星枢支持这个版本，启用的模组都会生效。' : 'XingShu supports this version. All your mods load.',
      };
    case 'part': {
      const names = paused.slice(0, 3).join(zh ? '、' : ', ');
      return {
        mood,
        headline: [lead, zh ? `有 ${paused.length} 个模组暂停使用。` : `${paused.length} of your mods ${paused.length === 1 ? 'is' : 'are'} paused.`],
        note: zh
          ? `${names}${paused.length > 3 ? ` 等 ${paused.length} 个` : ''}要等插件更新后才能恢复，其他模组照常生效。`
          : `${names}${paused.length > 3 ? ` and ${paused.length - 3} more` : ''} will be back with a plugin update. Everything else works.`,
      };
    }
    case 'wait':
      return {
        mood,
        headline: [lead, zh ? '启动时会自动适配。' : 'XingShu adapts at launch.'],
        note: zh ? '点击“启动游戏”即可，星枢会先适配这个版本。没有适配成功时，游戏照常启动，只是不载入模组。' : 'Just launch the game. If adapting does not work, the game still starts, without mods.',
      };
    default:
      return {
        mood,
        headline: [lead, zh ? '星枢暂时不能用。' : 'XingShu does not work yet.'],
        // 更新了一次，仍比插件支持的版本旧：要更新的是游戏，不是插件。
        note: disk?.gameBehind
          ? zh ? '当前的游戏版本低于星枢插件支持的版本，请先更新游戏。在此之前启动游戏，不会载入需要插件的模组。' : 'This game version is older than the one the plugin supports. Update the game first. Until then the game runs without the mods that need the plugin.'
          : zh ? '请等待插件更新。在此之前游戏可以照常玩，只是不载入需要插件的模组。' : 'Wait for a plugin update. Until then the game runs without the mods that need it.',
      };
  }
}
