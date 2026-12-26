/** 网页上挪了地方的旧地址。发出去的链接、收藏夹、搜索引擎里都还有，每一条都要继续有效。 */

/** 只有启动器里才有的页面，网页上打开就去首页。 */
const LAUNCHER_ONLY = [
  'tools', 'extensions/launcher', 'extensions/plugins', 'extensions/packages', 'extensions/import',
  'player/profile', 'player/accounts', 'account/center', 'player/characters', 'player/cards', 'player/chips', 'player/maps', 'player/matches',
  'room', 'runtime', 'spectator', 'bridge', 'diagnostics', 'maintenance/transactions', 'maintenance/backups',
];

export const OLD_ADDRESSES: ReadonlyArray<readonly [from: string, to: string]> = [
  ['atelier', '/dashboard'],
  ['atelier/*', '/dashboard'],
  // 有人把编号直接接在清单地址后面分享（比如 /extensions/mods/pc-voice）。
  ['extensions/mods/:modId', '/mod/:modId'],
  ['data', '/stats'],
  ['bot-guide', '/bot'],
  ['extensions/bot-guide', '/bot'],
  ['tools/plugin-guide', '/extensions/plugin-guide'],
  ['settings', '/account?tab=settings'],
  // 收藏的是带文件名的首页。
  ['index.html', '/dashboard'],
  // 网站地图里公布过的，搜索引擎里可能还有。
  ['characters', '/dashboard'],
  ['matches', '/dashboard'],
  ['replay', '/player/replay'],
  ...LAUNCHER_ONLY.map((from) => [from, '/dashboard'] as const),
];

/** 旧地址去哪：“:名字”换成地址里的那一段，问号后面的参数原样留着。 */
export function movedTo(target: string, url: string, params: Readonly<Record<string, string | undefined>> = {}): string {
  const [path, own] = target.split('?');
  const { searchParams } = new URL(url);
  new URLSearchParams(own).forEach((value, key) => searchParams.set(key, value));
  const query = searchParams.toString();
  return `${path.replace(/:(\w+)/g, (_, key: string) => encodeURIComponent(params[key] ?? ''))}${query ? `?${query}` : ''}`;
}
