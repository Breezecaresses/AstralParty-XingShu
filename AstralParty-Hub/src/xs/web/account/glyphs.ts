import { PAGE_GLYPHS } from '../../launcher/glyphPaths';
import { SHAPES } from '../shapes';
import type { TabId } from './tabs';

/** 六格各用什么图形。账号页最上面那一行和顶栏的账号菜单用同一套。 */
export const TAB_GLYPHS: Readonly<Record<TabId, readonly string[]>> = {
  profile: PAGE_GLYPHS.matches,
  'game-bindings': PAGE_GLYPHS.accounts,
  projects: PAGE_GLYPHS.plugins,
  collections: SHAPES.heart,
  'edit-profile': PAGE_GLYPHS.profile,
  settings: SHAPES.sliders,
};
