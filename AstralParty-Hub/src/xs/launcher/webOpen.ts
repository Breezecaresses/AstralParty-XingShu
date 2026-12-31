import { isSafeLauncherModRef, isSafeLauncherVersion } from '../../shared/launcherDeepLink.ts';
import { areModVersionsEquivalent } from '../../shared/workshopUpdate.ts';

/**
 * 网页上点“用星枢启动器安装”以后，启动器这一边怎么接。
 *
 * 网页用 xingshu:// 唤起启动器，后端（src-tauri/src/deep_link.rs）核对过，再换成启动器里的一个地址
 * /extensions/launcher?openMod=…&openVer=… 交过来。模组页认出它，转到那个模组的介绍页，
 * 由用户核对后自己点安装。任何时候都不自动安装。
 *
 * 游戏里看不到队友手牌时的提示也走同一条路，交过来的是 /hands，由 app/LauncherApp.tsx 直接转过去，不经过这里。
 */

export interface WebOpen {
  /** 模组的编号，或网址里的名字。工坊的详情接口两种都认。 */
  modRef: string;
  /** 网页上点的是哪个版本。只有版本列表里的按钮才带，主按钮不带。 */
  version: string;
}

/** 从地址里读出要打开哪个模组。没有，或者写得不对，返回 null。 */
export function readWebOpen(params: URLSearchParams): WebOpen | null {
  const modRef = (params.get('openMod') ?? '').trim();
  if (!isSafeLauncherModRef(modRef)) return null;
  // 后端拼地址时没有转义，版本号里的加号读出来会变成空格。版本号本来就不含空格，换回去即可。
  const version = (params.get('openVer') ?? '').trim().replace(/ /g, '+');
  return { modRef, version: isSafeLauncherVersion(version) ? version : '' };
}

/** 随地址带给介绍页，让它知道这次是从网页打开的。 */
export interface WebOpenState {
  xsFromWeb: { version: string };
}

export function readWebOpenState(state: unknown): { version: string } | null {
  const from = (state as Partial<WebOpenState> | null | undefined)?.xsFromWeb;
  return from && typeof from.version === 'string' ? { version: from.version } : null;
}

/**
 * 启动器只能安装工坊当前的版本。网页上点的是另一个版本时返回它，好把这件事说清楚。
 * 就是当前版本，或者点的那个版本已经装着，都没有要说的，返回空串。
 */
export function otherVersionPicked(picked: string, current?: string | null, installed?: string | null): string {
  if (!picked || !current || areModVersionsEquivalent(picked, current)) return '';
  return installed && areModVersionsEquivalent(picked, installed) ? '' : picked;
}
