import { isTauriRuntime } from '../../../shared/runtime';
import type { PanelKind } from './useDeskBall';

/** 小窗和换小人外面那圈描边的宽度。窗口要留出来，不然会被切掉。 */
export const RING = 5;
export const MENU_WIDTH = 330;
/** 换小人按这么大画，屏幕放不下时整个缩小。 */
export const PICKER_WIDTH = 1480;
export const PICKER_HEIGHT = 900;
const PICKER_ROOM = 24;

export function pickerScale(): number {
  // 浏览器里预览时按页面的大小。
  const [availWidth, availHeight] = isTauriRuntime() ? [window.screen.availWidth, window.screen.availHeight] : [window.innerWidth, window.innerHeight];
  return Math.min(1, (availWidth - PICKER_ROOM) / (PICKER_WIDTH + 2 * RING), (availHeight - PICKER_ROOM) / (PICKER_HEIGHT + 2 * RING));
}

/** 打开时先给的大小。窗口里的内容排好以后会按量到的再调一次，所以差一点没关系。 */
export function roughSize(kind: Exclude<PanelKind, null>): [width: number, height: number] {
  if (kind === 'tip') return [200, 88];
  if (kind === 'menu') return [MENU_WIDTH + 2 * RING, 440];
  const scale = pickerScale();
  return [(PICKER_WIDTH + 2 * RING) * scale, (PICKER_HEIGHT + 2 * RING) * scale];
}
