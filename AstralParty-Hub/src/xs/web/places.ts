import { SHAPES } from './shapes';
import { PAGE_GLYPHS } from '../launcher/glyphPaths';

/** 顶栏和手机底栏的几个去处。手机底栏最后还有一个“我的”。 */
export type PlaceId = 'mods' | 'stats' | 'wishes' | 'bot' | 'dev' | 'me';

export const PLACES: Array<{ id: Exclude<PlaceId, 'me'>; to: string; zh: string; en: string; glyph: readonly string[] }> = [
  { id: 'mods', to: '/dashboard', zh: '模组', en: 'Mods', glyph: SHAPES.mods },
  { id: 'stats', to: '/stats', zh: '数据统计', en: 'Stats', glyph: PAGE_GLYPHS.ranking },
  { id: 'wishes', to: '/wishes', zh: '许愿反馈', en: 'Wishes', glyph: SHAPES.wish },
  { id: 'bot', to: '/bot', zh: 'Bot', en: 'Bot', glyph: SHAPES.bot },
  { id: 'dev', to: '/extensions/creator', zh: '开发者', en: 'Creators', glyph: PAGE_GLYPHS.plugins },
];

/** 首页有两个地址。 */
export const isHome = (pathname: string) => pathname === '/dashboard' || pathname === '/extensions/mods';

/** 一个地址属于哪个去处。管理后台和找不到的页面不属于任何一个。 */
export function placeOf(pathname: string): PlaceId | null {
  const at = (...starts: string[]) => starts.some((start) => pathname === start || pathname.startsWith(`${start}/`));
  if (at('/dashboard', '/extensions/mods', '/mod', '/author')) return 'mods';
  if (at('/stats', '/player/replay')) return 'stats';
  if (at('/wishes', '/feedback')) return 'wishes';
  if (at('/bot')) return 'bot';
  if (at('/extensions/creator', '/extensions/plugin-guide')) return 'dev';
  if (at('/account', '/platform-account', '/player/card')) return 'me';
  return null;
}
