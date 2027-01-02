import { SHAPES } from './shapes';
import { PAGE_GLYPHS } from '../launcher/glyphPaths';
import { placeOf, type PlaceId } from './placeOf';

export { placeOf, type PlaceId };

export const PLACES: Array<{ id: Exclude<PlaceId, 'me'>; to: string; zh: string; en: string; glyph: readonly string[] }> = [
  { id: 'mods', to: '/dashboard', zh: '模组', en: 'Mods', glyph: SHAPES.mods },
  { id: 'stats', to: '/stats', zh: '数据统计', en: 'Stats', glyph: PAGE_GLYPHS.ranking },
  { id: 'wishes', to: '/wishes', zh: '许愿反馈', en: 'Wishes', glyph: SHAPES.wish },
  { id: 'bot', to: '/bot', zh: 'Bot', en: 'Bot', glyph: SHAPES.bot },
  { id: 'dev', to: '/extensions/creator', zh: '开发者', en: 'Creators', glyph: PAGE_GLYPHS.plugins },
];

/** 首页有两个地址。 */
export const isHome = (pathname: string) => pathname === '/dashboard' || pathname === '/extensions/mods';
