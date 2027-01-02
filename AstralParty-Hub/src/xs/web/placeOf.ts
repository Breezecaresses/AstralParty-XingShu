/** 顶栏和手机底栏的几个去处。手机底栏最后还有一个“我的”。 */
export type PlaceId = 'mods' | 'stats' | 'wishes' | 'bot' | 'dev' | 'me';

/** 一个地址属于哪个去处。管理后台和找不到的页面不属于任何一个。 */
export function placeOf(pathname: string): PlaceId | null {
  const at = (...starts: string[]) => starts.some((start) => pathname === start || pathname.startsWith(`${start}/`));
  if (at('/dashboard', '/extensions/mods', '/mod', '/author')) return 'mods';
  if (at('/stats', '/player/replay')) return 'stats';
  if (at('/wishes', '/feedback', '/bot-feedback')) return 'wishes';
  if (at('/bot')) return 'bot';
  if (at('/extensions/creator', '/extensions/plugin-guide')) return 'dev';
  if (at('/account', '/platform-account', '/player/card')) return 'me';
  return null;
}
