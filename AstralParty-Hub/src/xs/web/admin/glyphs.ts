import { PAGE_GLYPHS } from '../../launcher/glyphPaths';
import { SHAPES } from '../shapes';
import type { TabId } from './tabs';

/** 五格各用什么图形。 */
export const TAB_GLYPHS: Readonly<Record<TabId, readonly string[]>> = {
  overview: SHAPES.stairs,
  queue: SHAPES.scan,
  credit: SHAPES.flag,
  users: PAGE_GLYPHS.profile,
  mods: SHAPES.mods,
};
